// The rule behind AcidDeath.cs, without the engine.
namespace LivingWasteland.MeitouMod;

public static class AcidRules
{
    const float Enough = 25;            // less than this on every part is a few bruises

    /// <summary>Whether the harm every part shares is what made a vital part deadly (<c>Flesh - Stun &lt; -MaxHp</c>, the engine's rule).</summary>
    internal static bool ByAcid(IReadOnlyList<(bool Vital, float Flesh, float Stun, float MaxHp)> parts)
    {
        if (parts.Count < 2) return false;
        float shared = parts.Min(p => p.Stun);
        var deadly = parts.Where(p => p.Vital && p.Flesh - p.Stun < -p.MaxHp).ToList();
        return shared >= Enough && deadly.Count > 0 && deadly.All(p => p.Flesh - (p.Stun - shared) >= -p.MaxHp);
    }
}
