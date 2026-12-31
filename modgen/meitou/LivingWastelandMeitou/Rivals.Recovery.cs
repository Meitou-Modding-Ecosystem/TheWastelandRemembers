using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Data.Fcs;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    static void BeginRecovery(Rival rival, double next)
    {
        rival.Phase = Phase.Recovering;
        rival.Next = next;
        rival.MissingSince = null;
        rival.Prepared = rival.Stabilized = false;
        rival.Escaping = rival.Exposed = rival.Away = false;
        rival.HeldLine = rival.HeldHistory = null;
        rival.ReportedSteering = null;
    }

    bool Treat(CharacterCold cold, float hours)
    {
        if (data is null || cold.Race is not { } race || cold.Medical is not { Dead: false } med) return false;
        var context = new MedicalContext(data.Bodies.Constants, data.BodyOptions, race)
        {
            HasStats = cold.Stats is not null,
            Strength = cold.Stats?.Strength ?? 50,
        };
        med.Recover(hours, context);
        return true;
    }

    /// <summary>Once for each hunt, whenever they are first at hand: healed, dressed, armed, and a lost limb replaced. Says what was fitted.</summary>
    (bool Leg, bool Arm, ProstheticRules.Tier Tier) PrepareForHunt(World world, Rival rival, CharacterCold cold, string origin = "loaded")
    {
        if (rival.Prepared || cold.InCombat || Pursuit.Captive(cold) || TooFarGone(cold)) return default;
        string before = Condition(cold);
        var kitBefore = Loadout(cold);
        bool treated = Treat(cold, 96);
        int irons = Unshackle(cold);
        Rearm(rival, cold);
        // Jame (Discord, 2026-12-29): fitted all through the hunt before, so a leg taken off a downed rival grew back at once, to sell again
        var mended = Mend(cold, rival);
        if (mended.Leg || mended.Arm)
            LwMod.Log($"rivals: {rival.Name} was fitted{(mended.Leg ? " a leg" : "")}{(mended.Leg && mended.Arm ? " and" : "")}{(mended.Arm ? " an arm" : "")} ({mended.Tier.ToString().ToLowerInvariant()})");
        Relearn(rival, cold);
        Sharpen(rival, cold);
        PackLimb(rival, cold);
        rival.Prepared = true;
        var kitAfter = Loadout(cold);
        LwMod.Log(FormattableString.Invariant($"rivals: {rival.Name} return {rival.Returns + 1}; {origin}, treatment {(treated ? "applied" : "unavailable")}{(irons > 0 ? ", shackles off" : "")}, {before} -> {Condition(cold)}; weapon {kitBefore.Weapon} -> {kitAfter.Weapon}, coat {kitBefore.Coat} -> {kitAfter.Coat}, clothes worn {kitBefore.Worn} -> {kitAfter.Worn}, tick {world.Tick}"));
        return mended;
    }

    // grizz (Discord, 2026-12-18): rivals came back shackled. An escaped slave keeps the locked armour on until it is picked or cut, and
    // re-arming counted the irons as a coat. Two to four days of recovery is time enough to be rid of them: worn shackles come off
    // before the hunt, so the coat is replaced like any other missing kit.
    static int Unshackle(CharacterCold cold)
    {
        if (cold.Inventory is not { } kit) return 0;
        var worn = kit.Items.Where(i => i.IsLocked && InventoryCommands.IsEquipmentSection(i.Section)).ToList();
        foreach (var item in worn) kit.Remove(item);
        return worn.Count;
    }

    static string Condition(CharacterCold cold) => cold.Medical is { } med
        ? FormattableString.Invariant($"blood {med.Blood:0.0}, wounded parts {med.Parts.Count(p => p.Limb != LimbState.Stump && p.Flesh < p.MaxHp)}, down {med.Incapacitated}")
        : "health unavailable";

    static (string Weapon, string Coat, int Worn) Loadout(CharacterCold cold) =>
        (cold.Inventory?.Items.FirstOrDefault(i => i.Type is FcsRecordType.Weapon or FcsRecordType.Crossbow)?.Name ?? "none",
         cold.Inventory?.Items.FirstOrDefault(i => i.Type == FcsRecordType.Armour && i.EquipmentSection == "armour")?.Name ?? "none",
         cold.Inventory?.Items.Count(i => i.Type == FcsRecordType.Armour && InventoryCommands.IsEquipmentSection(i.Section)) ?? 0);

    static void LogDeath(Rival rival, CharacterCold? cold, string when) =>
        LwMod.Log($"rivals: {rival.Name} died ({when}, cause {cold?.Medical?.Cause.ToString() ?? "not reported"}, returns {rival.Returns})");
}
