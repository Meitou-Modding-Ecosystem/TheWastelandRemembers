// The engine's death notice calls a death by acid rain, acid water or acid ground a vital part and nothing more, and the Fallen read "Died of their
// wounds" (bench, Iron Valleys, 2026-12-30). Acid harms every part alike, which nothing else does: take away what all of them share, and if nobody
// would have died of the rest, the acid did it.
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace LivingWasteland.MeitouMod;

public static class AcidDeath
{
    public static string? Cause(CharacterCold cold, string cause, string site) =>
        cause == "VitalPart" && site == "Other" && cold.Medical is { } medical &&
        AcidRules.ByAcid([.. medical.Parts.Where(p => p.Template.LimbSlot < 0 || p.Limb == LimbState.Original).Select(p => (p.IsVital, p.Flesh, p.Stun, p.MaxHp))])
            ? "Died of acid burns" : null;
}
