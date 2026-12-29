using UnityEngine;

namespace DLS.Description
{
	public enum RenderingMode
	{
		// Only found in settings saved before the rendering mode existed. Replaced on load, see Loader.LoadAppSettings.
		Unspecified,
		Uncapped,
		VSync,
		// Frames are limited to AppSettings.MaxFrameRate
		Capped,
	}

	public struct AppSettings
	{
		public const int MinAllowedFrameRate = 10;
		public const int MaxAllowedFrameRate = 1000;

		public int ResolutionX;
		public int ResolutionY;
		public FullScreenMode fullscreenMode;
		public RenderingMode renderingMode;
		public int MaxFrameRate;
		public bool ShowFpsDisplay;

		// Legacy: the rendering mode replaced this toggle. It's only read once, when settings saved before the rendering
		// mode existed are loaded, and the loader clears it afterwards so the migration can't be applied again.
		public bool VSyncEnabled;

		public static AppSettings Default() =>
			new()
			{
				ResolutionX = 1920,
				ResolutionY = 1080,
				fullscreenMode = FullScreenMode.FullScreenWindow,
				renderingMode = RenderingMode.Capped,
				MaxFrameRate = 60,
				ShowFpsDisplay = false,
			};
	}
}
