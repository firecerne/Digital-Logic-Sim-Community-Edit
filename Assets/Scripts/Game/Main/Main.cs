using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DLS.Description;
using DLS.Graphics;
using DLS.SaveSystem;
using Seb.Helpers;
using UnityEngine;

namespace DLS.Game
{
	public static class Main
	{
		public static readonly Version DLSVersion = new(2, 1, 6);
		public static readonly Version DLSVersion_EarliestCompatible = new(2, 0, 0);
		public static readonly Version DLSVersion_ModdedID = new(1, 2, 1);
		public const string LastUpdatedString = "5 May 2025";
		public const string LastUpdatedModdedString = "7 February 2026";

		public static AppSettings ActiveAppSettings;
		public static ShortcutSettings ActiveShortcutSettings;

		public static Project ActiveProject { get; private set; }

		public static Vector2Int FullScreenResolution => new(Display.main.systemWidth, Display.main.systemHeight);
		public static AudioState audioState;

		public static void Init(AudioState audioState)
		{
			SavePaths.EnsureDirectoryExists(SavePaths.ProjectsPath);
			SaveAndApplyAppSettings(Loader.LoadAppSettings());
			SaveAndApplyShortcutSettings(Loader.LoadShortcutSettings());
			Main.audioState = audioState;
		}

		public static void Update()
		{
			bool mainMenuActive = UIDrawer.ActiveMenu == UIDrawer.MenuType.MainMenu;

			if (!mainMenuActive)
			{
				CameraController.Update();
				ActiveProject.Update();
			}

			// Menus with values that change without input ask for a frame here, before the draw decision is made
			UIDrawer.Update();

			// On-demand rendering: shapes may only be submitted on frames that Unity is going to present
			bool shouldDrawThisFrame = FramePacing.ShouldSubmitDraws;

			if (shouldDrawThisFrame)
			{
				// Interaction is evaluated while drawing, so let it act on presses/releases that happened on skipped frames
				InputHelper.BeginLatchedEdgeScope();
				
				try
				{
					if (!mainMenuActive)
					{
						InteractionState.ClearFrame();
						WorldDrawer.DrawWorld(ActiveProject);
					}

					UIDrawer.Draw();

					if (ActiveAppSettings.ShowFpsDisplay)
						FpsDisplay.UpdateAndDraw();
				}finally
				{
					InputHelper.EndLatchedEdgeScope();
				}
				
			}

			HandleGlobalInput();

			// Applied at the end of the frame so the interval is already in place before the next frame is decided
			FramePacing.Update(shouldDrawThisFrame);
		}


		public static void SaveAndApplyAppSettings(AppSettings newSettings)
		{
			AppSettings oldSettings = ActiveAppSettings;

			// Save new settings
			ActiveAppSettings = newSettings;
			Saver.SaveAppSettings(newSettings);

			// Only touch the screen mode when it actually changed: re-applying it resizes the window and blacks the screen
			// out briefly, which rendering-only settings changes have no reason to trigger. (The resolution also counts as
			// changed on startup, where nothing has been applied yet.)
			bool screenSettingsChanged = oldSettings.ResolutionX != newSettings.ResolutionX
				|| oldSettings.ResolutionY != newSettings.ResolutionY
				|| oldSettings.fullscreenMode != newSettings.fullscreenMode
				|| oldSettings.ResolutionX <= 0 || oldSettings.ResolutionY <= 0;

			if (screenSettingsChanged)
			{
				int width = newSettings.fullscreenMode is FullScreenMode.Windowed ? newSettings.ResolutionX : FullScreenResolution.x;
				int height = newSettings.fullscreenMode is FullScreenMode.Windowed ? newSettings.ResolutionY : FullScreenResolution.y;
				Screen.SetResolution(width, height, newSettings.fullscreenMode);
			}

			ApplyRenderingSettings(newSettings);
		}

		// Frame pacing is a choice between three modes rather than two independent toggles.
		static void ApplyRenderingSettings(AppSettings settings)
		{
			QualitySettings.vSyncCount = settings.renderingMode is RenderingMode.VSync ? 1 : 0;

			// Note: Unity ignores targetFrameRate while vsync is enabled, so it only matters in capped mode (-1 = uncapped)
			Application.targetFrameRate = settings.renderingMode is RenderingMode.Capped ? Mathf.Clamp(settings.MaxFrameRate, AppSettings.MinAllowedFrameRate, AppSettings.MaxAllowedFrameRate) : -1;
		}

		public static void SaveAndApplyShortcutSettings(ShortcutSettings shortcutSettings)
		{
			//Save shortcuts
			ActiveShortcutSettings = shortcutSettings;
			Saver.SaveShortcutSettings(shortcutSettings);

			//Apply shortcuts
			KeyboardShortcuts.LoadShortcutSettings(shortcutSettings);
		}

		public static void LoadMainMenu()
		{
			UIDrawer.SetActiveMenu(UIDrawer.MenuType.MainMenu);
		}

		public static void CreateOrLoadProject(string projectName, string startupChipName = "")
		{
			if (Loader.ProjectExists(projectName)) { ActiveProject = LoadProject(projectName); Saver.SaveProjectDescription(ActiveProject.description); }
			else ActiveProject = CreateProject(projectName);

			ActiveProject.LoadDevChipOrCreateNewIfDoesntExist(startupChipName);
			ActiveProject.StartSimulation();
			ActiveProject.audioState = audioState;
			UIDrawer.SetActiveMenu(UIDrawer.MenuType.None);
		}

		static Project CreateProject(string projectName)
		{
			ProjectDescription initialDescription = new()
			{
				ProjectName = projectName,
				DLSVersion_LastSaved = DLSVersion.ToString(),
				DLSVersion_LastSavedModdedVersion = DLSVersion_ModdedID.ToString(),
				DLSVersion_EarliestCompatible = DLSVersion_EarliestCompatible.ToString(),
				CreationTime = DateTime.Now,
				TimeSpentSinceCreated = new(),
				Prefs_ChipPinNamesDisplayMode = PreferencesMenu.DisplayMode_OnHover,
				Prefs_MainPinNamesDisplayMode = PreferencesMenu.DisplayMode_OnHover,
				Prefs_AddNewChipToStarredItems = true,
				Prefs_SimTargetStepsPerSecond = 1000,
				Prefs_SimStepsPerClockTick = 250,
				Prefs_SimPaused = false,
				AllCustomChipNames = Array.Empty<string>(),
				StarredList = BuiltinCollectionCreator.GetDefaultStarredList().ToList(),
				ChipCollections = new List<ChipCollection>(BuiltinCollectionCreator.CreateDefaultChipCollections()),
				pinBitCounts = Project.PinBitCounts,
				SplitMergePairs = Project.SplitMergePairs
			};

			Saver.SaveProjectDescription(initialDescription);
			return LoadProject(projectName);
		}

		public static void OpenSaveDataFolderInFileBrowser()
		{
			try
			{
				string path = SavePaths.AllData;

				if (!Directory.Exists(path)) throw new Exception("Path does not not exist: " + path);

				path = path.Replace("\\", "/");
				string url = "file://" + (path.StartsWith("/") ? path : "/" + path);
				Application.OpenURL(url);
			}
			catch (Exception e)
			{
				Debug.LogError("Error opening folder: " + e.Message);
			}
		}

		static Project LoadProject(string projectName) => Loader.LoadProject(projectName);

		static void HandleGlobalInput()
		{
			if (KeyboardShortcuts.OpenSaveDataFolderShortcutTriggered()) OpenSaveDataFolderInFileBrowser();
		}

		public class Version
		{
			public readonly int Major;
			public readonly int Minor;
			public readonly int Patch;

			public Version(int major, int minor, int patch)
			{
				Major = major;
				Minor = minor;
				Patch = patch;
			}

			public int ToInt() => Major * 100000 + Minor * 1000 + Patch;

			public static Version Parse(string versionString)
			{
				string[] versionParts = versionString.Split('.');
				int major = int.Parse(versionParts[0]);
				int minor = int.Parse(versionParts[1]);
				int patch = int.Parse(versionParts[2]);
				return new Version(major, minor, patch);
			}

			public static bool TryParse(string versionString, out Version version)
			{
				try
				{
					version = Parse(versionString);
					return true;
				}
				catch
				{
					version = null;
					return false;
				}
			}

			public override string ToString() => $"{Major}.{Minor}.{Patch}";
		}
	}
}