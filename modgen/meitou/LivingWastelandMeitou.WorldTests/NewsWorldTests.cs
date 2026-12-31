using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// News from other mods (News.cs): what the squad hears goes into History once. Proving Grounds both notes the squad's own arena wins
// (WastelandApi.Note) and reports them as news (Report) with the same words; seen in play as two identical History lines.
[Collection("settings")]
public class NewsHeardOnceWorldTests
{
    static readonly Vector3 Scratch = new(10000, 150, 10000);

    static SimWorld Town()
    {
        var town = W.Rec("town-scratch", FcsRecordType.Town, "Scratch");
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-scratch", "town-scratch", Scratch, null)]);
        var world = W.World(new LwDeedsSystem([], data), new NewsSystem(data));
        W.Spawn(world, "Knife", W.Player, Scratch + new Vector3(100, 0, 0));
        world.RunTicks(61);
        return world;
    }

    static int Lines(SimWorld world, string text) => LwDeeds.For(world)!.Record.History.Count(h => h.Text == text);

    // Meitou #4579 (2026-12-30): "Word on the road: Gate guards at ... seized a smuggler's contraband shipment." ten times in four days,
    // one town after another. Fails on dn.
    [Fact]
    public void The_same_story_about_the_next_town_is_not_posted_again_within_a_week()
    {
        var before = LwMod.Settings.OtherModsNews;
        LwMod.Settings.OtherModsNews = true;
        try
        {
            var town = W.Rec("town-scratch", FcsRecordType.Town, "Scratch");
            var next = W.Rec("town-next", FcsRecordType.Town, "Next Town");
            var data = W.Data([town, next], [new TownPlacement("i-scratch", town.StringId, Scratch, null),
                new TownPlacement("i-next", next.StringId, Scratch + Vector3.UnitX * 3000, null)]);
            using var world = W.World(new LwDeedsSystem([], data), new NewsSystem(data));
            W.Spawn(world, "Knife", W.Player, Scratch + new Vector3(100, 0, 0));
            world.RunTicks(61);
            Assert.True(WastelandApi.Report("supply-smuggler-bust", "Scratch", "", "Gate guards at Scratch seized a shipment.", 60, "supplylines"));
            world.RunTicks(61);
            Assert.True(WastelandApi.Report("supply-smuggler-bust", "Next Town", "", "Gate guards at Next Town seized a shipment.", 60, "supplylines"));
            world.RunTicks(61);
            Assert.All(WastelandApi.News(0), n => Assert.True((bool)n["Heard"]));
            Assert.Equal(2, WastelandApi.News(0).Count);
            Assert.Single(world.TakeMessages(), t => t.Contains("seized a shipment", StringComparison.Ordinal));
        }
        finally { LwMod.Settings.OtherModsNews = before; }
    }

    [Fact]
    public void A_townsperson_can_report_a_nearby_live_camp_when_the_news_board_is_empty()
    {
        var town = W.Rec("town-scratch", FcsRecordType.Town, "Scratch");
        town.Ints["type"] = (int)TownType.Town;
        var farTown = W.Rec("town-far", FcsRecordType.Town, "Far Town");
        farTown.Ints["type"] = (int)TownType.Town;
        var far = Scratch + Vector3.UnitX * 60_000;
        var outlaw = W.Rec("outlaw-t", FcsRecordType.Character, "Bram of the Dunes");
        var data = W.Data([town, farTown, outlaw], [new TownPlacement("i-scratch", town.StringId, Scratch, null),
            new TownPlacement("i-far", farTown.StringId, far, null)]);
        var camps = new OutlawCampsSystem([new CampCode(0, outlaw.Name, outlaw.StringId, "camp-template", [])], null, data);
        var book = (CampBook)typeof(OutlawCampsSystem).GetField("book", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(camps)!;
        var news = new NewsSystem(data);
        using var world = W.World(camps, news);
        var local = W.Spawn(world, "Local", W.Bandits, Scratch);
        var distant = W.Spawn(world, "Distant", W.Bandits, far);
        var before = (LwMod.Settings.OutlawCamps, OutlawCampsSystem.NewsTowns, LwMod.Log);
        var lines = new List<string>();
        try
        {
            LwMod.Settings.OutlawCamps = true;
            OutlawCampsSystem.NewsTowns = ["Scratch", "Far Town"];
            LwMod.Log = lines.Add;
            book.Set(0, new CampEntry(Scratch.X + 1500, Scratch.Z, 0, OutlawNews.Raiding));
            world.RunTicks(2);

            news.AnswerAsk(world, local);
            Assert.Contains(lines, l => l.Contains($"Local said \"Word is, {outlaw.Name}", StringComparison.Ordinal));
            lines.Clear();
            news.AnswerAsk(world, distant);
            Assert.DoesNotContain(lines, l => l.Contains(outlaw.Name, StringComparison.Ordinal));

            lines.Clear();
            world.Uniques.Died(outlaw.StringId, byPlayer: false, faction: W.Bandits);
            news.AnswerAsk(world, local);
            Assert.DoesNotContain(lines, l => l.Contains(outlaw.Name, StringComparison.Ordinal));
        }
        finally { (LwMod.Settings.OutlawCamps, OutlawCampsSystem.NewsTowns, LwMod.Log) = before; }
    }

    // Meitou #3428 (2026-12-22): asked for news on days 69 and 71, with the moving camps off as they come, townsfolk said "Same as ever."
    // while two dozen outlaws were about. Fails on dh.
    [Fact]
    public void With_nothing_on_the_board_and_no_camps_people_speak_of_the_gangs_about()
    {
        var town = W.Rec("town", FcsRecordType.Town, "Scratch");
        town.Ints["type"] = (int)TownType.Town;
        var data = W.Data([town, W.Rec("outlaw-t", FcsRecordType.Character, "Bram")], [new TownPlacement("i-scratch", town.StringId, Scratch, null)]);
        var camps = new OutlawCampsSystem([new CampCode(0, "Bram", "outlaw-t", "camp-template", [])], null, data);
        var book = (CampBook)typeof(OutlawCampsSystem).GetField("book", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(camps)!;
        var news = new NewsSystem(data);
        using var world = W.World(camps, news);
        var (first, second) = (W.Spawn(world, "Local", W.Bandits, Scratch), W.Spawn(world, "Neighbour", W.Bandits, Scratch + Vector3.UnitX * 20));
        var before = (LwMod.Settings.OutlawCamps, LwMod.Log);
        var lines = new List<string>();
        try
        {
            LwMod.Settings.OutlawCamps = false;
            LwMod.Log = lines.Add;
            book.Set(0, new CampEntry(Scratch.X + 1500, Scratch.Z, 0, OutlawNews.Raiding));         // stands in for the zones of its ground
            world.RunTicks(2);
            while (camps.DoingOf(world, 0) != OutlawNews.LyingLow) world.GameHours += 6;
            news.AnswerAsk(world, first);
            Assert.Contains(lines, l => AskLines.Hiding.Any(t => l.Contains(string.Format(t, "Bram"), StringComparison.Ordinal)));      // lying low: only that
            lines.Clear();
            while (camps.DoingOf(world, 0) != OutlawNews.Raiding) world.GameHours += 6;
            news.AnswerAsk(world, first);
            Assert.Contains(lines, l => AskLines.Raiding.Any(t => l.Contains($"Local said \"{string.Format(t, "Bram")}\"", StringComparison.Ordinal)));
            lines.Clear();
            news.AnswerAsk(world, second);
            Assert.DoesNotContain(lines, l => l.Contains("Bram", StringComparison.Ordinal));     // nor by the next one along
            world.GameHours += 48;
            world.Uniques.Died("outlaw-t", byPlayer: false, faction: W.Bandits);
            news.AnswerAsk(world, first);
            Assert.DoesNotContain(lines, l => l.Contains("Bram", StringComparison.Ordinal));
        }
        finally { (LwMod.Settings.OutlawCamps, LwMod.Log) = before; }
    }

    [SkippableFact]
    public void Asking_about_another_mods_resident_can_return_the_news_about_them()
    {
        if (typeof(Meitou.Simulation.Factions.Squad).GetProperty("ModTags") is not { } tags) throw new SkipException("can't run here: typeof(Meitou.Simulation.Factions.Squad).GetProperty('ModTags') is not { } tags");
        using var world = Town();
        var residents = new Meitou.Simulation.Factions.Squad
            { Id = world.Squads.NextId(), TemplateId = "residents", Faction = W.Player };
        world.Squads.Add(residents);
        Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(residents))["fiefdom"] = "town";
        W.Spawn(world, "Resident", W.Player, Scratch, squad: residents.Id);
        var speaker = W.Spawn(world, "Local", W.Bandits, Scratch);
        world.RunTicks(2);
        var news = NewsSystem.For(world)!;
        const string report = "Resident opened the gate at dawn.";
        Assert.True(news.Report("gate-open", "Scratch", "Dust Bandits", report, 65, "test"));
        var log = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            news.AnswerAsk(world, speaker);
            var said = Assert.Single(lines, line => line.StartsWith("ask for news: Local said", StringComparison.Ordinal));
            Assert.Contains(AskLines.Openings(new(AskPeople.None, AskJob.Any)), lead => said.Contains(string.Format(lead, report), StringComparison.Ordinal));
        }
        finally { LwMod.Log = log; }
    }

    [Fact]
    public void A_speaker_picked_up_before_the_answer_stays_quiet()
    {
        using var world = Town();
        var speaker = W.Spawn(world, "Local", W.Bandits, Scratch);
        var carrier = W.Spawn(world, "Carrier", W.Player, Scratch);
        world.RunTicks(2);
        var news = NewsSystem.For(world)!;
        var oldLog = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(world.Characters.Cold(speaker.Slot), carrier);
            news.AnswerAsk(world, speaker);
            Assert.DoesNotContain(lines, line => line.StartsWith("ask for news: Local said", StringComparison.Ordinal));
        }
        finally { LwMod.Log = oldLog; }
    }

    [Fact]
    public void News_the_squads_record_already_has_is_not_noted_twice()
    {
        var world = Town();
        const string won = "Knife defeated Ressa Vane at Scratch.";
        Assert.True(WastelandApi.Note(won));                                                  // the arena notes the win itself
        Assert.True(WastelandApi.Report("arena-unique-beaten", "Scratch", "Bloodstamp", won, 65, "ProvingGroundsMeitou"));
        const string other = "Scratch's pit has a new champion.";
        Assert.True(WastelandApi.Report("arena-upset", "Scratch", "Bloodstamp", other, 30, "ProvingGroundsMeitou"));
        world.RunTicks(120);                                                                  // the squad is right there: it hears both
        Assert.Equal(1, Lines(world, won));
        Assert.Equal(1, Lines(world, other));                                                 // control: news it didn't have is noted
    }
    [Fact]
    public void Two_different_minigame_results_reach_town_talk_and_a_repeated_result_is_ignored()
    {
        using var world = Town();
        var speaker = W.Spawn(world, "Publican", W.Bandits, Scratch);
        world.RunTicks(2);
        const string source = "pza.catcrawlers";
        const string pot = "someone took the Cat Crawlers dealer for 2,000 cats";
        const string shift = "someone hit it big on the Overcharge machine, 2,000 cats";
        const string history = "Knife took a 2,000-cat pot off the Cat Crawlers dealer.";
        Assert.True(WastelandApi.Note(history));
        Assert.True(WastelandApi.Report("bar-game", "Scratch", "", pot, 45, source));
        Assert.True(WastelandApi.Report("bar-game", "Scratch", "", shift, 50, source));
        Assert.False(WastelandApi.Report("bar-game", "Scratch", "", pot, 45, source));
        Assert.Equal(1, Lines(world, history));

        var oldLog = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            var news = NewsSystem.For(world)!;
            news.AnswerAsk(world, speaker);
            news.AnswerAsk(world, speaker);
            Assert.Contains(lines, line => line.StartsWith("ask for news: Publican said") && line.Contains(pot, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(lines, line => line.StartsWith("ask for news: Publican said") && line.Contains(shift, StringComparison.OrdinalIgnoreCase));
        }
        finally { LwMod.Log = oldLog; }
    }

    [Fact]
    public void Asked_news_records_the_time_it_was_heard_and_the_place_in_the_report()
    {
        var world = Town();
        var speaker = W.Spawn(world, "Local", W.Bandits, Scratch);
        world.RunTicks(2);
        var news = NewsSystem.For(world)!;
        const string text = "The gate at Scratch closed at dawn.";
        Assert.True(news.Report("gate-closed", "Scratch", "Dust Bandits", text, 65, "test"));
        var record = LwDeeds.For(world)!.Record;
        world.GameHours += 3;
        record.Hours = world.GameHours - 1;
        record.Place = "Stack";

        news.AnswerAsk(world, speaker);

        var entry = Assert.Single(record.History, row => row.Text == text);
        Assert.Equal(world.GameHours, entry.Hours);
        Assert.Equal("Scratch", entry.Place);
        Assert.Equal(world.GameHours - 1, record.Hours);
        Assert.Equal("Stack", record.Place);
    }

}
