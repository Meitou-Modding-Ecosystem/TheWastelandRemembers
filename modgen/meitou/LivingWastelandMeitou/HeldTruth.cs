using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Whether a one-of-a-kind character is really held. Meitou calls one "imprisoned" the moment anyone but a friend picks them up, and only
/// takes it back once they stand in a town friendly to them, which a bandit rarely does. So an outlaw picked up and put down again stayed
/// "in chains" for good: jobs paid, their price and news stopped, and a successor took their gang (SWEEP.md F2).
/// While the character is loaded they're asked themselves. An outlaw of ours seen free goes back to being alive and about. For anyone else the
/// game's own state is left alone, and only our jobs and the Atlas remember that they got away.
/// </summary>
internal static class HeldTruth
{
    /// <summary>The records our "taken alive" job endings are about (codes from the manifest's heldTargets).</summary>
    internal static IReadOnlyList<string> Targets = [];

    static string LetGoKey(string record) => "@let go " + record;

    static CharacterCold? Loaded(World world, string record) =>
        world.Uniques.Find(record) is { } entry && !entry.Handle.IsNone && world.Characters.TryResolveNext(entry.Handle, out int slot)
            ? world.Characters.Cold(slot) : null;

    static bool Bound(CharacterCold who) => who.IsImprisoned || who.SlaveState != 0 || OutlawCampsSystem.HasLockedShackles(who);

    static bool InHand(CharacterCold who) => Bound(who) || !who.CarriedBy.IsNone;

    /// <summary>On their own feet with nobody holding them.</summary>
    static bool WalksFree(CharacterCold who) =>
        !who.IsPlayer && !Bound(who) && who.CarriedBy.IsNone && who.Medical is not ({ Dead: true } or { Incapacitated: true });

    /// <summary>Called imprisoned, but only slung over a shoulder or lying where they were put down: nothing has been settled yet.</summary>
    internal static bool Unsettled(World world, string record) =>
        world.Uniques.StateOf(record) == UniqueState.Imprisoned && Loaded(world, record) is { IsPlayer: false } who && !Bound(who);

    /// <summary>Whether they're held now: what they say themselves, else how they were when last seen.</summary>
    internal static bool Held(World world, string record)
    {
        if (world.Uniques.StateOf(record) != UniqueState.Imprisoned) return false;
        return Loaded(world, record) is { } who ? InHand(who) : LwState.For(world).Core.Get(LetGoKey(record)) == 0;
    }

    /// <summary>What a "taken alive" job asks: held now, or sold alive by the squad. Whoever bought them may have let them go since, and the job
    /// is done all the same.</summary>
    internal static bool Delivered(World world, string record) => Held(world, record) || world.Uniques.StateOf(record) != UniqueState.Dead &&
        LwState.For(world).Data?.Db.Find(record)?.Name is { Length: > 0 } name && LwDeeds.For(world)?.Record.SoldAlive(name) == true;

    sealed record CagedNames(long Tick, HashSet<string> Names);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, CagedNames> caged = new();
    const int CagedTicks = 90;             // 3 game seconds: bar talk asks for this many times in one pass

    /// <summary>
    /// Whether someone of this name, one of many (every fog nest has a Fog Prince), is alive in one of the squad's own cages, or was sold alive
    /// for a bounty. Meitou keeps states for unique characters only, so "Fog Prince imprisoned by player" could never turn true.
    /// </summary>
    internal static bool HeldNamed(World world, PopulationData? data, string name)
    {
        if (LwDeeds.For(world)?.Record.SoldAlive(name) == true) return true;
        if (!caged.TryGetValue(world, out var now) || world.Tick < now.Tick || world.Tick - now.Tick >= CagedTicks)
            caged.AddOrUpdate(world, now = new(world.Tick, [.. InOurCages(world, data)]));
        return now.Names.Any(held => TitleRule.Matches(name, held));
    }

    static IEnumerable<string> InOurCages(World world, PopulationData? data)
    {
        foreach (var cage in world.Fixtures.All)
            if (cage.Kind == FixtureKind.Cage && cage.Owner >= 0 && cage.Owner == world.Player.Faction && !cage.Occupant.IsNone &&
                world.Characters.TryResolveNext(cage.Occupant, out int slot) &&
                world.Characters.Cold(slot) is { IsPlayer: false, IsImprisoned: true, Medical: not { Dead: true } } who &&
                data?.Db.Find(who.RecordId)?.Name is { } name)
                yield return name;
    }

    /// <summary>Alive and in nobody's hands.</summary>
    internal static bool AtLarge(World world, string record) =>
        world.Uniques.StateOf(record) != UniqueState.Dead && !Held(world, record);

    /// <summary>Looks at everyone called imprisoned who is loaded: ours go back to alive once free, the rest are noted for our jobs.</summary>
    internal static void Observe(World world, IReadOnlyDictionary<string, string> ours)
    {
        foreach (var (record, name) in ours)
        {
            if (world.Uniques.StateOf(record) != UniqueState.Imprisoned || Loaded(world, record) is not { } who || !WalksFree(who)) continue;
            world.Uniques.Freed(record);
            LwMod.Log($"outlaw custody: {name} is on their feet with nobody holding them, so not a prisoner");
        }
        var core = LwState.For(world).Core;
        foreach (string record in Targets.Concat(AtlasSystem.For(world)?.PersonRecords ?? []).Distinct())
        {
            if (ours.ContainsKey(record) || Loaded(world, record) is not { } who) continue;
            int letGo = world.Uniques.StateOf(record) == UniqueState.Imprisoned && !InHand(who) ? 1 : 0;
            if (core.Get(LetGoKey(record)) != letGo) core.Set(LetGoKey(record), letGo);
        }
    }
}
