using DLS.Description;

namespace DLS.SaveSystem
{
    public static class SavedDescriptionCachingCorrector
    {
	    /// If somehow the chip was saved as cacheable when it shouldn't be, correct that.
	    /// Uses the same measurements and limits as SimChip.CanCache, so a chip that would
	    /// be refused when simulated is also refused when loaded.
	    public static void CorrectCachingAbility(ChipDescription description)
	    {
		    if (!description.ShouldBeCached)
		    {
			    return;
		    }

		    // userOptedIn is true on purpose: the question here is whether the chip could be
		    // cached at all, not whether the player asked for it.
		    if (!description.MeasurePinMetrics().SatisfiesCachingLimits(userOptedIn: true))
		    {
			    description.ShouldBeCached = false;
		    }
	    }
    }
}
