using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class KnockoutFightWorldTests
{
    [SkippableTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Only_a_nearby_foe_with_a_short_knockout_keeps_the_fight_open(bool coma, bool nearby)
    {
        if (!LifecycleWatch.BuildWatches().TryGetValue("Knockout", out var watch)) throw new SkipException("can't run here: !LifecycleWatch.BuildWatches().TryGetValue('Knockout', out var watch)");
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker, (ITickSystem)Activator.CreateInstance(watch)!);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Bandit", W.Bandits, new Vector3(nearby || coma ? 100 : 2000, 0, 0));
        var cold = world.Characters.Cold(leaf.Slot)!;
        var medical = world.Characters.Cold(foe.Slot)!.Medical!;
        cold.InCombat = true;
        tracker.HitResolved(world, W.Hit(world, leaf, foe));
        world.RunTicks(31);
        Assert.True(tracker.Deeds.Record.InFight);
        cold.InCombat = false;
        void Medical(string name, object value) => typeof(MedicalState).GetProperty(name)!.SetValue(medical, value);
        Medical(nameof(MedicalState.Unconscious), true);
        Medical("KoTimer", 10f);
        Medical("Coma", coma);

        world.RunTicks(180);

        Assert.Equal(nearby, tracker.Deeds.Record.InFight);
        if (!nearby) return;

        Medical(nameof(MedicalState.Unconscious), false);
        Medical("KoTimer", 0f);
        cold.InCombat = true;
        world.RunTicks(31);
        cold.InCombat = false;
        world.Characters.Place(foe.Slot, new Vector3(2000, 0, 0), 0);
        world.RunTicks(180);
        Assert.False(tracker.Deeds.Record.InFight);
        Assert.Equal(1, tracker.Deeds.Record.Members["Leaf"].Fights);
    }

    [Theory]
    [InlineData("knocked out")]
    [InlineData("killed")]
    public void A_foe_someone_else_puts_down_is_still_a_fight_the_squad_won(string how)
    {
        // Discord 2026-12-08 (Bric3d): the squad fought its rival at Sho-Battai's gate, two samurai gate guards knocked him out, and the
        // fight went down as lost ("traded blows and came away without a win") and the rival as having beaten the squad
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Hettie", W.Bandits, new Vector3(100, 0, 0));
        var cold = world.Characters.Cold(leaf.Slot)!;
        cold.InCombat = true;
        tracker.HitResolved(world, W.Hit(world, leaf, foe));                 // a blow, not the one that drops her
        world.RunTicks(31);
        Assert.True(tracker.Deeds.Record.InFight);
        cold.InCombat = false;
        var medical = world.Characters.Cold(foe.Slot)!.Medical!;
        typeof(MedicalState).GetProperty(how == "killed" ? nameof(MedicalState.Dead) : nameof(MedicalState.Unconscious))!.SetValue(medical, true);
        if (how != "killed") typeof(MedicalState).GetProperty("Coma")!.SetValue(medical, true);

        world.RunTicks(240);

        Assert.False(tracker.Deeds.Record.InFight);
        var leafRecord = tracker.Deeds.Record.Members["Leaf"];
        Assert.Equal((1, 1, 0), (leafRecord.Fights, leafRecord.FightsWon, leafRecord.Knockouts));   // won; not Leaf's knockout
        // (a death with nobody else's blow after the squad's is the squad's kill: existing kill credit)
        Assert.DoesNotContain(tracker.Deeds.Record.History, h => h.Text.Contains("without a win"));
    }
}
