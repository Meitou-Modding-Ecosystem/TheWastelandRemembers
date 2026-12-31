using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Xunit;

/// <summary>Jame (Discord, 2026-12-29): a leg taken off a downed rival grew back at once, "an infinite prosthetic producing machine".</summary>
[Collection("settings")]
public sealed class RivalLimbWorldTests
{
    const string Leg = "96136-Newwworld.mod";

    [Fact]
    public void A_rival_is_fitted_with_a_leg_once_for_each_hunt()
    {
        const string name = "Legless rival";
        var limb = W.Rec(Leg, FcsRecordType.LimbReplacement, "Economy Leg");
        limb.Ints["slot"] = 52;                             // the left leg
        limb.Floats["HP"] = limb.Floats["HP 1"] = 100;
        var data = W.Data([limb, W.Rec("r-" + name, FcsRecordType.Character, name)]);
        var rivals = new RivalsSystem(data);
        var bag = new Inventory(20, 20);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        var part = new HealthPart(new BodyPartTemplate { StringId = "left-leg", Name = "Left Leg", Type = BodyPartType.Leg, CollapsePart = 0x20 }, 1, 100)
            { Limb = LimbState.Stump };
        var body = world.Characters.Cold(enemy.Slot)!.Medical = new MedicalState([part]);
        rivals.Read(W.SavedRival(name, "lost a leg to your squad", 0, 500, 0, boosted: 0, next: 0));

        world.RunTicks(421);
        Assert.Equal(LimbState.Replaced, part.Limb);
        Assert.Single(bag.Items, i => i.Record == Leg);

        for (int taken = 0; taken < 3; taken++)
        {
            if (body.RemoveReplacement(2) is { } leg) bag.Remove(leg);
            world.RunTicks(421);
            Assert.Equal(LimbState.Stump, part.Limb);
            Assert.DoesNotContain(bag.Items, i => i.Record == Leg);
        }

        // nor for the next hunt: the starving have one leg in them, not one a week (the user, 2026-12-30)
        var rival = Assert.Single((List<RivalsSystem.Rival>)typeof(RivalsSystem)
            .GetField("rivals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rivals)!);
        typeof(RivalsSystem).GetMethod("BeginRecovery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, [rival, 0.0]);
        world.RunTicks(421);
        Assert.Equal(LimbState.Stump, part.Limb);
        Assert.DoesNotContain(bag.Items, i => i.Record == Leg);
        Assert.NotEqual(ProstheticRules.Able.Fights, rival.Able);
    }

    static HealthPart Part(string id, BodyPartType type, int bit, bool lost) =>
        new(new BodyPartTemplate { StringId = id, Name = id, Type = type, CollapsePart = bit }, 1, 100) { Limb = lost ? LimbState.Stump : LimbState.Original };

    static RivalsSystem.Rival Only(RivalsSystem rivals) => Assert.Single((List<RivalsSystem.Rival>)typeof(RivalsSystem)
        .GetField("rivals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rivals)!);

    /// <summary>Without the left arm a two-handed weapon goes for one that takes one hand; without the right one nothing is held, so it's feet. What
    /// they were good at comes along, or they'd come back weaker for it (the user, 2026-12-30).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_arm_short_they_fight_another_way_and_no_worse(bool leftLost)
    {
        const string name = "One-armed rival";
        FcsRecord Blade(string id, int category) { var w = W.Rec(id, FcsRecordType.Weapon, id); w.Ints["skill category"] = category; return w; }
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["weapons"] = [new FcsReference("w-plank", 1, 0, 100), new FcsReference("w-sabre", 1, 0, 100)];
        var data = W.Data([Blade("w-plank", 3), Blade("w-sabre", 1), character]);
        var rivals = new RivalsSystem(data);
        var bag = new Inventory(20, 20);
        var plank = data.Items.Create("w-plank")!;
        plank.Section = "back";
        bag.Items.Add(plank);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        var cold = world.Characters.Cold(enemy.Slot)!;
        var st = cold.Stats = new CharacterStats();
        foreach (var k in Enum.GetValues<StatsEnumerated>().Where(k => k != 0)) st[k] = 10;
        st[StatsEnumerated.HeavyWeapons] = 40;
        var body = cold.Medical = new MedicalState([Part("left-arm", BodyPartType.Arm, 4, leftLost), Part("right-arm", BodyPartType.Arm, 2, !leftLost)]);
        rivals.Read(W.SavedRival(name, "lost an arm to your squad", 0, 500, 0, boosted: 0, next: 0));

        world.RunTicks(421);

        Assert.False(body.ArmWorks(leftLost));                              // the poor get no arm
        Assert.Equal(ProstheticRules.Able.Fights, Only(rivals).Able);
        if (leftLost)
        {
            Assert.Equal("w-sabre", Assert.Single(bag.Items, i => i.Type == FcsRecordType.Weapon).Record);
            Assert.True(st[StatsEnumerated.Sabres] >= 40, $"sabres {st[StatsEnumerated.Sabres]}");
        }
        else Assert.True(st[StatsEnumerated.MartialArts] >= 40, $"martial arts {st[StatsEnumerated.MartialArts]}");
        Assert.True(st[StatsEnumerated.MeleeAttack] * ProstheticRules.ArmCost >= 14.9f, $"attack {st[StatsEnumerated.MeleeAttack]}, of which 66% counts");
        float attack = st[StatsEnumerated.MeleeAttack];
        world.RunTicks(842);
        Assert.Equal(attack, st[StatsEnumerated.MeleeAttack]);              // once
    }

    /// <summary>Someone who can't walk, with nobody to send, doesn't come crawling.</summary>
    [Fact]
    public void One_who_cannot_walk_and_has_no_friends_gives_it_up_and_it_is_saved()
    {
        const string name = "Crawling rival";
        var data = W.Data([W.Rec("r-" + name, FcsRecordType.Character, name)]);         // no legs to be had in this world
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(5000, 150, 0), new Inventory(20, 20));
        world.Characters.Cold(enemy.Slot)!.Medical = new MedicalState([Part("left-leg", BodyPartType.Leg, 0x20, true)]);
        rivals.Read(W.SavedRival(name, "lost a leg to your squad", 0, 5000, 0, boosted: 0, next: 0));
        var r = Only(rivals);
        r.LimbsHad = 1 << 2;                                                 // had their one leg already
        r.Arms = 0.66f;
        world.RunTicks(421);
        Assert.Equal((ProstheticRules.Able.NoLegs, RivalsSystem.Phase.Settled), (r.Able, r.Phase));

        using var saved = new MemoryStream();
        rivals.Write(saved);
        saved.Position = 0;
        var again = new RivalsSystem(data);
        again.Read(saved);
        var back = Only(again);
        Assert.Equal((r.LimbsHad, r.Arms, r.Stride, r.Able, r.FriendsBeaten, r.Friends), (back.LimbsHad, back.Arms, back.Stride, back.Able, back.FriendsBeaten, back.Friends));
    }
}
