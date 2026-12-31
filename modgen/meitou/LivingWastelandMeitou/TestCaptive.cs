using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Play-test builds only: F10 "Wasteland Remembers: spawn a test captive". Type a TWR named outlaw's (or successor's) name, or "queen" for
/// the Western Hive Queen; the character is spawned in its own faction beside the first selected squad member and knocked out, ready to
/// carry to a cage. Saves the trip for the prisoner-recovery and Hive envoy play tests. A unique spawned this way becomes the one Meitou
/// tracks (the original stays wherever it was): use a test save.
/// </summary>
public static class TestCaptive
{
    const double KnockOutSeconds = 600;
    static readonly Queue<string> requests = new();
    static (string Record, string Name, long Since)? waiting;
    static IReadOnlyList<CampCode> camps = [];
    static string shown = "type a named outlaw's name, a successor's, or queen";

    internal static void Register(ModContext context, IReadOnlyList<CampCode> outlaws)
    {
        if (!PlayTest.On) return;
        camps = outlaws;
        context.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: spawn a test captive (name or queen)"), d =>
        {
            if (string.IsNullOrWhiteSpace(d.Field)) return Volatile.Read(ref shown);
            lock (requests) requests.Enqueue(d.Field.Trim());
            return $"spawning {d.Field.Trim()} knocked out beside your selected character (unpause)";
        }, hasField: true);
    }

    /// <summary>The same as typing the name in the row, for the shortcuts.</summary>
    internal static void Ask(string name) { lock (requests) requests.Enqueue(name); }

    /// <summary>The record and display name a typed name means, or null.</summary>
    internal static (string Record, string Name)? Resolve(string typed, IReadOnlyList<CampCode> outlaws)
    {
        string t = typed.Trim();
        if (t.Equals("queen", StringComparison.OrdinalIgnoreCase) || t.Equals("hive queen", StringComparison.OrdinalIgnoreCase) ||
            t.Equals("western hive queen", StringComparison.OrdinalIgnoreCase))
            return (PrisonerCases.WesternQueen, "the Western Hive Queen");
        foreach (var camp in outlaws)
        {
            if (camp.Name.Equals(t, StringComparison.OrdinalIgnoreCase)) return (camp.Character, camp.Name);
            if (camp.Successor is { } s && s.Name.Equals(t, StringComparison.OrdinalIgnoreCase)) return (s.Character, s.Name);
        }
        return null;
    }

    /// <summary>The faction id of the gang the character leads. The outlaws' own records name none, only their gangs' do, so a spawn of the record
    /// alone put them in the first faction hostile to the player (Bloodraiders on the test bench, 2026-12-23) and nobody of theirs could come for
    /// them. The queen's names none either: hers is the Western Hive. Null, the record's own faction, for anyone else.</summary>
    internal static string? GangFaction(PopulationData? data, string record, IReadOnlyList<CampCode> outlaws) =>
        outlaws.Select(o => o.Character == record ? o.Squad : o.Successor is { } s && s.Character == record ? s.Squad : null).FirstOrDefault(q => q is not null)
            is { } squad ? data?.Db.Find(squad)?.GetReferences("faction").Select(f => f.TargetStringId).FirstOrDefault()
            : record == PrisonerCases.WesternQueen ? data?.Factions.FirstOrDefault(f => f.BaseName == "Western Hive")?.Id : null;

    /// <summary>Spawns queued captives and knocks each out once Meitou has made it. Called every tick (lw-state).</summary>
    internal static void Tick(World world)
    {
        if (!PlayTest.On) return;
        if (waiting is { } w)
        {
            if (world.Uniques.Find(w.Record) is { } unique && !unique.Handle.IsNone)
            {
                world.Commands.Enqueue(new DebugKnockOut([unique.Handle], (float)KnockOutSeconds) { Tick = world.Tick });
                string hostile = w.Record == PrisonerCases.WesternQueen ? "" : MakeHostile(world, unique.Handle);  // no gang comes for her: an envoy does, from a hive that still talks
                GiveBounty(world, unique.Handle);
                GiveRoad(world, unique.Handle, w.Record);
                Report($"test captive: {w.Name} spawned and knocked out; carry them to a cage{hostile}");
                waiting = null;
            }
            else if (world.Tick - w.Since > (long)Math.Ceiling(10 / world.TickSeconds))
            {
                Report($"test captive: {w.Name} did not appear (the spawn found no ground?); try again somewhere flat");
                waiting = null;
            }
            return;
        }
        string? typed;
        lock (requests) typed = requests.Count > 0 ? requests.Dequeue() : null;
        if (typed is null) return;
        if (Resolve(typed, camps) is not { } found)
        {
            Report($"test captive: no named outlaw, successor or queen called '{typed}' (F10 > outlaw camps lists them)");
            return;
        }
        if (Beside(world) is not { } at)
        {
            Report("test captive: select one of your characters first");
            return;
        }
        // in their gang's faction: with no faction named, the four-argument DebugSpawn (Meitou 0.23+) uses the record's own; the floor's has none
        var spawnType = typeof(DebugSpawn);
        var ctor = spawnType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 4);
        if (ctor is null)
        {
            Report("test captive: this Meitou cannot spawn in a chosen faction (needs 0.23 or newer)");
            return;
        }
        var spawn = (DebugSpawn)ctor.Invoke([found.Record, new Vector2(at.X, at.Z), GangFaction(LwState.For(world).Data, found.Record, camps), null]);
        world.Commands.Enqueue(spawn with { Tick = world.Tick });
        waiting = (found.Record, found.Name, world.Tick);
        Report($"test captive: spawning {found.Name}");
    }

    /// <summary>A recovery party only comes from a faction at -30 or worse with the squad (PrisonerRecovery.Hostile), and the Dust Bandits
    /// start at -10 though they attack on sight: a play test would wait on a long feud first. Play-test builds only (Tick's guard).</summary>
    internal static string MakeHostile(World world, CharacterId captive)
    {
        var data = LwState.For(world).Data;
        int player = world.Player.Faction;
        if (data is null || player < 0 || !world.Characters.TryResolveNext(captive, out int slot) || world.Characters.Cold(slot) is not { } cold)
            return "";
        int faction = cold.Faction;
        if (faction < 0 || faction == player || faction >= data.Factions.Count) return "";
        float now = data.Relations.Get(faction, player);
        if (now <= HostileLine) return "";
        data.Relations.Add(faction, player, HostileLine - now);
        return $" ({data.Factions[faction].Name} set from {now:0} to {HostileLine:0} so a recovery party may come)";
    }

    internal const float HostileLine = -30;

    /// <summary>A debug spawn rolls no bounty (only the population's own spawns do), so no police chief paid for the outlaw lying beside you (seen
    /// on the test bench, 2026-12-23). They get the one their record gives anyone the game makes from it.</summary>
    internal static void GiveBounty(World world, CharacterId captive)
    {
        if (LwState.For(world).Data is not { } data || !world.Characters.TryResolveNext(captive, out int slot) ||
            world.Characters.Cold(slot) is not { Bounties: null } cold) return;
        cold.Bounties = Meitou.Simulation.Crime.SpawnBounties.Roll(data, data.Db.Find(cold.RecordId), world.Seed, captive, world.Tick);
    }

    /// <summary>A debug spawn belongs to no town and no party, so the captive was gone after a load and nobody could walk them home out of sight (the
    /// test bench, 2026-12-23). They get what the game gives anybody it cages: a party of their own, from their gang's squad and nearest home.</summary>
    internal static bool GiveRoad(World world, CharacterId captive, string record)
    {
        if (LwState.For(world).Data is not { } data || !world.Characters.TryResolveNext(captive, out int slot) ||
            world.Characters.Cold(slot) is not { } cold || world.Squads.Find(cold.SquadId) is not { PlatoonId: < 0 } squad) return false;
        if (squad.Town < 0)
        {
            var at = world.Characters.Next[slot].Position;
            int home = Enumerable.Range(0, Math.Min(data.Sites.Count, data.SiteFactions.Count))
                .OrderBy(i => data.SiteFactions[i] == cold.Faction ? 0 : 1).ThenBy(i => Vector3.DistanceSquared(data.Sites[i].Position, at)).DefaultIfEmpty(-1).First();
            if (home < 0) return false;
            typeof(Squad).GetProperty(nameof(Squad.Town))!.SetValue(squad, home);
        }
        string? theirs = record == PrisonerCases.WesternQueen ? "96294-Dialogue.mod"
            : camps.Select(o => o.Character == record ? o.Squad : o.Successor is { } s && s.Character == record ? s.Squad : null).FirstOrDefault(q => q is not null);
        if (theirs is not null && data.Db.Find(theirs) is not null) typeof(Squad).GetProperty(nameof(Squad.TemplateId))!.SetValue(squad, theirs);
        return EscortStandIns.GiveRoad(world, cold, captive);
    }

    static Vector3? Beside(World world)
    {
        var table = world.Characters;
        foreach (var id in world.Player.Selection)
            if (table.TryResolveNext(id, out int slot) && table.Next[slot].Alive)
                return table.Next[slot].Position + new Vector3(60, 0, 0);
        for (int i = 0; i < table.HighWater; i++)
            if (table.Next[i] is { Alive: true, Dormant: false } c && table.Cold(i) is { IsPlayer: true })
                return c.Position + new Vector3(60, 0, 0);
        return null;
    }

    static void Report(string message)
    {
        Volatile.Write(ref shown, message);
        LwMod.Log(message);
    }
}
