using System.Threading;
using DLS.Simulation;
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
	/// </remarks>
	public static class FramePacing
	{
		// While idle, present one frame in every N. Low enough to stay responsive to changes we don't know about.
		const int idleRenderInterval = 30;

		// Keep rendering flat out for a short while after the last change, so animations and one-frame effects finish.
		const float settleDuration = 0.5f;

		static int visualDirty; // written from the sim thread, consumed on the main thread
		static float lastActivityTime;
		static Vector3 previousMousePosition;

		/// <summary>Signals that something which is displayed has changed. Safe to call from the sim thread.</summary>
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
		/// <remarks>
		/// The interval is set for the frame *after* the one being decided so that <see cref="OnDemandRendering.willCurrentFrameRender"/>
		/// is read on a frame whose interval Unity already had when it made its own decision. Changing the interval before
		/// reading the flag lets the two disagree on interval transitions, which presents a frame with nothing submitted.
		/// </remarks>
		public static void Update()
		{
			bool visualStateChanged = Interlocked.Exchange(ref visualDirty, 0) != 0;
			bool hasInput = HasInputThisFrame();
			bool backgroundWork = SimChip.isCreatingACache;

			if (visualStateChanged || hasInput)
				lastActivityTime = Time.unscaledTime;

			bool settling = Time.unscaledTime - lastActivityTime < settleDuration;
			bool renderEveryFrame = visualStateChanged || hasInput || settling || backgroundWork;

			int interval = renderEveryFrame ? 1 : idleRenderInterval;
			if (OnDemandRendering.renderFrameInterval != interval)
				OnDemandRendering.renderFrameInterval = interval;
		}

		static bool HasInputThisFrame()
		{
			Vector3 mousePosition = Input.mousePosition;
			bool mouseMoved = mousePosition != previousMousePosition;
			previousMousePosition = mousePosition;

			return mouseMoved || Input.anyKey || Input.mouseScrollDelta != Vector2.zero || Input.touchCount > 0;
		}
	}
}
