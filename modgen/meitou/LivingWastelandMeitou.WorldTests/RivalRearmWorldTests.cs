using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Xunit;

[Collection("settings")]
public sealed class RivalRearmWorldTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_returning_rival_fills_empty_equipment_slots_and_keeps_their_own_gear(bool keptGear)
    {
        const string name = "Returning rival";
        var sword = W.Rec("rival-weapon", FcsRecordType.Weapon, "Sabre");
        var coat = W.Rec("rival-coat", FcsRecordType.Armour, "Travelling coat");
        coat.Ints["slot"] = (int)AttachSlot.Body;
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["weapons"] = [new FcsReference(sword.StringId, 1, 0, 100)];
        character.References["clothing"] = [new FcsReference(coat.StringId, 1, 100, 0)];
        var data = W.Data([sword, coat, character]);
        var rivals = new RivalsSystem(data);
        var bag = new Inventory(20, 20);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        var cold = world.Characters.Cold(enemy.Slot)!;
        ItemInstance? keptSword = null;
        ItemInstance? keptCoat = null;
        if (keptGear)
        {
            keptSword = data.Items.Create(sword.StringId)!;
            keptSword.Section = "hip";
            keptCoat = data.Items.Create(coat.StringId)!;
            keptCoat.Section = "armour";
            bag.Items.AddRange([keptSword, keptCoat]);
        }
        rivals.Read(W.SavedRival(name, "barely survived your squad", 0, 500, 0, boosted: 0, next: 0));

        world.RunTicks(421);

        var weapon = Assert.Single(bag.Items, i => i.Type == FcsRecordType.Weapon);
        var armour = Assert.Single(bag.Items, i => i.Section == "armour");
        Assert.NotEqual("main", weapon.Section);
        Assert.Equal(sword.StringId, weapon.Record);
        Assert.Equal(coat.StringId, armour.Record);
        if (keptGear)
        {
            Assert.Same(keptSword, weapon);
            Assert.Same(keptCoat, armour);
        }
        else
        {
            Assert.Equal(20, armour.Level);
            Assert.NotNull(cold.Fighter);
        }
    }
}
