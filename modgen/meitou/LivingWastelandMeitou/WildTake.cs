// A rival from a squad of the wilds has no party of their own: Meitou keeps those squads in their sector's list, in the world or kept off it,
// and nothing could send them after the squad off screen (Merrow the Unbowed, 2026-12-20). PopulationSystem.TakeWildSquad (proposed
// in MeitouClient #3267, closed; to come back as a PR of its own, in no Meitou yet) makes the squad holding a character with a lasting id a party a mod runs, loaded or kept, and
// gives its id; it refuses (-1) a squad it must not move (an occupier, a slave squad, a master with its slaves, no faction, a bad home).
// Read by reflection: older Meitou has none, and LastingId itself came after the 0.17.3 floor. Tried once a game hour per rival at most.
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static class WildTake
{
    static readonly Type? lastingId = typeof(World).Assembly.GetType("Meitou.Simulation.LastingId");
    static readonly MethodInfo? take = lastingId is null ? null
        : typeof(PopulationSystem).GetMethod("TakeWildSquad", [typeof(World), lastingId, typeof(int)]) is { ReturnType: var r } m && r == typeof(int) ? m : null;
    static readonly Dictionary<ulong, int> tried = [];
    static readonly HashSet<ulong> refused = [];
    static World? seen;
    static Func<PopulationSystem, World, ulong, int, int>? call = take is null ? null : Real;

    /// <summary>Whether this Meitou can take a wild squad into a mod's party (false once a call has failed).</summary>
    internal static bool Available => call is not null;

    /// <summary>For tests: a stand-in for Meitou's call (null: none), or the real one again with <paramref name="real"/>.</summary>
    internal static void Bind(Func<PopulationSystem, World, ulong, int, int>? stand, bool real = false)
    {
        call = real ? (take is null ? null : Real) : stand;
        seen = null;
    }

    // Meitou's call with the lasting id built by reflection (LastingId(ulong Value) on the owner's branch)
    static int Real(PopulationSystem population, World world, ulong actor, int home) =>
        (int)take!.Invoke(population, [world, Activator.CreateInstance(lastingId!, actor), home])!;

    /// <summary>
    /// The rival's wild squad taken into a party of its own, near <paramref name="x"/>, <paramref name="z"/> with the nearest town of another
    /// faction as its home; null when Meitou can't or won't, or it was tried this game hour.
    /// </summary>
    internal static Platoon? Take(World world, PopulationSystem population, PopulationData data, ulong actor, float x, float z, int faction)
    {
        if (call is not { } invoke || actor == 0) return null;   // no lasting id yet: tried again next pass
        if (!ReferenceEquals(seen, world)) { seen = world; tried.Clear(); refused.Clear(); }
        int hour = (int)world.GameHours;
        if (tried.TryGetValue(actor, out int last) && last == hour) return null;
        tried[actor] = hour;

        int home = Pursuit.OriginFor(data, x, z, faction);
        if (home < 0) return null;
        int id;
        // anything it throws (a released call or LastingId shaped differently from the owner's branch) turns the take off, never the
        // rivals: an exception reaching their pass stops them for the session
        try { id = invoke(population, world, actor, home); }
        catch (Exception e)
        {
            call = null;
            LwMod.Log($"rivals: Meitou's TakeWildSquad threw ({e.GetBaseException().Message}); squads of the wilds are left in place");
            return null;
        }
        if (id < 0 && refused.Add(actor)) LwMod.Log($"rivals: Meitou refused to take the squad of the wilds holding lasting id {actor} (home site {home})");
        return id >= 0 ? world.Platoons.Find(id) : null;
    }

    static readonly FieldInfo? keptField = typeof(PopulationSystem).GetField("_keptWild", BindingFlags.Instance | BindingFlags.NonPublic);
    static PropertyInfo? storedOf;

    /// <summary>
    /// Whether an unloaded sector of the wilds keeps a living character that <paramref name="them"/> matches. Meitou holds such a squad in the
    /// sector's own list, on no party's roster and with no live id, and brings the same people back when the sector loads. Only read. False
    /// where the list can't be read.
    /// </summary>
    internal static bool Keeps(PopulationSystem? population, Func<CharacterCold, bool> them)
    {
        if (population is null || keptField?.GetValue(population) is not System.Collections.IDictionary sites) return false;
        foreach (var kept in sites.Values)
        {
            if (kept is not System.Collections.IEnumerable squads) continue;
            foreach (var squad in squads)
            {
                if (squad is null) continue;
                storedOf ??= squad.GetType().GetProperty("Stored");
                if (storedOf?.GetValue(squad) is StoredSquad stored &&
                    stored.Members.Any(m => m.Cold is { DiedTick: < 0, Medical: not { Dead: true } } c && them(c))) return true;
            }
        }
        return false;
    }
}
