using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using SaveGame = Meitou.Data.Save.SaveGame;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Our parties saved on the road (RoadParties.cs): the engine loads such a party where it had got to, but its people where they last stood in
// the world, as the original game does.
[Collection("settings")]
public class RoadPartiesWorldTests
{
    static readonly Vector3 FarAway = new(60000, 150, -60000);

    static void Look(SimWorld world, Vector3 at, int ticks)
    {
        world.Commands.Enqueue(new Meitou.Simulation.FocusCommand(at) { Tick = world.Tick + 1 });
        world.RunTicks(ticks);
    }

    static Platoon Mine(SimWorld world) => Assert.Single(world.Platoons.All, p => p is { Dead: false } && typeof(Platoon).GetProperty("ModSpawned")!.GetValue(p) is true)!;

    /// <summary>A party seen at the origin, sent on off screen and saved on its way, then loaded: the new world with its party and where it had got to.</summary>
    static (SimWorld World, Platoon Party, Vector2 At) SavedOnTheRoad(string tag)
    {
        if (!Pursuit.HasTags || typeof(Platoon).GetProperty("ModSpawned") is null) throw new SkipException("a Meitou that saves no party of a mod's");
        if (typeof(SimWorld).Assembly.GetName().Version < new Version(0, 26)) throw new SkipException("0.25 loads a party where its people stand: nothing to gather");
        var (first, population, _) = WildTakeWorldTests.WildWorld(WildTakeWorldTests.WildData());
        using var _ = first;
        var party = Pursuit.MakeCrew(first, population, population.Data, "wild-t", "a crew", (500, 500), (500, 20000))!;
        if (tag.Length > 0) Assert.True(Pursuit.Mark(party, tag));
        first.RunTicks(600);
        Assert.Equal(PlatoonState.Loaded, party.State);
        Look(first, FarAway, 3000);
        Assert.Equal(PlatoonState.Unloaded, party.State);
        party.Position = new Vector2(500, 20000);   // where its orders took it
        string root = Directory.CreateTempSubdirectory("twr-road").FullName, folder = Path.Combine(root, "quicksave");
        SaveCapture.Capture(first, population.Data, new SaveClock(1, 13, 0)).Write(folder);

        var (next, wilds, _) = WildTakeWorldTests.WildWorld(WildTakeWorldTests.WildData());
        SaveLoader.Load(next, SaveGame.Load(folder), wilds.Data);
        Directory.Delete(root, true);
        next.Commands.Enqueue(new Meitou.Simulation.FocusCommand(new Vector3(500, 150, 20000)) { Tick = next.Tick + 1 });
        var back = Mine(next);
        Assert.True(Vector2.Distance(back.Position, new Vector2(500, 20000)) < 5, $"the party itself is at {back.Position}");
        return (next, back, back.Position);
    }

    /// <summary>Where its people are once it has come into the world: with it, or it is back out of the world where they were.</summary>
    static Vector2 Stands(SimWorld world, Platoon party)
    {
        if (world.Squads.Find(party.SquadId) is not { } squad) return party.Position;
        var at = world.Characters.Next[squad.Leader.Slot].Position;
        return new Vector2(at.X, at.Z);
    }

    /// <summary>With the engine's word that a save has loaded, and without it (before 0.21): the mod's own system on the first tick.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_party_of_ours_saved_on_the_road_has_its_people_with_it_after_the_load(bool told)
    {
        var (world, party, at) = SavedOnTheRoad("lw:crew:test");
        using var _ = world;
        if (told) WorldReady.Ready(world, true);
        else new RoadPartiesSystem().SlowWorld(world);
        world.RunTicks(600);
        Assert.Equal(PlatoonState.Loaded, party.State);
        Assert.True(Vector2.Distance(Stands(world, party), at) < 600, $"the party was at {at}, its people are at {Stands(world, party)}");
        Assert.Equal(0, RoadParties.Gather(world));
    }

    [SkippableFact]
    public void A_party_that_is_not_ours_is_left_to_the_game()
    {
        var (world, party, at) = SavedOnTheRoad("");
        using var _ = world;
        WorldReady.Ready(world, true);
        world.RunTicks(600);
        Assert.True(Vector2.Distance(Stands(world, party), at) > 10000, $"moved, though it isn't ours: {Stands(world, party)}");
    }

    [SkippableFact]
    public void A_party_whose_people_are_with_it_is_not_touched()
    {
        var (world, party, _) = SavedOnTheRoad("lw:crew:test");
        using var __ = world;
        Assert.Equal(1, RoadParties.Gather(world));
        var anchor = party.Saved!.Anchor;
        Assert.Equal(0, RoadParties.Gather(world));
        Assert.Equal(anchor, party.Saved.Anchor);
    }
}
