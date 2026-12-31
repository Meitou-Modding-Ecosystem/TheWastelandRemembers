using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Locks;
using Xunit;

public class CrierPerformanceWorldTests
{
    [Fact]
    public void Out_of_range_locals_do_not_allocate_per_candidate()
    {
        var market = new Vector3(14000, 150, 14000);
        var owner = W.Rec("locals", FcsRecordType.Faction, "Locals");
        var town = W.Rec("market", FcsRecordType.Town, "Market");
        town.References["faction"] = [new("locals", 0, 0, 0)];
        town.Ints["type"] = 2;                      // a town: nobody cries the news in a nest
        var data = W.Data([owner, town], [new TownPlacement("market-placement", "market", market, null)]);
        var talk = new DialogueSystem(data);
        using var world = W.World();
        W.Spawn(world, "Leaf", W.Player, market);
        int locals = data.FactionIndex("locals");
        Assert.Equal(locals, data.SiteFactions[data.TownAt(market)]);
        for (int i = 0; i < 500; i++)
            W.Spawn(world, "Local", locals, market + new Vector3(900, 0, i));
        world.RunTicks(1);
        for (int i = 0; i < 8; i++) Criers.Look(world, talk, data);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Criers.Look(world, talk, data);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allocated < 4096, $"An out-of-range crowd allocated {allocated} bytes in a crier pass.");
    }

    /// <summary>Seen on the bench (2026-12-30): in Rebirth the guards called "News! Fresh news!" at the squad's own slaves.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]       // on the run: nobody has them
    public void Nobody_cries_the_news_at_a_slave_of_theirs(int slaveState, bool calls)
    {
        var market = new Vector3(14000, 150, 14000);
        var owner = W.Rec("locals", FcsRecordType.Faction, "Locals");
        var town = W.Rec("market", FcsRecordType.Town, "Market");
        town.References["faction"] = [new("locals", 0, 0, 0)];
        town.Ints["type"] = 2;                      // a town: nobody cries the news in a nest
        var data = W.Data([owner, town], [new TownPlacement("market-placement", "market", market, null)]);
        var talk = new DialogueSystem(data);
        using var world = W.World();
        var ours = W.Spawn(world, "Leaf", W.Player, market);
        W.Spawn(world, "Local", data.FactionIndex("locals"), market + new Vector3(120, 0, 0));
        world.Characters.Cold(ours.Slot)!.SlaveState = (byte)slaveState;
        world.RunTicks(1);
        Criers.lastCall.Clear();

        Criers.Look(world, talk, data);

        Assert.Equal(calls, Criers.lastCall.Count > 0);
    }

    [Fact]
    public void Criers_choose_a_free_speaker_over_an_enslaved_local()
    {
        using var world = W.World();
        var market = new Vector3(14000, 150, 14000);
        var listener = W.Spawn(world, "Leaf", W.Player, market);
        var worker = W.Spawn(world, "Worker", W.Bandits, market + new Vector3(120, 0, 0));
        var free = W.Spawn(world, "Free local", W.Bandits, market + new Vector3(160, 0, 0));
        world.Characters.Cold(worker.Slot)!.SlaveState = 1;
        world.RunTicks(1);

        Assert.Equal(free, Criers.FindCrier(world, W.Bandits, [(listener, market)])!.Value.Crier);
    }

    /// <summary>Seen on the bench (2026-12-27): in The Hub an escaped servant called "Bar's open. Water's extra." to the street. A runaway
    /// hides. Somebody who was a servant once lives there openly, and may.</summary>
    [Theory]
    [InlineData("42020-rebirth.mod", false)]      // Escaped Servant
    [InlineData("8907-Dialogue.mod", false)]      // Slave escapee Holy Nation
    [InlineData("1304-gamedata.base", false)]     // Hungry bandit (Mourn's squatters)
    [InlineData("42061-rebirth.mod", true)]       // Ex-Servant
    public void A_runaway_slave_does_not_cry_the_news(string record, bool cries)
    {
        using var world = W.World();
        var market = new Vector3(14000, 150, 14000);
        var listener = W.Spawn(world, "Leaf", W.Player, market);
        var local = W.Spawn(world, "Local", W.Bandits, market + new Vector3(120, 0, 0));
        world.Characters.Cold(local.Slot)!.RecordId = record;
        world.RunTicks(1);

        Assert.Equal(cries, Criers.FindCrier(world, W.Bandits, [(listener, market)]) is not null);
    }

    [Fact]
    public void Criers_keep_the_same_order_for_ties_and_choose_the_nearest_awake_speaker()
    {
        using var world = W.World();
        var market = new Vector3(14000, 150, 14000);
        var peer = market + new Vector3(40, 0, 0);
        var leaf = W.Spawn(world, "Leaf", W.Player, market);
        var ruka = W.Spawn(world, "Ruka", W.Player, peer);
        var sleeper = W.Spawn(world, "Sleeper", W.Bandits, market + new Vector3(120, 0, 0));
        var first = W.Spawn(world, "First", W.Bandits, market + new Vector3(160, 0, 0));
        W.Spawn(world, "Second", W.Bandits, market + new Vector3(160, 0, 0));
        W.Spawn(world, "Too close", W.Bandits, market + new Vector3(20, 0, 0));
        world.Characters.Cold(sleeper.Slot)!.InSomething = HeldState.Bed;
        world.RunTicks(1);

        var picked = Criers.FindCrier(world, W.Bandits, [(leaf, market), (ruka, peer)]);

        // The fallback client cannot identify sleepers, so it keeps the original closest candidate.
        Assert.Equal(Sleep.Is(world, sleeper) ? first : sleeper, picked!.Value.Crier);
        Assert.Equal(ruka, picked.Value.Listener);
    }
}
