using LivingWasteland.MeitouMod;
using Xunit;

// Player logs (#2957, Meitou 0.35): 49 "took Blueprints (armour) x1" lines in a row, and the whole outlaw roster logged again on each of
// 11 loads (280 lines). Meitou loads the mod afresh with each save, so a static memory of what was logged starts empty every time.
public class LogNoiseWorldTests
{
    [Fact]
    public void The_same_goods_taken_again_and_again_are_counted_not_logged_each_time()
    {
        var thefts = new TheftsSystem();
        var lines = Enumerable.Range(0, 49).Select(i => thefts.TakeLine("Black Scratch", "Blueprints (armour)", 1, 1000, 10 + i * 0.01))
            .Where(l => l is not null).ToList();
        Assert.Equal(5, lines.Count);                                     // the first, then at 10, 20, 30, 40 (the old code: 49)
        Assert.Contains("40 times in a row", lines[^1]);
        Assert.NotNull(thefts.TakeLine("Black Scratch", "Hemp", 1, 50, 10.6));          // other goods: a line of their own
        Assert.NotNull(thefts.TakeLine("Black Scratch", "Hemp", 1, 50, 12));            // an hour later: a new take
    }

    [Fact]
    public void The_outlaw_roster_is_one_line_after_a_load_and_a_line_per_change_after_it()
    {
        var reported = new Dictionary<(int Index, string Name), int>();
        (int, string, int)[] roster = [(0, "Ysolde Gorehollow", 1), (1, "Veldt Harrow", 4), (2, "Teshin Ro", 2)];
        var first = LwSystem.OutlawLines(reported, roster, 22.3);
        Assert.Single(first);
        Assert.Contains("Veldt Harrow is licking wounds", first[0]);
        Assert.Empty(LwSystem.OutlawLines(reported, roster, 22.4));
        roster[1] = (1, "Veldt Harrow", 1);
        Assert.Equal(["outlaw news: Veldt Harrow is raiding (day 22.5)"], LwSystem.OutlawLines(reported, roster, 22.5));
    }
}
