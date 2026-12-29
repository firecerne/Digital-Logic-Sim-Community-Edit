using System.Threading;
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
	/// movement alone renders at <see cref="hoverRenderInterval"/> and only returns to every-frame rendering once the thing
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
		// While idle, present one frame in every N. Low enough to stay responsive to changes we don't know about.
		const int idleRenderInterval = 30;

		// While the mouse is moving but whatever it's over hasn't changed, present one frame in every N. This bounds how
		// late a hover highlight can appear without paying full render cost for merely moving the cursor.
		const int hoverRenderInterval = 4;

		// Keep rendering flat out for a short while after input ends, so drags, wire creation and other multi-frame input
		// effects finish. Changes reported via MarkVisualDirty don't extend this window: they draw a single frame.
		const float settleDuration = 0.5f;

		static int visualDirty; // written from the sim thread, consumed on the main thread
		static float lastActivityTime;
		static Vector3 previousMousePosition;
		static bool previousMouseIsOverUI;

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
			
			bool mouseMoved = MouseHasMovedThisFrame();
			bool renderEveryFrame = shouldSettle || visualStateChanged || hoverTargetChanged || backgroundWork || caretBlinked || settling;

			int interval = mouseMoved ? hoverRenderInterval : idleRenderInterval;
			interval = renderEveryFrame ? 1 : interval;
			if (OnDemandRendering.renderFrameInterval != interval)
				OnDemandRendering.renderFrameInterval = interval;
		}

		// Held buttons and keys, scroll and touch. Any of these can change what is displayed without the hover target
		// changing, so they both render every frame and keep the settle window open (this deliberately includes mouse
		// buttons held for dragging).
		static bool HasHeldInput()
		{
			return Input.anyKey || Input.mouseScrollDelta != Vector2.zero || Input.touchCount > 0;
		}

		static bool MouseHasMovedThisFrame()
		{
			Vector3 mousePosition = Input.mousePosition;
			bool mouseMoved = mousePosition != previousMousePosition;
			previousMousePosition = mousePosition;
			return mouseMoved;
		}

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
