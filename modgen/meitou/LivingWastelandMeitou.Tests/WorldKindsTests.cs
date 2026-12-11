using LivingWasteland.MeitouMod;
using Xunit;

public class WorldKindsTests
{
    [Fact]
    public void The_same_kind_can_fit_one_role_and_fail_another()
    {
        Assert.False(WorldKinds.CanShareNews("Renamed Fogmen", "18893-rebirth.mod"));
        Assert.False(WorldKinds.HoldsGrudges("Renamed Fogmen", "18893-rebirth.mod", null, "unknown"));
        Assert.False(WorldKinds.KeepsLaw("Fishmen"));
        Assert.False(WorldKinds.HoldsGrudges("Western Hive", null, "Hive Worker Drone", "unknown"));
        Assert.True(WorldKinds.HoldsGrudges("Hive Diaspora", null, "Hive Worker Drone", "unknown"));
        Assert.True(WorldKinds.CanShareNews("Hive Diaspora"));
        Assert.False(WorldKinds.CanBargainInWords("96351-Dialogue.mod"));
        Assert.True(WorldKinds.CanBargainInWords("regular-hiver"));
        Assert.False(WorldKinds.CanOfferWork("Starving Vagrant"));
        Assert.True(WorldKinds.CanOfferWork("Slave Trader"));
        Assert.Equal(300, WorldKinds.LookoutRange("Fogmen"));
    }
}
