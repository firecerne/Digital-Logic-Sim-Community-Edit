using System;
using System.Collections.Generic;
using UnityEngine;

namespace DLS.Description
{
	public class ChipDescription
	{
		// ---- Name Comparison ----
		public const StringComparison NameComparison = StringComparison.OrdinalIgnoreCase;
		public static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

		// ---- Data ----
		public string DLSVersion;
		public string LastSavedModdedVersion;
		public string Name;
		public NameDisplayLocation NameLocation;
		public ChipType ChipType;
		public bool CanBeCached;
		public bool ShouldBeCached;
		public Vector2 Size;
		public Color Colour;
		public PinDescription[] InputPins;
		public PinDescription[] OutputPins;
		public SubChipDescription[] SubChips;
		public WireDescription[] Wires;
		public DisplayDescription[] Displays;
		public bool HasCustomLayout = false;

		// ---- Convenience Functions ----
		public bool HasDisplay() => Displays != null && Displays.Length > 0;

		/// <summary>
		/// Gathers this description's pins for the shared cacheability measurement. Connections
		/// are not stored on pins, only on the chip's wires, so each output pin's number of
		/// sources is counted here; wires that target a subchip are ignored because they say
		/// nothing about this chip's own output pins.
		/// </summary>
		public ChipPinMetrics MeasurePinMetrics()
		{
			PinDescription[] inputPins = InputPins ?? Array.Empty<PinDescription>();
			PinDescription[] outputPins = OutputPins ?? Array.Empty<PinDescription>();
			Span<PinSample> samples = stackalloc PinSample[inputPins.Length + outputPins.Length];

			Dictionary<int, int> outputConnections = CountOutputConnections(outputPins);

			for (int i = 0; i < inputPins.Length; i++)
			{
				samples[i] = new PinSample(inputPins[i].BitCount, true, 0);
			}

			for (int i = 0; i < outputPins.Length; i++)
			{
				PinDescription pin = outputPins[i];
				int inDegree = outputConnections[pin.ID];
				samples[inputPins.Length + i] = new PinSample(pin.BitCount, false, inDegree);
			}

			return ChipPinMetrics.Measure(samples);
		}

		Dictionary<int, int> CountOutputConnections(PinDescription[] outputPins)
		{
			Dictionary<int, int> connections = new();

			// Every output pin gets an entry up front, so callers can index the result
			// directly whether or not this chip has any wires.
			foreach (PinDescription pin in outputPins)
				connections[pin.ID] = 0;

			if (Wires == null || Wires.Length == 0)
				return connections;

			foreach (WireDescription wire in Wires)
			{
				int ownerID = wire.TargetPinAddress.PinOwnerID;
				if (!connections.ContainsKey(ownerID))
					continue;
				connections[ownerID] = connections.GetValueOrDefault(ownerID) + 1;
			}

			return connections;
		}

		public bool NameMatch(string otherName) => NameMatch(Name, otherName);
		public static bool NameMatch(string a, string b) => string.Equals(a, b, NameComparison);
	}

	public enum NameDisplayLocation
	{
		Centre,
		Top,
		Hidden
	}
}