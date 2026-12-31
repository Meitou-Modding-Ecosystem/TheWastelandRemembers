namespace LivingWasteland.MeitouMod;

/// <summary>A rival's band goes at the rival's pace. No engine types: unit tested. World units, ten to the metre.</summary>
internal static class PaceRules
{
    /// <summary>Whether somebody this far from the squad stands still till the one they follow, <paramref name="lead"/> from it, has caught up.</summary>
    internal static bool Waits(float own, float lead) => lead - own > 80f;

    /// <summary>Whether the first of them is near enough to charge (60 m) and the one whose hunt it is isn't, by more than 15 m. Right on top of the
    /// squad nobody waits any more.</summary>
    internal static bool TooEarly(float nearest, float lead) => nearest > 150f && nearest < 600f && lead > 600f && lead - nearest > 150f;
}
