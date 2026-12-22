using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Locks;
using Xunit;

[Collection("settings")]
public sealed class RivalEligibilityWorldTests
{
    [SkippableTheory]
    [InlineData("own", true, false, true)]
    [InlineData("own", true, true, true)]
    [InlineData("enemy", true, false, false)]
    [InlineData("player", true, false, false)]
    [InlineData("own", false, false, false)]
    [InlineData("corpse", true, false, false)]
    public void A_bed_rescue_changes_the_grudge_only_for_a_foe_the_squad_downed(string rescue, bool downed, bool afterFight, bool credited)
    {
        var engine = typeof(World).Assembly;
        if (engine.GetType("Meitou.Simulation.Locks.HeldCause") is null) throw new SkipException("can't run here: engine.GetType('Meitou.Simulation.Locks.HeldCause') is null");
        var watch = LifecycleWatch.BuildWatches()[nameof(LifecycleWatch.Held)];
        var data = W.Data([]);
        var rivals = new RivalsSystem(data);
        var carry = new CarrySystem(new GameConstants(), new BodyOptions());
        var beds = new BedSystem(data) { Carry = carry };
        using var world = W.World(rivals, (ITickSystem)Activator.CreateInstance(watch)!);
        var at = PrisonerDealsWorldTests.At;
        var leaf = W.Spawn(world, "Leaf", W.Player, at);
        var foe = W.Spawn(world, "Opponent", W.Bandits, at);
        var carrier = rescue == "player" ? leaf : W.Spawn(world, "Carrier", rescue == "enemy" ? W.Bandits + 1 : W.Bandits, at);
        var opponent = world.Characters.Cold(foe.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(opponent.Medical, downed);
        rivals.Hit(world, W.Hit(world, leaf, foe), opponent, world.Characters.Cold(leaf.Slot), "Leaf", leader: !downed);
        world.RunTicks(2);
        if (afterFight) rivals.FightEnded(world, won: true);
        if (rescue == "corpse") typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(opponent.Medical, true);

        var bed = new Fixture { Id = "rescue-bed", Building = "bed-building", Kind = FixtureKind.Bed, Position = at, Owner = W.Bandits };
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", hidden)!.GetValue(world.Fixtures)!).Add(bed.Id, bed);
        var lifter = world.Characters.Cold(carrier.Slot)!;
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.Carrying))!.SetValue(lifter, foe);
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(opponent, carrier);
        typeof(BedSystem).GetMethod("LayIn", hidden)!.Invoke(beds, [world, carrier.Slot, lifter, foe, bed]);
        Assert.Equal(foe, bed.Occupant);
        world.RunTicks(2);
        if (!afterFight) rivals.FightEnded(world, won: true);
        world.GameHours += 10;
        world.RunTicks(350);

        if (rescue == "corpse")
        {
            Assert.Empty(rivals.Told());
            Assert.DoesNotContain(world.TakeMessages(), line => line.Contains("carried to safety"));
            return;
        }
        var rival = Assert.Single(rivals.Told());
        Assert.Equal(credited, rival.Grudge.Contains("carried to safety"));
        Assert.Equal(credited, world.TakeMessages().Any(line => line.Contains("carried to safety")));
    }

    [Theory]
    [InlineData("Fogmen", "18893-rebirth.mod", "", false)]
    [InlineData("Ocean Dwellers", "96359-rebirth.mod", "", false)]
    [InlineData("Thrall Masters", "thrall-fixture", "", false)]
    [InlineData("Dust Bandit Chapter", "another-faction", "Deadhive Soldier", false)]
    [InlineData("Cannibals", "518-gamedata.base", "", true)]
    [InlineData("Hive Colony", "18000-gamedata.base", "Hive Worker Drone", false)]
    [InlineData("Hive Colony", "56777-Dialogue.mod", "Hive Soldier Drone", false)]
    [InlineData("Hive Colony", "18000-gamedata.base", "Hive Prince", true)]
    [InlineData("Hive Diaspora", "fixture-hive", "Hive Worker Drone", true)]
    public void Only_people_who_can_hold_a_grudge_become_rivals(string factionName, string factionId, string race, bool eligible)
    {
        var data = W.Data([W.Rec(factionId, FcsRecordType.Faction, factionName)]);
        int faction = Array.FindIndex(data.Factions.ToArray(), f => f.Id == factionId);
        Assert.True(faction >= 0);
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Opponent", faction, new Vector3(500, 150, 0));
        var candidate = world.Characters.Cold(enemy.Slot)!;
        candidate.Race = new RaceData { Name = race };

        rivals.Hit(world, W.Hit(world, leaf, enemy), candidate, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);

        Assert.Equal(eligible, candidate.Name != "Opponent");
    }

    [Fact]
    public void A_candidate_with_a_failing_vital_part_is_left_alone()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Opponent", W.Bandits, new Vector3(500, 150, 0));
        var candidate = world.Characters.Cold(enemy.Slot)!;
        var head = new HealthPart(new BodyPartTemplate { StringId = "head", Name = "Head", Type = BodyPartType.Head, Vital = true }, 1, 100) { Flesh = -1 };
        candidate.Medical = new MedicalState([head]) { Blood = 65 };

        rivals.Hit(world, W.Hit(world, leaf, enemy), candidate, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);

        Assert.Equal("Opponent", candidate.Name);
    }

    [Fact]
    public void A_recovering_rivals_blood_is_protected_between_slow_passes()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Opponent", W.Bandits, new Vector3(500, 150, 0));
        var candidate = world.Characters.Cold(enemy.Slot)!;
        candidate.Race = new RaceData { Name = "Small race", MinBlood = 40, MaxBlood = 60 };
        candidate.Medical!.Blood = 32;

        rivals.Hit(world, W.Hit(world, leaf, enemy), candidate, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);
        world.RunTicks(2);
        candidate.Medical.Blood = 2;
        world.RunTicks(1);

        Assert.NotEqual("Opponent", candidate.Name);
        Assert.Equal(16, candidate.Medical.Blood);
    }
}
