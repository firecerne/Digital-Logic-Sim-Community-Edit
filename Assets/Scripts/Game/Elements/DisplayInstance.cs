using System;
using System.Collections.Generic;
using DLS.Description;
using DLS.Simulation;
using Seb.Types;
using UnityEngine;

namespace DLS.Game
{
	public class DisplayInstance : IClickable
	{
		public List<DisplayInstance> ChildDisplays;
		public DisplayDescription Desc;
		public ChipType DisplayType;
		public Bounds2D LastDrawBounds;

		// Copy of the sim state this display was last drawn from (see StateDiffers)
		uint[] statePrev;
		PinStateValue[] inputStatesPrev;

		// Position/scale within the chip. Change-detecting so that moving or resizing a display always triggers a redraw.
		public Vector2 Position
		{
			get => Desc.Position;
			set
			{
				if (Desc.Position == value) return;
				Desc.Position = value;
				FramePacing.MarkVisualDirty();
			}
		}

		public float Scale
		{
			get => Desc.Scale;
			set
			{
				if (Desc.Scale == value) return;
				Desc.Scale = value;
				FramePacing.MarkVisualDirty();
			}
		}

		// Displays aren't pins, so the pin-state check can't tell when they change. Compares the sim state this display
		// is drawn from with the state it was last drawn with, and records the new state. Call once per frame from the
		// sim thread, alongside the pin state updates (the drawer reads the same sim state).
		public bool StateDiffers(SimChip sim)
		{
			// Custom displays show one of the chip's own subchip displays, so the state on screen belongs to that subchip
			if (DisplayType is ChipType.Custom)
			{
				SimChip subChipSim = null;
				if (sim != null)
				{
					(bool success, SimChip chip) = sim.TryGetSubChipFromID(Desc.SubChipID);
					if (success)
						subChipSim = chip;
				}

				bool childDiffers = false;
				foreach (DisplayInstance child in ChildDisplays)
				{
					childDiffers |= child.StateDiffers(subChipSim);
				}

				return childDiffers;
			}

			// Display visuals come from the display chip's input pins (segments, on/off) and from its internal state
			// (screen buffer, colour, switch position). Both are read at draw time, so both are compared here.
			uint[] state = sim?.InternalState;
			SimPin[] inputPins = sim?.InputPins;

			bool differs;

			if (state == null)
				differs = statePrev != null; // became unplaced
			else
				differs = statePrev == null || !StateIsEqual(state) || !InputPinsAreEqual(inputPins);

			// Note: the whole internal state is compared, including memory that isn't currently shown (such as a
			// display's back-buffer). This can occasionally draw a frame that looks unchanged, but never misses one.
			CacheState(state, inputPins);
			return differs;
		}

		bool StateIsEqual(uint[] state)
		{
			if (statePrev.Length != state.Length) return false;

			for (int i = 0; i < state.Length; i++)
			{
				if (statePrev[i] != state[i]) return false;
			}

			return true;
		}

		// A display draws from its chip's input pins: segments and on/off state use the first bit of a pin, the 8-bit
		// RGB LED uses a whole byte, so the full value of each input pin is compared. The count is whatever the
		// display's chip has, so nothing here needs revisiting if a display gains more inputs.
		bool InputPinsAreEqual(SimPin[] inputPins)
		{
			if (inputStatesPrev == null || inputStatesPrev.Length != inputPins.Length) return false;

			for (int i = 0; i < inputPins.Length; i++)
			{
				if (inputStatesPrev[i].Differs(inputPins[i].State)) return false;
			}

			return true;
		}

		void CacheState(uint[] state, SimPin[] inputPins)
		{
			if (inputPins == null)
			{
				inputStatesPrev = null;
				statePrev = null;
				return;
			}

			if (inputStatesPrev == null || inputStatesPrev.Length != inputPins.Length)
				inputStatesPrev = new PinStateValue[inputPins.Length];

			// Copied, not referenced: the >32-bit representation is an array that the sim may hand out by reference
			for (int i = 0; i < inputPins.Length; i++)
			{
				inputStatesPrev[i].CopyFrom(inputPins[i].State);
			}

			if (state == null)
			{
				statePrev = null;
				return;
			}

			if (statePrev == null || statePrev.Length != state.Length)
				statePrev = new uint[state.Length];
			Array.Copy(state, statePrev, state.Length);
		}
	}
}
