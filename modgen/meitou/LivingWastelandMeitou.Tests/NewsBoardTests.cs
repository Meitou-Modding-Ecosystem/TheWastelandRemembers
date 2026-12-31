using System.IO;
using LivingWasteland.MeitouMod;
using Xunit;

public class NewsBoardTests
{
    [Theory]
    [InlineData("Gate guards at Stack seized a smuggler's contraband shipment (1 confiscated).", "Gate guards at Stack seized a smuggler's contraband shipment.")]
    [InlineData("A supply caravan carrying contraband near The Hub was raided (2 lost).", "A supply caravan carrying contraband near The Hub was raided.")]
    [InlineData("The Shek (all of them) marched on Stack", "The Shek (all of them) marched on Stack.")]
    public void Nobody_says_a_count_in_brackets(string sent, string said) =>
        Assert.Equal(said, NewsBoard.Line("supply-smuggler-bust", "Stack", "", sent));

    [Fact]
    public void Another_mods_sentence_is_told_of_one_place_at_a_time()
    {
        var b = new NewsBoard();
        foreach (var (town, hours) in new[] { ("Stack", 1d), ("Blister Hill", 10d), ("Heft", 20d) })
            Assert.NotNull(b.Accept("supply-smuggler-bust", town, "", $"Gate guards at {town} seized a shipment.", "supplylines", 60, hours, 0, 0, out _));
        Assert.Equal(["Heft"], b.Talked(24).Select(i => i.Place));
        b.Accept("supply-caravan-raided", "The Hub", "", "A caravan near The Hub was raided.", "supplylines", 55, 21, 0, 0, out _);
        Assert.Equal(["Heft", "The Hub"], b.Talked(24).Select(i => i.Place));
        foreach (string town in new[] { "Squin", "Admag" }) b.Accept("raid", town, "", $"Bandits hit {town}.", "TWR raids", 50, 22, 0, 0, out _);
        Assert.Contains("Squin", b.Talked(24).Select(i => i.Place));       // our own are held to nothing
    }

    [Theory]    // Meitou #4406 (2026-12-30): marched on, besieged and rid of it, all in the minute the squad came near
    [InlineData("siege-began", "siege-broken", true)]
    [InlineData("war-march", "town-fell", true)]
    [InlineData("supply-siege-began", "supply-siege-lifted", true)]
    [InlineData("war-march", "siege-began", false)]        // still going on
    [InlineData("town-fell", "siege-broken", false)]
    public void A_siege_that_is_over_is_no_news(string first, string then, bool over)
    {
        var b = new NewsBoard();
        var old = b.Accept(first, "Holy Mines", "Shek Kingdom", "It began.", "dustlife", 45, 10, 0, 0, out _)!;
        Assert.False(b.Overtaken(old, 11));
        b.Accept(then, "Stack", "Shek Kingdom", "Something else.", "dustlife", 55, 20, 0, 0, out _);
        Assert.False(b.Overtaken(old, 21));                 // another town
        b.Accept(then, "Holy Mines", "Shek Kingdom", "It ended.", "dustlife", 55, 30, 0, 0, out _);
        Assert.Equal(over, b.Overtaken(old, 31));
        Assert.Equal(!over, b.Talked(31).Contains(old));
    }

    [Theory]
    [InlineData("supply-smuggler-bust", "Gate guards at {0} seized a shipment.", 24, true)]
    [InlineData("supply-smuggler-bust", "Gate guards at {0} seized a shipment.", 24 * 8, false)]
    [InlineData("war-march", "The Holy Nation march on {0}.", 24, false)]
    [InlineData("siege-broken", "The siege of {0} is broken.", 24, false)]
    public void History_has_another_mods_sentence_once_a_week(string kind, string text, double later, bool told)
    {
        var item = new NewsItem { Kind = kind, Place = "Stack", Text = string.Format(text, "Stack"), Source = "supplylines", Hours = later };
        (double, string, string)[] history = [(0, "Blister Hill", string.Format(text, "Blister Hill"))];
        Assert.Equal(told, NewsBoard.ToldLately(item, history, later));
        Assert.False(NewsBoard.ToldLately(item, [(0, "Blister Hill", "Something else at Blister Hill.")], later));
    }

    [Theory]
    [InlineData("iron", 24, true)]
    [InlineData("iron", 24 * 8, false)]
    public void Raided_caravans_are_one_story_a_week_whatever_they_carried(string goods, double later, bool told)
    {
        // Six of a player's 25 lines were caravans, each with other goods (Meitou #4579)
        var item = new NewsItem { Kind = "supply-caravan-raided", Place = "Holy Farm", Text = $"A supply caravan carrying {goods} near Holy Farm was raided.",
            Source = "supplylines", Hours = later };
        Assert.Equal(told, NewsBoard.ToldLately(item, [(0, "Empty Ruins", "A supply caravan carrying arms near Empty Ruins was raided.")], later));
        Assert.Equal(told, NewsBoard.ToldLately(item, [(0, "Holy Farm", "A supply caravan carrying grain near Holy Farm was raided.")], later));
        Assert.False(NewsBoard.ToldLately(item, [(0, "Empty Ruins", "Empty Ruins is under siege and its supply lines are cut.")], later));
    }

    [Fact]
    public void A_kind_without_text_uses_its_line()
    {
        Assert.Equal("Okran's Shield has fallen to the United Cities.", NewsBoard.Line("town-fell", "Okran's Shield", "United Cities", ""));
        Assert.Equal("The Holy Nation have laid siege to Stack.", NewsBoard.Line("siege-began", "Stack", "The Holy Nation", ""));
        Assert.Equal("A caravan of the Traders Guild went missing near the Hub.", NewsBoard.Line("caravan-lost", "the Hub", "Traders Guild", ""));
        Assert.Equal("Okran's Shield has fallen.", NewsBoard.Line("town-fell", "Okran's Shield", "", ""));
        Assert.Equal("Stack is under siege.", NewsBoard.Line("siege-began", "Stack", "", ""));
        Assert.Null(NewsBoard.Line("something-new", "Stack", "", ""));                          // an unknown kind needs a text
        Assert.Equal("The Phoenix is dead.", NewsBoard.Line("anything", "Blister Hill", "", "the Phoenix is dead"));
    }

    [Theory]    // Meitou #3665: two mods' players read goods ids in History and in the news
    [InlineData("A supply caravan carrying food.cactus near Till was raided (4 lost).", "A supply caravan carrying cactus near Till was raided.")]
    [InlineData("A supply caravan carrying build.iron_plates near Till was raided.", "A supply caravan carrying iron plates near Till was raided.")]
    [InlineData("A supply caravan carrying food near Till was raided.", "A supply caravan carrying food near Till was raided.")]
    [InlineData("Everyone stopped carrying. They ran.", "Everyone stopped carrying. They ran.")]
    public void Goods_are_said_in_words(string text, string line) =>
        Assert.Equal(line, NewsBoard.Line("supply-caravan-raided", "Till", "", text));

    [Fact]
    public void The_same_news_from_two_mods_is_said_once()
    {
        var b = new NewsBoard();
        Assert.NotNull(b.Accept("town-fell", "Okran's Shield", "United Cities", "", "dustlife", 80, 100, 0, 0, out _));
        Assert.Null(b.Accept("town-fell", "okran's shield", "United Cities", "", "other", 60, 105, 0, 0, out var why));
        Assert.Equal("already reported", why);
        Assert.NotNull(b.Accept("town-fell", "Okran's Shield", "The Holy Nation", "", "dustlife", 80, 130, 0, 0, out _));   // retaken later
        Assert.Null(b.Accept("siege-began", "", "", "", "x", 50, 130, 0, 0, out why));
        Assert.Equal("no place", why);
    }

    [Fact]
    public void Towns_talk_about_the_weightiest_live_news()
    {
        var b = new NewsBoard();
        b.Accept("town-short", "Stack", "", "", "d", 20, 0, 0, 0, out _);
        b.Accept("town-fell", "Bad Teeth", "Shek Kingdom", "", "d", 90, 10, 0, 0, out _);
        b.Accept("caravan-lost", "Hub", "Traders Guild", "", "d", 40, 20, 0, 0, out _);
        b.Accept("siege-began", "Stack", "Shek Kingdom", "", "d", 90, 30, 0, 0, out _);
        var t = b.Talked(40);
        Assert.Equal(["siege-began", "town-fell", "caravan-lost"], t.ConvertAll(i => i.Kind));
        Assert.DoesNotContain(b.Talked(40 + 24 * 8), i => i.Kind == "town-short");                // older than a week: not talked about
        b.Prune(24 * 12);
        Assert.Empty(b.Items);
    }

    // Dustlife 0.9.1 reports a war: about one piece a day, half of them weighty, so all three slots were its own up to three quarters of the time.
    [Fact]
    public void One_mods_war_leaves_room_for_other_news()
    {
        var b = new NewsBoard();
        foreach (var (place, weight) in new[] { ("Stack", 80), ("Bast", 80), ("Endin", 65) })
            b.Accept("war-march", place, "The Holy Nation", $"The Holy Nation march on {place}.", "dustlife", weight, 10, 0, 0, out _);
        Assert.Equal(["Stack", "Bast", "Endin"], b.Talked(20).ConvertAll(i => i.Place));          // nothing else to say: all of it
        b.Accept("custody:1:taken", "Hub", "", "Bad Pete sits in a cage in the Hub.", "TWR outlaw custody", 40, 12, 0, 0, out _);
        Assert.Equal(["Stack", "Bast", "Hub"], b.Talked(20).ConvertAll(i => i.Place));
        for (int k = 0; k < 3; k++) b.Accept("custody:" + k, "Squin", "", $"Word {k}.", "TWR outlaw custody", 90, 13, 0, 0, out _);
        Assert.Equal(3, b.Talked(20).Count(i => i.Place == "Squin"));                               // our own news isn't rationed
    }

    // Dustlife's sieges last up to a week and mostly end with no word: its own list says which stand
    [Fact]
    public void A_siege_stands_as_long_as_the_mod_that_reported_it_says()
    {
        var b = new NewsBoard();
        b.Accept("siege-began", "Stack", "Shek Kingdom", "", "dustlife", 60, 100, 0, 0, out _, "town:stack");
        double late = 100 + NewsBoard.SiegeHours + 50;
        Assert.Empty(b.Sieges(late));
        Assert.Equal(("Shek Kingdom", "Stack"), Assert.Single(b.Sieges(late, null, _ => true)));
        Assert.Empty(b.Sieges(110, null, _ => false));
        Assert.Single(b.Sieges(110, null, _ => null));                                              // it doesn't know: the three days
        b.Accept("siege-began", "Stack", "The Holy Nation", "", "dustlife", 60, 130, 0, 0, out _, "town:stack");
        Assert.Equal("The Holy Nation", Assert.Single(b.Sieges(140, null, _ => true)).Faction);     // the newest besieger only
    }

    [Fact]
    public void News_survives_a_save()
    {
        var b = new NewsBoard();
        var it = b.Accept("town-fell", "Okran's Shield", "United Cities", "", "dustlife", 80, 100, 12.5f, -3, out _)!;
        it.Heard = true; it.HeardHours = 101;
        var ms = new MemoryStream();
        b.Write(new BinaryWriter(ms));
        ms.Position = 0;
        var c = new NewsBoard();
        c.Read(new BinaryReader(ms));
        Assert.Single(c.Items);
        Assert.True(c.Items[0].Heard);
        Assert.Equal("Okran's Shield has fallen to the United Cities.", c.Items[0].Text);
        Assert.Null(c.Accept("town-fell", "Okran's Shield", "United Cities", "", "dustlife", 80, 102, 0, 0, out _));
    }

    /// <summary>On the bench, 2026-12-27: Dustlife besieged Stack, Supply Lines noticed, and the squad heard of the one siege twice in a minute.</summary>
    [Theory]
    [InlineData("siege-began", "supply-siege-began")]
    [InlineData("siege-broken", "supply-siege-lifted")]
    public void One_siege_from_two_mods_is_one_piece_of_news(string war, string supply)
    {
        var first = new NewsBoard();
        first.Accept(war, "Stack", "Shek Kingdom", "", "dustlife", 60, 100, 0, 0, out _, "town:stack");
        Assert.Null(first.Accept(supply, "Stack", "", "Stack: the supply lines", "supplylines", 75, 101, 0, 0, out var why, "town:stack"));
        Assert.Equal("already reported", why);
        Assert.NotNull(first.Accept(supply, "Squin", "", "Squin: the supply lines", "supplylines", 75, 101, 0, 0, out _, "town:squin"));

        // the other way round, the news that names the besieger takes the other's place, and isn't told again to a squad that heard it
        var second = new NewsBoard();
        second.Accept(supply, "Stack", "", "Stack: the supply lines", "supplylines", 75, 100, 0, 0, out _, "town:stack")!.Heard = true;
        var named = second.Accept(war, "Stack", "Shek Kingdom", "", "dustlife", 60, 101, 0, 0, out _, "town:stack");
        Assert.NotNull(named);
        Assert.True(named.Heard);
        Assert.Same(named, Assert.Single(second.Items));
    }
}
