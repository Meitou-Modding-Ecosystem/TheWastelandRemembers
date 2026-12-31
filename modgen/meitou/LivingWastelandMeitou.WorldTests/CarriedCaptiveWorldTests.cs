using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

// #3031 (a player's log): Anti-Slavers told the squad "A slaver. I won't forget the face." and added heat while two of them carried their
// own downed squadmate. The vanilla condition counts anyone carried; TWR's lines about captives also ask LwMod.CarryingStranger.
public class CarriedCaptiveWorldTests
{
    [Fact]
    public void A_downed_squadmate_carried_is_no_captive_but_a_carried_bandit_is()
    {
        using var world = W.World();
        var feetgore = W.Spawn(world, "Feetgore", W.Player, new Vector3(0, 150, 0));
        var grok = W.Spawn(world, "Grok", W.Player, new Vector3(1, 150, 0));
        var bandit = W.Spawn(world, "Hungry bandit", W.Bandits, new Vector3(2, 150, 0));
        Assert.False(LwMod.CarryingStranger(world, feetgore));            // empty hands
        world.Characters.Cold(feetgore.Slot)!.Carrying = grok;
        Assert.False(LwMod.CarryingStranger(world, feetgore));            // their own: the old check called this slaving
        world.Characters.Cold(feetgore.Slot)!.Carrying = bandit;
        Assert.True(LwMod.CarryingStranger(world, feetgore));
    }

    // #3031: the lookout called Land Bats "someone" not here to trade
    [Fact]
    public void A_beast_is_an_animal_and_a_person_is_not()
    {
        using var world = W.World();
        var bandit = W.Spawn(world, "Hungry bandit", W.Bandits, Vector3.Zero);
        var bat = W.Spawn(world, "Landbat", W.Bandits, Vector3.UnitX);
        world.Characters.Cold(bat.Slot)!.Animal = new Meitou.Data.Gameplay.Bodies.AnimalData { StringId = "landbat" };
        Assert.False(LwMod.IsAnimal(world, bandit));
        Assert.True(LwMod.IsAnimal(world, bat));
        Assert.False(LwMod.IsAnimal(world, CharacterId.None));
    }

    /// <summary>"Buy a cudgel, at least" to somebody with no arms (bench, 2026-12-30).</summary>
    [Fact]
    public void Somebody_with_no_arms_has_no_hand_to_hold_a_weapon_until_one_is_fitted()
    {
        using var world = W.World();
        var leaf = W.Spawn(world, "Leaf", W.Player, new(0, 150, 0));
        Meitou.Simulation.Bodies.HealthPart Arm(string side) => new(new Meitou.Data.Gameplay.Bodies.BodyPartTemplate { StringId = side, Name = side,
            Type = Meitou.Data.Gameplay.Bodies.BodyPartType.Arm }, 1, 100);
        var arms = new[] { Arm("Left Arm"), Arm("Right Arm") };
        world.Characters.Cold(leaf.Slot)!.Medical = new(arms);
        Assert.True(LwMod.HasHand(world, leaf));
        arms[0].Limb = Meitou.Simulation.Bodies.LimbState.Stump;
        Assert.True(LwMod.HasHand(world, leaf));
        arms[1].Limb = Meitou.Simulation.Bodies.LimbState.Stump;
        Assert.False(LwMod.HasHand(world, leaf));
        arms[1].Limb = Meitou.Simulation.Bodies.LimbState.Replaced;
        Assert.True(LwMod.HasHand(world, leaf));
    }
}
