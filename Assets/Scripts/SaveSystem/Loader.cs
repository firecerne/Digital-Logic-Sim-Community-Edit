using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DLS.Description;
using DLS.Game;
using DLS.Simulation;

namespace DLS.SaveSystem
{
	public static class Loader
	{
		public static AppSettings LoadAppSettings()
		{
			if (!File.Exists(SavePaths.AppSettingsPath))
				return AppSettings.Default();

			string settingsString = File.ReadAllText(SavePaths.AppSettingsPath);
			AppSettings settings = Serializer.DeserializeAppSettings(settingsString);

			// Settings saved before the rendering mode existed have no mode: derive one from the old vsync toggle. The
			// toggle is cleared so that the migration only ever happens once (settings get saved again on startup).
			if (settings.renderingMode is RenderingMode.Unspecified)
			{
				settings.renderingMode = settings.VSyncEnabled ? RenderingMode.VSync : RenderingMode.Capped;
				settings.VSyncEnabled = false;
			}

			// Missing (from those same old settings) or out of range: use the default
			if (settings.MaxFrameRate < AppSettings.MinAllowedFrameRate || settings.MaxFrameRate > AppSettings.MaxAllowedFrameRate)
				settings.MaxFrameRate = AppSettings.Default().MaxFrameRate;

			return settings;
		}

		public static ShortcutSettings LoadShortcutSettings()
		{
			if (!File.Exists(SavePaths.ShortcutSettingsPath))
				return ShortcutSettings.Default();

			string shortcutsString = File.ReadAllText(SavePaths.ShortcutSettingsPath);
			ShortcutSettings shortcutSettings = Serializer.DeserializeShortcutSettings(shortcutsString);
			UpgradeHelper.ApplyVersionChangesToShortcuts(ref shortcutSettings);
			return shortcutSettings;
		}

		public static Project LoadProject(string projectName)
		{
			ProjectDescription projectDescription = LoadProjectDescription(projectName, out bool descriptionWasUpgraded);
			if (projectDescription.TimeSpentSinceCreated == null) projectDescription.TimeSpentSinceCreated = new();

			// The project upgrade only patches the description in memory. Write it back straight away so the changes are
			// persisted without waiting for the player to save. Only done for the project being opened: listing project
			// descriptions must not rewrite them.
			if (descriptionWasUpgraded)
				Saver.SaveProjectDescription(projectDescription);

			ChipLibrary chipLibrary = LoadChipLibrary(projectDescription);

			SimChip.combinationalChipCaches.Clear();

			return new Project(projectDescription, chipLibrary);
		}

		public static bool ProjectExists(string projectName)
		{
			string path = SavePaths.GetProjectDescriptionPath(projectName);
			return File.Exists(path);
		}

		public static ProjectDescription LoadProjectDescription(string projectName) => LoadProjectDescription(projectName, out _);

		public static ProjectDescription LoadProjectDescription(string projectName, out bool wasUpgraded)
		{
			string path = SavePaths.GetProjectDescriptionPath(projectName);
			if (!File.Exists(path)) throw new Exception("No project description found at " + path);

			ProjectDescription desc = Serializer.DeserializeProjectDescription(File.ReadAllText(path));
			desc.ProjectName = projectName; // Enforce name = directory name (in case player modifies manually -- operations like deleting projects rely on this)

			for (int i = 0; i < desc.StarredList.Count; i++)
			{
				StarredItem starred = desc.StarredList[i];
				starred.CacheDisplayStrings();
				desc.StarredList[i] = starred;
			}

			foreach (ChipCollection collection in desc.ChipCollections)
			{
				collection.UpdateDisplayStrings();
			}

			// Apply changes necessary to ProjectDesc file for modded game (reports whether anything was missing)
			wasUpgraded = UpgradeHelper.ApplyVersionChangesToProject(ref desc);
			return desc;
		}

		// Get list of saved project descriptions (ordered by last save time)
		public static ProjectDescription[] LoadAllProjectDescriptions()
		{
			List<ProjectDescription> projectDescriptions = new();

			foreach (string dir in Directory.EnumerateDirectories(SavePaths.ProjectsPath))
			{
				try
				{
					string projectName = Path.GetFileName(dir);
					projectDescriptions.Add(LoadProjectDescription(projectName));
				}
				catch (Exception)
				{
					// Ignore invalid project directory
				}
			}

			projectDescriptions.Sort((a, b) => b.LastSaveTime.CompareTo(a.LastSaveTime));
			return projectDescriptions.ToArray();
		}

		static ChipLibrary LoadChipLibrary(ProjectDescription projectDescription)
		{
			string chipDirectoryPath = SavePaths.GetChipsPath(projectDescription.ProjectName);
            ChipDescription[] loadedChips = new ChipDescription[projectDescription.AllCustomChipNames.Length];

			if (!Directory.Exists(chipDirectoryPath) && loadedChips.Length > 0) throw new DirectoryNotFoundException(chipDirectoryPath);

			ChipDescription[] builtinChips = BuiltinChipCreator.CreateAllBuiltinChipDescriptions(projectDescription);
			HashSet<string> customChipNameHashset = new(ChipDescription.NameComparer);

            for (int i = 0; i < projectDescription.AllCustomChipNames.Length; i++)
			{
				string chipPath = Path.Combine(chipDirectoryPath, projectDescription.AllCustomChipNames[i] + ".json");
				string chipSaveString = File.ReadAllText(chipPath);

				ChipDescription chipDesc = Serializer.DeserializeChipDescription(chipSaveString);
                loadedChips[i] = chipDesc;
				customChipNameHashset.Add(chipDesc.Name);
			}

            // If built-in chip name conflicts with a custom chip, the built-in chip must have been added in a newer version.
            // In that case, simply exclude the built-in chip. TODO: warn player that they should rename their chip if they want access to new builtin version
            builtinChips = builtinChips.Where(b => !customChipNameHashset.Contains(b.Name)).ToArray();

			UpgradeHelper.ApplyVersionChanges(loadedChips, builtinChips);
			return new ChipLibrary(loadedChips, builtinChips); 
		}
	}
}