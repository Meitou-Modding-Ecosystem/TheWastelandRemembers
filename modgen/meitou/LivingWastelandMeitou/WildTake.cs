// A rival from a squad of the wilds has no party of their own: Meitou keeps those squads in their sector's list, in the world or kept off it,
// and nothing could send them after the squad off screen (Merrow the Unbowed, 2026-12-20). PopulationSystem.DraftSquad (our second Meitou PR,
// roadmap 2.130; in Meitou 0.57.0) makes the squad a character in the world is in a party a mod runs, by the steps a campaign drafts one, and
// gives its id; it refuses (-1) a squad it must not move (an occupier, a slave squad, a master with its slaves, captives, no faction).
// Asked while the rival is in the world, from the moment they are one, so their squad is a party before its sector unloads.
// Read by reflection: older Meitou has none. Tried once a game hour per rival at most.
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static class WildTake
{
    static readonly MethodInfo? take =
        typeof(PopulationSystem).GetMethod("DraftSquad", [typeof(World), typeof(CharacterId)]) is { ReturnType: var r } m && r == typeof(int) ? m : null;
    static readonly Dictionary<ulong, int> tried = [];
    static readonly HashSet<ulong> refused = [];
    static World? seen;
    static Func<PopulationSystem, World, CharacterId, int>? call = take is null ? null : Real;

    /// <summary>Whether this Meitou can take a wild squad into a mod's party (false once a call has failed).</summary>
    internal static bool Available => call is not null;

    /// <summary>Whether a mod drafted this party out of the wilds: a mod's, with no home town, which one a mod spawned always has.</summary>
    internal static bool Drafted(Platoon p) => p.Origin < 0 && modSpawned?.GetValue(p) is true;
    static readonly PropertyInfo? modSpawned = typeof(Platoon).GetProperty("ModSpawned");   // newer than the 0.17.3 floor

    // newer than the 0.17.3 floor, but any Meitou that can draft has it
    static readonly MethodInfo? despawn = typeof(PopulationSystem).GetMethod("DespawnPlatoon", [typeof(World), typeof(int)]);
    internal static bool LetGo(World world, PopulationSystem population, int party) => despawn?.Invoke(population, [world, party]) is true;

    /// <summary>For tests: a stand-in for Meitou's call (null: none), or the real one again with <paramref name="real"/>.</summary>
    internal static void Bind(Func<PopulationSystem, World, CharacterId, int>? stand, bool real = false)
    {
        call = real ? (take is null ? null : Real) : stand;
        seen = null;
    }

    static int Real(PopulationSystem population, World world, CharacterId member) => (int)take!.Invoke(population, [world, member])!;

    /// <summary>
    /// The rival's wild squad taken into a party of its own, which has no home town; null when Meitou can't or won't, or it was tried this game hour. <paramref name="member"/> is the rival, in the
    /// world now, and <paramref name="actor"/> their lasting id.
    /// </summary>
    internal static Platoon? Take(World world, PopulationSystem population, CharacterId member, ulong actor)
    {
        if (call is not { } invoke || member.IsNone || actor == 0) return null;   // no lasting id yet: tried again next pass
        if (!ReferenceEquals(seen, world)) { seen = world; tried.Clear(); refused.Clear(); }
        int hour = (int)world.GameHours;
        if (tried.TryGetValue(actor, out int last) && last == hour) return null;
        tried[actor] = hour;

        int id;
        // anything it throws (a released call that behaves differently from the PR's) turns the take off, never the
        // rivals: an exception reaching their pass stops them for the session
        try { id = invoke(population, world, member); }
        catch (Exception e)
        {
            call = null;
            LwMod.Log($"rivals: Meitou's DraftSquad threw ({e.GetBaseException().Message}); squads of the wilds are left in place");
            return null;
        }
        if (id < 0 && refused.Add(actor)) LwMod.Log($"rivals: Meitou refused to take the squad of the wilds holding lasting id {actor}");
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
