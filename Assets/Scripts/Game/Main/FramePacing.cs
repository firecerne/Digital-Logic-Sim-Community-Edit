using System.Threading;
using DLS.Description;
using DLS.Simulation;
using Seb.Helpers;
using Seb.Vis.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace DLS.Game
{
	/// <summary>
	/// Controls how often frames are presented, independently of the rest of the game loop.
	/// </summary>
	/// <remarks>
	/// Frames are rendered every frame while something is changing (input, or the viewed chip's pin states), and only
	/// occasionally while nothing is: <see cref="OnDemandRendering.renderFrameInterval"/> tells Unity to skip presenting
	/// them. Skipped frames still run the loop (input, simulation sync, UI state), so only the expensive part stops.
	/// <para>
	/// The idle interval is a safety net rather than "never": anything that changes without input or sim state still gets
	/// drawn, at the cost of a frame or two of latency. Call <see cref="MarkVisualDirty"/> from anything that changes what
	/// is displayed outside of input handling.
	/// </para>
	/// <para>
	/// Moving the mouse is handled separately from other input: hover state is only known after a frame has been drawn, so
	/// movement alone renders at <see cref="HoverRenderInterval"/> and only returns to every-frame rendering once the thing
	/// under the mouse actually changes. Anything held down (drag, wire creation, camera pan, keys) renders every frame.
	/// </para>
	/// <para>
	/// Some things change without any input or sim state: the caret of a focused text field, elements that move with
	/// no button held (placing, duplicating, wire previews, arranging displays), and the displays on chip faces. Each
	/// of those reports when what's actually on screen changes.
	/// </para>
	/// </remarks>
	public static class FramePacing
	{
		// Presentation rate floors for the reduced-rate modes, so that lowering the frame rate ceiling can't make hovering
		// or idling unresponsive. The intervals these translate to are derived from the current ceiling, see
		// HoverRenderInterval and IdleRenderInterval.
		const float hoverFrameRateFloor = 15;
		const float idleFrameRateFloor = 2;

		// Keep rendering flat out for a short while after input ends, so drags, wire creation and other multi-frame input
		// effects finish. Changes reported via MarkVisualDirty don't extend this window: they draw a single frame.
		const float settleDuration = 0.5f;

		static int visualDirty; // written from the sim thread, consumed on the main thread
		static float lastActivityTime;
		static Vector3 mousePositionAtLastDrawnFrame;
		static bool previousMouseIsOverUI;

		// (window, start time, frames, result) for measuring the rate the loop actually runs at
		const float loopRateWindow = 0.5f;
		static float loopRateWindowStartTime = -1;
		static int loopRateWindowFrames;

		/// <summary>
		/// The frame rate the render interval multiplies: the loop's own ceiling, which is the frame rate setting when capped,
		/// the display's refresh rate with vsync, and the measured loop rate when uncapped. Exposed for the FPS display, so
		/// the number it shows is the same one the intervals are calculated from.
		/// </summary>
		public static int BaseFrameRate
		{
			get
			{
				AppSettings settings = Main.ActiveAppSettings;

				switch (settings.renderingMode)
				{
					case RenderingMode.Capped:
						return Mathf.Clamp(settings.MaxFrameRate, AppSettings.MinAllowedFrameRate, AppSettings.MaxAllowedFrameRate);
					case RenderingMode.VSync:
						// Unity ignores targetFrameRate while vsync is enabled, so the loop runs at the display's refresh rate
						return Mathf.Max(1, Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value));
					default:
						// Uncapped: the loop runs as fast as it can, so use what it has been measured at (60 until measured)
						return measuredLoopFrameRate > 0 ? Mathf.Max(1, Mathf.RoundToInt(measuredLoopFrameRate)) : 60;
				}
			}
		}

		static float measuredLoopFrameRate;

		/// <summary>Interval while the mouse is moving but the hover target hasn't changed (one presented frame in every N).</summary>
		public static int HoverRenderInterval => IntervalForFrameRate(hoverFrameRateFloor);

		/// <summary>Interval while nothing is changing (one presented frame in every N). Low enough to stay responsive to changes we don't know about.</summary>
		public static int IdleRenderInterval => IntervalForFrameRate(idleFrameRateFloor);

		/// <summary>The interval currently in effect (one presented frame in every N).</summary>
		public static int CurrentRenderInterval => Mathf.Max(1, OnDemandRendering.renderFrameInterval);

		/// <summary>The presentation rate that the current interval should give, at the current base frame rate.</summary>
		public static float CurrentTargetFrameRate => BaseFrameRate / (float)CurrentRenderInterval;

		// Intervals are whole numbers of loop frames, so round down: that keeps the resulting rate at or above the floor
		static int IntervalForFrameRate(float frameRate) => Mathf.Max(1, (int)(BaseFrameRate / frameRate));

		/// <summary>
		/// Signals that something which is displayed has changed, which draws the next frame. Safe to call from the sim
		/// thread. A single mark only buys a single frame, so something that keeps changing has to call this each time.
		/// </summary>
		public static void MarkVisualDirty() => Interlocked.Exchange(ref visualDirty, 1);

		/// <summary>True when Unity is going to present this frame, and therefore when draw calls must be submitted.</summary>
		/// <remarks>
		/// Submission and presentation have to be gated on the same condition: shapes submitted on a frame that isn't
		/// presented are discarded by the drawer's per-frame reset, leaving an empty command buffer behind. In practice
		/// the two can still disagree on interval transitions, which <see cref="Seb.Vis.DrawManager"/> handles by keeping
		/// the previous frame's commands when nothing was submitted.
		/// </remarks>
		public static bool ShouldSubmitDraws => OnDemandRendering.willCurrentFrameRender;

		/// <summary>Applies the render interval for the next frame. Call once per frame, after drawing.</summary>
		/// <param name="drewThisFrame">Whether the frame that just finished was drawn.</param>
		/// <remarks>
		/// The interval is set for the frame *after* the one being decided so that <see cref="OnDemandRendering.willCurrentFrameRender"/>
		/// is read on a frame whose interval Unity already had when it made its own decision. Changing the interval before
		/// reading the flag lets the two disagree on interval transitions, which presents a frame with nothing submitted.
		/// </remarks>
		public static void Update(bool drewThisFrame)
		{
			// Skipped frames don't evaluate any UI, so edge-triggered input happening on them would be lost. Record it here
			// for replay on the next drawn frame.
			if (drewThisFrame)
				InputHelper.ClearLatchedEdges();
			else
				InputHelper.CaptureLatchedEdges();
				
			bool heldInput = HasHeldInput(); // keys, mouse buttons, scroll, touch
			// Combine all values which should settle, currently only heldInput. This is included in
			// renderEveryFrame so that settleDuration being set to 0 (which may happen if we make it
			// configurable) doesn't break in a confusing way.
			bool shouldSettle = heldInput;
			
			// Note: currently, only inputs cause a settling period, excluding un-held mouse movements.
			// If we run into problems with other dirty frame causes not settling in a single frame,
			// the alternative is to add settling for them but shorten the settling time.
			if (shouldSettle)
				lastActivityTime = Time.unscaledTime;
			
			bool visualStateChanged = Interlocked.Exchange(ref visualDirty, 0) != 0;
			
			bool hoverTargetChanged = HoverTargetHasChanged();
			bool backgroundWork = SimChip.isCreatingACache;
			bool caretBlinked = UI.CaretBlinkPhaseChanged();
			bool settling = Time.unscaledTime - lastActivityTime < settleDuration;
			
			bool mouseMoved = MouseMovedSinceLastDrawnFrame();
			bool renderEveryFrame = shouldSettle || visualStateChanged || hoverTargetChanged || backgroundWork || caretBlinked || settling;

			UpdateMeasuredLoopFrameRate();

			int interval = mouseMoved ? HoverRenderInterval : IdleRenderInterval;
			interval = renderEveryFrame ? 1 : interval;
			if (OnDemandRendering.renderFrameInterval != interval)
				OnDemandRendering.renderFrameInterval = interval;

			// The frame that gets presented carries the hover state for this pointer position, so it settles to the idle rate
			if (drewThisFrame)
				mousePositionAtLastDrawnFrame = Input.mousePosition;
		}

		// Needed while uncapped, where the loop has no ceiling to take the base frame rate from
		static void UpdateMeasuredLoopFrameRate()
		{
			// Start the window on the first frame, so the first measurement isn't stretched over the time before it
			if (loopRateWindowStartTime < 0)
			{
				loopRateWindowStartTime = Time.unscaledTime;
				return;
			}

			loopRateWindowFrames++;

			float elapsed = Time.unscaledTime - loopRateWindowStartTime;
			if (elapsed < loopRateWindow) return;

			measuredLoopFrameRate = loopRateWindowFrames / elapsed;
			loopRateWindowFrames = 0;
			loopRateWindowStartTime = Time.unscaledTime;
		}

		// Held buttons and keys, scroll and touch. Any of these can change what is displayed without the hover target
		// changing, so they both render every frame and keep the settle window open (this deliberately includes mouse
		// buttons held for dragging).
		static bool HasHeldInput()
		{
			return Input.anyKey || Input.mouseScrollDelta != Vector2.zero || Input.touchCount > 0;
		}

		// Interaction reads the hover state as it was evaluated on the last drawn frame (InteractionState.MouseIsOverUI
		// is only written while drawing), so moving the mouse keeps the hover rate until a frame with the current
		// pointer position has been presented. Otherwise a click landing just after the pointer flicks onto a menu
		// button would be checked against a stale value and acted on by the world as well as the UI.
		static bool MouseMovedSinceLastDrawnFrame() => Input.mousePosition != mousePositionAtLastDrawnFrame;

		// Hover state is only known on frames that were drawn: ClearFrame() moves the last drawn target into
		// ElementUnderMousePrevFrame, and drawing repopulates ElementUnderMouse for this frame.
		static bool HoverTargetHasChanged()
		{
			bool mouseIsOverUI = InteractionState.MouseIsOverUI;
			bool changed = mouseIsOverUI != previousMouseIsOverUI || InteractionState.ElementUnderMouse != InteractionState.ElementUnderMousePrevFrame;
			previousMouseIsOverUI = mouseIsOverUI;
			return changed;
		}
	}
}
