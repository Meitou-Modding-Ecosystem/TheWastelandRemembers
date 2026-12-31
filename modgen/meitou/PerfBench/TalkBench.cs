using System.Collections;
using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

/// <summary>
/// What "would this person talk to the squad?" costs (World.CanTalk), with the game's own records and with TWR's added. After 0.43.3 Meitou asks
/// it for every awake NPC within 2,000 units of the view every 20 to 39 ticks (TalkCache), so the last line is the cost of a crowd per tick.
/// Needs the game's data files: TWR_GAME_DATA.
/// </summary>
static class TalkBench
{
    const float MeanRefreshTicks = 29.5f;

    public static int Run(IDictionary conditions, IEnumerable<SystemFactory> factories, string mod)
    {
        if (Environment.GetEnvironmentVariable("TWR_GAME_DATA") is not { Length: > 0 } masters)
        {
            Console.Error.WriteLine("Set TWR_GAME_DATA to the folder with gamedata.base and the three game mods.");
            return 2;
        }
        Console.WriteLine($"Meitou {typeof(World).Assembly.GetName().Version}. Every squad member of the game's own squads who can be spoken to.");
        var plain = Crowd(masters, null, null, [], null);
        Crowd(masters, mod, conditions, factories.ToArray(), plain);
        return 0;
    }

    static HashSet<string> Crowd(string masters, string? mod, IDictionary? conditions, SystemFactory[] factories, HashSet<string>? same)
    {
        var order = new LoadOrder();
        foreach (string name in new[] { "gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod" })
            order.Entries.Add(new LoadOrderEntry(name, Path.Combine(masters, name)));
        if (mod is not null) order.Entries.Add(new LoadOrderEntry("LivingWasteland.mod", mod));
        var db = GameDatabase.Load(order);
        var data = PopulationData.Create(db, []);
        var extensions = new SimulationExtensions();
        extensions.Systems.AddRange(factories);
        var spent = new Dictionary<int, (long Ticks, int Calls)>();
        bool timing = false;
        foreach (DictionaryEntry e in conditions ?? new Hashtable())
        {
            var (code, ask) = ((int)e.Key, (DialogueConditionHandler)e.Value!);
            extensions.DialogueConditions[code] = check =>
            {
                if (!timing) return ask(check);
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                bool holds = ask(check);
                var (ticks, calls) = spent.GetValueOrDefault(code);
                spent[code] = (ticks + System.Diagnostics.Stopwatch.GetTimestamp() - start, calls + 1);
                return holds;
            };
        }
        var walk = new OpenGroundWalkability((_, _) => 150);
        var systems = StandardSystems.Build(data, walk, new StandardSystemOptions
            { Parts = StandardParts.Population | StandardParts.Dialogue, Extensions = extensions });
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 1 }, walk, systems.Systems);
        world.Player.Faction = data.PlayerFaction;
        var lead = Spawn(world, "Lead", null, data.PlayerFaction, true, null);
        var people = new List<(CharacterId Id, string Key)>();
        // most town squads name no faction: they take the one that lists them ("squads", "squad default") or the first town's; here, that list
        var listed = new Dictionary<string, string>();
        foreach (var f in db.OfType(FcsRecordType.Faction))
            foreach (string list in new[] { "squads", "squad default" })
                foreach (var r in f.GetReferences(list)) listed.TryAdd(r.TargetStringId, f.StringId);
        foreach (var town in db.OfType(FcsRecordType.Town))
            if (town.GetReferences("faction") is [var ruler, ..])
                foreach (string list in new[] { "residents", "bar squads", "roaming squads", "default resident" })
                    foreach (var r in town.GetReferences(list)) listed.TryAdd(r.TargetStringId, ruler.TargetStringId);
        foreach (var template in db.OfType(FcsRecordType.SquadTemplate))
        {
            if (template.StringId.EndsWith("-LivingWasteland.mod", StringComparison.Ordinal)) continue;
            string? owner = template.GetReferences("faction") is [var named, ..] ? named.TargetStringId : listed.GetValueOrDefault(template.StringId);
            int faction = owner is null ? -1 : data.FactionIndex(owner);
            if (faction < 0) continue;
            foreach (string role in new[] { "leader", "squad" })
            {
                if (template.GetReferences(role) is not [var first, ..]) continue;
                string key = $"{template.StringId}|{role}|{first.TargetStringId}";
                if (same is not null && !same.Contains(key)) continue;
                var squad = new Squad { Id = world.Squads.NextId(), TemplateId = template.StringId, Faction = faction };
                var id = Spawn(world, key, first.TargetStringId, faction, false, squad);
                if (role == "leader") squad.Leader = id;
                people.Add((id, key));
            }
        }
        world.TellReady(false);
        world.RunTicks(2);
        // the menu's plain test (no talker) keeps those with something to be asked at all, as MayTalk does in the cache
        var talkers = people.Where(p => world.CanTalk(p.Id)).ToArray();
        if (same is null) return talkers.Select(p => p.Key).ToHashSet().Also(_ => Report("the game alone", world, talkers, lead));
        Report("with TWR", world, talkers, lead);
        timing = true;
        foreach (var p in talkers) world.CanTalk(p.Id, lead);
        double us = 1e6 / System.Diagnostics.Stopwatch.Frequency;
        Console.WriteLine("  our conditions by code (time over one pass of everyone, calls, each):");
        foreach (var (code, (ticks, calls)) in spent.OrderByDescending(x => x.Value.Ticks).Take(12))
            Console.WriteLine(FormattableString.Invariant($"    {code}: {ticks * us:0} us, {calls}, {ticks * us / calls:0.00} us"));
        return same;
    }

    static T Also<T>(this T value, Action<T> act) { act(value); return value; }

    static void Report(string label, World world, (CharacterId Id, string Key)[] talkers, CharacterId lead)
    {
        int yes = talkers.Count(p => world.CanTalk(p.Id, lead));
        var each = new double[talkers.Length];
        for (int round = 0; round < 6; round++)
            for (int i = 0; i < talkers.Length; i++)
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int j = 0; j < 20; j++) world.CanTalk(talkers[i].Id, lead);
                each[i] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds / 20;
            }
        double mean = each.Average();
        var sorted = each.Order().ToArray();
        Console.WriteLine(FormattableString.Invariant(
            $"{label}: {talkers.Length} people asked, {yes} would talk; {mean:0.0} us each (median {sorted[sorted.Length / 2]:0.0}, p95 {sorted[sorted.Length * 95 / 100]:0.0}, worst {sorted[^1]:0.0})"));
        Console.WriteLine(FormattableString.Invariant($"  a crowd of 100: {100 * mean / MeanRefreshTicks:0.0} us/tick; if all 100 fall on one tick: {100 * mean / 1000:0.00} ms"));
        Console.WriteLine("  dearest: " + string.Join("; ", each.Select((t, i) => (t, i)).OrderByDescending(x => x.t).Take(4)
            .Select(x => FormattableString.Invariant($"{x.t:0} us {talkers[x.i].Key}"))));
    }

    static CharacterId Spawn(World world, string name, string? record, int faction, bool player, Squad? squad)
    {
        var id = world.Characters.Spawn(new CharacterHot { Alive = true, Position = new Vector3(world.Characters.HighWater % 60, 150, world.Characters.HighWater / 60) * 10 },
            new CharacterCold { Name = name, RecordId = record, IsPlayer = player, Faction = faction, SquadId = squad?.Id ?? -1, Medical = new MedicalState([]) }, world.Tick);
        if (squad is null) return id;
        squad.Members.Add(id);
        world.Squads.Add(squad);
        return id;
    }
}
