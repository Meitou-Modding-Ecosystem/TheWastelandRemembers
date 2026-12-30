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

        // the next hunt, days later, is another matter
        var rival = Assert.Single((List<RivalsSystem.Rival>)typeof(RivalsSystem)
            .GetField("rivals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rivals)!);
        typeof(RivalsSystem).GetMethod("BeginRecovery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, [rival, 0.0]);
        world.RunTicks(421);
        Assert.Equal(LimbState.Replaced, part.Limb);
        Assert.Single(bag.Items, i => i.Record == Leg);
    }

    /// <summary>Jame (Discord, 2026-12-29): "infinite legs and 0 arms". A poor rival came for revenge without an arm to swing with.</summary>
    [Theory]
    [InlineData(8, true)]                                   // a polearm takes both
    [InlineData(0, false)]                                  // a katana takes the right one
    public void A_poor_rival_without_arms_gets_what_the_weapon_takes(int category, bool both)
    {
        const string name = "Armless rival";
        FcsRecord Arm(string id, int slot)
        {
            var arm = W.Rec(id, FcsRecordType.LimbReplacement, "Economy Arm");
            arm.Ints["slot"] = slot;
            arm.Floats["HP"] = arm.Floats["HP 1"] = 100;
            return arm;
        }
        var blade = W.Rec("w-blade", FcsRecordType.Weapon, "Blade");
        blade.Ints["skill category"] = category;
        var data = W.Data([Arm("96134-Newwworld.mod", 50), Arm("96137-Newwworld.mod", 51), blade, W.Rec("r-" + name, FcsRecordType.Character, name)]);
        var rivals = new RivalsSystem(data);
        var bag = new Inventory(20, 20);
        var weapon = data.Items.Create("w-blade")!;
        weapon.Section = "back";
        bag.Items.Add(weapon);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        HealthPart Stump(string id, int bit) => new(new BodyPartTemplate { StringId = id, Name = id, Type = BodyPartType.Arm, CollapsePart = bit }, 1, 100) { Limb = LimbState.Stump };
        var (left, right) = (Stump("left-arm", 4), Stump("right-arm", 2));
        var body = world.Characters.Cold(enemy.Slot)!.Medical = new MedicalState([left, right]);
        rivals.Read(W.SavedRival(name, "lost an arm to your squad", 0, 500, 0, boosted: 0, next: 0));

        world.RunTicks(421);
        Assert.True(body.ArmWorks(left: false));
        Assert.Equal(both, body.ArmWorks(left: true));
    }
}
