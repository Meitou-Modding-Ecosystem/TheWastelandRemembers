using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Xunit;

// {"carries": item or [items]} (content/x_carried.json): a line about what the traveller in front of the speaker has on them. The condition
// counts the items on the condition's character only (LwMod.CarriedOn), any of the set, not what the rest of the squad carries.
public class CarriedWorldTests
{
    [Fact]
    public void Carries_counts_any_item_of_the_set_on_that_character_only()
    {
        var world = W.World();
        var leafBag = new Inventory();
        var rukaBag = new Inventory();
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero, leafBag);
        var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(30, 0, 0), rukaBag);
        world.RunTicks(1);
        var goggles = new HashSet<string>(StringComparer.Ordinal) { "goggles", "ashland hat" };

        Assert.Equal(0, LwMod.CarriedOn(world, leaf, goggles));
        rukaBag.Items.Add(new ItemInstance { Record = "goggles", Name = "Ashlander Stormgoggles" });
        Assert.Equal(0, LwMod.CarriedOn(world, leaf, goggles));                  // Ruka's goggles aren't Leaf's
        Assert.Equal(1, LwMod.CarriedOn(world, ruka, goggles));
        leafBag.Items.Add(new ItemInstance { Record = "ashland hat", Name = "Ashland Hat" });
        leafBag.Items.Add(new ItemInstance { Record = "page", Name = "Folded Page" });
        Assert.Equal(1, LwMod.CarriedOn(world, leaf, goggles));                  // the other item of the set counts; others don't
    }

    [Fact]
    public void A_maker_counts_only_that_makers_blades()
    {
        var world = W.World();
        var bag = new Inventory();
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero, bag);
        world.RunTicks(1);
        var katana = new HashSet<string>(StringComparer.Ordinal) { "katana" };

        bag.Items.Add(new ItemInstance { Record = "katana", Name = "Katana", CompanyId = "catun" });
        Assert.Equal(1, LwMod.CarriedOn(world, leaf, katana));
        Assert.Equal(0, LwMod.CarriedOn(world, leaf, katana, "cross"));        // a shop katana isn't the Emperor's
        bag.Items.Add(new ItemInstance { Record = "katana", Name = "Katana", CompanyId = "cross" });
        Assert.Equal(1, LwMod.CarriedOn(world, leaf, katana, "cross"));
    }

    [Fact]
    public void Gear_level_reads_the_best_equipped_blade_and_armour_piece_only()
    {
        var world = W.World();
        var bag = new Inventory();
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero, bag);
        world.RunTicks(1);
        Assert.Equal(0, LwMod.GearLevelOn(world, leaf, armour: false));
        Assert.Equal(0, LwMod.GearLevelOn(world, leaf, armour: true));

        bag.Items.Add(new ItemInstance { Record = "katana", Name = "Katana", Type = FcsRecordType.Weapon, Level = 5, Section = "hip" });       // Rusted Junk
        bag.Items.Add(new ItemInstance { Record = "nodachi", Name = "Nodachi", Type = FcsRecordType.Weapon, Level = 80, Section = "main" });    // Edge 3, in the bag
        bag.Items.Add(new ItemInstance { Record = "shirt", Name = "Shirt", Type = FcsRecordType.Armour, Level = 20, Section = "shirt" });       // Shoddy
        bag.Items.Add(new ItemInstance { Record = "plate", Name = "Plate", Type = FcsRecordType.Armour, Level = 95, Section = "main" });        // Masterwork, in the bag
        Assert.Equal(5, LwMod.GearLevelOn(world, leaf, armour: false));
        Assert.Equal(20, LwMod.GearLevelOn(world, leaf, armour: true));

        bag.Items.Add(new ItemInstance { Record = "sabre", Name = "Sabre", Type = FcsRecordType.Weapon, Level = 70, Section = "back" });        // Edge 1, worn
        bag.Items.Add(new ItemInstance { Record = "hat", Name = "Hat", Type = FcsRecordType.Armour, Level = 80, Section = "head" });            // Specialist
        Assert.Equal(70, LwMod.GearLevelOn(world, leaf, armour: false));
        Assert.Equal(80, LwMod.GearLevelOn(world, leaf, armour: true));
    }
}
