using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class LimbRecordWorldTests
{
    static HealthPart GiveArm(World world, CharacterId actor)
    {
        var arm = new HealthPart(new BodyPartTemplate { StringId = "left-arm", Name = "Left Arm", Type = BodyPartType.Arm }, 1, 100);
        world.Characters.Cold(actor.Slot)!.Medical = new MedicalState([arm]);
        return arm;
    }

    [SkippableTheory]
    [InlineData("Blow", "to Hagar")]
    [InlineData("Wound", "to a worsening wound")]
    [InlineData("Eaten", "to an animal")]
    [InlineData("Rack", "on a torture rack")]
    public void Native_limb_notices_record_the_cause(string causeName, string detail)
    {
        var changeType = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.LimbChange");
        if (changeType?.GetProperty("Cause") is not { } cause ||
            !LifecycleWatch.BuildWatches().TryGetValue("Limb", out var watch)) throw new SkipException("can't run here: !LifecycleWatch.BuildWatches().TryGetValue('Limb', out var watch))");
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker, (ITickSystem)Activator.CreateInstance(watch)!);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Hagar", W.Bandits, Vector3.UnitX);
        GiveArm(world, leaf);
        world.RunTicks(31);
        var notice = Activator.CreateInstance(changeType, [world.Tick, leaf, 0, "Left Arm", LimbState.Original, LimbState.Stump])!;
        cause.SetValue(notice, Enum.Parse(cause.PropertyType, causeName));
        changeType.GetProperty("By")!.SetValue(notice, enemy);

        LifecycleWatch.Limb(world, notice);

        Assert.Contains(tracker.Deeds.Record.History, entry => entry.Text == $"Leaf lost an arm {detail}.");
    }

    [SkippableFact]
    public void The_limb_notice_records_a_new_loss_once_before_the_next_squad_look()
    {
        if (!LifecycleWatch.BuildWatches().TryGetValue("Limb", out var watch)) throw new SkipException("can't run here: !LifecycleWatch.BuildWatches().TryGetValue('Limb', out var watch)");
        var rule = new TitleRule("survivor", "the Survivor", "member", "limbs_lost", null, null, 1);
        var tracker = new LwDeedsSystem([rule], W.Data([]));
        using var world = W.World(tracker, (ITickSystem)Activator.CreateInstance(watch)!);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var arm = GiveArm(world, leaf);
        world.RunTicks(31);

        arm.Limb = LimbState.Stump;
        world.RunTicks(1); // state observers run now, the squad look does not
        Assert.Equal(1, tracker.Deeds.Record.Members["Leaf"].LimbsLost);
        Assert.True(tracker.Deeds.Record.HoldsTop("Leaf", rule.Id));
        world.RunTicks(30);
        Assert.Equal(1, tracker.Deeds.Record.Members["Leaf"].LimbsLost);

        arm.Limb = LimbState.Replaced;
        world.RunTicks(31);
        arm.Limb = LimbState.Stump;
        world.RunTicks(31);
        Assert.Equal(1, tracker.Deeds.Record.Members["Leaf"].LimbsLost);
    }

    [Fact]
    public void A_world_without_the_observer_still_records_limb_loss_by_sampling()
    {
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker);
        var arm = GiveArm(world, W.Spawn(world, "Leaf", W.Player, Vector3.Zero));
        world.RunTicks(31);
        arm.Limb = LimbState.Stump;
        world.RunTicks(31);
        Assert.Equal(1, tracker.Deeds.Record.Members["Leaf"].LimbsLost);
    }
}
