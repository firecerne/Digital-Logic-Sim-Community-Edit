using DLS.Game;
using Seb.Vis;
using Seb.Vis.UI;
using UnityEngine;

namespace DLS.Graphics
{
	/// <summary>
	/// Draws the measured frame rate in the top-left corner of the screen, on every screen.
	/// </summary>
	/// <remarks>
	/// Off by default: it's mainly a debugging tool. Toggled in the rendering settings (see <see cref="RenderingMenu"/>),
	/// and only drawn when that's enabled (see <see cref="Main.Update"/>).
	/// </remarks>
	public static class FpsDisplay
	{
		const float sampleInterval = 0.25f;
		const float fontSize = 16;
		const float padding = 14;

		static int frameCount;
		static float windowStartTime;
		static float fps;

		public static void UpdateAndDraw()
		{
			// Measured against the wall clock rather than summing frame deltas: this is only called on frames that are
			// actually presented, and a skipped frame's delta time is the length of the loop frame, not the time since
			// the last presentation.
			float now = Time.unscaledTime;

			if (windowStartTime == 0)
				windowStartTime = now;

			frameCount++;
			float windowDuration = now - windowStartTime;

			if (windowDuration >= sampleInterval)
			{
				fps = frameCount / windowDuration;
				frameCount = 0;
				windowStartTime = now;
			}

			// The numbers after the measured rate come from the frame pacer, so they describe what it's aiming for
			string label = $"FPS {fps:0.#} | ceiling {FramePacing.BaseFrameRate} | target {FramePacing.CurrentTargetFrameRate:0.#} | interval {FramePacing.CurrentRenderInterval}";
			Vector2 position = new(padding, Screen.height - padding);

			// Start our own layer so the text is drawn on top of the world and of every menu
			UI.StartNewLayer();
			Draw.Text(DrawSettings.ActiveUITheme.FontBold, label, fontSize, position + new Vector2(1, -1), Anchor.TopLeft, Color.black);
			Draw.Text(DrawSettings.ActiveUITheme.FontBold, label, fontSize, position, Anchor.TopLeft, Color.white);
		}
	}
}
