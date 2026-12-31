using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>PZA's Composer link (ComposerLink.cs): what a party is to the story, and how long it can be kept waiting.</summary>
public class BeatRulesTests
{
    [Fact]
    public void Only_a_rival_with_a_history_is_the_climax()
    {
        const double fromPeak = 64;                                      // the Composer's peak on normal: three quarters of its 85
        Assert.True(BeatRules.Crew < fromPeak && BeatRules.Reprisal < fromPeak);
        for (int returns = 0; returns < 3; returns++) Assert.True(BeatRules.Rival(returns, 0, false) < fromPeak);
        Assert.True(BeatRules.Rival(3, 0, false) >= fromPeak);
        Assert.True(BeatRules.Rival(0, 1, false) >= fromPeak);
        Assert.True(BeatRules.Rival(0, 0, true) is >= fromPeak and <= 85);
    }

    [Fact]
    public void Asking_again_is_the_same_question()
    {
        Assert.Equal(BeatRules.Ask(PartyClaims.Crew("Squin", 10)), BeatRules.Ask(PartyClaims.Crew("Squin", 11.5)));
        Assert.NotEqual(BeatRules.Ask(PartyClaims.Crew("Squin", 10)), BeatRules.Ask(PartyClaims.Crew("Stack", 10)));
        Assert.Equal("rival:Hollin: the Unbowed", BeatRules.Ask(PartyClaims.Rival("Hollin: the Unbowed")));
    }

    [Fact]
    public void Nobody_is_kept_waiting_for_good_and_an_old_wait_is_no_wait()
    {
        Assert.False(BeatRules.Overdue(100 + BeatRules.LongestWait - 1, 100));
        Assert.True(BeatRules.Overdue(100 + BeatRules.LongestWait, 100));
        Assert.False(BeatRules.Stale(100 + BeatRules.LongestWait, 100));
        Assert.True(BeatRules.Stale(100 + BeatRules.LongestWait * 3, 100));
        Assert.True(BeatRules.Stale(90, 100));                           // an earlier save was loaded
    }
}
