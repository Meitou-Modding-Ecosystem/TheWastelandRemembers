using System.Numerics;
using System.Runtime.CompilerServices;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class RivalAlertsWorldTests
{
    static void With(bool on, Action act)
    {
        bool before = LwMod.Settings.RivalAlerts;
        LwMod.Settings.RivalAlerts = on;
        try { act(); }
        finally { LwMod.Settings.RivalAlerts = before; }
    }

    [Fact]
    public void They_are_on_unless_turned_off() => Assert.True(new LwSettings().RivalAlerts);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_new_rival_is_recorded_either_way_and_shown_only_when_on(bool on) => With(on, () =>
    {
        var data = W.Data([W.Rec("r-Hollin", FcsRecordType.Character, "Hollin")]);
        var deeds = new LwDeedsSystem([], data);
        var rivals = new RivalsSystem(data);
        using var world = W.World(deeds, rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var hollin = W.Spawn(world, "Hollin", W.Bandits, new Vector3(100, 0, 0));
        var cold = world.Characters.Cold(hollin.Slot)!;
        var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 90 };
        var arm = new HealthPart(new BodyPartTemplate { StringId = "arm", Name = "Arm", Type = BodyPartType.Arm }, 1, 100) { Limb = LimbState.Stump };
        cold.Medical = new MedicalState([chest, arm]) { Blood = 95 };
        world.RunTicks(2);
        deeds.Deeds.Record.FightLook(["Leaf"], []);
        rivals.Hit(world, W.Hit(world, leaf, hollin) with { Part = 1 }, cold, world.Characters.Cold(leaf.Slot), "Leaf", false);
        rivals.FightEnded(world, won: true);

        var away = new Vector3(0, 0, 3000);
        Unsafe.AsRef(in world.Characters.Previous[leaf.Slot]).Position = away;
        world.Characters.Next[leaf.Slot].Position = away;
        world.GameHours += 3;
        world.TakeMessages();
        world.RunTicks(301);

        Assert.True(Assert.Single(rivals.All).Told);
        Assert.Equal(on, world.TakeMessages().Any(m => m.Contains("crawled away from the fight", StringComparison.Ordinal)));
        Assert.Contains(deeds.Deeds.Record.History, h => h.Text.Contains("swore to come back", StringComparison.Ordinal));
    });
}
