using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Xunit;

public sealed class ContractOfferWorldTests
{
    [Fact]
    public void Local_fighters_unlock_contracts_without_blocking_starter_work()
    {
        using var world = W.World();
        var rookie = W.Spawn(world, "Rookie", W.Player, Vector3.Zero);
        var veteran = W.Spawn(world, "Veteran", W.Player, Vector3.UnitX * 1200);
        var local = W.Spawn(world, "Local", W.Player, Vector3.UnitX * 50);
        var table = world.Characters;
        var rookieBody = table.Cold(rookie.Slot)!;
        rookieBody.Stats = Fighter(10);
        table.Cold(veteran.Slot)!.Stats = Fighter(41);
        table.Cold(local.Slot)!.Stats = Fighter(1);

        Assert.True(ContractOffers.Allows(world, rookie, 1));
        Assert.False(ContractOffers.Allows(world, rookie, 2));
        Assert.False(ContractOffers.Allows(world, rookie, 3));
        Assert.True(ContractOffers.Allows(world, veteran, 2));
        Assert.False(ContractOffers.Allows(world, veteran, 3));
        Assert.True(ContractOffers.Allows(world, veteran, 7));
        Assert.True(ContractOffers.Allows(world, veteran, 1));

        table.Cold(local.Slot)!.Stats = Fighter(39);
        table.Cold(rookie.Slot)!.Stats = Fighter(26);
        Assert.True(ContractOffers.Allows(world, rookie, 3));
        var captive = W.Spawn(world, "Wrong outlaw", W.Bandits, Vector3.Zero);
        rookieBody.Carrying = captive;
        Assert.False(ContractOffers.Allows(world, rookie, 1));
        Assert.False(ContractOffers.CarryingTarget(world, rookie, "r-Right outlaw"));
        Assert.True(ContractOffers.CarryingTarget(world, rookie, "r-Wrong outlaw"));
    }

    static CharacterStats Fighter(float ability)
    {
        var stats = new CharacterStats();
        foreach (var skill in new[] { StatsEnumerated.MeleeAttack, StatsEnumerated.MeleeDefence, StatsEnumerated.Toughness })
            stats[skill] = ability;
        return stats;
    }
}
