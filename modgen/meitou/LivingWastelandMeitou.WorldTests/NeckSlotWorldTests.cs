using System.Collections;
using System.Reflection;
using Meitou.Modding;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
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
    // is taken by section 'lw_neck'"). With its data file loaded, TWR's neck goes in as a second section, leaving the slot to it.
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

    [Fact]
    public void Without_a_neck_owning_mod_our_neck_keeps_the_slot()
    {
        Assert.Null(Trophies.NeckOwnerLoaded(["gamedata.base", "Newwworld.mod", "LivingWasteland.mod", "ExtraInventorySectionsPlugin.mod"]));
        Assert.NotNull(Trophies.NeckOwnerLoaded(["extrainventorysections.MOD"]));
        Assert.NotNull(Trophies.NeckOwnerLoaded(["/home/x/233860/3844431017/ExtraInventorySections.mod"]));
    }
}
