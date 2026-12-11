using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Player;
using Xunit;

[Collection("settings")]
public sealed class PlayTestShortcutWorldTests
{
    [Fact]
    public void Faction_shortcut_acts_on_the_world_only_in_a_play_test_build()
    {
        var data = W.Data([]);
        var system = new LwSystem(null, null, data);
        using var world = W.World(system);
        data.Relations.Add(W.Bandits, W.Player, -10);
        float initial = data.Relations.Get(W.Bandits, W.Player);

        world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(PlayTestShortcuts.Action.Hostile, "Dust Bandits", []) { Tick = world.Tick });
        world.RunTicks(2);

        Assert.Equal(PlayTest.On ? -30 : initial, data.Relations.Get(W.Bandits, W.Player));
    }

    [Fact]
    public void Teleport_moves_only_selected_squadmates_in_a_play_test_build()
    {
        var town = W.Rec("shortcut-place", FcsRecordType.Town, "The Gate");
        var destination = new Vector3(12000, 150, 800);
        var data = W.Data([town], [new TownPlacement("shortcut-marker", town.StringId, destination, null)]);
        var system = new LwSystem(null, null, data);
        using var world = W.World(system, new PlayerSystem(data));
        var leader = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var companion = W.Spawn(world, "Friend", W.Player, Vector3.Zero);
        var outsider = W.Spawn(world, "Guard", W.Bandits, Vector3.Zero);

        world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(PlayTestShortcuts.Action.Travel, "The Gate", [leader, outsider]) { Tick = world.Tick });
        world.RunTicks(5);

        Assert.Equal(PlayTest.On ? destination.X : 0, world.Characters.Next[leader.Slot].Position.X);
        Assert.Equal(0, world.Characters.Next[companion.Slot].Position.X);
        Assert.Equal(0, world.Characters.Next[outsider.Slot].Position.X);
    }

    [Fact]
    public void Envoy_clock_shortcut_is_consumed_once_and_stays_in_its_world()
    {
        using var world = W.World();
        using var another = W.World();
        PlayTestShortcuts.RequestEnvoyPass(world);
        Assert.False(PlayTestShortcuts.TakeEnvoyPass(another));
        Assert.Equal(PlayTest.On, PlayTestShortcuts.TakeEnvoyPass(world));
        Assert.False(PlayTestShortcuts.TakeEnvoyPass(world));
    }
}
