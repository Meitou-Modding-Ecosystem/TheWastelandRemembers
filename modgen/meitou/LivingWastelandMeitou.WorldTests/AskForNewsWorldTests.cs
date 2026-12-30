using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Xunit;
using System.Reflection;

/// <summary>Ask for news as a talk (roadmap 2.209): somebody of the squad asks out loud, and the answer comes a moment later.</summary>
[Collection("settings")]
public sealed class AskForNewsWorldTests
{
    static readonly Vector3 Stack = new(10000, 150, 10000);

    static int Law;

    static string? Said(World world, CharacterId who)
    {
        var barks = (System.Collections.IDictionary)typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        return barks.Contains(who) && barks[who] is { } bark
            ? bark as string ?? bark.GetType().GetFields().Select(f => f.GetValue(bark)).OfType<string>().FirstOrDefault() ??
              bark.GetType().GetProperties().Select(p => p.GetValue(bark)).OfType<string>().First()
            : null;
    }

    static void Quiet(World world) => ((System.Collections.IDictionary)typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!).Clear();

    static void In(Action<World, NewsSystem, LwDeedsSystem> test)
    {
        var oldSession = NightlyHooks.CurrentAsks;
        bool enabled = LwMod.Settings.AskForNews;
        try
        {
            LwMod.Settings.AskForNews = true;
            var town = W.Rec("town-stack", FcsRecordType.Town, "Stack");
            town.Ints["type"] = 2;
            town.Floats["size radius"] = 3000;
            town.References["faction"] = [new FcsReference("law-t", 0, 0, 0)];
            var law = W.Rec("law-t", FcsRecordType.Faction, "United Cities");
            law.Bools["offers bounties"] = true;
            var data = W.Data([law, town], [new TownPlacement("i-stack", "town-stack", Stack, null)]);
            var news = new NewsSystem(data);
            var deeds = new LwDeedsSystem([], data);
            using var world = W.World(news, deeds);
            Law = data.FactionIndex("law-t");
            test(world, news, deeds);
        }
        finally
        {
            LwMod.Settings.AskForNews = enabled;
            NightlyHooks.CurrentAsks = oldSession;
        }
    }

    static int Answer(World world) => (int)Math.Ceiling(AskLines.AnswerAfter / world.TickSeconds) + 2;

    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    [InlineData(45)]
    public void The_squad_asks_at_once_and_the_answer_comes_a_moment_later_however_the_click_falls(int after) => In((world, news, deeds) =>
    {
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var far = W.Spawn(world, "Farhand", W.Player, Stack + new Vector3(400, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(2 + after);
        Assert.True(news.Report("siege-broken", "Stack", "Shek Kingdom", "", 55, "test"));
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);       // clicked twice: one talk
        world.RunTicks(1);
        Assert.EndsWith("?", Said(world, ruka));
        Assert.Null(Said(world, far));
        Assert.Null(Said(world, local));
        world.RunTicks(Answer(world) / 2);
        Assert.Null(Said(world, local));
        world.RunTicks(Answer(world) / 2 + 2);
        Assert.Contains("siege of Stack is broken", Said(world, local));
    });

    [Fact]
    public void Asked_again_they_remember() => In((world, news, deeds) =>
    {
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        var questions = new List<string>();
        var answers = new List<string>();
        for (int ask = 0; ask < 3; ask++)
        {
            Quiet(world);
            NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
            world.RunTicks(1);
            questions.Add(Said(world, ruka)!);
            world.RunTicks(Answer(world));
            answers.Add(Said(world, local)!);
        }
        var voice = new AskVoice(AskPeople.None, AskJob.Any);
        Assert.Contains(answers[0], AskLines.NothingLeft(voice, 0, false));
        Assert.Contains(answers[1], AskLines.NothingLeft(voice, 1, false));
        Assert.Contains(answers[2], AskLines.NothingLeft(voice, 2, false));
        Assert.Contains(questions[1], AskLines.Questions(null, 0, 0));
        Assert.DoesNotContain(questions[0], AskLines.Questions(null, 0, 0));
    });

    [Fact]
    public void A_siege_already_over_is_no_news() => In((world, news, deeds) =>
    {
        W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        Assert.True(news.Report("siege-began", "Stack", "Shek Kingdom", "", 90, "test"));
        Assert.True(news.Report("siege-broken", "Stack", "Shek Kingdom", "", 55, "test"));
        for (int i = 0; i < 3; i++)
        {
            Quiet(world);
            NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
            world.RunTicks(Answer(world) + 2);
            Assert.DoesNotContain("laid siege", Said(world, local) ?? "", StringComparison.Ordinal);
        }
    });

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public void Only_somebody_held_as_a_slave_answers_as_one(int state, bool slave) => In((world, news, deeds) =>
    {
        W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        var cold = world.Characters.Cold(local.Slot)!;
        var field = cold.GetType().GetProperty("SlaveState")!;
        field.SetValue(cold, (byte)state);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(Answer(world) + 2);
        Assert.Equal(slave, Said(world, local) is "Nobody tells us anything." or "We work. That's the news.");
    });

    [Fact]
    public void A_child_does_not_do_the_asking() => In((world, news, deeds) =>
    {
        var child = W.Spawn(world, "Pip", W.Player, Stack + new Vector3(60, 0, 0));
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(200, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        var growing = typeof(Children).GetField("growing", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        growing.GetType().GetMethod("AddOrUpdate")!.Invoke(growing, [world, new HashSet<CharacterId> { child }]);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(1);
        Assert.EndsWith("?", Said(world, ruka));
    });

    [Fact]
    public void Nobody_near_enough_asks_and_the_answer_still_comes() => In((world, news, deeds) =>
    {
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(2000, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(2);
        Assert.Null(Said(world, ruka));
        Assert.NotNull(Said(world, local));
    });

    [Fact]
    public void With_no_news_they_talk_about_a_name_the_squad_has_made() => In((world, news, deeds) =>
    {
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        var other = W.Spawn(world, "Other", W.Bandits, Stack + new Vector3(50, 0, 0));
        world.RunTicks(40);
        var cold = world.Characters.Cold(ruka.Slot)!;
        string key = deeds.Deeds.Who(world, ruka, cold);
        deeds.Deeds.Record.Member(key).Titles.Add("companion-battle-tested");
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(Answer(world) + 1);
        Assert.Contains("Ruka", Said(world, local));
        Assert.Contains("Battle-tested Companion", Said(world, local));
        Assert.DoesNotContain("got with you", Said(world, local));       // Ruka asked: it's said to them
        NightlyHooks.CurrentAsks!.Asks.Enqueue(other);       // the next one along doesn't say it too
        world.RunTicks(Answer(world) + 1);
        Assert.DoesNotContain("Ruka", Said(world, other));
    });

    [Fact]
    public void With_no_news_they_mention_the_price_on_somebody_there_once() => In((world, news, deeds) =>
    {
        var ruka = W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", Law, Stack);
        var other = W.Spawn(world, "Other", Law, Stack + new Vector3(50, 0, 0));
        world.RunTicks(3);
        var cold = world.Characters.Cold(ruka.Slot)!;
        cold.Bounties ??= new();
        cold.Bounties.Get(Law, "United Cities").Amount = 2000;
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(Answer(world) + 1);
        Assert.Matches("2.?000 cats", Said(world, local));
        Assert.Matches("^(You|News\\? You)", Said(world, local));       // to the one who asked, whose question is still over their head
        NightlyHooks.CurrentAsks!.Asks.Enqueue(other);
        world.RunTicks(Answer(world) + 1);
        Assert.DoesNotContain("cats", Said(world, other));
    });

    // bench, 2026-12-30: somebody at the Hub, where the squad had done nothing, said the guards knew them
    [Theory]
    [InlineData(0, null)]
    [InlineData(8, false)]
    [InlineData(20, true)]
    public void Only_a_town_with_a_grudge_says_the_guards_know_you(double heat, bool? unwelcome) => In((world, news, deeds) =>
    {
        W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", Law, Stack);
        world.RunTicks(3);
        if (heat > 0) deeds.Deeds.Heat.AddCrime("Stack", "United Cities", heat);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(Answer(world) + 1);
        string said = Said(world, local);
        Assert.Equal(unwelcome == false, AskLines.Watched.Contains(said));
        Assert.Equal(unwelcome == true, AskLines.Unwelcome.Contains(said));
    });

    // bench, 2026-12-30: thirteen people in a row each named another gang out raiding
    [Fact]
    public void Two_people_in_a_row_do_not_both_talk_of_gangs_and_a_local_knows_the_next_town()
    {
        TownPlacement Place(string id, float x) => new("i-" + id, "town-" + id, Stack + new Vector3(x, 0, 0), null);
        FcsRecord Town(string id, string name)
        {
            var town = W.Rec("town-" + id, FcsRecordType.Town, name);
            town.Ints["type"] = 2;
            town.Floats["size radius"] = 3000;
            town.References["faction"] = [new FcsReference("law-t", 0, 0, 0)];
            return town;
        }
        var data = W.Data([W.Rec("law-t", FcsRecordType.Faction, "United Cities"), Town("a", "Stack"), Town("b", "Heft"),
            W.Rec("o1", FcsRecordType.Character, "Bram"), W.Rec("o2", FcsRecordType.Character, "Cass")], [Place("a", 0), Place("b", 40000)]);
        var camps = new OutlawCampsSystem([new CampCode(0, "Bram", "o1", "s1", []), new CampCode(1, "Cass", "o2", "s2", [])], null, data);
        var book = (CampBook)typeof(OutlawCampsSystem).GetField("book", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(camps)!;
        var news = new NewsSystem(data);
        using var world = W.World(camps, news);
        var before = (LwMod.Settings.OutlawCamps, LwMod.Log);
        var lines = new List<string>();
        try
        {
            LwMod.Settings.OutlawCamps = false;
            LwMod.Log = lines.Add;
            foreach (int i in new[] { 0, 1 }) book.Set(i, new CampEntry(Stack.X + 1500, Stack.Z, 0, OutlawNews.Raiding));
            int law = data.FactionIndex("law-t");
            var people = Enumerable.Range(0, 3).Select(i => W.Spawn(world, "Local" + i, law, Stack + new Vector3(i * 20, 0, 0))).ToList();
            world.RunTicks(2);
            while (camps.DoingOf(world, 0) != OutlawNews.Raiding || camps.DoingOf(world, 1) != OutlawNews.Raiding) world.GameHours += 6;
            foreach (var one in people) news.AnswerAsk(world, one);
            Assert.Single(lines, l => l.Contains("Bram", StringComparison.Ordinal) || l.Contains("Cass", StringComparison.Ordinal));
            Assert.Single(lines, l => l.Contains("Heft, east of here", StringComparison.Ordinal));
        }
        finally { (LwMod.Settings.OutlawCamps, LwMod.Log) = before; }
    }

    [Fact]
    public void Switched_off_after_the_question_nothing_is_answered() => In((world, news, deeds) =>
    {
        W.Spawn(world, "Ruka", W.Player, Stack + new Vector3(100, 0, 0));
        var local = W.Spawn(world, "Local", W.Bandits, Stack);
        world.RunTicks(3);
        NightlyHooks.CurrentAsks!.Asks.Enqueue(local);
        world.RunTicks(1);
        LwMod.Settings.AskForNews = false;
        world.RunTicks(Answer(world) + 1);
        Assert.Null(Said(world, local));
    });
}
