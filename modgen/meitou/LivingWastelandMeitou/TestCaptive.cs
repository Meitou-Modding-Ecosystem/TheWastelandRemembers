using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;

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

    /// <summary>Spawns queued captives and knocks each out once Meitou has made it. Called every tick (lw-state).</summary>
    internal static void Tick(World world)
    {
        if (!PlayTest.On) return;
        if (waiting is { } w)
        {
            if (world.Uniques.Find(w.Record) is { } unique && !unique.Handle.IsNone)
            {
                world.Commands.Enqueue(new DebugKnockOut([unique.Handle], (float)KnockOutSeconds) { Tick = world.Tick });
                string hostile = MakeHostile(world, unique.Handle);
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
        // the record's own faction: the four-argument DebugSpawn (Meitou 0.23+) with no faction named uses it; the floor's has none
        var spawnType = typeof(DebugSpawn);
        var ctor = spawnType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 4);
        if (ctor is null)
        {
            Report("test captive: this Meitou cannot spawn in a chosen faction (needs 0.23 or newer)");
            return;
        }
        var spawn = (DebugSpawn)ctor.Invoke([found.Record, new Vector2(at.X, at.Z), null, null]);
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
