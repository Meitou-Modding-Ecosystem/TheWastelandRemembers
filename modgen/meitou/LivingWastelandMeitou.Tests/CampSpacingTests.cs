using LivingWasteland.MeitouMod;
using Xunit;

// The by play test: Gaffer Marrowbone's and Hodd Crake's camps 30 m apart fought off screen; the loser's camp was made again on the spot
// and they fought again, about 120 times each.
public class CampSpacingTests
{
    [Fact]
    public void A_camp_keeps_a_kilometre_from_other_camps()
    {
        var others = new List<(float X, float Z)> { (-16151, -131522) };
        Assert.False(CampRules.ApartFrom(others, -16322, -131291));    // the two camps in the log
        Assert.True(CampRules.ApartFrom(others, -16151 + 10001, -131522));
        Assert.True(CampRules.ApartFrom([], 0, 0));
    }

    [Fact]
    public void A_camp_wiped_out_this_session_regroups_for_a_day()
    {
        var lostAt = new Dictionary<int, double>();
        Assert.True(CampRules.MayRemake(lostAt, justLost: false, 7, 10));          // new, or dropped by a loaded save: at once
        Assert.False(CampRules.MayRemake(lostAt, justLost: true, 7, 50));          // seen, then gone: wait
        Assert.False(CampRules.MayRemake(lostAt, justLost: false, 7, 60));
        Assert.True(CampRules.MayRemake(lostAt, justLost: false, 7, 50 + CampRules.Regroup));
        Assert.True(CampRules.MayRemake(lostAt, justLost: false, 7, 80));          // the wait is over
    }
}
