using LivingWasteland.MeitouMod;
using Xunit;

// A captive asked for news answers in their own people's voice; a Hive Queen screams (play test of bg: the Queen spoke a plain line).
public class CaptiveTalkTests
{
    [Fact]
    public void Each_captive_answers_in_their_own_voice()
    {
        Assert.Equal("EEEEEH!", CaptiveTalk.Line("96351-Dialogue.mod", "Bloodraiders", 0));
        Assert.Equal("EEEEEH!", CaptiveTalk.Line("57334-Newwworld.mod", null, 3));
        Assert.Contains("sisters", CaptiveTalk.Line("x", "Flotsam Ninjas", 0));
        foreach (var ninjas in new[] { "Sand Ninjas", "Shinobi Thieves", "Trade Ninjas" })      // only the Flotsam Ninjas are a sisterhood
            for (ulong roll = 0; roll < 6; roll++) Assert.DoesNotContain("sisters", CaptiveTalk.Line("x", ninjas, roll));
        Assert.Contains("Okran", CaptiveTalk.Line("x", "The Holy Nation", 0));
        Assert.Contains("Shek", CaptiveTalk.Line("x", "Shek Kingdom", 0));
        Assert.Contains("Hungry", CaptiveTalk.Line("x", "Cannibals", 0));
        Assert.DoesNotContain("Hrrh", CaptiveTalk.Line("x", "Cannibal Hunters", 0));      // people who hunt cannibals, not cannibals
        Assert.Contains("unit", CaptiveTalk.Line("x", "Skin Bandits", 1));
        Assert.Equal("Open the cage and I might remember something.", CaptiveTalk.Line("x", "Some Mod's Faction", 5));
        Assert.Equal("Open the cage and I might remember something.", CaptiveTalk.Line(null, null, 0));
    }
}
