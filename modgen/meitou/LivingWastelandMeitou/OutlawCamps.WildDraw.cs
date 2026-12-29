// A named outlaw's gang is also on its regions' lists of wandering squads. Whichever of the two the game makes first gets the outlaw, so with
// moving camps on, a band met on the road took the outlaw and the camp stood there without its leader (7 of the 40 camps on the test bench,
// 2026-12-23): the Atlas and the contract pointed at nobody. With camps off, the gang a contract places could lose its leader the same way.
// While an outlaw keeps a camp or an open contract has them placed, the regions' draw leaves their gang out.
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    static readonly PropertyInfo? wildDraw = typeof(BiomeGroupData).GetProperty("HomelessSpawns") is { CanWrite: true } p ? p : null;

    /// <summary>Each region's list as the game data gives it, to put back.</summary>
    static readonly ConditionalWeakTable<BiomeGroupData, IReadOnlyList<RecordLink>> drawn = new();
    string? drawnFor;

    /// <summary>Takes the gangs we place out of the regions' draws, and puts back the rest (dead or jailed outlaws, camps off, contract closed).
    /// A null world is one being made: its first squads may be drawn before the first tick.</summary>
    internal OutlawCampsSystem SetWildDraw(World? world)
    {
        if (wildDraw is null || data?.Biomes is not { } biomes) return this;
        IEnumerable<CampCode> placed = LwMod.Settings.OutlawCamps ? outlaws
            : world is not null && PlacesContractTargets ? OpenTargets(world).Select(t => t.Outlaw) : [];
        var kept = placed.Where(o => world is null || world.Uniques.StateOf(o.Character) == UniqueState.Alive).Select(o => o.Squad)
            .ToHashSet(StringComparer.Ordinal);
        string now = string.Join('|', kept.Order(StringComparer.Ordinal));
        if (now == drawnFor) return this;
        drawnFor = now;
        foreach (var group in biomes.Groups)
        {
            var original = drawn.GetValue(group, g => g.HomelessSpawns);
            // the same entries in the same order with no share: a sector being filled on another thread counts through the list by index
            wildDraw.SetValue(group, original.Any(l => kept.Contains(l.Id))
                ? original.Select(l => kept.Contains(l.Id) ? l with { V0 = 0 } : l).ToList() : original);
        }
        return this;
    }

    /// <summary>
    /// Whether this party follows a rival (<see cref="RivalsSystem"/>) and hasn't the outlaw in it. On a Meitou with DraftSquad a band met on the road becomes the
    /// party of whoever in it holds a grudge: taken for the outlaw's camp, it was pinned down, moved, or taken out of the world for lacking its
    /// leader, and the rival with it (2026-12-29).
    /// </summary>
    internal static bool ARivalsWithout(World world, string outlaw, Platoon p) => RivalsSystem.IsARivals(p) && !(
        p.Stored?.Members.Any(m => m.Cold?.RecordId == outlaw) == true ||
        p.Saved?.Members.Any(m => m is { Gone: false, Dead: false } && m.Source.RecordId == outlaw) == true ||
        p.SquadId >= 0 && world.Uniques.Find(outlaw) is { } entry && !entry.Handle.IsNone && world.Characters.TryResolveNext(entry.Handle, out int slot) &&
            world.Characters.Cold(slot)?.SquadId == p.SquadId);

    /// <summary>Whether a band with its outlaw in it is out hunting for one of its own: neither held in camp nor moved until that's over.</summary>
    static bool OutWithARival(World world, Platoon p) => RivalsSystem.IsARivals(p) && RivalsSystem.For(world)?.HuntsWith(p) == true;

    /// <summary>Whether a camp out of sight was left without its outlaw while nobody else has them (a save from before the draw left them out):
    /// the game never puts a leader back into a squad it has already made.</summary>
    internal static bool LostItsLeader(World world, CampCode o, Platoon camp) =>
        camp is { State: PlatoonState.Unloaded, Stored: { Members.Count: > 0 } stored } && world.Uniques.Find(o.Character) is not { Claimed: true } &&
        stored.Members.All(m => m.Cold?.RecordId != o.Character);

    /// <summary>Takes such a camp out of the world, out of everyone's sight, so it's made again with its leader.</summary>
    static bool Remade(World world, CampCode o, Platoon camp, List<(float X, float Z)> players)
    {
        var at = (camp.Position.X, camp.Position.Y);
        if (!LostItsLeader(world, o, camp) || !CampRules.MayMove(at, at, players) || !world.Platoons.Remove(camp.Id)) return false;
        LwMod.Log($"outlaw camps: {o.Name}'s gang was made without them; it's made again");
        return true;
    }
}
