using LivingWasteland.MeitouMod;
using Xunit;

public class WorldKindsTests
{
    [Fact]
    public void The_same_kind_can_fit_one_role_and_fail_another()
    {
        Assert.False(WorldKinds.CanShareNews("Renamed Fogmen", "18893-rebirth.mod"));
        Assert.False(WorldKinds.HoldsGrudges("Renamed Fogmen", "18893-rebirth.mod", null, "unknown"));
        Assert.False(WorldKinds.CanShareNews("Shrieking Bandits"));
        Assert.False(WorldKinds.CanShareNews("Renamed machines", "42085-rebirth.mod"));
        Assert.True(WorldKinds.Wordless("41587-rebirth.mod"));                 // a Fogman
        Assert.False(WorldKinds.Wordless(null));
        Assert.False(WorldKinds.KeepsLaw("Fishmen"));
        Assert.False(WorldKinds.KeepsLaw("Painted Tribe"));
        Assert.False(WorldKinds.KeepsLaw("Blood Butcher Tribe"));
        Assert.False(WorldKinds.HoldsGrudges("Hive Colony", "18000-gamedata.base", "Hive Worker Drone", "unknown"));
        Assert.False(WorldKinds.HoldsGrudges("Western Hive", null, "Hive Worker Drone", "unknown"));
        Assert.True(WorldKinds.HoldsGrudges("Hive Diaspora", null, "Hive Worker Drone", "unknown"));
        Assert.True(WorldKinds.CanShareNews("Hive Diaspora"));
        Assert.False(WorldKinds.CanBargainInWords("96351-Dialogue.mod"));
        Assert.True(WorldKinds.CanBargainInWords("regular-hiver"));
        Assert.False(WorldKinds.CanOfferWork("Starving Vagrant"));
        Assert.True(WorldKinds.CanOfferWork("Slave Trader"));
        Assert.Equal(300, WorldKinds.LookoutRange("Fogmen"));
    }

    /// <summary>Races of Children of Kenshi 0.1.1, who also stand in Dust Bandit, Starving Bandit and cannibal squads.</summary>
    [Theory]
    [InlineData("Greenlander Child", true)]
    [InlineData("Shek Child", true)]
    [InlineData("Hive Soldier South Juvenile", true)]
    [InlineData("Hatchling", true)]
    [InlineData("Greenlander", false)]
    [InlineData("Hive Prince", false)]
    [InlineData(null, false)]
    public void No_child_is_made_a_rival(string? race, bool child)
    {
        Assert.Equal(child, WorldKinds.IsChild(race));
        Assert.Equal(!child, WorldKinds.HoldsGrudges("Dust Bandits", null, race, "unknown"));
    }

    [Theory]
    [InlineData(34, false)]   // a new game: day 1, 10:00
    [InlineData(36, false)]   // noon
    [InlineData(48, true)]    // midnight
    [InlineData(47, true)]    // 23:00, sunset
    [InlineData(52.9, true)]  // just before sunrise
    [InlineData(53, false)]   // 05:00, sunrise
    [InlineData(46.9, false)] // just before sunset
    public void Night_runs_from_sunset_at_23_to_sunrise_at_5(double gameHours, bool night) =>
        Assert.Equal(night, WorldKinds.IsNight(gameHours));

    [Fact]
    public void Either_skill_popup_mod_makes_the_skill_notices_stand_down()
    {
        Assert.Equal("Level Up Notify", WorldKinds.SkillPopupMod(["Meitou.Simulation", "LevelUpNotify"]));
        Assert.Equal("Skill Level Up Info", WorldKinds.SkillPopupMod([null, "MeitouSkillLevelUpInfo"]));
        Assert.Null(WorldKinds.SkillPopupMod(["LivingWastelandMeitou", "SparringMeitou"]));
    }
}
