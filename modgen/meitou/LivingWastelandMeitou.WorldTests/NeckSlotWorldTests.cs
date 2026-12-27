using System.Collections;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Modding;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Saving;
using Xunit;

// Another mod owns the neck (FCS slot 11): NUE's inventory registers "nue.neck" and hides it. Trophies.AddSlot then adds TWR's neck as a
// second section for slot 11 (Meitou 0.23 ModSlot.Secondary). This checks the engine's side of that: the refusal it matches on, and that
// a secondary neck section is accepted. Older Meitou has no Secondary: nothing to check.
[Collection("settings")]
public sealed class NeckSlotWorldTests
{
    [SkippableFact]
    public void The_registered_neck_slot_has_a_caption_when_supported()
    {
        var slotType = typeof(World).Assembly.GetType("Meitou.Simulation.Items.ModSlot");
        if (slotType?.GetProperty("Label") is not { } label) throw new SkipException("can't run here: slotType?.GetProperty('Label') is not { } label");
        var context = RecordHotkeyWorldTests.Context();

        Trophies.AddSlot(context, 336, 224);

        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var pending = typeof(ModContext).GetProperty("Pending", instance)!.GetValue(context)!;
        var slots = (IEnumerable)pending.GetType().GetProperty("Slots", instance)!.GetValue(pending)!;
        Assert.Equal("NECK", label.GetValue(Assert.Single(slots.Cast<object>())));
    }

    [SkippableFact]
    public void A_neck_slot_already_taken_by_another_mod_still_takes_ours_as_a_second_section()
    {
        var asm = typeof(World).Assembly;
        var slotType = asm.GetType("Meitou.Simulation.Items.ModSlot");
        var slots = asm.GetType("Meitou.Simulation.Items.ModSlots");
        if (slotType?.GetProperty("Secondary") is not { CanWrite: true } secondary || slots is null) throw new SkipException("can't run here: slotType?.GetProperty('Secondary') is not { CanWrite: true } secondary || slots is null");
        var clear = slots.GetMethod("Clear", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        var refusal = slots.GetMethod("Refusal")!;
        object Make(string section) => slotType.GetConstructors().Single(c => c.GetParameters().Length == 6)
            .Invoke([section, Trophies.NeckSlot, 2, 2, 336, 224]);
        clear.Invoke(null, null);
        try
        {
            slots.GetMethod("Add")!.Invoke(null, [Make("nue.neck")]);
            var ours = Make(Trophies.Section);
            Assert.Contains("is taken by section", (string)refusal.Invoke(null, [ours])!);
            secondary.SetValue(ours, true);
            Assert.Null(refusal.Invoke(null, [ours]));
        }
        finally { clear.Invoke(null, null); }
    }

    // Extra Inventory Sections claims the neck slot itself and fails to start if it's taken (a player's log on cd3 and cm: "FCS slot 11
    // is taken by section 'lw_neck'"). With its data file loaded, TWR's neck goes in as a second section, leaving the slot to it, and stays
    // out of the window: it used to be drawn on top of that mod's Hands slot (Meitou #3339).
    [SkippableFact]
    public void With_Extra_Inventory_Sections_loaded_our_neck_leaves_the_slot_to_it()
    {
        var asm = typeof(World).Assembly;
        var slotType = asm.GetType("Meitou.Simulation.Items.ModSlot");
        var slots = asm.GetType("Meitou.Simulation.Items.ModSlots");
        if (slotType?.GetProperty("Secondary") is not { CanWrite: true } secondary || slots is null) throw new SkipException("can't run here: slotType?.GetProperty('Secondary') is not { CanWrite: true } secondary || slots is null");
        var context = RecordHotkeyWorldTests.Context();
        context.Data.Files.Add("gamedata.base");
        context.Data.Files.Add(@"C:\Steam\steamapps\workshop\content\233860\3844431017\ExtraInventorySections.mod");

        Trophies.AddSlot(context, 366, 236);

        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var pending = typeof(ModContext).GetProperty("Pending", instance)!.GetValue(context)!;
        var ours = Assert.Single(((IEnumerable)pending.GetType().GetProperty("Slots", instance)!.GetValue(pending)!).Cast<object>());
        Assert.True((bool)secondary.GetValue(ours)!);
        int Of(string name) => (int)slotType.GetProperty(name)!.GetValue(ours)!;
        Assert.True(Of("X") + Of("Width") * 100 < 0 && Of("Y") + Of("Height") * 100 < 0, $"our section is in the window at {Of("X")},{Of("Y")}");
        if (slotType.GetProperty("Label") is { } label) Assert.Null(label.GetValue(ours));

        // and the engine then lets the other mod's own neck section have slot 11
        var clear = slots.GetMethod("Clear", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        clear.Invoke(null, null);
        try
        {
            slots.GetMethod("Add")!.Invoke(null, [ours]);
            var theirs = slotType.GetConstructors().Single(c => c.GetParameters().Length == 6).Invoke(["neck", Trophies.NeckSlot, 2, 2, 0, 0]);
            Assert.Null(slots.GetMethod("Refusal")!.Invoke(null, [theirs]));
        }
        finally { clear.Invoke(null, null); }
    }

    /// <summary>Extra Inventory Sections' neck slot and ours beside it, as registered with both mods on (ours alone when it has none).</summary>
    static void WithSlots(bool theirs, Action run)
    {
        var asm = typeof(World).Assembly;
        var slotType = asm.GetType("Meitou.Simulation.Items.ModSlot");
        var slots = asm.GetType("Meitou.Simulation.Items.ModSlots");
        if (slotType?.GetProperty("Secondary") is not { CanWrite: true } secondary || slots is null) throw new SkipException("can't run here: no ModSlot.Secondary");
        object Make(string section) => slotType.GetConstructors().Single(c => c.GetParameters().Length == 6)
            .Invoke([section, Trophies.NeckSlot, 2, 2, Trophies.OffWindow, Trophies.OffWindow]);
        var clear = slots.GetMethod("Clear", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        clear.Invoke(null, null);
        try
        {
            var ours = Make(Trophies.Section);
            secondary.SetValue(ours, true);
            slots.GetMethod("Add")!.Invoke(null, [ours]);
            if (theirs) slots.GetMethod("Add")!.Invoke(null, [Make("neck")]);
            run();
        }
        finally { clear.Invoke(null, null); }
    }

    /// <summary>A saved character's items, loaded as the engine loads them: a charm worn in our section and a main grid with no room left.</summary>
    static Inventory LoadedWithAFullBag()
    {
        var person = W.Rec("person-t", FcsRecordType.Character, "Leaf");
        var data = W.Data([person, W.Rec("charm-t", FcsRecordType.Item, "Charm"), W.Rec("junk-t", FcsRecordType.Item, "Junk")]);
        var saved = new Inventory();
        var charm = data.Items.Create("charm-t")!;
        charm.Section = Trophies.Section;
        saved.Items.Add(charm);
        while (data.Items.Create("junk-t") is { } junk && InventoryCompat.Add(saved, junk)) { }
        var notes = new List<string>();
        var bag = SavedKit.ToInventory(SavedKit.FromInventory(saved), data.Items, notes, data.Db.Find("person-t"));
        Assert.Empty(notes);                                                    // nothing moved or lost by the load
        Assert.False(InventoryCompat.Add(bag, data.Items.Create("junk-t")!));   // and the bag really is full
        return bag;
    }

    static ItemInstance Charm(Inventory bag) => Assert.Single(bag.Items, i => i.Record == "charm-t");

    [SkippableFact]
    public void A_charm_worn_in_an_older_save_moves_to_the_other_mods_neck_slot_even_with_a_full_bag() => WithSlots(true, () =>
    {
        var bag = LoadedWithAFullBag();
        int items = bag.Items.Count;
        using var world = W.World(new NeckHandover());
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, bag);
        world.RunTicks(31);
        Assert.Equal("neck", Charm(bag).Section);
        Assert.Equal(items, bag.Items.Count);
    });

    [SkippableFact]
    public void A_charm_with_nowhere_to_go_is_kept_until_the_bag_has_room() => WithSlots(true, () =>
    {
        var bag = LoadedWithAFullBag();
        var other = new ItemInstance { Record = "amulet", Name = "Amulet", Section = "neck" };
        bag.Items.Add(other);
        using var world = W.World(new NeckHandover());
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, bag);
        world.RunTicks(91);
        Assert.Equal(Trophies.Section, Charm(bag).Section);
        Assert.Single(world.TakeMessages(), m => m.Contains("no room in the bag for the Charm"));   // said once, not every pass

        bag.Items.Remove(bag.Items.First(i => i.Record == "junk-t"));
        world.RunTicks(31);
        Assert.Equal("main", Charm(bag).Section);
        Assert.Equal("neck", other.Section);
    });

    [SkippableFact]
    public void With_no_neck_slot_at_all_a_hidden_charm_goes_to_the_bag() => WithSlots(false, () =>
    {
        var bag = LoadedWithAFullBag();
        bag.Items.Remove(bag.Items.First(i => i.Record == "junk-t"));
        using var world = W.World(new NeckHandover());
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, bag);
        world.RunTicks(31);
        Assert.Equal("main", Charm(bag).Section);
    });

    [Fact]
    public void Without_a_neck_owning_mod_our_neck_keeps_the_slot()
    {
        Assert.Null(Trophies.NeckOwnerLoaded(["gamedata.base", "Newwworld.mod", "LivingWasteland.mod", "ExtraInventorySectionsPlugin.mod"]));
        Assert.NotNull(Trophies.NeckOwnerLoaded(["extrainventorysections.MOD"]));
        Assert.NotNull(Trophies.NeckOwnerLoaded(["/home/x/233860/3844431017/ExtraInventorySections.mod"]));
    }
}
