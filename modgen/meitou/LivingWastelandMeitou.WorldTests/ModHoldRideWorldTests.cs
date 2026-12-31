using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

// Cage Beast - Roaming Fortress (Meitou 0.26.2) holds its deck riders with CharacterCold.ModHold and moves them with the beast. The squad
// record counts that as riding, not walking; another mod's hold counts as neither. Older Meitou has no ModHold: nothing to test there.
[Collection("settings")]
public sealed class ModHoldRideWorldTests
{
    static object? Hold(string mod)
    {
        var modHold = typeof(CharacterCold).GetProperty("ModHold");
        if (modHold is null) return null;
        var carrier = modHold.PropertyType.GetProperty("By")!.PropertyType;
        var id = carrier.GetMethod("Of", [typeof(string), typeof(int)])!.Invoke(null, [mod, 7])!;
        return Activator.CreateInstance(modHold.PropertyType, id);
    }

    static (double Ridden, double Walked, int Mode) Ride(string mod)
    {
        var deeds = new LwDeedsSystem([], null);
        using var world = W.World(deeds);
        var rider = W.Spawn(world, "Rider", W.Player, new Vector3(0, 150, 0));
        world.RunTicks(20);
        var cold = world.Characters.Cold(rider.Slot)!;
        typeof(CharacterCold).GetProperty("ModHold")!.SetValue(cold, Hold(mod));
        int mode = TransportLink.Mode(world, rider);
        for (int i = 0; i < 400; i++)
        {
            var to = new Vector3(0.5f * (i + 1), 150, 0);           // the beast carries the rider; its own legs don't move
            world.Characters.Place(rider.Slot, to, 0);
            world.RunTicks(1);
        }
        var me = deeds.Deeds.Record.Member("Rider");
        return (me.Ridden, me.Distance, mode);
    }

    [SkippableFact]
    public void A_Cage_Beast_deck_rider_rides()
    {
        if (Hold(TransportLink.CageBeast) is null) throw new SkipException("can't run here: Hold(TransportLink.CageBeast) is null");
        var (ridden, walked, mode) = Ride(TransportLink.CageBeast);
        Assert.Equal(TransportLink.Riding, mode);
        Assert.True(ridden > 50, $"ridden {ridden}");
        Assert.True(walked < 10, $"walked {walked}");
    }

    [SkippableFact]
    public void Another_mods_hold_is_neither_a_ride_nor_a_walk()
    {
        if (Hold("some.other.mod") is null) throw new SkipException("can't run here: Hold('some.other.mod') is null");
        var (ridden, walked, mode) = Ride("some.other.mod");
        Assert.Equal(TransportLink.Held, mode);
        Assert.Equal(0, ridden);
        Assert.True(walked < 10, $"walked {walked}");
    }

    [Fact]
    public void Nobody_held_is_on_foot()
    {
        using var world = W.World();
        var walker = W.Spawn(world, "Walker", W.Player, new Vector3(0, 150, 0));
        world.RunTicks(2);
        Assert.Equal(TransportLink.None, TransportLink.HoldMode(world, walker));
    }
}
