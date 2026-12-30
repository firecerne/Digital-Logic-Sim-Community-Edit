using DLS.Description;
using DLS.Game;
using Seb.Types;
using Seb.Vis;
using Seb.Vis.UI;
using UnityEngine;

namespace DLS.Graphics
{
	/// <summary>
	/// Menu for the rendering settings: frame pacing mode, the frame rate cap that goes with it, and the FPS display.
	/// These are app settings rather than project settings, so the menu is reachable from both the main menu and the
	/// in-game preferences menu.
	/// </summary>
	/// <remarks>
	/// Drawn as an overlay on top of whichever menu is open (see <see cref="UIDrawer.Draw"/>), rather than as its own
	/// <see cref="UIDrawer.MenuType"/>: that way neither menu has to give up its state while this one is up. The
	/// preferences menu keeps the description it restores on cancel, and the main menu keeps its current screen.
	/// <para>
	/// Changes are applied immediately rather than on confirm, so the effect is visible straight away (the FPS display
	/// especially). Settings are global, so there's nothing to cancel back to.
	/// </para>
	/// </remarks>
	public static class RenderingMenu
	{
		const float menuWidth = 46;
		const float entrySpacing = 0.5f;
		const float verticalOffset = 4;

		static readonly string[] modeOptions = { "UNCAPPED", "VSYNC", "CAPPED" };
		static readonly string[] onOffOptions = { "OFF", "ON" };

		static readonly Vector2 entrySize = new(menuWidth, DrawSettings.SelectorWheelHeight);
		static readonly Vector2 settingFieldSize = new(entrySize.x * 0.28f, entrySize.y);

		static readonly int maxFrameRateDigits = AppSettings.MaxAllowedFrameRate.ToString().Length;

		static readonly UIHandle ID_Mode = new("RenderingMenu_Mode");
		static readonly UIHandle ID_MaxFrameRate = new("RenderingMenu_MaxFrameRate");
		static readonly UIHandle ID_FpsDisplay = new("RenderingMenu_FpsDisplay");

		public static bool IsOpen { get; private set; }

		// Frame the menu was opened on (see Draw)
		static int openedFrame;

		public static void Open()
		{
			IsOpen = true;
			openedFrame = Time.frameCount;
			UpdateUIFromSettings();
		}

		public static void Close() => IsOpen = false;

		static void UpdateUIFromSettings()
		{
			AppSettings settings = Main.ActiveAppSettings;
			UI.GetWheelSelectorState(ID_Mode).index = ModeToWheelIndex(settings.renderingMode);
			UI.GetWheelSelectorState(ID_FpsDisplay).index = settings.ShowFpsDisplay ? 1 : 0;
			UI.GetInputFieldState(ID_MaxFrameRate).SetText(settings.MaxFrameRate.ToString(), false);
		}

		public static void Draw()
		{
			// Buttons act on the mouse-down edge, and reading that edge doesn't consume it, so the click that opened this
			// menu would also press whatever ended up under the cursor. Draw nothing for that one frame instead.
			if (Time.frameCount == openedFrame) return;

			// Own layer: layers are drawn in order, and each layer draws its shapes before its text. Sharing the layer
			// with the menu underneath would put this menu's background below that menu's text.
			UI.StartNewLayer();

			DrawSettings.UIThemeDLS theme = DrawSettings.ActiveUITheme;
			Color labelCol = Color.white;
			Color headerCol = new(0.46f, 1, 0.54f);
			Color warningCol = new(1, 0.7f, 0.27f);

			// Note: edited as a copy, so the comparison below only saves once the whole change has been collected
			AppSettings settings = Main.ActiveAppSettings;
			bool settingsChanged = false;

			MenuHelper.DrawBackgroundOverlay();
			Draw.ID panelID = UI.ReservePanel();

			Vector2 topLeft = UI.Centre + new Vector2(-menuWidth / 2, verticalOffset);
			Vector2 pos = topLeft;

			using (UI.BeginBoundsScope(true))
			{
				UI.DrawText("RENDERING", theme.FontBold, theme.FontSizeRegular, pos, Anchor.TextCentreLeft, headerCol);
				pos += Vector2.down * (entrySize.y + entrySpacing);

				int modeIndex = MenuHelper.LabeledOptionsWheel("Rendering mode", labelCol, pos, entrySize, ID_Mode, modeOptions, settingFieldSize.x);
				pos += Vector2.down * (entrySize.y + entrySpacing);

				RenderingMode mode = WheelIndexToMode(modeIndex);

				if (mode != settings.renderingMode)
				{
					settings.renderingMode = mode;
					settingsChanged = true;
				}

				InputFieldState maxFrameRateState = MenuHelper.LabeledInputField("FPS cap", labelCol, pos, entrySize, ID_MaxFrameRate, IsValidFrameRateString, settingFieldSize.x);
				pos += Vector2.down * (entrySize.y + entrySpacing * 2);

				// At most two lines, split at a word boundary: a single line would be wider than the menu
				(string capWarningLineOne, string capWarningLineTwo) = mode switch
				{
					RenderingMode.Uncapped => ("The FPS cap is not used while uncapped.", string.Empty),
					RenderingMode.VSync => ("The FPS cap is not used with VSync.", "Frames limited by your display's refresh rate."),
					_ => (string.Empty, string.Empty)
				};

				// The space for the warning is reserved whether or not there is one, so that changing the mode doesn't
				// change the shape of the menu.
				const int warningLineCount = 2;
				float warningLineHeight = entrySize.y * 0.6f;
				float totalWarningLineHeight = warningLineHeight * warningLineCount + entrySpacing;
				Vector2 warningPos = pos + Vector2.right;

				if (!string.IsNullOrEmpty(capWarningLineOne))
					UI.DrawText(capWarningLineOne, theme.FontRegular, theme.FontSizeRegular, warningPos, Anchor.TextCentreLeft, warningCol);
				if (!string.IsNullOrEmpty(capWarningLineTwo))
					UI.DrawText(capWarningLineTwo, theme.FontRegular, theme.FontSizeRegular, warningPos + Vector2.down * warningLineHeight, Anchor.TextCentreLeft, warningCol);

				// Report a fixed-size area for the warning, so the menu's bounds don't depend on the text
				UI.OverridePreviousBounds(Bounds2D.CreateFromTopLeftAndSize(pos, new Vector2(menuWidth, totalWarningLineHeight)));
				pos += Vector2.down * (totalWarningLineHeight + entrySpacing);

				// Only apply a cap that's fully typed and in range (typing "6" on the way to "60" shouldn't set 6)
				if (int.TryParse(maxFrameRateState.text, out int maxFrameRate)
					&& maxFrameRate >= AppSettings.MinAllowedFrameRate
					&& maxFrameRate <= AppSettings.MaxAllowedFrameRate
					&& maxFrameRate != settings.MaxFrameRate)
				{
					settings.MaxFrameRate = maxFrameRate;
					settingsChanged = true;
				}

				int fpsDisplayIndex = MenuHelper.LabeledOptionsWheel("FPS display", labelCol, pos, entrySize, ID_FpsDisplay, onOffOptions, settingFieldSize.x);
				pos += Vector2.down * (entrySize.y + entrySpacing);

				if ((fpsDisplayIndex == 1) != settings.ShowFpsDisplay)
				{
					settings.ShowFpsDisplay = fpsDisplayIndex == 1;
					settingsChanged = true;
				}

				bool closeClicked = MenuHelper.DrawButton("CLOSE", pos, menuWidth, false);

				MenuHelper.DrawReservedMenuPanel(panelID, UI.GetCurrentBoundsScope());

				if (closeClicked || KeyboardShortcuts.CancelShortcutTriggered())
				{
					Close();
				}
			}

			if (settingsChanged)
			{
				Main.SaveAndApplyAppSettings(settings);
			}
		}

		static RenderingMode WheelIndexToMode(int wheelIndex) =>
			wheelIndex switch
			{
				0 => RenderingMode.Uncapped,
				1 => RenderingMode.VSync,
				_ => RenderingMode.Capped
			};

		static int ModeToWheelIndex(RenderingMode mode) =>
			mode switch
			{
				RenderingMode.Uncapped => 0,
				RenderingMode.VSync => 1,
				_ => 2
			};

		static bool IsValidFrameRateString(string s)
		{
			if (string.IsNullOrEmpty(s)) return true;

			foreach (char c in s)
			{
				if (!char.IsDigit(c)) return false;
			}

			// Values above the limit are rejected as they're typed (there's no valid way to type past it). The lower bound
			// is deliberately left out: it's checked when applying, so a half-typed "6" on the way to "60" stays typable.
			// The length check also rules out anything too large to parse.
			return s.Length <= maxFrameRateDigits && int.Parse(s) <= AppSettings.MaxAllowedFrameRate;
		}
	}
}
