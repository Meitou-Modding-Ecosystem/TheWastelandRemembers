using LivingWasteland.MeitouMod;
using Xunit;

public class ExileRulesTests
{
    [Fact]
    public void About_a_third_of_exiles_hold_it()
    {
        Assert.Equal(330, Enumerable.Range(0, 1000).Count(i => ExileRules.HoldsIt((ulong)i)));
    }

    [Fact]
    public void Gangs_are_picked_by_weight_and_none_without_any()
    {
        Assert.Null(ExileRules.Pick([], 5));
        Assert.Null(ExileRules.Pick([("a", 0), ("b", -3)], 5));
        (string, int)[] two = [("a", 1), ("b", 0), ("c", 3)];
        Assert.Equal(["a", "c", "c", "c", "a"], Enumerable.Range(0, 5).Select(i => ExileRules.Pick(two, (ulong)i)));
    }

    [Fact]
    public void Only_those_who_rob_for_a_living_are_for_hire()
    {
        Assert.True(ExileRules.ForHire("200-gamedata.base"));
        Assert.False(ExileRules.ForHire("1233-gamedata.base"));
        Assert.False(ExileRules.ForHire(null));
    }

    // "Farmstead" holds an "arm", "Leggett" a "leg": neither was lost
    [Theory]
    [InlineData("Farmstead")]
    [InlineData("Old Legacy")]
    [InlineData("Screwtown")]
    public void What_they_say_goes_by_the_exile_whatever_the_town_is_called(string town)
    {
        for (int key = 0; key < 4; key++)
            Assert.Contains(BarkLines.Rival(ExileRules.Grudge(town), 0, 0, key), new[] { "You threw me out. I've come to return the favour.", "Remember me? You showed me the gate." });
    }
}
