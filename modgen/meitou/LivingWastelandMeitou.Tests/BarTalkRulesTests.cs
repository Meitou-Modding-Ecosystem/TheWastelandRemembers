using LivingWasteland.MeitouMod;
using Xunit;

public class BarTalkRulesTests
{
    [Fact]
    public void A_cell_is_not_a_bar()
    {
        Assert.False(BarTalkRules.Listens(imprisoned: true));   // #2207: a jailed player was told shopping tips by pen-mates
        Assert.False(BarTalkRules.Speaks(imprisoned: true));
        Assert.True(BarTalkRules.Listens(imprisoned: false));
        Assert.True(BarTalkRules.Speaks(imprisoned: false));
    }
}
