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
    [Fact]
    public void A_modifier_coming_off_shows_no_level_up_but_training_does()
    {
        if (Notices.LevelUpNotifyLoaded) return;
        using var world = W.World();
        var glass = W.Spawn(world, "Notice fixture Glass", W.Player, Vector3.Zero);
        var stats = world.Characters.Cold(glass.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Thieving] = 83, [StatsEnumerated.Cooking] = 3 };
        var mode = Notices.Mode;
        try
        {
            Notices.Mode = "Skills only";
            world.RunTicks(1);
            stats.Modifiers.Set("fixture.tired", StatsEnumerated.Thieving, -8);
            Notices.Watch(world, null);

            // the modifier comes off: the shown level climbs back to 83 and holds past the settle time
            stats.Modifiers.RemoveAll("fixture.tired");
            Settle(world);
            Assert.DoesNotContain(SkillLines(), text => text.StartsWith("Notice fixture Glass", StringComparison.Ordinal));

            // a level trained is still told, at its trained level, with a bonus on top left out
            stats.Modifiers.Set("fixture.rested", StatsEnumerated.Cooking, 2);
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
