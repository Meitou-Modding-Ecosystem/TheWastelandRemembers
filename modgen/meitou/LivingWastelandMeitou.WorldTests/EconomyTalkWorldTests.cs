using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Xunit;

// Roadmap 2.135 item 2 (PZA's Supply Lines, its EconomyApi read 2026-12-20): asked for news, a local talks about their own town's siege,
// hunger, dear food or a good the shops can't get, read through SupplyLinesLink (bound to a stand-in here). Nothing without Supply Lines.
[Collection("settings")]
public sealed class EconomyTalkWorldTests
{
    static readonly Vector3 Here = new(10000, 150, 10000);

    /// <summary>A town of faction 60-t at <see cref="Here"/>, a local in it and a Supply Lines stand-in giving <paramref name="hardship"/> for its node.</summary>
    static string? Asked(TownHardship? hardship, int asks = 1, double hoursBetween = 0, Func<string?, string>? word = null,
        Action<NewsSystem>? before = null)
    {
        bool news = LwMod.Settings.OtherModsNews;
        try
        {
            LwMod.Settings.OtherModsNews = true;
            var town = W.Rec("t-market", FcsRecordType.Town, "Market");
            town.Ints["type"] = (int)Meitou.Data.Gameplay.TownType.Town;
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var data = W.Data([town], [new TownPlacement("home-market", town.StringId, Here, null)]);
            SupplyLinesLink.Bind(node => node == "town:home-market" ? hardship : null, word: word);
            var system = new NewsSystem(data);
            using var world = W.World(new LwDeedsSystem([], data), system);
            W.Spawn(world, "Leaf", W.Player, Here + Vector3.UnitZ * 3);
            var speaker = W.Spawn(world, "Ruka", W.Bandits, Here + Vector3.UnitX);
            world.GameHours = 150;
            world.RunTicks(2);
            var barks = (System.Collections.IDictionary)typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
            before?.Invoke(system);
            string? said = null;
            for (int k = 0; k < asks; k++)
            {
                barks.Clear();
                world.GameHours += hoursBetween;
                system.AnswerAsk(world, speaker);
                said = barks.Contains(speaker) ? barks[speaker]!.ToString() : null;
            }
            return said;
        }
        finally
        {
            LwMod.Settings.OtherModsNews = news;
            SupplyLinesLink.Reset();
        }
    }

    [Theory]
    [InlineData(true, 1, 0, 1, null, "siege|army")]
    [InlineData(false, 0.3, 0, 1, null, "hungry")]
    [InlineData(false, 1, 0, 2, null, "food|bite")]
    [InlineData(false, 1, 0, 1, "iron", "iron")]
    public void A_local_talks_about_their_towns_hardship(bool besieged, double fed, double foodShort, double price, string? good, string words)
    {
        string? said = Asked(new TownHardship(besieged, fed, foodShort, price, good));
        Assert.NotNull(said);
        Assert.Contains(words.Split('|'), w => said.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Nothing_is_said_of_a_town_doing_fine_or_without_supply_lines()
    {
        foreach (var said in new[] { Asked(new TownHardship(false, 1, 0, 1, null)), Asked(null) })
            Assert.True(said is null || !said.Contains("hungry", StringComparison.OrdinalIgnoreCase) && !said.Contains("siege"));
    }

    [Fact]
    public void A_topic_is_said_once_per_town_every_twelve_hours()
    {
        var hungry = new TownHardship(false, 0.3, 0, 1, null);
        Assert.DoesNotContain("hungry", Asked(hungry, asks: 2, hoursBetween: 1) ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("hungry", Asked(hungry, asks: 2, hoursBetween: 13) ?? "", StringComparison.OrdinalIgnoreCase);
    }

    // Supply Lines' EconomyApi version 9: a caravan bound for a place the squad hasn't found. It marks the caravan as it answers, so it is
    // asked only when the line is said.
    const string Caravan = "A caravan set out from here with food. Bound for some place I'd wager you've never seen.";

    [Fact]
    public void Someone_asked_for_news_tells_of_a_caravan_bound_for_an_unknown_place()
    {
        var asked = new List<string?>();
        Assert.Contains(Caravan, Asked(null, word: node => { asked.Add(node); return Caravan; }) ?? "");
        Assert.Equal(["town:home-market"], asked);
        Assert.DoesNotContain(Caravan, Asked(null, word: _ => "") ?? "");
    }

    [Fact]
    public void A_siege_and_news_the_squad_has_not_heard_come_before_the_caravan()
    {
        int asked = 0;
        string Word(string? node) { asked++; return Caravan; }
        Assert.DoesNotContain(Caravan, Asked(new TownHardship(true, 1, 0, 1, null), word: Word) ?? "");
        void Tell(NewsSystem news) => Assert.True(news.Report("rumour", "Market", "", "The well has gone sour", 50, "test"));
        Assert.Contains("well has gone sour", Asked(null, word: Word, before: Tell));
        Assert.Equal(0, asked);                                              // not said, so no caravan was marked for nothing
        Assert.Contains(Caravan, Asked(null, asks: 2, word: Word, before: Tell) ?? "");
        Assert.Equal(1, asked);
    }
}
