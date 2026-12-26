using System.IO;
using LivingWasteland.MeitouMod;
using Xunit;

public class NewsBoardTests
{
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
    [InlineData("A supply caravan carrying food.cactus near Till was raided (4 lost).", "A supply caravan carrying cactus near Till was raided (4 lost).")]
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
}
