using Meitou.Simulation;
using Meitou.Simulation.Locks;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    const string RescuedGrudge = " and was carried to safety by their own";

    internal void BedRescue(World world, CharacterId patient, CharacterId carrier, Fixture bed)
    {
        var table = world.Characters;
        if (patient == carrier || !table.TryResolveNext(patient, out int slot) || !table.Next[slot].Alive ||
            table.Cold(slot) is not { IsPlayer: false, Animal: null, Medical: { Dead: false, Incapacitated: true },
                InSomething: HeldState.Bed, InWhat: { } fixture, Faction: >= 0 and var faction } || fixture != bed.Id ||
            faction == world.Player.Faction || !table.TryResolveNext(carrier, out int helper) ||
            table.Cold(helper) is not { IsPlayer: false, Animal: null } ally || ally.Faction != faction) return;

        if (hurt.TryGetValue(patient, out var defeated) && defeated.Defeated) defeated.Rescued = true;

        // The carrier can reach the bed just after the victory pass has already picked the survivor.
        var pending = rivals.Find(r => !r.Told && r.Phase == Phase.Recovering && r.Id == patient && IsRival(world, r, patient));
        if (pending is not null && !pending.Grudge.EndsWith(RescuedGrudge, StringComparison.Ordinal))
            pending.Grudge += RescuedGrudge;
    }
}
