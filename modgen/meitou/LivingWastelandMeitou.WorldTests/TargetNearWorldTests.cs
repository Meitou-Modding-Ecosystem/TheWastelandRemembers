using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

/// <summary>The "target_near" dialogue condition (metres between speaker and target), for lines that should wait until the target is
/// close. Not for lookout calls: Lookout marks a squad as called even when no line fits, so the Fogmen range is in Lookout.RangeFor.</summary>
public sealed class TargetNearWorldTests
{
    [Fact]
    public void Metres_apart_reads_the_game_units_as_tenths_of_a_metre()
    {
        var world = W.World();
        var lookout = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var near = W.Spawn(world, "Fog Heavy", W.Bandits, new Vector3(300, 0, 0));      // 30 m
        var far = W.Spawn(world, "Fogman", W.Bandits, new Vector3(0, 0, 900));          // 90 m
        world.RunTicks(1);

        Assert.Equal(30, LwMod.MetresApart(world, lookout, near), 1);
        Assert.Equal(90, LwMod.MetresApart(world, lookout, far), 1);
        Assert.True(LwMod.MetresApart(world, lookout, near) < 40);
        Assert.False(LwMod.MetresApart(world, lookout, far) < 40);
    }

    [Fact]
    public void Someone_who_cant_be_found_counts_as_far_away()
    {
        var world = W.World();
        var lookout = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        world.RunTicks(1);
        Assert.True(LwMod.MetresApart(world, lookout, CharacterId.None) > 1000);
        Assert.True(LwMod.MetresApart(world, lookout, lookout) > 1000);
    }
}
