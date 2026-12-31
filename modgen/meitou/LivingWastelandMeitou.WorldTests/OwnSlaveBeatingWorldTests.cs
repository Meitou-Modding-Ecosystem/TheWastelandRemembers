using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

/// <summary>Open Arms' overseer beats a restless slave down, up to once a day each. It isn't a fight the squad won.</summary>
[Collection("settings")]
public sealed class OwnSlaveBeatingWorldTests
{
    [Theory]
    [InlineData(1, false, 0, 0)]
    [InlineData(2, false, 1, 0)]        // broken loose: a fight like any other
    [InlineData(0, false, 1, 0)]
    [InlineData(1, true, 0, 1)]         // beaten to death is still a killing
    public void A_beating_is_not_a_knockout_to_boast_of(byte slaveState, bool dies, int knockouts, int kills)
    {
        var deeds = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(deeds);
        var overseer = W.Spawn(world, "Overseer", W.Player, Vector3.Zero);
        var slave = W.Spawn(world, "Bandit", W.Bandits, new Vector3(20, 0, 0));
        var cold = world.Characters.Cold(slave.Slot)!;
        (cold.SlaveState, cold.SlaveOwner) = (slaveState, slaveState == 0 ? -1 : W.Player);
        world.RunTicks(31);
        typeof(MedicalState).GetProperty(dies ? nameof(MedicalState.Dead) : nameof(MedicalState.Unconscious))!.SetValue(cold.Medical, true);
        deeds.HitResolved(world, W.Hit(world, overseer, slave));
        var member = deeds.Deeds.Record.Members.GetValueOrDefault("Overseer");
        Assert.Equal(knockouts, member?.Knockouts ?? 0);
        Assert.Equal(kills, member?.Kills ?? 0);
    }
}
