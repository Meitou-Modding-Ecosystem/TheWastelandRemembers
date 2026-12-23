using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Roadmap 2.111 to 2.113: the squad's own bar, landmarks in History and the Atlas, and visitors who notice a building's style.</summary>
[Collection("settings")]
public sealed class OwnBarWorldTests : IDisposable
{
    const string BarSite = "own-bar", ModId = "LivingWastelandMeitou";
    const int Hivers = 2, Hiveless = 3;
    static readonly Vector3 At = new(10000, 150, 10000);
    readonly (bool Bar, bool Styles, int Talk, bool Outposts) old =
        (LwMod.Settings.OwnBar, LwMod.Settings.BuildingStyleRemarks, LwMod.Settings.Talk, LwMod.Settings.RememberOutposts);
    readonly OwnBarTable? oldTable = OwnBar.Table;

    public OwnBarWorldTests()
    {
        (LwMod.Settings.OwnBar, LwMod.Settings.BuildingStyleRemarks, LwMod.Settings.RememberOutposts) = (true, true, true);
        if (LwMod.Settings.Talk == 0) LwMod.Settings.Talk = 100;
        OwnBar.Table = new(["bar"], [new("bar", ["bar"], "The squad opened a bar at {outpost}.", "Bar opened"), new("mound", ["mound"], "The squad raised a mound at {outpost}.", "Mound raised")],
            [new("own", "Our own bar, {name}.", "Give it time, {name}."), new("fallen", "To {fallen}.")],
            new() { ["hive"] = ["mound"] }, [new("hive", ["Looks like home."], ["Western Hive"]), new("hive", ["Smells like home."], Races: ["Hive"])]);
    }

    public void Dispose()
    {
        (LwMod.Settings.OwnBar, LwMod.Settings.BuildingStyleRemarks, LwMod.Settings.Talk, LwMod.Settings.RememberOutposts) = old;
        OwnBar.Table = oldTable;
        (SquadMembershipWorldTests.fixtureSight, SquadMembershipWorldTests.fixtureBuilding) = (null, null);
    }

    static PopulationData Data()
    {
        FcsRecord house(string id, string name)
        {
            var r = W.Rec(id, FcsRecordType.Building, name);
            r.References["interior"] = [new FcsReference("interior-mesh", 0, 0, 0)];
            return r;
        }
        var sit = W.Rec("sit", FcsRecordType.BuildingFunctionality, "chair");
        sit.Ints["function"] = TownBuildings.ChairFunction;
        var stool = W.Rec("stool", FcsRecordType.Building, "Stool");
        stool.References["functionality"] = [new("sit", 0, 0, 0)];
        var bench = W.Rec("bench", FcsRecordType.Building, "Weapon Smith");
        return W.Data([house("shack", "Small Shack"), house("bar", "Swamp Bar"), house("mound", "Hive Queen's Mound"), sit, stool, bench,
            W.Rec("hive", FcsRecordType.Faction, "Western Hive"), W.Rec("nomads", FcsRecordType.Faction, "Nomads")]);
    }

    static BuildSite Build(SimWorld world, PlayerTown town, string id, string record, string? parent = null, float off = 0, int owner = W.Player, bool complete = true)
    {
        var site = new BuildSite { Id = id, Record = record, Owner = owner, Position = town.Position + new Vector3(off, 0, 0), Materials = [],
            Parent = parent, Town = town.Number, Complete = complete };
        world.Buildings.Add(site);
        return site;
    }

    static List<string> Said(SimWorld world, List<string> all)
    {
        if (typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world) is IDictionary up)
            foreach (var bark in up.Values) if (((ValueTuple<string, long>)bark).Item1 is var text && !all.Contains(text)) all.Add(text);
        return all;
    }

    static List<string> Listen(SimWorld world, int ticks)
    {
        var all = new List<string>();
        for (int i = 0; i < ticks; i += 10) { world.RunTicks(10); Said(world, all); }
        return all;
    }

    static (SimWorld World, PlayerTown Town, BuildSite Bar, OwnBar System, PopulationData Data) Bar(params ITickSystem[] extra)
    {
        var data = Data();
        var system = new OwnBar(data);
        var world = W.World([new LwDeedsSystem([], data), .. extra, system]);
        world.Buildings.AddTown(At, W.Player, "Rivergate");
        var town = world.Buildings.Towns.First();
        town.Public = true;
        var bar = Build(world, town, BarSite, "bar");
        bar.Public = true;
        SquadMembershipWorldTests.fixtureSight = world.Sight;
        SquadMembershipWorldTests.fixtureBuilding = slot => world.Characters.Cold(slot)?.IsPlayer == true ? BarSite : null;
        return (world, town, bar, system, data);
    }

    /// <summary>Keeps someone at the smithy, as Meitou's production does.</summary>
    sealed class KeepAtWork : ITickSystem
    {
        public CharacterId Who = CharacterId.None;
        public string Site = "smithy";
        public void SlowWorld(SimWorld world)
        {
            if (Who.IsNone) return;
            world.Characters.Next[Who.Slot].Task = (byte)CharacterTask.Operate;
            world.Characters.Cold(Who.Slot)!.OperateSite = Site;
        }
    }

    [SkippableFact]
    public void A_squadmate_on_a_stool_is_at_ease()
    {
        var sitting = new KeepAtWork { Site = "stool-1" };
        var (world, town, _, _, _) = Bar(sitting);
        Build(world, town, "stool-1", "stool", BarSite, 5);
        W.Spawn(world, "Leaf", W.Player, At);
        sitting.Who = W.Spawn(world, "Sage", W.Player, At);
        Assert.NotEmpty(Listen(world, 400));
    }

    [SkippableFact]
    public void Two_squadmates_in_their_own_bar_talk_and_the_other_answers_by_name()
    {
        var (world, _, _, _, _) = Bar();
        W.Spawn(world, "Leaf", W.Player, At);
        W.Spawn(world, "Sage", W.Player, At);
        var said = Listen(world, 400);
        Assert.Contains(said, l => l is "Our own bar, Leaf." or "Our own bar, Sage.");
        string speaker = said.Contains("Our own bar, Leaf.") ? "Sage" : "Leaf";
        Assert.Contains($"Give it time, {speaker}.", said);
        Assert.Equal(2, said.Count);       // and then the bar is quiet for a while
    }

    [SkippableTheory]
    [InlineData("alone")]
    [InlineData("setting off")]
    [InlineData("talk off")]
    [InlineData("another building")]
    [InlineData("not finished")]
    [InlineData("someone else's bar")]
    [InlineData("a fight inside")]
    [InlineData("at work")]
    [InlineData("a death today")]
    [InlineData("no Building Variety")]
    public void The_bar_stays_quiet_when_it_should(string why)
    {
        var atWork = new KeepAtWork();
        var (world, town, bar, _, _) = Bar(atWork);
        W.Spawn(world, "Leaf", W.Player, At);
        var sage = why == "alone" ? CharacterId.None : W.Spawn(world, "Sage", W.Player, At);
        world.RunTicks(1);
        switch (why)
        {
            case "setting off": LwMod.Settings.OwnBar = false; break;
            case "talk off": LwMod.Settings.Talk = 0; break;
            case "another building": SquadMembershipWorldTests.fixtureBuilding = _ => "elsewhere"; break;
            case "not finished": bar.Complete = false; break;
            case "someone else's bar": bar.Owner = W.Bandits; break;
            case "a fight inside": W.Spawn(world, "Ash", W.Player, At); world.Characters.Cold(sage.Slot)!.InCombat = true; break;
            case "at work":
                Build(world, town, "smithy", "bench", BarSite);
                atWork.Who = sage;
                break;
            case "a death today": LwDeeds.For(world)!.Record.Died("Bo", world.GameHours, "Rivergate", null, null, null); break;
            case "no Building Variety": OwnBar.Table = OwnBar.Table! with { Bars = ["something else"] }; break;
        }
        var said = new List<string>();
        for (int i = 0; i < 40; i++)
        {
            world.RunTicks(10);
            Said(world, said);
            if (why == "a fight inside") world.Characters.Cold(sage.Slot)!.InCombat = true;
        }
        Assert.Empty(said);
    }

    static (Squad Party, List<CharacterId> Members) Traders(SimWorld world, PlayerTown town, int faction, int count, Vector3 at, string? race = null)
    {
        var board = new Blackboard([]);
        typeof(Blackboard).GetProperty(nameof(Blackboard.Current))!.SetValue(board,
            new AiPackage { Id = "trade", Name = "Trade", Signal = 16, Roles = [[], [], [], [], []] });
        board.InTown = board.Destination = CampaignTown.OfPlayer(town.Number);
        (board.TraderState, board.TraderWait, board.InTownSince) = (1, 6, world.GameHours);     // a stay of six hours, as Meitou gives them
        var party = new Squad { Id = world.Squads.NextId(), TemplateId = "traders", Faction = faction, Ai = board };
        world.Squads.Add(party);
        var members = new List<CharacterId>();
        for (int i = 0; i < count; i++)
        {
            var id = W.Spawn(world, $"Trader {i}", faction, at, squad: party.Id);
            world.Characters.Cold(id.Slot)!.Ai = new AiMind { Squad = party, MemberIndex = i };
            if (!party.Members.Contains(id)) party.Members.Add(id);
            members.Add(id);
        }
        party.Leader = members[0];
        return (party, members);
    }

    static bool Drinking(SimWorld world, CharacterId id) => world.Characters.Cold(id.Slot)?.Running is { } run && run.Row == OwnBar.Row &&
        world.Characters.Next[id.Slot].Task == (byte)CharacterTask.Operate;

    /// <summary>A bar with two stools, and parties arriving one after another until one goes in (a third of them stay out).</summary>
    static (SimWorld World, PlayerTown Town, BuildSite Bar, Squad Party, List<CharacterId> Members) Visited(int count = 6)
    {
        if (!OwnBar.SeatsAvailable) throw new SkipException("can't run here: !OwnBar.SeatsAvailable");
        var data = Data();
        var system = new OwnBar(data);
        var world = W.World(new LwDeedsSystem([], data), new AiSystem(data), new ProductionSystem(data), system);
        var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
        town.Public = true;
        var bar = Build(world, town, BarSite, "bar");
        Build(world, town, "stool-1", "stool", BarSite, 5);
        Build(world, town, "stool-2", "stool", BarSite, 10);
        SquadMembershipWorldTests.fixtureSight = world.Sight;
        SquadMembershipWorldTests.fixtureBuilding = _ => null;
        for (int tries = 0; tries < 12; tries++)
        {
            var (party, members) = Traders(world, town, W.Bandits, count, At + new Vector3(60, 0, 0));
            world.RunTicks(180);
            if (members.Any(m => Drinking(world, m))) return (world, town, bar, party, members);
            foreach (var m in members) world.Characters.Next[m.Slot].Alive = false;
        }
        throw new Xunit.Sdk.XunitException("no party ever went in");
    }

    [SkippableFact]
    public void Two_of_a_visiting_party_take_a_seat_but_never_the_trader_and_they_leave_after_an_hour()
    {
        var (world, _, _, _, members) = Visited();
        Assert.Equal(2, members.Count(m => Drinking(world, m)));
        Assert.False(Drinking(world, members[0]));
        Assert.Equal(2, members.Where(m => Drinking(world, m)).Select(m => world.Characters.Cold(m.Slot)!.OperateSite).Distinct().Count());
        double came = world.GameHours;
        while (world.GameHours < came + 0.8) world.RunTicks(60);
        Assert.Equal(2, members.Count(m => Drinking(world, m)));
        while (world.GameHours < came + 1.2) world.RunTicks(60);
        Assert.DoesNotContain(members, m => Drinking(world, m));
    }

    [SkippableFact]
    public void Traders_who_find_every_stool_taken_look_in_again()
    {
        var (world, town, _, _, first) = Visited();
        var later = Enumerable.Range(0, 4).SelectMany(_ => Traders(world, town, W.Bandits, 6, At + new Vector3(60, 0, 0)).Members).ToList();
        double came = world.GameHours;
        world.RunTicks(180);
        Assert.DoesNotContain(later, m => Drinking(world, m));
        while (world.GameHours < came + 1.3) world.RunTicks(60);
        Assert.DoesNotContain(first, m => Drinking(world, m));
        Assert.Contains(later, m => Drinking(world, m));
    }

    [SkippableTheory]
    [InlineData("setting off")]
    [InlineData("the visit is over")]
    [InlineData("the bar closes")]
    [InlineData("the party is attacked")]
    public void Visitors_get_up_when(string why)
    {
        var (world, _, bar, party, members) = Visited();
        switch (why)
        {
            case "setting off": LwMod.Settings.OwnBar = false; break;
            case "the visit is over": party.Ai!.Destination = CampaignTown.None; party.Ai.TraderState = 2; party.Ai.TraderWait = 0; break;
            case "the bar closes": bar.Public = false; break;
            case "the party is attacked": world.Characters.Cold(members[0].Slot)!.InCombat = true; break;
        }
        world.RunTicks(100);
        Assert.DoesNotContain(members, m => Drinking(world, m));
    }

    [SkippableFact]
    public void Traders_stopping_on_their_way_to_another_town_are_visitors_too()
    {
        var (world, town, _, party, members) = Visited();
        var other = world.Buildings.AddTown(At * 3, W.Bandits, "Elsewhere");
        party.Ai!.Destination = CampaignTown.OfPlayer(other.Number);
        world.RunTicks(200);
        Assert.Contains(members, m => Drinking(world, m));
        Assert.True(OutpostMemories.TraderIsVisiting(world, world.Characters.Cold(members[0].Slot)!, town));
    }

    [Fact]
    public void A_seated_visitors_goal_has_words_and_other_goals_keep_theirs()
    {
        MethodInfo text = typeof(TaskBehaviours).GetMethod("Text", [typeof(TaskType)])!;
        string idle = (string)text.Invoke(null, [TaskType.OperateMachinery])!;
        OwnBar.NameTheGoal();
        Assert.Equal("Having a drink", text.Invoke(null, [OwnBar.Row]));
        Assert.Equal(idle, text.Invoke(null, [TaskType.OperateMachinery]));
    }

    [SkippableFact]
    public void A_visitor_something_else_took_from_the_seat_is_left_alone()
    {
        var (world, _, _, _, members) = Visited();
        var drinker = members.First(m => Drinking(world, m));
        var cold = world.Characters.Cold(drinker.Slot)!;
        const TaskType Another = (TaskType)19999;       // another mod's row, on the same stool
        TaskStart.Start(world, drinker.Slot, new TaskRequest(CharacterTask.Operate, Another, TaskSource.Goal) { Site = cold.OperateSite });
        Assert.Equal(Another, cold.Running?.Row);
        LwMod.Settings.OwnBar = false;
        world.RunTicks(100);
        Assert.Equal(Another, cold.Running?.Row);
        Assert.Equal((byte)CharacterTask.Operate, world.Characters.Next[drinker.Slot].Task);
    }

    [SkippableFact]
    public void A_closed_town_or_a_bar_without_stools_gets_no_visitors()
    {
        if (!OwnBar.SeatsAvailable) throw new SkipException("can't run here: !OwnBar.SeatsAvailable");
        foreach (bool stools in new[] { true, false })
        {
            var data = Data();
            using var world = W.World(new LwDeedsSystem([], data), new ProductionSystem(data), new OwnBar(data));
            var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
            town.Public = !stools;
            Build(world, town, BarSite, "bar");
            if (stools) Build(world, town, "stool-1", "stool", BarSite, 5);
            SquadMembershipWorldTests.fixtureSight = world.Sight;
            SquadMembershipWorldTests.fixtureBuilding = _ => null;
            var all = Enumerable.Range(0, 8).SelectMany(_ => Traders(world, town, W.Bandits, 6, At + new Vector3(60, 0, 0)).Members).ToList();
            world.RunTicks(300);
            Assert.DoesNotContain(all, m => Drinking(world, m));
        }
    }

    [SkippableFact]
    public void The_first_bar_and_mound_at_an_outpost_are_in_History_and_the_Atlas_once_and_after_a_reload()
    {
        if (!OutpostMemories.Available) throw new SkipException("can't run here: !OutpostMemories.Available");
        var data = Data();
        var outposts = new OutpostMemories(data, null, ModId);
        using var world = W.World(new LwDeedsSystem([], data), outposts);
        world.RunTicks(110);          // the game was already being watched before this outpost
        var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
        Build(world, town, "shack-1", "shack");
        world.RunTicks(200);
        List<string> notes() => LwDeeds.For(world)!.Record.History.Select(h => h.Text).ToList();
        Assert.Contains("The squad founded Rivergate.", notes());
        Assert.DoesNotContain(notes(), n => n.Contains("bar"));
        Build(world, town, BarSite, "bar", complete: false);
        world.RunTicks(200);
        Assert.DoesNotContain(notes(), n => n.Contains("bar"));
        world.Buildings.Find(BarSite)!.Complete = true;
        world.RunTicks(200);
        Build(world, town, "bar-2", "bar", off: 50);
        world.RunTicks(200);
        Build(world, town, "mound-1", "mound", off: 100);
        world.RunTicks(200);
        Assert.Single(notes(), "The squad opened a bar at Rivergate.");
        Assert.Single(notes(), "The squad raised a mound at Rivergate.");
        var page = outposts.AtlasRows(LwDeeds.For(world)!.Record).Single().Page;
        Assert.Contains(page, l => l.StartsWith("Bar opened, day "));
        Assert.Contains(page, l => l.StartsWith("Mound raised, day "));
    }

    [SkippableFact]
    public void What_already_stood_at_an_older_outpost_is_on_its_page_without_a_day_or_a_line()
    {
        if (!OutpostMemories.Available) throw new SkipException("can't run here: !OutpostMemories.Available");
        var (data, table) = (Data(), OwnBar.Table!);
        var outposts = new OutpostMemories(data, null, ModId);
        using var world = W.World(new LwDeedsSystem([], data), outposts);
        world.RunTicks(110);
        var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
        OwnBar.Table = null;          // the build before this one
        Build(world, town, BarSite, "bar");
        world.RunTicks(300);
        OwnBar.Table = table;         // the update
        world.RunTicks(200);
        Build(world, town, "mound-1", "mound", off: 100);
        world.RunTicks(200);
        var record = LwDeeds.For(world)!.Record;
        Assert.DoesNotContain(record.History, h => h.Text.Contains("bar"));
        Assert.Contains(record.History, h => h.Text == "The squad raised a mound at Rivergate.");
        Assert.Contains("Bar opened.", outposts.AtlasRows(record).Single().Page);
    }

    static (SimWorld World, PlayerTown Town, PopulationData Data) Mound(float leaf = 100)
    {
        var data = Data();
        var world = W.World(new LwDeedsSystem([], data), new BuildingStyles(data, null));
        var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
        Build(world, town, "mound-1", "mound");
        W.Spawn(world, "Leaf", W.Player, At + new Vector3(leaf, 0, 0));
        return (world, town, data);
    }

    [SkippableFact]
    public void Hive_traders_notice_a_mound_at_most_once_a_day_and_some_parties_say_nothing()
    {
        var (world, town, data) = Mound();
        int hive = data.FactionIndex("hive");
        int spoke = 0, parties = 0;
        for (; parties < 12 && spoke == 0; parties++)
        {
            Traders(world, town, hive, 3, At + new Vector3(50, 0, 0));
            if (Listen(world, 240).Contains("Looks like home.")) spoke++;
        }
        Assert.Equal(1, spoke);
        for (int i = 0; i < 8; i++) Traders(world, town, hive, 3, At + new Vector3(50, 0, 0));
        Assert.DoesNotContain("Looks like home.", Listen(world, 3000).Skip(1));
        Assert.True(world.GameHours - LwDeeds.For(world)!.Record.CrewStat(BuildingStyles.LastRemark(town.Number)) > 0);
    }

    [SkippableTheory]
    [InlineData("setting off")]
    [InlineData("talk off")]
    [InlineData("someone with no style of their own")]
    [InlineData("not visiting")]
    [InlineData("far from the mound")]
    [InlineData("nobody to hear")]
    [InlineData("silent in the base game")]
    [InlineData("at war")]
    public void Nobody_remarks_when(string why)
    {
        var (world, town, data) = Mound(why == "nobody to hear" ? 700 : why == "far from the mound" ? 1500 : 100);
        int hive = data.FactionIndex("hive");
        var silent = WorldKinds.SilentInTheBaseGame;
        try
        {
            if (why == "setting off") LwMod.Settings.BuildingStyleRemarks = false;
            if (why == "talk off") LwMod.Settings.Talk = 0;
            if (why == "at war") data.Relations.Add(hive, W.Player, -100);
            if (why == "silent in the base game") WorldKinds.SilentInTheBaseGame = new HashSet<string> { "r-Trader 0", "r-Trader 1", "r-Trader 2" };
            for (int i = 0; i < 12; i++)
            {
                var (party, _) = Traders(world, town, why.StartsWith("someone") ? data.FactionIndex("nomads") : hive, 3,
                    At + new Vector3(why == "far from the mound" ? 1600 : 50, 0, 0));
                if (why == "not visiting") party.Ai!.TraderState = 0;
            }
            Assert.Empty(Listen(world, 2000));
        }
        finally { WorldKinds.SilentInTheBaseGame = silent; }
    }
}
