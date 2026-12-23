using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Xunit;

/// <summary>Who a line is about, and where it is said: the checks behind the talk that names a recruit or a town (SWEEP.md F19, F37, F29).</summary>
public sealed class PeopleAndPlacesWorldTests
{
    [Fact]
    public void Nobody_says_where_to_hire_someone_who_is_dead_or_already_with_you()
    {
        using var world = W.World();
        const string record = "r-Beep";
        Assert.True(LwMod.StillAbout(world, record));                               // nobody has met them yet
        var free = W.Spawn(world, "Beep", W.Bandits, new Vector3(100, 150, 100));
        world.Uniques.Bind(record, free);
        world.RunTicks(1);
        Assert.True(LwMod.StillAbout(world, record));
        world.Characters.Cold(free.Slot)!.IsPlayer = true;                          // hired
        Assert.False(LwMod.StillAbout(world, record));
        world.Characters.Cold(free.Slot)!.IsPlayer = false;                         // and let go
        Assert.True(LwMod.StillAbout(world, record));
        world.Uniques.Died(record, false);
        Assert.False(LwMod.StillAbout(world, record));
    }

    [Theory]
    [InlineData("United Cities", TownType.Town, 0, true)]
    [InlineData("United Cities", TownType.Town, -40, false)]        // they'd shoot first
    [InlineData("Dust Bandits", TownType.Town, 0, false)]           // a bandit camp: they attack anyone
    [InlineData("United Cities", TownType.NestMarker, 0, false)]    // a den
    public void Talk_of_a_town_is_said_in_a_town_that_would_have_you(string owner, TownType type, float relation, bool said)
    {
        var data = HuntersWorldTests.Data(type, townFaction: owner);
        int faction = Enumerable.Range(0, data.Factions.Count).Last(i => data.Factions[i].Name == owner);
        data.Relations.Add(faction, W.Player, relation);
        using var world = W.World(new LwSystem(null, null, data));
        var inside = W.Spawn(world, "Leaf", W.Player, new Vector3(5000, 150, 2000));
        var outside = W.Spawn(world, "Wick", W.Player, new Vector3(-60000, 150, -60000));
        world.RunTicks(2);
        Assert.Equal(said, LwMod.LivedIn(world, inside));
        Assert.False(LwMod.LivedIn(world, outside));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Someone_in_a_fight_does_not_stop_to_tell_the_news(bool fighting)
    {
        var news = new NewsSystem(HuntersWorldTests.Data(townFaction: "United Cities"));
        using var world = W.World(news);
        W.Spawn(world, "Leaf", W.Player, new Vector3(5000, 150, 2000));
        var guard = W.Spawn(world, "Guard", W.Bandits, new Vector3(5010, 150, 2000));
        world.RunTicks(2);
        world.Characters.Cold(guard.Slot)!.InCombat = fighting;
        var (log, lines) = (LwMod.Log, new List<string>());
        try
        {
            LwMod.Log = lines.Add;
            news.AnswerAsk(world, guard);
        }
        finally { LwMod.Log = log; }
        Assert.Equal(fighting, lines.Any(l => l.Contains("is in a fight and said nothing", StringComparison.Ordinal)));
    }
}
