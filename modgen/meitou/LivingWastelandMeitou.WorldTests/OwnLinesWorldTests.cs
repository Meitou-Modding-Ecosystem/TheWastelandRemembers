using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;
using Xunit;
using Xunit.Abstractions;

// Talk To in the built mod, through Meitou's own picker: the people we made, and people in a cage, say what was written for them.
[Collection("settings")]
public sealed class OwnLinesWorldTests(ITestOutputHelper output)
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const string Suffix = "-LivingWasteland.mod";

    // SWEEP.md F20: the mercenary packages they speak from hire and trade, so the build took their hiring talk off with the small talk.
    [SkippableFact]
    public void Every_recruit_of_ours_offers_to_join()
    {
        using var f = Fixture.Load();
        if (f is null) throw new SkipException("can't run here: f is null");
        var offers = f.Roots(n => n.StartsWith("rc_", StringComparison.Ordinal) && n.EndsWith("_recruit", StringComparison.Ordinal));
        Assert.Equal(12, offers.Length);
        var wrong = new List<string>();
        foreach (var offer in offers)
        {
            string who = offer.GetReferences("is character").Single().TargetStringId;
            var (won, _) = f.TalkTo(who, "Mercenary Guild", caged: false);
            if (won?.StringId != offer.StringId) wrong.Add($"{offer.Name}: {f.Db.Find(who)!.Name} says {won?.Record.Name ?? "nothing"}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // The price was taken on "Here. That should do it." and they joined on the line after: with a full squad the game refuses the join, and the
    // cats were gone (a review of this build). As the game's own hires do it, they join first and are paid on the same line.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hiring_a_recruit_is_paid_only_when_they_join(bool full)
    {
        using var f = Fixture.Load();
        if (f is null) throw new SkipException("can't run here: f is null");
        f.SquadOf(full ? f.Data.Bodies.Constants.MaxFactionSize : 3);
        var wrong = new List<string>();
        foreach (var offer in f.Roots(n => n.StartsWith("rc_", StringComparison.Ordinal) && n.EndsWith("_recruit", StringComparison.Ordinal)))
        {
            string who = offer.GetReferences("is character").Single().TargetStringId;
            var (joined, paid) = f.Hire(who, offer.StringId);
            if (joined == full || paid > 0 == full || paid is < 0 or > 2000) wrong.Add($"{offer.Name}: joined {joined}, paid {paid}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // SWEEP.md F21: every Talk To line was given "I am not caged", the prisoners' own included.
    [SkippableFact]
    public void A_captured_ruler_talks_about_it_in_the_cage()
    {
        using var f = Fixture.Load();
        if (f is null) throw new SkipException("can't run here: f is null");
        var lines = f.Roots(n => n.EndsWith("_talk_captive", StringComparison.Ordinal));
        Assert.True(lines.Length >= 17);
        var wrong = new List<string>();
        foreach (var root in lines)
        {
            string who = root.GetReferences("is character").Single().TargetStringId;
            foreach (bool caged in new[] { true, false })
            {
                f.World.Uniques.Captured(who, true);
                f.World.RunTicks(40);   // the world states follow on the population's next look
                var (won, all) = f.TalkTo(who, null, caged);
                if (!all.Any(n => n.StringId == root.StringId)) wrong.Add($"{root.Name} belongs to nobody");
                else if (won?.StringId == root.StringId != caged) wrong.Add($"{root.Name}, caged {caged}: says {won?.Record.Name ?? "nothing"}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [SkippableTheory]
    [InlineData("pc_band_talk", "Dust Bandits", "Greenlander")]
    [InlineData("pc_uc_talk", "United Cities", "Greenlander")]
    [InlineData("pc_shek_talk", "Shek Kingdom", "Shek")]
    [InlineData("pc_hive_talk", "Western Hive", "Hive Worker Drone")]
    public void A_prisoner_answers_with_a_prisoners_line(string line, string faction, string race)
    {
        using var f = Fixture.Load();
        if (f is null) throw new SkipException("can't run here: f is null");
        var speaker = f.Db.OfType(FcsRecordType.Character).First(c => !c.StringId.EndsWith(Suffix, StringComparison.Ordinal) && f.Carries(c.StringId, line));
        var (caged, _) = f.TalkTo(speaker.StringId, faction, caged: true, race);
        var (free, _) = f.TalkTo(speaker.StringId, faction, caged: false, race);
        output.WriteLine($"{speaker.Name}: caged {caged?.Record.Name ?? "nothing"}, free {free?.Record.Name ?? "nothing"}");
        Assert.StartsWith("pc_", caged?.Record.Name ?? "nothing");
        Assert.EndsWith("_talk", caged!.Record.Name);
        Assert.NotEqual(caged.StringId, free?.StringId);
    }

    // SWEEP.md F1 and F32: every job that ends with someone's death stops being offered once they're dead, whoever did it, and every one that
    // ends with an outlaw of ours names them, so "Find contract targets" can put them in the world and say where.
    [SkippableFact]
    public void Kill_jobs_know_when_their_target_is_dead_and_who_it_is()
    {
        var db = BuiltTalkWorldTests.LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        (string Npc, bool ByPlayer)? DeathOf(string state) => db.Find(state) is { } s && s.GetReferences("NPC is").ToArray() is [var one] && one.Values.Value0 == 0
            ? (one.TargetStringId, s.GetBool("player involvement")) : null;
        var wrong = new List<string>();
        int offers = 0;
        foreach (var root in db.OfType((FcsRecordType)18).Where(r => r.StringId.EndsWith(Suffix, StringComparison.Ordinal) && r.Name.EndsWith("offer", StringComparison.Ordinal)))
        {
            var no = root.GetReferences("world state").Where(r => r.Values.Value0 == 0).Select(r => DeathOf(r.TargetStringId)).OfType<(string Npc, bool ByPlayer)>().ToArray();
            foreach (var target in no.Where(s => s.ByPlayer))
            {
                offers++;
                if (!no.Contains((target.Npc, false))) wrong.Add($"{root.Name} is offered when {db.Find(target.Npc)?.Name} is dead");
            }
        }
        Assert.InRange(offers, 80, 1000);

        using var codes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        var camps = codes.RootElement.GetProperty("camps").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("character").GetString()!);
        int ends = 0;
        foreach (var job in codes.RootElement.GetProperty("jobDetails").EnumerateObject())
        {
            const string killed = " killed by player";
            if (!job.Value.TryGetProperty("reportState", out var state) || state.GetString() is not { } text || !text.EndsWith(killed, StringComparison.Ordinal) ||
                !camps.TryGetValue(text[..^killed.Length], out var outlaw)) continue;
            ends++;
            if (!job.Value.TryGetProperty("targetRecord", out var target) || target.GetString() != outlaw) wrong.Add($"{job.Name} has no target");
        }
        Assert.Equal(21, ends);
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    sealed class Fixture : IDisposable
    {
        public required GameDatabase Db;
        public required PopulationData Data;
        public required DialogueSystem Talk;
        public required World World;
        public required CharacterId Player;
        readonly Type conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        readonly MethodInfo pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;

        public static Fixture? Load()
        {
            var db = BuiltTalkWorldTests.LoadFixture(out string folder);
            if (db is null) return null;
            var data = PopulationData.Create(db, []);
            var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
            var handlers = (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType().GetProperty("Conditions", Instance)!.GetValue(pending)!;
            var population = new PopulationSystem(data);
            var talk = new DialogueSystem(data, population: population) { Extensions = new SimulationExtensions() };
            foreach (var (code, handler) in handlers) talk.Extensions.DialogueConditions.Add(code, handler);
            var world = W.World(population, talk);
            world.Player.Faction = data.PlayerFaction;
            world.Player.Money = 50_000;
            var player = W.Spawn(world, "Traveller", data.PlayerFaction, Vector3.Zero);
            world.RunTicks(2);
            return new Fixture { Db = db, Data = data, Talk = talk, World = world, Player = player };
        }

        public GameRecord[] Roots(Func<string, bool> named) => Db.OfType((FcsRecordType)18)
            .Where(r => r.StringId.EndsWith(Suffix, StringComparison.Ordinal) && named(r.Name)).ToArray();

        public bool Carries(string record, string line) => Data.Dialogue.SetFor(record, null, false, player: false, animal: false)
            .For(DialogueEvents.PlayerTalkToMe).Any(n => n.Record.Name == line);

        /// <summary>What a fresh character of this record would open with, and every Talk To root they carry.</summary>
        public (DialogueNode? Won, IReadOnlyList<DialogueNode> All) TalkTo(string record, string? faction, bool caged, string? raceName = null)
        {
            faction ??= Db.Find(record)!.GetReferences("faction").Select(r => Db.Find(r.TargetStringId)?.Name).FirstOrDefault() ?? "Drifters";
            int side = Data.Factions.Select((x, i) => (x, i)).First(p => p.x.Name == faction).i;
            var race = raceName is not null ? Db.OfType(FcsRecordType.Race).First(r => r.BaseName == raceName) : Db.Find(record)!.GetReferences("race").Select(r => Db.Find(r.TargetStringId)).FirstOrDefault(r => r is not null)
                ?? Db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander");
            var who = World.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.UnitX * 5 }, new CharacterCold
            {
                Name = Db.Find(record)!.Name, Race = RaceData.From(race, Db), Faction = side, RecordId = record,
                Medical = new Meitou.Simulation.Bodies.MedicalState([]),
            }, World.Tick);
            var cold = World.Characters.Cold(who.Slot)!;
            if (caged) typeof(CharacterCold).GetProperty("InSomething", Instance)!.SetValue(cold, Meitou.Simulation.Locks.HeldState.Imprisoned);
            var roots = Data.Dialogue.SetFor(record, null, false, player: false, animal: false).For(DialogueEvents.PlayerTalkToMe);
            var state = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(state, who);
            conversation.GetField("Player", Instance)!.SetValue(state, Player);
            conversation.GetField("Event", Instance)!.SetValue(state, DialogueEvents.PlayerTalkToMe);
            conversation.GetProperty("DryRun", Instance)?.SetValue(state, true);
            object?[] args = [World, state, roots, 0, null];
            if (pick.GetParameters().Length == 6) args = [.. args, true];
            var picked = pick.Invoke(Talk, args);
            return ((DialogueNode?)picked?.GetType().GetProperty("Root", Instance)?.GetValue(picked), roots);
        }

        /// <summary>The player's squad, this many in all, the traveller among them.</summary>
        public void SquadOf(int count)
        {
            var squad = new Squad { Id = World.Squads.NextId(), TemplateId = "player", Faction = Data.PlayerFaction, Name = "Nameless" };
            for (int i = 0; i < count; i++)
            {
                var id = i == 0 ? Player : W.Spawn(World, $"Hand {i}", Data.PlayerFaction, Vector3.UnitZ * i);
                var cold = World.Characters.Cold(id.Slot)!;
                cold.IsPlayer = true;
                cold.SquadId = squad.Id;
                squad.Members.Add(id);
            }
            squad.Leader = Player;
            World.Squads.Add(squad);
        }

        /// <summary>Pays the recruit through their own talk: the effects of the traveller's paying line, then of the recruit's answer.</summary>
        public (bool Joined, long Paid) Hire(string record, string root)
        {
            TalkTo(record, "Mercenary Guild", caged: false);
            var npc = World.Characters.IdOf(World.Characters.HighWater - 1);
            Assert.Equal(record, World.Characters.Cold(npc.Slot)!.RecordId);
            DialogueNode? yes = null, answer = null;
            void Find(DialogueNode n)
            {
                foreach (var next in n.Children)
                {
                    if (yes is null && next.Effects.Any(e => e.Action == DialogueActions.JoinSquadWithEdit)) (yes, answer) = (n, next);
                    Find(next);
                }
            }
            Find(Data.Dialogue.Node(root)!);
            var state = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(state, npc);
            conversation.GetField("Player", Instance)!.SetValue(state, Player);
            conversation.GetField("Event", Instance)!.SetValue(state, DialogueEvents.PlayerTalkToMe);
            long before = World.Player.Money;
            var run = typeof(DialogueSystem).GetMethod("RunEffects", Instance)!;
            foreach (var line in new[] { yes!, answer! }) run.Invoke(Talk, [World, state, line, npc]);
            return (World.Characters.Cold(npc.Slot)!.IsPlayer, before - World.Player.Money);
        }

        public void Dispose() => World.Dispose();
    }
}
