// A rival leads the people who follow them.
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    /// <summary>
    /// Someone who made their name against the squad isn't one of the ranks any more: they lead whoever came along. The game keeps the leader a squad was
    /// made with, so a paladin picked out of the ranks set out behind one of their own Holy Chosen (Bric3d, Discord, 2026-12-30: "looks like he got
    /// demoted, he's now following leader, a chosen"), and one carried off kept walking behind whoever had carried them after a load. Theirs from the
    /// first hunt on. While they are down somebody else acts for them, by the game's own rule.
    /// </summary>
    void Lead(World world, Rival r, CharacterCold cold, Platoon? party)
    {
        if (r.Phase != Phase.Hunting && r.Returns + r.Wins == 0 || r.Able == ProstheticRules.Able.NoLegs || party is not { Dead: false, State: PlatoonState.Loaded } ||
            party.SquadId != cold.SquadId || cold.IsPlayer || !cold.CarriedBy.IsNone || Pursuit.Captive(cold) || BearerOf(r) is not null) return;
        if (world.Squads.Find(cold.SquadId) is not { } own || own.Leader == r.Id || !own.Members.Contains(r.Id)) return;
        if (world.Characters.TryResolveNext(own.Leader, out _) && world.Uniques.RecordOf(own.Leader) is not null) return;       // Lord Phoenix follows nobody
        string before = world.Characters.TryResolveNext(own.Leader, out int s) ? world.Characters.Cold(s)?.Name ?? "nobody" : "nobody";
        own.Leader = r.Id;
        LwMod.Log($"rivals: {r.Name} leads their squad now ({before} did)");
    }
}
