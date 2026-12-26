using System;

namespace DLS.Description
{
	/// <summary>
	/// One pin's contribution to the cacheability measurements. Each container
	/// (ChipDescription, SimChip) builds these in the only way its own storage allows:
	/// a ChipDescription has to count wire targets, a SimChip reads its precomputed
	/// connection count.
	/// </summary>
	public readonly struct PinSample
	{
		public readonly int BitWidth;
		public readonly bool IsInput;
		public readonly int InDegree;

		public PinSample(int bitWidth, bool isInput, int inDegree)
		{
			BitWidth = bitWidth;
			IsInput = isInput;
			InDegree = inDegree;
		}
	}

	/// <summary>
	/// The measurements that decide whether a chip may be cached, plus the limits to
	/// compare them against. Build one via <see cref="ChipDescription.MeasurePinMetrics"/>
	/// or <see cref="DLS.Simulation.SimChip.MeasurePinMetrics"/>: both feed the same
	/// <see cref="Measure"/> so the load-time correction and the simulation can't drift
	/// apart.
	/// </summary>
	public readonly struct ChipPinMetrics
	{
		// If a chip has a pin wider than this, it is never cached: the cache stores inputs
		// and outputs as int32, and half of each is used for the tri-state flags.
		public const int MAX_PIN_WIDTH_WHEN_CACHING = 16;

		// Caching is opt-out: a chip is cached when the player leaves the setting on, up to
		// USER_CACHING input bits. Beyond USER_CACHING it is never cached, because cache
		// memory grows exponentially with the input bits.
		// AUTO_CACHING no longer gates anything: it marks the threshold below which caching
		// used to be forced, which the 1.3.0 migration uses to tell a stored `false` that
		// was never a choice apart from one that was.
		public const int MAX_NUM_INPUT_BITS_WHEN_AUTO_CACHING = 12;
		public const int MAX_NUM_INPUT_BITS_WHEN_USER_CACHING = 24;

		public readonly int LargestInputWidth;
		public readonly int LargestOutputWidth;
		public readonly int TotalInputWidth;
		public readonly int MostOutputPinConnections;

		public int LargestPinWidth => Math.Max(LargestInputWidth, LargestOutputWidth);

		ChipPinMetrics(int largestInputWidth, int largestOutputWidth, int totalInputWidth, int mostOutputPinConnections)
		{
			LargestInputWidth = largestInputWidth;
			LargestOutputWidth = largestOutputWidth;
			TotalInputWidth = totalInputWidth;
			MostOutputPinConnections = mostOutputPinConnections;
		}

		/// <summary>
		/// The single place the measurements are calculated. Containers only differ in how
		/// they build the samples.
		/// </summary>
		public static ChipPinMetrics Measure(ReadOnlySpan<PinSample> pins)
		{
			int largestInputWidth = 0;
			int largestOutputWidth = 0;
			int totalInputWidth = 0;
			int mostOutputPinConnections = 0;

			foreach (PinSample pin in pins)
			{
				if (pin.IsInput)
				{
					totalInputWidth += pin.BitWidth;
					if (pin.BitWidth > largestInputWidth)
						largestInputWidth = pin.BitWidth;
				}
				else
				{
					if (pin.BitWidth > largestOutputWidth)
						largestOutputWidth = pin.BitWidth;
					// Only output pins are counted: an output pin can be driven by several
					// sources, in which case the simulation has to pick one, so the chip is
					// no longer a pure function of its inputs.
					if (pin.InDegree > mostOutputPinConnections)
						mostOutputPinConnections = pin.InDegree;
				}
			}

			return new ChipPinMetrics(largestInputWidth, largestOutputWidth, totalInputWidth, mostOutputPinConnections);
		}

		/// <summary>
		/// True when these measurements stay within the limits that make caching sound and
		/// caching is enabled for this chip. <paramref name="userOptedIn"/> is the chip's
		/// caching setting: it never lifts the hard limits.
		/// </summary>
		public bool SatisfiesCachingLimits(bool userOptedIn)
		{
			if (LargestPinWidth > MAX_PIN_WIDTH_WHEN_CACHING) return false;
			if (MostOutputPinConnections > 1) return false;
			if (TotalInputWidth > MAX_NUM_INPUT_BITS_WHEN_USER_CACHING) return false;
			return userOptedIn;
		}
	}
}
