using LivingWasteland.MeitouMod;
using Xunit;

// Roadmap 2.135 item 2: what a local says about their own town's hardship, from PZA's Supply Lines.
public sealed class EconomyTalkRulesTests
{
    static readonly TownHardship Fine = new(false, 1, 0, 1, null);

    [Fact]
    public void A_town_doing_fine_has_nothing_to_say() => Assert.Null(EconomyTalkRules.Topic(Fine));

    [Fact]
    public void The_worst_hardship_is_the_one_talked_about()
    {
        var everything = new TownHardship(true, 0.2, 0.9, 2.1, "iron");
        Assert.Equal("siege", EconomyTalkRules.Topic(everything));
        Assert.Equal("hungry", EconomyTalkRules.Topic(everything with { Besieged = false }));
        Assert.Equal("dear food", EconomyTalkRules.Topic(everything with { Besieged = false, Fed = 1 }));
        Assert.Equal("short of iron", EconomyTalkRules.Topic(Fine with { ScarceGood = "iron" }));
    }

    [Theory]
    [InlineData(0.69, 0, 1, "hungry")]
    [InlineData(0.7, 0, 1, null)]
    [InlineData(1, 0.6, 1, "dear food")]
    [InlineData(1, 0.59, 1.59, null)]
    [InlineData(1, 0, 1.6, "dear food")]
    public void Thresholds(double fed, double foodShort, double price, string? topic) =>
        Assert.Equal(topic, EconomyTalkRules.Topic(Fine with { Fed = fed, FoodShort = foodShort, FoodPrice = price }));

    [Fact]
    public void Only_sieges_and_hunger_come_before_news_from_the_roads()
    {
        Assert.True(EconomyTalkRules.Serious("siege"));
        Assert.True(EconomyTalkRules.Serious("hungry"));
        Assert.False(EconomyTalkRules.Serious("dear food"));
        Assert.False(EconomyTalkRules.Serious("short of arms"));
    }

    [Fact]
    public void A_good_we_dont_talk_about_is_no_topic()
    {
        Assert.Null(EconomyTalkRules.Topic(Fine with { ScarceGood = "contraband" }));
        Assert.Null(EconomyTalkRules.Topic(Fine with { ScarceGood = "labour" }));
    }

    [Theory]
    [InlineData("siege")]
    [InlineData("hungry")]
    [InlineData("dear food")]
    [InlineData("short of materials")]
    public void Every_topic_has_lines_and_short_lines_name_the_good(string topic)
    {
        var lines = Enumerable.Range(0, 12).Select(r => EconomyTalkRules.Line(topic, (ulong)r)).ToHashSet();
        Assert.True(lines.Count >= 2);
        Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l)));
        if (topic.StartsWith("short of")) Assert.All(lines, l => Assert.Contains("{1}", l));
        Assert.All(lines, l => Assert.DoesNotContain("\u2014", l));
    }
}
