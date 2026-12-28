using System;
using System.Linq;
using LivingWasteland.MeitouMod;
using Xunit;

public class PursuitWinRulesTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(900, 450)]
    [InlineData(1_000_000, 5000)]
    [InlineData(-50, 0)]
    public void A_party_that_wins_takes_half_the_cats_and_5000_at_most(long cats, long taken) => Assert.Equal(taken, BarkLines.Share(cats));

    [Fact]
    public void They_bring_up_the_last_time_only_when_there_was_one()
    {
        string[] All(Func<int, string> say) => Enumerable.Range(0, 12).Select(say).Distinct().ToArray();
        foreach (bool crew in new[] { true, false })
        {
            var first = All(k => BarkLines.Won(crew, "Squin", k, 0, 0));
            var again = All(k => BarkLines.Won(crew, "Squin", k, 1, 0));
            var back = All(k => BarkLines.Won(crew, "Squin", k, 0, 1));
            Assert.Empty(first.Intersect(again).Concat(first.Intersect(back)).Concat(again.Intersect(back)));
            Assert.All(first.Concat(again).Concat(back), l => Assert.DoesNotContain("{", l));
        }
        foreach (var opening in new Func<int, int, int, string>[] { (k, w, l) => BarkLines.Crew("Squin", k, w, l), (k, w, l) => BarkLines.Reprisal("Kestrel", k, w, l) })
            Assert.Empty(All(k => opening(k, 0, 0)).Intersect(All(k => opening(k, 1, 0)).Concat(All(k => opening(k, 0, 1)))));
        Assert.Empty(All(k => BarkLines.Leaving(k, 0)).Intersect(All(k => BarkLines.Leaving(k, 5))));
    }

    [Fact]
    public void A_siege_counts_until_it_is_broken_the_town_falls_or_three_days_pass()
    {
        NewsBoard Board() { var b = new NewsBoard(); b.Accept("siege-began", "Stack", "The Holy Nation", "", "pza.dustlife", 60, 100, 0, 0, out _, "town:stack"); return b; }
        var open = Board();
        Assert.Equal(("The Holy Nation", "Stack"), Assert.Single(open.Sieges(110)));
        Assert.Empty(open.Sieges(100 + NewsBoard.SiegeHours + 1));
        Assert.Empty(open.Sieges(110, _ => false));
        open.Accept("siege-broken", "Squin", "", "", "pza.dustlife", 60, 120, 0, 0, out _, "town:squin");
        Assert.Single(open.Sieges(121));                                       // another town's siege
        foreach (var end in new[] { "siege-broken", "town-fell" })
        {
            var board = Board();
            board.Accept(end, "Stack", "The Holy Nation", "", "pza.dustlife", 60, 120, 0, 0, out _, "town:stack");
            Assert.Empty(board.Sieges(121));
            board.Accept("siege-began", "Stack", "United Cities", "", "pza.dustlife", 60, 130, 0, 0, out _, "town:stack");
            Assert.Equal("United Cities", Assert.Single(board.Sieges(131)).Faction);
        }
        var nameless = new NewsBoard();
        nameless.Accept("siege-began", "Stack", "", "", "x", 60, 100, 0, 0, out _);
        Assert.Empty(nameless.Sieges(101));
    }

    [Fact]
    public void A_crew_that_robs_nobody_does_not_speak_of_pockets()
    {
        for (int key = 0; key < 12; key++)
            Assert.DoesNotContain("pockets", BarkLines.Won(crew: true, "Squin", key, 0, 0, rob: false));
        Assert.Contains(Enumerable.Range(0, 12), key => BarkLines.Won(crew: true, "Squin", key, 0, 0).Contains("pockets"));
    }
}
