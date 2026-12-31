using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

/// <summary>
/// The skill level-up notices follow trained levels: another mod's stat modifier coming on or off (KenZzz's Tired ending lifts every skill
/// by a tenth) is no level gained.
/// </summary>
[Collection("settings")]
public sealed class SkillNoticeWorldTests
{
    [SkippableFact]
    public void A_modifier_coming_off_shows_no_level_up_but_training_does()
    {
        if (Notices.LevelUpNotifyLoaded) throw new SkipException("can't run here: Notices.LevelUpNotifyLoaded");
        // stat modifiers and CharacterStats.Stored are newer than the 0.17.3 floor: nothing to test before them
        if (typeof(CharacterStats).GetProperty("Modifiers") is not { } modifiers || typeof(CharacterStats).GetMethod("Stored") is null) throw new SkipException("can't run here: typeof(CharacterStats).GetProperty('Modifiers') is not { } modifiers || typeof(CharacterStats).GetMethod('Stored') is null");
        using var world = W.World();
        var glass = W.Spawn(world, "Notice fixture Glass", W.Player, Vector3.Zero);
        var stats = world.Characters.Cold(glass.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Thieving] = 83, [StatsEnumerated.Cooking] = 3 };
        var mode = Notices.Mode;
        try
        {
            Notices.Mode = "Skills only";
            world.RunTicks(1);
            Modify(modifiers, stats, "Set", "fixture.tired", StatsEnumerated.Thieving, -8f);
            Notices.Watch(world, null);

            // the modifier comes off: the shown level climbs back to 83 and holds past the settle time
            Modify(modifiers, stats, "RemoveAll", "fixture.tired");
            Settle(world);
            Assert.DoesNotContain(SkillLines(), text => text.StartsWith("Notice fixture Glass", StringComparison.Ordinal));

            // a level trained is still told, at its trained level, with a bonus on top left out
            Modify(modifiers, stats, "Set", "fixture.rested", StatsEnumerated.Cooking, 2f);
            stats[StatsEnumerated.Thieving] = 84;
            Settle(world);
            Assert.Contains(Notices.SkillLine("Notice fixture Glass", "Thievery", 84), SkillLines());
            Assert.DoesNotContain(SkillLines(), text => text.Contains("Cooking", StringComparison.Ordinal) && text.Contains("Glass", StringComparison.Ordinal));
        }
        finally
        {
            Notices.Mode = mode;
        }
    }

    [SkippableFact]
    public void A_dead_squadmate_gets_no_level_up_notices()
    {
        if (Notices.LevelUpNotifyLoaded) throw new SkipException("can't run here: Notices.LevelUpNotifyLoaded");
        using var world = W.World();
        var body = W.Spawn(world, "Notice fixture Corpse", W.Player, Vector3.Zero);
        var cold = world.Characters.Cold(body.Slot)!;
        var stats = cold.Stats = new CharacterStats { [StatsEnumerated.Toughness] = 10 };
        var mode = Notices.Mode;
        try
        {
            Notices.Mode = "Skills only";
            world.RunTicks(1);
            Notices.Watch(world, null);
            Assert.NotNull(cold.Medical);
            cold.Medical!.Kill();
            Assert.True(world.Characters.Previous[body.Slot].Alive);     // a corpse keeps its slot
            stats[StatsEnumerated.Toughness] = 12;                         // eaten by an animal: blows still land
            Settle(world);
            Assert.DoesNotContain(SkillLines(), text => text.StartsWith("Notice fixture Corpse", StringComparison.Ordinal));
        }
        finally
        {
            Notices.Mode = mode;
        }
    }

    /// <summary>Calls a method of <c>stats.Modifiers</c> by reflection (the floor build has no modifiers).</summary>
    static void Modify(System.Reflection.PropertyInfo modifiers, CharacterStats stats, string method, params object[] args)
    {
        var set = modifiers.GetValue(stats)!;
        var m = set.GetType().GetMethods().First(x => x.Name == method && x.GetParameters().Length == args.Length);
        var ps = m.GetParameters();
        m.Invoke(set, [.. args.Select((a, i) => ps[i].ParameterType.IsInstanceOfType(a) ? a : Convert.ChangeType(a, ps[i].ParameterType))]);
    }

    /// <summary>
    /// Watches, then again after a change has held its 150 ticks.
    /// </summary>
    static void Settle(World world)
    {
        Notices.Watch(world, null);
        world.RunTicks(151);
        Notices.Watch(world, null);
    }

    static IEnumerable<string> SkillLines() => Notices.Current().Where(line => line.N.Kind == Notices.Kind.Skill).Select(line => line.N.Text);
}
