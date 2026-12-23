using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Xunit;

/// <summary>Talk about a boss stays near the boss's home; out to twice that, only the garbled version (content/x_far_news.json,
/// the far_place condition) is said.</summary>
[Collection("settings")]
public sealed class FarNewsWorldTests
{
    [Fact]
    public void A_speaker_is_near_far_or_beyond_a_town_by_the_news_range()
    {
        var locals = W.Rec("locals", FcsRecordType.Faction, "Locals");
        var market = W.Rec("market", FcsRecordType.Town, "Market");
        market.Ints["type"] = 2;
        market.References["faction"] = [new("locals", 0, 0, 0)];
        var at = new Vector3(0, 150, 0);
        var data = W.Data([locals, market], [new TownPlacement("market-placement", "market", at, null)]);
        var world = W.World();
        var state = new LwState { Data = data };
        LwState.Register(world, state);
        var near = W.Spawn(world, "Near", W.Bandits, at + Vector3.UnitX * 5 * CampRules.Km);
        var far = W.Spawn(world, "Far", W.Bandits, at + Vector3.UnitX * 12 * CampRules.Km);
        var beyond = W.Spawn(world, "Beyond", W.Bandits, at + Vector3.UnitZ * 20 * CampRules.Km);
        world.RunTicks(1);

        int reach = LwMod.Settings.NewsReach;
        try
        {
            LwMod.Settings.NewsReach = 5;                                 // near: 8 km, far: out to 16 km
            Assert.Equal(0, LwMod.TownRing(world, near, "Market"));
            Assert.Equal(1, LwMod.TownRing(world, far, "Market"));
            Assert.Equal(2, LwMod.TownRing(world, beyond, "Market"));
            Assert.Equal(0, LwMod.TownRing(world, far, "No Such Town"));   // unknown town: the plain news, never the garbled
        }
        finally { LwMod.Settings.NewsReach = reach; }
    }
}
