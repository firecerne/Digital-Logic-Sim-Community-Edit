using Seb.Vis;
using Seb.Vis.UI;
using UnityEngine;

namespace DLS.Graphics
{
	/// <summary>
	/// Draws the measured frame rate in the top-left corner of the screen, on every screen.
	/// </summary>
	/// <remarks>
	/// TODO: gate this behind a user setting (AppSettings) rather than always displaying it.
	/// </remarks>
	public static class FpsDisplay
	{
		const float sampleInterval = 0.25f;
		const float fontSize = 16;
		const float padding = 14;

		static int frameCount;
		static float elapsedTime;
		static float fps;

		public static void UpdateAndDraw()
		{
			frameCount++;
			elapsedTime += Time.unscaledDeltaTime;

			if (elapsedTime >= sampleInterval)
			{
				fps = frameCount / elapsedTime;
				frameCount = 0;
				elapsedTime = 0;
			}

			string label = $"FPS {fps:0.#}";
			Vector2 position = new(padding, Screen.height - padding);

			// Start our own layer so the text is drawn on top of the world and of every menu
			UI.StartNewLayer();
			Draw.Text(FontType.JetbrainsMonoBold, label, fontSize, position + new Vector2(1, -1), Anchor.TopLeft, Color.black);
			Draw.Text(FontType.JetbrainsMonoBold, label, fontSize, position, Anchor.TopLeft, Color.white);
		}
	}
}
