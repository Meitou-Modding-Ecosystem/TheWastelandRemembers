using LivingWasteland.MeitouMod;
using Xunit;

// Roadmap 2.198 (Meitou #4193, 2026-12-28): one gate guard said 12 of our lines in six minutes, as a believer, a doubter and an outlaw's sibling.
public class OwnVoiceTests
{
    [Fact]
    public void The_talk_conditions_value_says_who_may_say_it()
    {
        Assert.Equal((false, 0, 0), VoiceMemory.Asks(1));
        Assert.Equal((true, 0, 0), VoiceMemory.Asks(2));
        Assert.Equal((true, 1, 2), VoiceMemory.Asks(212));
        Assert.Equal((false, 2, 2), VoiceMemory.Asks(221));
    }

    [Fact]
    public void Somebody_who_has_spoken_rests_and_nobody_else_does()
    {
        var v = new VoiceMemory();
        Assert.True(v.Rested("23", "Lay Guard", 11));
        v.Spoke("23", "Lay Guard", 11);
        Assert.False(v.Rested("23", "Lay Guard", 11));
        Assert.False(v.Rested("23", "Lay Guard", 12.9));
        Assert.True(v.Rested("23", "Lay Guard", 11 + VoiceMemory.RestHours));
        Assert.True(v.Rested("24", "Lay Guard", 11.1));
        Assert.True(v.Rested("23", "Holy Farmer", 11.1));                // the id went to somebody else
        Assert.True(v.Rested("23", "Lay Guard", 10));                   // the clock went back
        for (int i = 0; i < 2000; i++) v.Spoke($"{i}", "Citizen", 20 + i);
        Assert.False(v.Rested("1999", "Citizen", 2019));
    }

    [Fact]
    public void Everybody_keeps_one_secret_or_none_and_the_kinds_come_out_even()
    {
        var v = new VoiceMemory();
        var counts = new int[3];
        for (int i = 0; i < 3000; i++)
        {
            int secret = v.SecretOf($"actor:{i}", 2);
            Assert.Equal(secret, v.SecretOf($"actor:{i}", 2));
            counts[secret]++;
        }
        Assert.All(counts, c => Assert.InRange(c, 800, 1200));
    }

    [Fact]
    public void A_secret_told_stays_theirs_and_only_lasting_people_are_saved()
    {
        var v = new VoiceMemory();
        int other = 3 - Math.Max(1, v.SecretOf("actor:7", 2));
        v.Told("actor:7", other);
        v.Told("12|Lay Guard", 1);
        Assert.Equal(other, v.SecretOf("actor:7", 2));
        Assert.Equal([("actor:7", other)], v.Kept);
        for (int i = 0; i < 3000; i++) v.Told($"actor:{i + 100}", 1);
        Assert.InRange(v.Kept.Count(), 900, 1000);
    }
}
