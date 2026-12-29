// The babies of Children of Kenshi for Meitou (1.0, read 2026-12-28): a squad member from birth, kept knocked out and carried on its mother's
// arm for weeks. To the engine that's somebody hurt and slung over a shoulder, so whatever asks who is down or being carried has to leave them out.
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class Babies
{
    /// <summary>The number that mod puts in a baby's look for as long as it is carried.</summary>
    internal const string Mark = "MeitouChildrenOfKenshi:bundle";

    public static bool Is(CharacterCold cold) =>
        (cold.Appearance?.Loadout?.Appearance.Record ?? cold.Appearance?.Body?.Record)?.Floats.ContainsKey(Mark) == true;
}
