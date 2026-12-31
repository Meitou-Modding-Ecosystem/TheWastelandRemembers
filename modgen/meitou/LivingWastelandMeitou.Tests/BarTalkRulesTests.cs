using LivingWasteland.MeitouMod;
using Xunit;

public class BarTalkRulesTests
{
    [Fact]
    public void A_cell_is_not_a_bar()
    {
        Assert.False(BarTalkRules.Listens(held: true));   // #2207: a jailed player was told shopping tips by pen-mates
        Assert.False(BarTalkRules.Speaks(imprisoned: true));
        Assert.True(BarTalkRules.Listens(held: false));
        Assert.True(BarTalkRules.Speaks(imprisoned: false));
    }

    [Fact]
    public void An_old_scar_is_not_brought_up_every_time_the_squad_comes_home()
    {
        Assert.True(BarTalkRules.OldScarDue(100, null));
        Assert.False(BarTalkRules.OldScarDue(108, 100));
        Assert.True(BarTalkRules.OldScarDue(172, 100));
        Assert.True(BarTalkRules.OldScarDue(50, 100));     // an older save was loaded
    }
}
