using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Xunit;

[Collection("settings")]
public sealed class KindnessReleaseWorldTests
{
    [SkippableTheory]
    [InlineData("Released", true, true)]
    [InlineData("Released", false, false)]
    [InlineData("GotOut", true, false)]
    [InlineData("Bought", true, false)]
    public void Native_held_cause_credits_only_a_named_squad_release(string cause, bool squadActor, bool credited)
    {
        var assembly = typeof(World).Assembly;
        var causeType = assembly.GetType("Meitou.Simulation.Locks.HeldCause");
        if (causeType is null || !LifecycleWatch.BuildWatches().TryGetValue("Held", out var watch)) throw new SkipException("can't run here: causeType is null || !LifecycleWatch.BuildWatches().TryGetValue('Held', out var watch)");
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(deeds, (ITickSystem)Activator.CreateInstance(watch)!);
        var at = PrisonerDealsWorldTests.At;
        W.Spawn(world, "Bystander", W.Player, at);
        var helper = W.Spawn(world, "Leaf", squadActor ? W.Player : W.Bandits, at);
        var prisoner = W.Spawn(world, "Prisoner", W.Bandits, at);
        var cage = PrisonerDealsWorldTests.Hold(world, prisoner);
        cage.Owner = W.Bandits;
        cage.Lock!.Locked = false;
        world.RunTicks(2);

        const BindingFlags hidden = BindingFlags.NonPublic;
        if (cause == "Released")
            Assert.True(W.FreePrisoner(world, helper, squadActor ? W.Player : W.Bandits, prisoner));
        else
        {
            Assert.True(world.Fixtures.Release(world, prisoner));
            var note = world.Fixtures.GetType().GetMethod("NoteHeld", hidden | BindingFlags.Instance)!;
            note.Invoke(world.Fixtures, [world, prisoner, Enum.Parse(causeType, cause), helper]);
        }
        world.RunTicks(2);

        Assert.Equal(credited ? 1 : 0, deeds.Deeds.Kindness.Freed);
        if (credited) Assert.Equal("Leaf", Assert.Single(deeds.Deeds.Kindness.People).Helper);
    }

    [SkippableTheory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void Cage_release_needs_the_players_fresh_crime_and_the_same_live_prisoner(bool reportCrime, bool freed, bool later, bool credited)
    {
        var hook = typeof(World).Assembly.GetType("Meitou.Simulation.Crime.ICrimeObserver");
        var report = typeof(CrimeSystem).GetMethods().FirstOrDefault(m => m.Name == "SetPending" && m.GetParameters().Length >= 6);
        if (hook is null || report is null || !LastingActors.Available || !LifecycleWatch.BuildWatches().TryGetValue("Held", out var watch)) throw new SkipException("can't run here: hook is null || report is null || !LastingActors.Available || !LifecycleWatch.BuildWatches().TryGetValue('Held', out var watch)");
        var data = W.Data([]);
        var crimes = new CrimeSystem(data.Relations);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(crimes, deeds, (ITickSystem)Activator.CreateInstance(watch)!);
        var at = PrisonerDealsWorldTests.At;
        var helper = W.Spawn(world, "Leaf", W.Player, at);
        var prisoner = W.Spawn(world, "Prisoner", W.Bandits, at);
        var cage = PrisonerDealsWorldTests.Hold(world, prisoner);
        cage.Owner = W.Bandits;
        cage.Lock!.Locked = false;
        world.RunTicks(2);

        if (reportCrime)
        {
            var args = new List<object?> { world, helper.Slot, CrimeCode.Terrorism, W.Bandits, prisoner, 3f };
            args.AddRange(report.GetParameters().Skip(args.Count).Select(p => p.DefaultValue));
            Assert.True((bool)report.Invoke(crimes, args.ToArray())!);
        }
        if (later) world.RunTicks(2);
        typeof(CharacterCold).GetProperty("Freed")!.SetValue(world.Characters.Cold(prisoner.Slot), freed);
        Assert.True(world.Fixtures.Release(world, prisoner));
        world.RunTicks(2);

        // A direct fixture mutation says Other on 0.26. Crime correlation is reserved for older clients.
        credited &= typeof(World).Assembly.GetType("Meitou.Simulation.Locks.HeldCause") is null;
        Assert.Equal(credited ? 1 : 0, deeds.Deeds.Kindness.Freed);
        if (credited)
        {
            var deed = Assert.Single(deeds.Deeds.Kindness.People);
            Assert.Equal("Leaf", deed.Helper);
            Assert.Equal("Dust Bandits", deed.Captor);
            Assert.Equal(LastingActors.Of(world.Characters.Cold(prisoner.Slot)!), deed.Actor);
        }
    }
}
