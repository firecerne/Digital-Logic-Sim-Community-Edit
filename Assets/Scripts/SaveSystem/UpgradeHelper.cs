using System.Collections.Generic;
using System.Linq;
using DLS.Description;
using DLS.Game;

namespace DLS.SaveSystem
{
	public static class UpgradeHelper
	{
		public static void ApplyVersionChanges(ChipDescription[] customChips, ChipDescription[] builtinChips)
		{
			Main.Version defaultVersion = new(2, 0, 0);
			Main.Version defaultModdedVersion = new(1, 0, 0);
			Main.Version version_2_1_4 = new(2, 1, 4);
			Main.Version moddedVersion_1_3_0 = new(1, 3, 0); // Fixed caching

			foreach (ChipDescription chipDesc in customChips)
			{
				if (!Main.Version.TryParse(chipDesc.DLSVersion, out Main.Version chipVersion))
				{
					chipVersion = defaultVersion;
				}

				if (!Main.Version.TryParse(chipDesc.LastSavedModdedVersion, out Main.Version moddedChipVersion))
				{
					moddedChipVersion = defaultModdedVersion;
				}

				if (chipVersion.ToInt() <= version_2_1_4.ToInt())
				{
					UpdateChipPre_2_1_5(chipDesc);
					chipDesc.DLSVersion = version_2_1_4.ToString();
				}

				if (moddedChipVersion.ToInt() < moddedVersion_1_3_0.ToInt())
				{
					UpdateChipPreModded_1_3_0(chipDesc);
					chipDesc.LastSavedModdedVersion = moddedVersion_1_3_0.ToString();
				}
			}
		}

		/// <summary>
		/// Brings an older project description up to date with the current build, adding anything it is missing.
		/// </summary>
		/// <returns>True if the description was changed, so the caller can persist it and stamp the new version.</returns>
		public static bool ApplyVersionChangesToProject(ref ProjectDescription projectDescription)
		{
			bool changed = false;
			Main.Version defaultModdedVersion = new(1, 0, 0);
			Main.Version moddedVersion_1_1_0 = new(1, 1, 0); // Custom IN and OUTS version
			Main.Version moddedVersion_1_1_1 = new(1, 1, 1); // New 16 and 32 bit pins
			Main.Version moddedVersion_1_3_0 = new(1, 3, 0); // RGB LED, plus the setting for auto-starring new chips


			bool canParseModdedVersion = Main.Version.TryParse(projectDescription.DLSVersion_LastSavedModdedVersion, out Main.Version projectVersion);

			bool isVersionEarlierThan_1_1_0 = !canParseModdedVersion || projectVersion.ToInt() < moddedVersion_1_1_0.ToInt();
			bool isVersionEarlierThan_1_1_1 = !canParseModdedVersion || projectVersion.ToInt() < moddedVersion_1_1_1.ToInt();
			bool isVersionEarlierThan_1_3_0 = !canParseModdedVersion || projectVersion.ToInt() < moddedVersion_1_3_0.ToInt();

			bool isSplitMergeInvalid = projectDescription.SplitMergePairs == null || projectDescription.SplitMergePairs.Count == 0;
			bool isPinBitCountInvalid = projectDescription.pinBitCounts == null || projectDescription.pinBitCounts.Count == 0;

			if (isVersionEarlierThan_1_1_0 | isPinBitCountInvalid)
			{
				projectDescription.pinBitCounts = Project.PinBitCounts;
				projectDescription.SplitMergePairs = Project.SplitMergePairs;
				changed = true;
			}

			if (isVersionEarlierThan_1_1_0 | isSplitMergeInvalid)
			{
				projectDescription.SplitMergePairs = Project.SplitMergePairs;
				changed = true;
			}
			
			if (isVersionEarlierThan_1_1_1)
			{
				projectDescription.pinBitCounts = projectDescription.pinBitCounts.Union(Project.PinBitCounts).ToList();
				projectDescription.SplitMergePairs = projectDescription.SplitMergePairs.Union(Project.SplitMergePairs).ToList();
				changed = true;
			}

			if (isVersionEarlierThan_1_3_0)
			{
				List<ChipCollection> chipCollections = projectDescription.ChipCollections;
				var chipCollectionToAddTo = chipCollections.FirstOrDefault(collection => ChipDescription.NameMatch(collection.Name, "DISPLAY")) ??
					chipCollections.FirstOrDefault(collection => ChipDescription.NameMatch(collection.Name, "OTHER"));
				changed |= addNewBuiltinChip(chipCollections, chipCollectionToAddTo, ChipType.DisplayLED_RGB);
				changed |= addNewBuiltinChip(chipCollections, chipCollectionToAddTo, ChipType.DisplayLED_RGB_8Bit);

				// Conserve the original behaviour (new chips were always starred) for projects that predate the setting.
				// Only a missing value is migrated: an explicit off is the player's choice and must survive later loads.
				if (projectDescription.Prefs_AddNewChipToStarredItems == null)
				{
					projectDescription.Prefs_AddNewChipToStarredItems = true;
					changed = true;
				}
			}

			return changed;
        }

		// Adds the chip to the collection if it is missing from the project's collections entirely.
		// Returns whether anything was actually added.
		static bool addNewBuiltinChip(List<ChipCollection> allChipCollections, ChipCollection chipCollectionToAddTo, ChipType type)
		{
			string name = ChipTypeHelper.GetName(type);
			if (allChipCollections.Any(collection => collection.Chips.Contains(name)))
				return false;

			chipCollectionToAddTo?.Chips.Add(name);
			return chipCollectionToAddTo != null;
		}

        static void UpdateChipPre_2_1_5(ChipDescription chipDesc)
		{
			string ledName = ChipTypeHelper.GetName(ChipType.DisplayLED);

			// Update input pin cols
			for (int i = 0; i < chipDesc.InputPins.Length; i++)
			{
				chipDesc.InputPins[i].Colour = GetNewPinColour(chipDesc.InputPins[i].Colour);
			}

			// ---- Added LED colour option (requires instance data array size of 1 for led subchips) ----
			for (int i = 0; i < chipDesc.SubChips.Length; i++)
			{
				SubChipDescription subChipDesc = chipDesc.SubChips[i];

				// Ensure LED type has colour data
				if (ChipDescription.NameMatch(subChipDesc.Name, ledName) && (subChipDesc.InternalData == null || subChipDesc.InternalData.Length == 0))
				{
					chipDesc.SubChips[i].InternalData = DescriptionCreator.CreateDefaultInstanceData(ChipType.DisplayLED);
				}

				// Update subchip output pin cols
				if (subChipDesc.OutputPinColourInfo == null) continue;
				for (int j = 0; j < subChipDesc.OutputPinColourInfo.Length; j++)
				{
					subChipDesc.OutputPinColourInfo[j].PinColour = GetNewPinColour(subChipDesc.OutputPinColourInfo[j].PinColour);
				}
			}

			// ---- Inserted ORANGE as colour option at index 1, so update old indices to correct values ----
			static PinColour GetNewPinColour(PinColour colOld)
			{
				int colourIndex = (int)colOld;
				if (colourIndex > 0) colourIndex++;

				return (PinColour)colourIndex;
			}
		}

		static void UpdateChipPreModded_1_3_0(ChipDescription chipDesc)
		{
			// ---- Caching is opt-out rather than forced below the auto threshold ----
			// The flag used to be ignored for chips with few input bits, so a stored false on
			// such a chip was never a choice the player could have made. Above the threshold
			// the wheel existed, so a false there is a real preference and is left alone.
			if (!chipDesc.ShouldBeCached
				&& chipDesc.MeasurePinMetrics().TotalInputWidth <= ChipPinMetrics.MAX_NUM_INPUT_BITS_WHEN_AUTO_CACHING)
				chipDesc.ShouldBeCached = true;

			// ---- Fixed Caching ----
			SavedDescriptionCachingCorrector.CorrectCachingAbility(chipDesc);
		}

		public static void ApplyVersionChangesToShortcuts(ref ShortcutSettings shortcutSettings)
		{
			Main.Version defaultModdedVersion = new(1, 2, 1);
			Main.Version moddedVersion_1_3_0 = new(1, 3, 0); // Edit elements hotkey

			if (!Main.Version.TryParse(shortcutSettings.LastSavedModdedVersion, out Main.Version moddedVersion))
			{
				moddedVersion = defaultModdedVersion;
			}
			
			if (moddedVersion.ToInt() < moddedVersion_1_3_0.ToInt())
			{
				UpdateShortcutSettingsPreModded_1_3_0(ref shortcutSettings);
				shortcutSettings.LastSavedModdedVersion = moddedVersion_1_3_0.ToString();
			}
		}

		private static void UpdateShortcutSettingsPreModded_1_3_0(ref ShortcutSettings shortcutSettings)
		{
			var defaults = ShortcutSettings.Default();
			shortcutSettings.EditElementShortcutTriggered = defaults.EditElementShortcutTriggered;
		}
	}
}