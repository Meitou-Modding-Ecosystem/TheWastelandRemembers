using LivingWasteland.MeitouMod;
using Xunit;
using Kind = LivingWasteland.MeitouMod.CageBeastRules.Kind;

public sealed class CageBeastRulesTests
{
    [Theory]
    [InlineData("4-CageBeastMobile.mod", Kind.Slavers)]
    [InlineData("35-CageBeastMobile.mod", Kind.Guild)]
    [InlineData("36-CageBeastMobile.mod", Kind.Hunt)]
    [InlineData("37-CageBeastMobile.mod", Kind.Herd)]
    [InlineData("38-CageBeastMobile.mod", Kind.None)]          // the player's own start crew: nothing to say to themselves
    [InlineData("1234-gamedata.base", Kind.None)]
    [InlineData(null, Kind.None)]
    public void A_caravan_is_known_by_its_template(string? template, Kind kind) => Assert.Equal(kind, CageBeastRules.Of(template));

    [Fact]
    public void Only_slavers_and_the_Guild_carry_prisoners_who_speak()
    {
        Assert.Equal(Kind.SlaveCage, CageBeastRules.Caged(Kind.Slavers));
        Assert.Equal(Kind.GuildCage, CageBeastRules.Caged(Kind.Guild));
        Assert.Equal(Kind.None, CageBeastRules.Caged(Kind.Hunt));
        Assert.Equal(Kind.None, CageBeastRules.Caged(Kind.Herd));
    }

    [Fact]
    public void Its_cages_are_known_by_the_mod_id()
    {
        Assert.True(CageBeastRules.IsCage("project.cagebeast.mobile:1042:3"));
        Assert.False(CageBeastRules.IsCage("cage-the-hub-12"));
        Assert.False(CageBeastRules.IsCage(null));
    }

    [Fact]
    public void One_remark_a_day()
    {
        Assert.True(CageBeastRules.Due(-1, 5));
        Assert.False(CageBeastRules.Due(10, 10 + CageBeastRules.Quiet - 0.1));
        Assert.True(CageBeastRules.Due(10, 10 + CageBeastRules.Quiet));
    }

    [Fact]
    public void Every_kind_that_speaks_has_lines_and_any_roll_picks_one()
    {
        foreach (var kind in Enum.GetValues<Kind>().Where(k => k != Kind.None))
        {
            Assert.NotEmpty(CageBeastRules.All(kind));
            foreach (int roll in new[] { 0, 1, 7, -3, int.MinValue, int.MaxValue })
                Assert.Contains(CageBeastRules.Line(kind, roll), CageBeastRules.All(kind));
        }
        Assert.Equal("", CageBeastRules.Line(Kind.None, 3));
    }
}
