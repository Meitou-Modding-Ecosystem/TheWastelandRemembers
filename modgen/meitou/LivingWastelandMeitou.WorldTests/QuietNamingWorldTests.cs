using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

namespace LivingWastelandMeitou.WorldTests;

// VolcanicThunder (Steam, 2026-12-29): a new Rock Bottom game told History that "Naked dude" goes by the name just given in character creation.
public sealed class QuietNamingWorldTests
{
    [Theory]
    [InlineData(5, false)]
    [InlineData(90, false)]
    [InlineData(600, true)]                      // long after: a rename in play is news
    public void A_new_games_name_is_no_news_and_a_later_rename_is(int seconds, bool told)
    {
        var deeds = new LwDeedsSystem([], null);
        using var world = W.World(deeds);
        world.GameHours = 34;                    // a new game's clock starts on day 1 at 10, never at 0
        var one = W.Spawn(world, "Naked dude", W.Player, new(14000, 150, 14000));
        world.RunTicks(seconds * 30);
        var cold = world.Characters.Cold(one.Slot)!;
        typeof(CharacterCold).GetProperty("Name")!.SetValue(cold, "Volcan");
        world.RunTicks(60);
        Assert.Equal(told, deeds.Deeds.Record.History.Any(h => h.Text.Contains("goes by")));
    }

    [Fact]
    public void However_long_character_creation_takes_the_name_is_no_news()
    {
        var deeds = new LwDeedsSystem([], null);
        using var world = W.World(deeds);
        world.GameHours = 34;
        world.Player.InCreation = true;
        var one = W.Spawn(world, "Naked dude", W.Player, new(14000, 150, 14000));
        world.RunTicks(600 * 30);
        typeof(CharacterCold).GetProperty("Name")!.SetValue(world.Characters.Cold(one.Slot)!, "Volcan");
        world.Player.InCreation = false;         // CONFIRM
        world.RunTicks(60);
        Assert.DoesNotContain(deeds.Deeds.Record.History, h => h.Text.Contains("goes by"));
    }
}
