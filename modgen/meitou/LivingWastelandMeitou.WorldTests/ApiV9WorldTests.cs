using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// WastelandApi version 9: another mod's guests (HostGuests), and the live news to read (News).
[Collection("settings")]
public sealed class ApiV9WorldTests : IDisposable
{
    const string Prefix = "my.tavern.guests.", Tag = Prefix + "3";
    static readonly Vector3 At = new(1000, 150, 2000);
    static readonly PropertyInfo? SharedTag = typeof(Platoon).GetProperty("ModTag");
    static readonly MethodInfo Bar = typeof(LwSystem).GetMethod("BarTalk", BindingFlags.Instance | BindingFlags.NonPublic)!;

    readonly Action<string> log = LwMod.Log;
    readonly List<string> lines = [];

    public ApiV9WorldTests()
    {
        GuestHosts.Clear();
        LwMod.Log = lines.Add;
    }

    public void Dispose()
    {
        GuestHosts.Clear();
        LwMod.Log = log;
    }

    static void NeedsTags()
    {
        if (SharedTag is null) throw new SkipException("can't run here: SharedTag is null");
    }

    static (Platoon Party, CharacterId Guest) Guests(SimWorld world, string? tag, string name = "Patron")
    {
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, TemplateId = "guests", Faction = W.Bandits, Key = 1,
            State = PlatoonState.Loaded, Position = new Vector2(At.X, At.Z) };
        var squad = new Squad { Id = world.Squads.NextId(), Faction = W.Bandits, TemplateId = "guests", PlatoonId = party.Id };
        party.SquadId = squad.Id;
        var guest = W.Spawn(world, name, W.Bandits, At, squad: squad.Id);
        squad.Members.Add(guest);
        world.Squads.Add(squad);
        if (tag is not null) SharedTag!.SetValue(party, tag);
        world.Platoons.Add(party);
        return (party, guest);
    }

    [Fact]
    public void Hosting_needs_no_loaded_game_but_needs_the_shared_tag()
    {
        Assert.True(WastelandApi.Version >= 9);
        bool can = SharedTag is not null;      // Meitou 0.21
        Assert.Equal(can, WastelandApi.HostGuests(Prefix, true, "tavern"));
        Assert.Equal(can, WastelandApi.HostGuests(Prefix, true, null!));
        Assert.Equal(can ? 1 : 0, GuestHosts.Asked.Count);
        Assert.Single(lines, l => l.StartsWith("api: ", StringComparison.Ordinal) && l.Contains(can ? "hosts the parties" : "from tavern"));
        foreach (string? bad in new[] { null, "", "   ", "bar", "lw:courier:1" })
            for (int again = 0; again < 2; again++) Assert.False(WastelandApi.HostGuests(bad!, true, "careless"));
        Assert.Equal(can ? 1 : 0, GuestHosts.Asked.Count);
    }

    /// <summary>A world where "Patron" has one bar line and one line on seeing the squad, both behind the real talk condition.</summary>
    static (SimWorld World, DialogueSystem Talk, LwSystem State) Tavern(int who = 0)
    {
        var voice = W.Rec("r-Patron", FcsRecordType.Character, "Patron");
        var pack = W.Rec("bar-pack", (FcsRecordType)73, "Tavern talk");
        voice.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [];
        var may = W.Rec("may-talk", (FcsRecordType)30, "our talk");
        may.Ints["condition name"] = TalkCode;
        may.Ints["who"] = who;
        var records = new List<FcsRecord> { voice, pack, may };
        foreach (var (ev, text) in new[] { (12, "The roads are rough."), (72, "Look who it is.") })
        {
            var root = W.Rec($"root-{ev}", (FcsRecordType)18, $"Chat {ev}");
            var line = W.Rec($"line-{ev}", (FcsRecordType)19, $"Line {ev}");
            pack.References["dialogs"].Add(new(root.StringId, ev, 0, 0));
            root.References["lines"] = [new(line.StringId, 0, 0, 0)];
            root.References["conditions"] = [new(may.StringId, 1, 0, 0)];
            root.Bools["monologue"] = true;
            root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
            line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
            line.Strings["text0"] = text;
            records.AddRange([root, line]);
        }
        var data = W.Data(records);
        var talk = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
        talk.Extensions.DialogueConditions.Add(TalkCode, check => check.Matches(LwMod.TalkAllowed(check)));
        var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, At + Vector3.UnitX * 100);
        return (world, talk, new LwSystem(null, talk, data));
    }

    const int TalkCode = 19103;

    static bool SaysInBar(SimWorld world, DialogueSystem talk, LwSystem state, CharacterId who)
    {
        try
        {
            SquadMembershipWorldTests.fixtureSight = world.Sight;
            Bar.Invoke(state, [world]);
            world.RunTicks(12);
            return talk.PublishSpeech().Any(b => b.Speaker == who && b.Text == "The roads are rough.");
        }
        finally { SquadMembershipWorldTests.fixtureSight = null; }
    }

    [SkippableTheory]
    [InlineData(Tag, true, true)]
    [InlineData(Tag, false, false)]
    [InlineData("bathhouse.customers.17", true, false)]
    [InlineData("house.of.pancakes.guests.4", true, false)]
    [InlineData(null, true, true)]
    public void Guests_say_bar_talk_only_when_their_host_asks_for_it(string? tag, bool barTalk, bool speaks)
    {
        NeedsTags();
        WastelandApi.HostGuests(Prefix, barTalk, "tavern");
        WastelandApi.HostGuests("bathhouse.customers.", barTalk, "someone else");
        WastelandApi.HostGuests("house.of.pancakes.", barTalk, "someone else");
        var (world, talk, state) = Tavern();
        using var _ = world;
        var (party, guest) = Guests(world, tag);
        world.RunTicks(2);
        // never the lines TWR says unprompted, even while it's letting a line past its pacing
        Assert.Equal(tag is null, TalkPacer.Exempt(() => talk.FireEvent(world, guest, world.Characters.IdOf(0), 72)));
        world.RunTicks(300);
        Assert.Equal(speaks, SaysInBar(world, talk, state, guest));
        Assert.Equal(tag is not null, BathhouseGuests.Visiting(world, guest));
        Assert.Equal(tag ?? "", (string?)SharedTag!.GetValue(party) ?? "");
    }

    /// <summary>Another mod's words over somebody's head (Living Voices' greeting on entering a town) aren't hidden behind an unprompted line of ours, which comes
    /// once they're done.</summary>
    [Fact]
    public void Nobody_starts_on_a_line_of_ours_while_another_mod_has_them_talking()
    {
        var (world, talk, _) = Tavern();
        using var closing = world;
        var local = W.Spawn(world, "Patron", W.Bandits, At + Vector3.UnitZ * 50);
        world.RunTicks(2);
        world.Bark(local, "Fair greeting on rough ground.");
        Assert.False(TalkPacer.Exempt(() => talk.FireEvent(world, local, world.Characters.IdOf(0), 72)));
        world.RunTicks(300);
        Assert.True(TalkPacer.Exempt(() => talk.FireEvent(world, local, world.Characters.IdOf(0), 72)));
    }

    /// <summary>The other way round: nobody says an unprompted line to a hosted guest, or to someone at a card table.</summary>
    [SkippableTheory]
    [InlineData(Tag, false, false)]
    [InlineData("bathhouse.customers.17", false, false)]
    [InlineData("house.of.pancakes.guests.4", false, false)]
    [InlineData(null, true, false)]
    [InlineData(null, false, true)]
    public void Nobody_starts_on_a_hosted_guest_or_a_card_player(string? tag, bool atCards, bool speaks)
    {
        NeedsTags();
        WastelandApi.HostGuests(Prefix, true, "tavern");
        var (world, talk, _) = Tavern(who: 1);
        using var closing = world;
        var (_, visitor) = Guests(world, tag, "Visitor");
        var local = W.Spawn(world, "Patron", W.Bandits, At + Vector3.UnitZ * 50);
        try
        {
            if (atCards) PZA.CatCrawlers.BarGamesApi.Seated.Add(visitor);
            world.RunTicks(2);
            Assert.Equal(speaks, TalkPacer.Exempt(() => talk.FireEvent(world, local, visitor, 72)));
        }
        finally { PZA.CatCrawlers.BarGamesApi.Seated.Clear(); }
    }

    [SkippableTheory]
    [InlineData("the mod asks late")]
    [InlineData("the party is marked late")]
    public void Guests_already_here_leave_the_news_menu_and_come_back_when_they_go(string order)
    {
        NeedsTags();
        var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", At, null)]);
        using var world = W.World(new NewsSystem(data));
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        var before = (LwMod.Settings.AskForNews, NightlyHooks.CurrentAsks);
        try
        {
            LwMod.Settings.AskForNews = true;
            bool lateAsk = order == "the mod asks late";
            if (!lateAsk) WastelandApi.HostGuests(Prefix, true, "tavern");
            var (party, guest) = Guests(world, lateAsk ? Tag : null);
            world.RunTicks(61);
            var target = new FakeMenuContext(new FakeSnapshot { Id = guest, Position = At });
            Assert.Single(reg.Verbs!(target));
            if (lateAsk) WastelandApi.HostGuests(Prefix, true, "tavern");
            else SharedTag!.SetValue(party, Tag);
            world.RunTicks(61);
            Assert.Empty(reg.Verbs(target));
            SharedTag!.SetValue(party, "");
            world.RunTicks(61);
            Assert.Single(reg.Verbs(target));
        }
        finally { (LwMod.Settings.AskForNews, NightlyHooks.CurrentAsks) = before; }
    }

    [SkippableFact]
    public void A_hostile_guest_sets_off_no_lookout_call()
    {
        NeedsTags();
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, At + Vector3.UnitX * 500);
        Guests(world, Tag);
        world.RunTicks(2);
        bool logChanges = LwMod.Settings.LogChanges;
        try
        {
            LwMod.Settings.LogChanges = true;
            WastelandApi.HostGuests(Prefix, true, "tavern");
            new Lookout().Look(world, talk, data);
            Assert.DoesNotContain(lines, l => l.StartsWith("lookout: ", StringComparison.Ordinal));
            GuestHosts.Clear();
            new Lookout().Look(world, talk, data);
            Assert.Single(lines, l => l.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally { LwMod.Settings.LogChanges = logChanges; }
    }

    [SkippableFact]
    public void Hosting_changes_nothing_in_the_save()
    {
        NeedsTags();
        var data = W.Data([]);
        var news = new NewsSystem(data);
        var state = new LwSystem(null, null, data);
        using var world = W.World(state, news);
        Guests(world, Tag);
        world.RunTicks(61);
        byte[] before = [.. Saved(state), .. Saved(news)];
        WastelandApi.HostGuests(Prefix, true, "tavern");
        Assert.Equal(before, (byte[])[.. Saved(state), .. Saved(news)]);
    }

    static byte[] Saved(IModSaveData system)
    {
        using var stream = new MemoryStream();
        system.Write(stream);
        return stream.ToArray();
    }

    // ---- News ----

    static (SimWorld World, NewsSystem News) Town(byte[]? save = null, float squadAt = 500_000)
    {
        var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", At, null)]);
        var news = new NewsSystem(data);
        if (save is not null) news.Read(new MemoryStream(save));
        var world = W.World(news);
        W.Spawn(world, "Leaf", W.Player, At + Vector3.UnitX * squadAt);
        return (world, news);
    }

    static string[] Texts(long since = 0) => WastelandApi.News(since).Select(r => (string)r["Text"]).ToArray();

    [Fact]
    public void Live_news_comes_oldest_first_in_plain_types_and_says_whether_the_squad_heard()
    {
        bool on = LwMod.Settings.OtherModsNews;
        try
        {
            LwMod.Settings.OtherModsNews = true;
            NewsSystem.Latest = null;
            Assert.Empty(WastelandApi.News(0));
            var (world, _) = Town();
            using var closing = world;
            world.RunTicks(2);
            Assert.Empty(WastelandApi.News(0));
            Assert.True(WastelandApi.Report("siege-began", "Stack", "The Holy Nation", "", 40, "war.mod"));
            Assert.True(WastelandApi.Report("caravan-lost", "Stack", "", "", 90, "tavern"));

            var rows = WastelandApi.News(0);
            Assert.Equal(["war.mod", "tavern"], rows.Select(r => (string)r["Source"]));
            var first = rows[0];
            Assert.Equal(["Faction", "Heard", "Hours", "Id", "Kind", "Node", "Place", "Source", "Text", "Weight"], first.Keys.Order());
            Assert.Equal(("siege-began", "Stack", "town:i-stack", "The Holy Nation", 40, false),
                ((string)first["Kind"], (string)first["Place"], (string)first["Node"], (string)first["Faction"], (int)first["Weight"], (bool)first["Heard"]));
            Assert.Equal(world.GameHours, (double)first["Hours"], 1);
            Assert.EndsWith("laid siege to Stack.", (string)first["Text"]);
            Assert.Equal(["tavern"], WastelandApi.News((long)first["Id"]).Select(r => (string)r["Source"]));
            Assert.Empty(WastelandApi.News((long)rows[1]["Id"]));
            Assert.Empty(WastelandApi.News(long.MaxValue));
            Assert.Equal(2, WastelandApi.News(-5).Count);

            W.Spawn(world, "Knife", W.Player, At);
            world.RunTicks(61);
            Assert.All(WastelandApi.News(0), r => Assert.True((bool)r["Heard"]));

            LwMod.Settings.OtherModsNews = false;       // switched off: left out, and back with the switch
            Assert.Empty(WastelandApi.News(0));
            LwMod.Settings.OtherModsNews = true;
            Assert.Equal(2, WastelandApi.News(0).Count);
        }
        finally { LwMod.Settings.OtherModsNews = on; }
    }

    [Fact]
    public void News_too_old_to_talk_about_is_left_out_before_it_is_forgotten()
    {
        var (world, news) = Town();
        using var closing = world;
        world.RunTicks(2);
        var board = (NewsBoard)typeof(NewsSystem).GetField("board", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(news)!;
        double now = world.GameHours;
        Assert.NotNull(board.Accept("siege-began", "Stack", "", "", "war.mod", 40, now - NewsBoard.LiveDays * 24 - 1, At.X, At.Z, out _));
        Assert.NotNull(board.Accept("town-short", "Stack", "", "", "war.mod", 40, now - NewsBoard.LiveDays * 24 + 1, At.X, At.Z, out _));
        Assert.Equal(["Stack is going hungry."], Texts());
        Assert.Equal(2, board.Items.Count);
    }

    /// <summary>What MODDER_API.md tells readers: ids belong to the save.</summary>
    [Fact]
    public void An_earlier_save_gives_the_later_ids_out_again()
    {
        var (first, news) = Town();
        byte[] save;
        long last;
        using (first)
        {
            first.RunTicks(2);
            Assert.True(WastelandApi.Report("siege-began", "Stack", "", "", 40, "war.mod"));
            save = Saved(news);
            Assert.True(WastelandApi.Report("caravan-lost", "Stack", "", "", 40, "war.mod"));
            last = (long)WastelandApi.News(0)[^1]["Id"];
        }
        var (second, _) = Town(save);
        using var closing = second;
        Assert.Empty(WastelandApi.News(0));             // not the last game's news before this one's first pass
        Assert.False(WastelandApi.Report("town-short", "Stack", "", "", 40, "war.mod"));
        second.RunTicks(2);
        Assert.Equal(["Stack is under siege."], Texts());
        Assert.True(WastelandApi.Report("town-short", "Stack", "", "", 40, "war.mod"));
        Assert.Equal(last, (long)WastelandApi.News(0)[^1]["Id"]);
        Assert.Empty(Texts(last));                      // the old id hides it, so a reader starts from 0 or its own saved id
        Assert.Contains("Stack is going hungry.", Texts());
    }
}
