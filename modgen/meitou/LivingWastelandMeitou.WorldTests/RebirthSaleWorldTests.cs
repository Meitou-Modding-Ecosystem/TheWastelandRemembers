using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Xunit;

[Collection("settings")]
public sealed class RebirthSaleWorldTests
{
    [Fact]
    public void Rebirths_sale_guard_applies_to_the_rebirth_site_only()
    {
        var rebirth = W.Rec("18921-Newwworld.mod", FcsRecordType.Town, "Rebirth");
        var other = W.Rec("other-town", FcsRecordType.Town, "Other Holy Nation Town");
        var at = new Vector3(0, 150, 0);
        var away = at + Vector3.UnitX * 4000;
        var data = W.Data([rebirth, other],
            [new TownPlacement("rebirth-placement", rebirth.StringId, at, null),
             new TownPlacement("other-placement", other.StringId, away, null)]);
        using var world = W.World();
        LwState.Register(world, new LwState { Data = data });
        var boss = W.Spawn(world, "Rebirth buyer", W.Bandits, at);
        var guard = W.Spawn(world, "Holy Nation guard", W.Bandits, away);
        var patrol = W.Spawn(world, "Holy Nation patrol", W.Bandits, away * 10);
        world.RunTicks(1);

        Assert.True(LwMod.AtRebirth(world, boss));
        Assert.False(LwMod.AtRebirth(world, guard));
        Assert.False(LwMod.AtRebirth(world, patrol));
    }
}
