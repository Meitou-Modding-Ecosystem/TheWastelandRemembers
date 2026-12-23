using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Xunit;
using LockAttempt = LivingWasteland.MeitouMod.CovertRecovery.LockAttempt;

public sealed class RecoveryLockWorldTests
{
    static readonly Vector3 At = PrisonerDealsWorldTests.At;

    [Fact]
    public void A_scout_approaches_the_gate_and_reports_a_refused_route()
    {
        var data = W.Data([]);
        var locks = new LockSystem(data.Bodies.Constants, data.BodyOptions);
        using var world = W.World(locks);
        var scout = W.Spawn(world, "Scout", W.Bandits, At - Vector3.UnitX * 150);
        var gate = RecoveryGateWorldTests.Gate(world, "gate", 1, At);

        Assert.True(CovertRecovery.Available);
        Assert.Equal(LockAttempt.Approaching, CovertRecovery.PickDoor(world, locks, scout.Slot, gate));
        var cold = world.Characters.Cold(scout.Slot)!;
        cold.WalkEnd = WalkEnd.Failed;
        Assert.Equal(LockAttempt.BlockedApproach, CovertRecovery.PickDoor(world, locks, scout.Slot, gate));
        Assert.True(gate.Lock!.EffectivelyLocked);
    }

    [Fact]
    public void A_scout_has_to_reach_the_cage_and_have_enough_skill_to_pick_it()
    {
        var data = W.Data([]);
        var locks = new LockSystem(data.Bodies.Constants, data.BodyOptions);
        using var world = W.World(locks);
        var captive = W.Spawn(world, "Captive", W.Bandits, At);
        var cage = PrisonerDealsWorldTests.Hold(world, captive);
        var scout = W.Spawn(world, "Scout", W.Bandits, At - Vector3.UnitX * 150);
        var cold = world.Characters.Cold(scout.Slot)!;
        cold.Stats = new CharacterStats { [StatsEnumerated.Lockpicking] = 0 };
        cage.Lock!.Level = 100;

        Assert.Equal(LockAttempt.NoWorkSpot, CovertRecovery.PickCage(world, locks, scout.Slot, cage));
        world.Characters.Place(scout.Slot, cage.Position, 0);
        if (!PrisonerHandover.Available)
        {
            Assert.Equal(LockAttempt.NoWorkSpot, CovertRecovery.PickCage(world, locks, scout.Slot, cage));
            Assert.True(cage.Lock.EffectivelyLocked);
            return;
        }

        Assert.Equal(LockAttempt.Unable, CovertRecovery.PickCage(world, locks, scout.Slot, cage));
        Assert.True(cage.Lock.EffectivelyLocked);

        cage.Lock.Level = 15;
        cold.Stats[StatsEnumerated.Lockpicking] = 95;
        Assert.Equal(LockAttempt.Working, CovertRecovery.PickCage(world, locks, scout.Slot, cage));
        var attempt = LockAttempt.Working;
        for (int i = 0; i < 90 && attempt == LockAttempt.Working; i++)
        {
            world.RunTicks(CovertRecovery.Cadence);
            attempt = CovertRecovery.PickCage(world, locks, scout.Slot, cage);
        }
        Assert.Equal(LockAttempt.Picked, attempt);
        Assert.False(cage.Lock.EffectivelyLocked);
        Assert.Equal(captive, cage.Occupant);
    }
}
