using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Locks;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Roadmap 2.196: a squadmate who serves their time, is bailed or pays gets a History line; one who broke out of jail got nothing.
/// The cage is left by the engine's own calls. Skipped before Meitou 0.26, which doesn't say how somebody left a cage.</summary>
[Collection("settings")]
public sealed class JailbreakWorldTests
{
    sealed class Jail : IDisposable
    {
        readonly (bool Remember, int Talk) old = (LwMod.Settings.WitnessesRememberFaces, LwMod.Settings.Talk);
        public readonly SimWorld World;
        public readonly LwDeedsSystem System;
        public readonly NewsSystem News;
        public readonly CrimeSystem Crimes;
        public readonly int Law;
        public readonly CharacterId Ruka, Leaf, Guard;
        public readonly Fixture Cage;

        public Jail(float sentence = 48, bool bounty = true, int? owner = null)
        {
            if (!LifecycleWatch.HasHeldCause || !LifecycleWatch.BuildWatches().TryGetValue("Held", out var watch)) throw new SkipException("can't run here: no held cause");
            (LwMod.Settings.WitnessesRememberFaces, LwMod.Settings.Talk) = (true, 100);
            var at = PrisonerDealsWorldTests.At;
            var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
            town.References["faction"] = [new FcsReference("law-t", 0, 0, 0)];
            var law = W.Rec("law-t", FcsRecordType.Faction, "Shek Kingdom");
            law.Bools["offers bounties"] = true;
            var data = W.Data([law, town], [new TownPlacement("i-squin", "town-squin", at, null)]);
            (System, News, Crimes) = (new([], data), new(data), new(data.Relations));
            Law = data.FactionIndex("law-t");
            World = W.World(Crimes, System, News, new LwSystem(null, null, data), (ITickSystem)Activator.CreateInstance(watch)!);
            Ruka = W.Spawn(World, "Ruka", W.Player, at);
            Leaf = W.Spawn(World, "Leaf", W.Player, at + Vector3.UnitX * 30);
            Guard = W.Spawn(World, "Guard", Law, at + Vector3.UnitX * 60);
            Cage = PrisonerDealsWorldTests.Hold(World, Ruka);
            Cage.Owner = owner ?? Law;
            typeof(Fixture).GetProperty("Site")!.SetValue(Cage, Enumerable.Range(0, data.Sites.Count).First(i => data.Sites[i].Town.Name == "Squin"));
            Him.Bounties ??= new();
            if (bounty) Him.Bounties.Get(Law, "Shek Kingdom").Amount = 2000;
            Him.Bounties.Get(int.MinValue, "").Amount = 500;                // what gangs hold against them, which Meitou files under no faction
            (Him.SentenceStart, Him.SentenceLength) = (World.GameHours, sentence);
            World.RunTicks(31);
        }

        public CharacterCold Him => World.Characters.Cold(Ruka.Slot)!;
        public string[] Told => [.. System.Deeds.Record.History.Select(h => h.Text).Where(t => t.Contains("Ruka"))];
        public string[] Words => [.. ((NewsBoard)typeof(NewsSystem).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).First(f => f.FieldType == typeof(NewsBoard))
            .GetValue(News)!).Items.Select(n => n.Text)];

        public void Open() => Cage.Lock!.Locked = false;
        public void GetOut() { Open(); Assert.True(World.Fixtures.GetOut(World, Ruka, Crimes)); World.RunTicks(31); }
        public void Pass(double hours) { World.GameHours += hours; World.RunTicks(31); }

        public void Dispose()
        {
            World.Dispose();
            (LwMod.Settings.WitnessesRememberFaces, LwMod.Settings.Talk) = old;
        }
    }

    static string? Bark(SimWorld world, CharacterId who) =>
        ((IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!)[who]?.ToString();

    [SkippableFact]
    public void One_who_breaks_out_is_told_of_once_they_are_clear_and_the_towns_talk()
    {
        using var jail = new Jail();
        jail.GetOut();
        Assert.Empty(jail.Told);                                         // still at the gate
        jail.Pass(1.1);
        Assert.Equal(["Ruka broke out of the cells at Squin."], jail.Told);
        Assert.Equal(["They say Ruka broke out of the cells at Squin."], jail.Words);
        Assert.Contains(Enumerable.Range(0, 3), r => Bark(jail.World, jail.Ruka)?.Contains(JailbreakRules.Clear(false, (ulong)r)) == true);
        jail.Pass(7);
        jail.World.RunTicks(600);
        Assert.Contains(Enumerable.Range(0, 60), r => Bark(jail.World, jail.Guard)?.Contains(JailbreakRules.Remark("Shek Kingdom", (ulong)r)) == true);
        Assert.Single(jail.Told);                                        // the squad hearing its own story is no second entry
    }

    [SkippableTheory]
    [InlineData("opened")]
    [InlineData("lifted")]
    [InlineData("picked")]
    [InlineData("forced")]
    public void The_squadmate_who_opened_the_cage_is_named(string way)
    {
        using var jail = new Jail();
        var leaf = jail.World.Characters.Cold(jail.Leaf.Slot)!;
        if (way == "picked") leaf.PickingLock = jail.Cage.Id;
        if (way == "forced") leaf.ForcingLock = jail.Cage.Id;
        jail.World.RunTicks(31);
        leaf.PickingLock = leaf.ForcingLock = null;
        jail.Open();
        if (way == "opened") Assert.True(W.FreePrisoner(jail.World, jail.Leaf, W.Player, jail.Ruka));
        else if (way == "lifted") Assert.True(jail.World.Fixtures.LiftOut(jail.World, jail.Ruka, jail.Leaf.Slot, jail.Crimes));
        else jail.GetOut();
        jail.World.RunTicks(31);
        jail.Pass(1.1);
        Assert.Equal(["Leaf broke Ruka out of the cells at Squin."], jail.Told);
        Assert.Equal(["They say Leaf got Ruka out of the cells at Squin. Walked them right out."], jail.Words);
    }

    [SkippableTheory]
    [InlineData("served")]
    [InlineData("no bounty")]
    [InlineData("own cage")]
    [InlineData("gang")]
    [InlineData("slave")]
    [InlineData("guard")]
    [InlineData("caught again")]
    public void No_jailbreak_is_told_when_it_was_none(string why)
    {
        using var jail = new Jail(why == "served" ? 0.001f : 48, why != "no bounty", why == "own cage" ? W.Player : why == "gang" ? W.Bandits : null);
        if (why == "served") jail.Pass(0.1);
        if (why == "slave") jail.Him.SlaveState = 1;
        jail.Open();
        if (why == "guard") Assert.True(W.FreePrisoner(jail.World, jail.Guard, jail.Law, jail.Ruka));
        else jail.GetOut();
        jail.World.RunTicks(31);
        if (why == "caught again")
        {
            Assert.True(jail.System.Deeds.Record.AnyBrokeOut);
            (jail.Him.InWhat, jail.Him.InSomething) = (jail.Cage.Id, HeldState.Imprisoned);
            jail.World.RunTicks(31);
        }
        Assert.False(jail.System.Deeds.Record.AnyBrokeOut);
        jail.Pass(2);
        Assert.DoesNotContain(jail.Told, t => t.Contains("broke"));
        Assert.Empty(jail.Words);
    }

    [SkippableFact]
    public void An_escape_saved_before_it_is_told_is_told_after_the_load_and_the_same_one_next_night_is_not()
    {
        using var jail = new Jail();
        jail.World.Characters.Cold(jail.Leaf.Slot)!.PickingLock = jail.Cage.Id;
        jail.World.RunTicks(31);
        jail.GetOut();
        jail.World.Characters.Cold(jail.Leaf.Slot)!.PickingLock = null;
        using var saved = PrisonerDealsWorldTests.Save(jail.System);
        jail.System.Deeds.Record.SetBrokeOut(Assert.Single(Keys(jail)), null);
        saved.Position = 0;
        jail.System.Read(saved);
        jail.Pass(1.1);
        Assert.Equal(["Leaf broke Ruka out of the cells at Squin."], jail.Told);
        Assert.False(jail.System.Deeds.Record.AnyBrokeOut);

        jail.Cage.Occupant = jail.Ruka;
        (jail.Him.InWhat, jail.Him.InSomething) = (jail.Cage.Id, HeldState.Imprisoned);
        jail.World.Characters.Cold(jail.Leaf.Slot)!.PickingLock = jail.Cage.Id;
        jail.World.RunTicks(31);
        jail.World.Characters.Cold(jail.Leaf.Slot)!.PickingLock = null;
        jail.GetOut();
        Assert.True(jail.System.Deeds.Record.AnyBrokeOut);
        jail.Pass(24);
        Assert.Single(jail.Told);
    }

    static IEnumerable<string> Keys(Jail jail) => [jail.System.Deeds.Who(jail.World, jail.Ruka, jail.Him)];
}
