using LivingWasteland.MeitouMod;
using Xunit;

public sealed class TownRemarkRulesTests
{
    static HashSet<string> All(Func<ulong, string?> line) => Enumerable.Range(0, 24).Select(r => line((ulong)r)).OfType<string>().ToHashSet();

    [Fact]
    public void A_serious_bounty_gets_a_sharper_line_than_a_minor_one()
    {
        Assert.Contains("They let you out? After what you did?", All(r => TownRemarkRules.Released("Dust Bandits", false, TownRemarkRules.Serious, 1, r)));
        Assert.DoesNotContain("They let you out? After what you did?", All(r => TownRemarkRules.Released("Dust Bandits", false, TownRemarkRules.Serious - 1, 1, r)));
        Assert.Contains("Learned your lesson, I hope.", All(r => TownRemarkRules.Released("Dust Bandits", true, 100, 1, r)));
    }

    [Fact]
    public void Bail_and_a_served_sentence_are_told_apart()
    {
        var bailed = All(r => TownRemarkRules.Released("Dust Bandits", true, 5000, 1, r));
        Assert.All(bailed, line => Assert.DoesNotContain("thrown away the key", line));
        Assert.Contains("Bought your way out. Must be nice.", bailed);
        Assert.Contains("Thanks for the bail. I owe you one.", All(r => TownRemarkRules.WalkedFree(true, r)));
        Assert.DoesNotContain("Thanks for the bail. I owe you one.", All(r => TownRemarkRules.WalkedFree(false, r)));
    }

    [Fact]
    public void A_second_stay_in_the_same_cells_is_noticed_whatever_the_bounty()
    {
        var again = All(r => TownRemarkRules.Released("Dust Bandits", false, 100, 2, r));
        Assert.Contains("You again? We should put your name on the cell door.", again);
        Assert.DoesNotContain("Learned your lesson, I hope.", again);
        Assert.Contains("Again? Okran's patience is long. Ours isn't.", All(r => TownRemarkRules.Released("The Holy Nation", false, 100, 3, r)));
    }

    [Fact]
    public void A_faction_has_its_own_line_some_of_the_time()
    {
        var holy = All(r => TownRemarkRules.Released("The Holy Nation", false, 5000, 1, r));
        Assert.Contains("Okran may forgive you. I won't.", holy);
        Assert.Contains(holy, line => !line.Contains("Okran", StringComparison.Ordinal));
        Assert.DoesNotContain("Okran may forgive you. I won't.", All(r => TownRemarkRules.Released("United Cities", false, 5000, 1, r)));
    }

    [Fact]
    public void A_bounty_payout_is_remarked_by_who_was_brought_in_and_how_much()
    {
        Assert.Contains("You brought in Peel? I'll be telling everyone.", All(r => TownRemarkRules.BountyPaid("Dust Bandits", "Peel", false, 2000, r)));
        var said = Enumerable.Range(0, 600).Select(r => TownRemarkRules.BountyPaid("United Cities", null, false, 2000, (ulong)r)).ToList();
        Assert.InRange(said.Count(l => l == "Another one for the Cities' cages."), 30, 110);   // one of nine lines, not one of four
        Assert.Equal(9, said.Distinct().Count());                                               // three Cities lines and six others
        Assert.Contains("One less on the roads.", All(r => TownRemarkRules.BountyPaid("United Cities", null, false, 2000, r)));
        Assert.Contains("Bringing in bodies now? Charming.", All(r => TownRemarkRules.BountyPaid("Dust Bandits", null, true, 2000, r)));
        Assert.DoesNotContain("Bringing in bodies now? Charming.", All(r => TownRemarkRules.BountyPaid("Dust Bandits", null, false, 2000, r)));
        Assert.All(All(r => TownRemarkRules.BountyPaid("Dust Bandits", "Peel", true, TownRemarkRules.Fortune, r)),
            line => Assert.DoesNotContain("Peel", line));
        Assert.All(All(r => TownRemarkRules.BroughtInLater("Peel", r)), line => Assert.Contains("Peel", line));
    }

    [Theory]
    [InlineData("Retreated", " They turned back.", true)]
    [InlineData("Defeated", " They were beaten.", true)]
    [InlineData("WonWithOpenDefences", " They got in.", true)]
    [InlineData("AssaultTimedOut", " They turned back.", true)]
    [InlineData("NoAssault", "", false)]
    [InlineData(null, "", false)]
    public void Raid_endings_have_a_shout_and_a_rumour_ending(string? outcome, string rumour, bool shout)
    {
        Assert.Equal(rumour, TownRemarkRules.RumourEnding(outcome));
        Assert.Equal(shout, outcome is not null && TownRemarkRules.RaiderShout(outcome, 0) is not null);
    }

    [Theory]
    [InlineData("bounty paid", "quiet", true)]
    [InlineData("bounty paid", "noticed", true)]
    [InlineData("bounty paid", "wanted", false)]
    [InlineData("brought in", "hunted", false)]
    [InlineData("released", "hunted", true)]
    public void Praise_is_not_said_by_a_town_hunting_the_squad(string topic, string tier, bool fits) =>
        Assert.Equal(fits, TownRemarkRules.Fits(topic, tier));
}
