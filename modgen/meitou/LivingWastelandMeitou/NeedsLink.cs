// Flesh and Fear (Workshop 3866101203): thirst, heat, cold and a rotting limb kill through MedicalState.Kill, which the death notice can only
// call a vital part. Its needs are status effects, public in Meitou, still on the body when the notice comes: one at its last stage, and no
// vital part that would have killed, is what they died of. Read by the effects' ids alone, so nothing here depends on that mod.
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace LivingWasteland.MeitouMod;

public static class NeedsLink
{
    const string Mod = "fleshandfear.";
    static readonly PropertyInfo? effectsOf = typeof(CharacterStats).GetProperty("EffectsOrNull");
    static readonly MethodInfo? get = effectsOf?.PropertyType.GetMethod("Get", [typeof(string)]);
    static readonly PropertyInfo? stacks = (Nullable.GetUnderlyingType(get?.ReturnType ?? typeof(int)) ?? get?.ReturnType)?.GetProperty("Stacks");

    /// <summary>What a need did to someone the engine says died of a vital part; null when none was at its last stage, or a wound explains it.</summary>
    public static string? Cause(CharacterCold cold, string cause, string site)
    {
        if (cause != "VitalPart" || site != "Other" || cold.Stats is not { } stats || cold.Medical is not { } medical) return null;
        if (medical.Parts.Any(p => p.IsVital && p.Flesh - p.Stun < -p.MaxHp)) return null;      // the engine's own rule for a deadly wound
        return Need(stats);
    }

    /// <summary>Whether someone who just went down only collapsed from a need, in no fight and with no wound to keep them down: nobody beat them.</summary>
    public static bool Collapsed(CharacterCold cold) =>
        cold is { InCombat: false, Stats: { } stats, Medical: { } medical } && !medical.Parts.Any(p => p.IsVital && p.IsDown) && Need(stats) is not null;

    static string? Need(CharacterStats stats)
    {
        if (stacks is null || effectsOf!.GetValue(stats) is not { } effects) return null;
        bool Last(string need) => get!.Invoke(effects, [Mod + need]) is { } on && (int)stacks.GetValue(on)! >= 2;
        return SquadRecord.NeedPhrase(Last("thirsty"), Last("hot"), Last("cold"), Last("blood-poisoning"));
    }
}
