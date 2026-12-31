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

    // Alcomancer (Discord, 2026-12-26): stripped rivals came back in a coat and nothing else
    [Fact]
    public void A_stripped_rival_comes_back_dressed_from_head_to_foot()
    {
        const string name = "Stripped rival";
        FcsRecord Piece(string id, AttachSlot slot)
        {
            var piece = W.Rec(id, FcsRecordType.Armour, id);
            piece.Ints["slot"] = (int)slot;
            return piece;
        }
        FcsRecord coat = Piece("s-coat", AttachSlot.Body), hat = Piece("s-hat", AttachSlot.Hat), rags = Piece("s-rags", AttachSlot.Legs),
            trousers = Piece("s-trousers", AttachSlot.Legs), shirt = Piece("s-shirt", AttachSlot.Shirt), ownShirt = Piece("s-own-shirt", AttachSlot.Shirt),
            boots = Piece("s-boots", AttachSlot.Boots), noBoots = Piece("s-no-boots", AttachSlot.Boots);
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["clothing"] =
        [
            new FcsReference(coat.StringId, 1, 100, 0), new FcsReference(hat.StringId, 1, 100, 0), new FcsReference(rags.StringId, 1, 20, 0),
            new FcsReference(trousers.StringId, 1, 80, 0), new FcsReference(shirt.StringId, 1, 100, 0),
            new FcsReference(noBoots.StringId, 0, 100, 0),      // no quantity: Meitou never wears it
            new FcsReference(boots.StringId, 1, 50, 0),
        ];
        var data = W.Data([coat, hat, rags, trousers, shirt, ownShirt, boots, noBoots, character]);
        var rivals = new RivalsSystem(data);
        var bag = new Inventory(20, 20);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        var kept = data.Items.Create(ownShirt.StringId)!;
        kept.Section = "shirt";
        bag.Items.Add(kept);
        rivals.Read(W.SavedRival(name, "barely survived your squad", 0, 500, 0, boosted: 0, next: 0));

        world.RunTicks(421);

        string Worn(string section) => Assert.Single(bag.Items, i => i.Section == section).Record;
        Assert.Equal(coat.StringId, Worn("armour"));
        Assert.Equal(hat.StringId, Worn("head"));
        Assert.Equal(trousers.StringId, Worn("legs"));      // the likelier of the two
        Assert.Equal(boots.StringId, Worn("boots"));
        Assert.Same(kept, Assert.Single(bag.Items, i => i.Section == "shirt"));
        Assert.Equal(5, bag.Items.Count);                   // nothing spare in the pack
    }

    [Fact]
    public void Someone_who_usually_goes_barefoot_still_does()
    {
        const string name = "Barefoot rival";
        var boots = W.Rec("b-boots", FcsRecordType.Armour, "Boots");
        boots.Ints["slot"] = (int)AttachSlot.Boots;
        var none = W.Rec("b-none", FcsRecordType.Armour, "None");
        none.Ints["slot"] = (int)AttachSlot.Boots;
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["clothing"] = [new FcsReference(boots.StringId, 1, 10, 0), new FcsReference(none.StringId, -1, 90, 0)];
        var rivals = new RivalsSystem(W.Data([boots, none, character]));
        var bag = new Inventory(20, 20);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        rivals.Read(W.SavedRival(name, "barely survived your squad", 0, 500, 0, boosted: 0, next: 0));
        world.RunTicks(421);
        Assert.Empty(bag.Items);
    }
}
