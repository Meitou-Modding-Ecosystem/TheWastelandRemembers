using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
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

    // roadmap 2.141: Meitou's TalkCache asks everyone in sight; only a giver the squad stands beside is worth a log line
    [Fact]
    public void Only_a_giver_beside_the_squad_logs_why_nothing_is_offered()
    {
        using var world = W.World();
        var member = W.Spawn(world, "Traveller", W.Player, Vector3.Zero);
        var beside = W.Spawn(world, "Guard beside", W.Bandits, Vector3.UnitX * 50);
        var across = W.Spawn(world, "Guard across town", W.Bandits, Vector3.UnitX * 1500);
        world.RunTicks(1);
        var previous = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            LwMod.OfferWhy(world, across, member, "band 2", "too far to matter");
            Assert.DoesNotContain(lines, l => l.Contains("Guard across town"));
            LwMod.OfferWhy(world, beside, member, "band 2", "not ready");
            LwMod.OfferWhy(world, beside, member, "band 2", "not ready");
            Assert.Single(lines, l => l.Contains("Guard beside"));

            // Meitou #3408: one line, not one from each guard in Squin
            var next = W.Spawn(world, "Guard next to them", W.Bandits, Vector3.UnitX * 60);
            LwMod.OfferWhy(world, beside, member, "band 3 (test)", "the squad isn't ready", squadWide: true);
            LwMod.OfferWhy(world, next, member, "band 3 (test)", "the squad isn't ready", squadWide: true);
            Assert.Single(lines, l => l.Contains("band 3 (test)"));
        }
        finally { LwMod.Log = previous; }
    }

    static CharacterStats Fighter(float ability)
    {
        var stats = new CharacterStats();
        foreach (var skill in new[] { StatsEnumerated.MeleeAttack, StatsEnumerated.MeleeDefence, StatsEnumerated.Toughness })
            stats[skill] = ability;
        return stats;
    }
}
