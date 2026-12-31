using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;
using World = Meitou.Simulation.World;

// Jame, 2026-12-29: Shade was bandaged, turned in to the Shek Kingdom, and still thought she owed the squad.
[Collection("settings")]
public sealed class KindnessWrongedWorldTests
{
    static (World World, LwDeedsSystem Deeds, CharacterId Leaf, CharacterId Shade) Saved(params ITickSystem[] more)
    {
        Skip.IfNot(LastingActors.Available, "this Meitou has no lasting ids");
        var deeds = new LwDeedsSystem([], W.Data([]));
        var world = W.World([deeds, .. more]);
        var leaf = W.Spawn(world, "Leaf", W.Player, PrisonerDealsWorldTests.At);
        var shade = W.Spawn(world, "Shade", W.Bandits, PrisonerDealsWorldTests.At + Vector3.UnitX * 20);
        world.RunTicks(2);
        Tend(world, deeds, shade);
        Assert.Single(deeds.Deeds.Kindness.People);
        return (world, deeds, leaf, shade);
    }

    static void Tend(World world, LwDeedsSystem deeds, CharacterId who) =>
        KindnessWatch.Remember(world, deeds.Deeds, who, world.Characters.Cold(who.Slot)!, KindnessKind.Saved, "Leaf", critical: true);

    [SkippableTheory]
    [InlineData(1000, true)]
    [InlineData(0, false)]                       // nobody paid for them
    public void Turned_in_for_the_bounty_they_owe_the_squad_nothing(int cats, bool over)
    {
        var (world, deeds, leaf, shade) = Saved();
        using var _ = world;
        BountyReceipts.Paid(world, leaf, shade, W.Bandits, cats);
        Assert.Equal(over ? 0 : 1, deeds.Deeds.Kindness.People.Count);
        Assert.Equal(over, deeds.Deeds.Kindness.DownedBySquad(LastingActors.Of(world.Characters.Cold(shade.Slot)!), world.GameHours));   // bandaged again in the cage: no kindness

        using var save = new MemoryStream();
        deeds.Write(save);
        save.Position = 0;
        var restored = new LwDeedsSystem([], deeds.Deeds.Data);
        restored.Read(save);
        Assert.Equal(over ? 0 : 1, restored.Deeds.Kindness.People.Count);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]                          // the town guard's doing is not the squad's
    public void Put_in_a_cage_by_the_squad_they_owe_it_nothing(bool bySquad)
    {
        if (typeof(Meitou.Simulation.Locks.FixtureRegistry).GetMethod("CagingsOf", [typeof(long)]) is null ||
            !LifecycleWatch.BuildWatches().TryGetValue("Held", out var watch)) throw new SkipException("this Meitou doesn't say who put them in");
        var (world, deeds, leaf, shade) = Saved((ITickSystem)Activator.CreateInstance(watch)!);
        using var _ = world;
        var guard = W.Spawn(world, "Guard", W.Bandits, PrisonerDealsWorldTests.At);
        var cage = PrisonerDealsWorldTests.Hold(world, CharacterId.None);
        cage.Owner = W.Bandits;
        world.RunTicks(2);
        var imprison = world.Fixtures.GetType().GetMethods().First(m => m.Name == "Imprison" && m.GetParameters().Length is >= 5 and <= 6);
        var args = imprison.GetParameters().Select((p, i) => i switch { 0 => world, 1 => shade, 2 => cage, 3 => 1f, 4 => bySquad ? leaf : guard, _ => p.DefaultValue }).ToArray();
        Assert.Equal(true, imprison.Invoke(world.Fixtures, args));
        world.RunTicks(2);
        Assert.True(world.Characters.Cold(shade.Slot)!.IsImprisoned);
        Assert.Equal(bySquad ? 0 : 1, deeds.Deeds.Kindness.People.Count);
    }

    // On the bench (2026-12-29): Meitou names nobody when it was a player's order, only that they let go of them in the same tick.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Carried_into_a_cage_on_an_order_they_owe_the_squad_nothing(bool bySquad)
    {
        if (!LifecycleWatch.BuildWatches().TryGetValue("Carry", out var watch)) throw new SkipException("this Meitou doesn't tell of carrying");
        var (world, deeds, leaf, shade) = Saved((ITickSystem)Activator.CreateInstance(watch)!);
        using var _ = world;
        var guard = W.Spawn(world, "Guard", W.Bandits, PrisonerDealsWorldTests.At);
        var cage = PrisonerDealsWorldTests.Hold(world, CharacterId.None);
        cage.Owner = W.Bandits;
        var carrier = world.Characters.Cold((bySquad ? leaf : guard).Slot)!;
        void Holds(CharacterId whom, CharacterId by)
        {
            typeof(CharacterCold).GetProperty("Carrying")!.SetValue(carrier, whom);
            typeof(CharacterCold).GetProperty("CarriedBy")!.SetValue(world.Characters.Cold(shade.Slot)!, by);
        }
        Holds(shade, bySquad ? leaf : guard);
        world.RunTicks(1);
        Assert.Single(deeds.Deeds.Kindness.People);                       // carrying them is no wrong: it may be to a bed
        Holds(CharacterId.None, CharacterId.None);
        var imprison = world.Fixtures.GetType().GetMethods().First(m => m.Name == "Imprison" && m.GetParameters().Length is >= 3 and <= 6);
        Assert.Equal(true, imprison.Invoke(world.Fixtures, imprison.GetParameters().Select((p, i) => i switch { 0 => world, 1 => shade, 2 => cage, 3 => 1f, _ => p.DefaultValue }).ToArray()));
        world.RunTicks(2);
        Assert.Equal(bySquad ? 0 : 1, deeds.Deeds.Kindness.People.Count);
    }

    [SkippableFact]
    public void Beaten_down_by_the_squad_they_owe_it_nothing()
    {
        var (world, deeds, leaf, shade) = Saved();
        using var _ = world;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(shade.Slot)!.Medical, true);
        deeds.HitResolved(world, W.Hit(world, leaf, shade));
        Assert.Empty(deeds.Deeds.Kindness.People);
    }

    [SkippableFact]
    public void The_squads_own_slave_owes_it_nothing()
    {
        var (world, deeds, _, shade) = Saved();
        using var __ = world;
        var cold = world.Characters.Cold(shade.Slot)!;
        Meitou.Simulation.Locks.FixtureRegistry.Enslave(world, cold, world.Player.Faction);
        world.RunTicks(151);
        Assert.Empty(deeds.Deeds.Kindness.People);
    }
}
