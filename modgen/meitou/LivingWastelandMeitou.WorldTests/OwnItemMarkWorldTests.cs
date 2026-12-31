using LivingWasteland.MeitouMod;
using Meitou.Simulation.Items;
using Xunit;

/// <summary>TWR's mark on its items (keepsakes, warrants, tokens) on Meitou 0.27+, where each mod keeps its own mark beside the shared
/// one that any mod can overwrite.</summary>
public sealed class OwnItemMarkWorldTests
{
    static readonly System.Reflection.PropertyInfo? shared = typeof(ItemInstance).GetProperty("ModTag");

    [SkippableFact]
    public void Another_mod_overwriting_the_shared_mark_does_not_take_a_keepsake_from_TWR()
    {
        if (shared is null || !ItemUses.HasOwnTags) throw new SkipException("before Meitou 0.27: one shared mark only");
        var keepsake = new ItemInstance { Record = "keepsake-t", Name = "Keepsake of the Fallen" };
        Assert.True(ItemUses.SetTag(keepsake, "fallen:Hollin"));
        Assert.Equal("fallen:Hollin", ItemUses.OwnTag(keepsake));
        Assert.Equal("fallen:Hollin", shared.GetValue(keepsake));   // item tooltips still read the shared mark

        shared.SetValue(keepsake, "another mod's mark");
        Assert.Equal("fallen:Hollin", ItemUses.Tag(keepsake));
    }

    [SkippableFact]
    public void An_item_marked_before_Meitou_027_still_reads_its_shared_mark()
    {
        if (shared is null) throw new SkipException("can't run here: shared is null");
        var warrant = new ItemInstance { Record = "warrant-t", Name = "Bounty Hunter's Warrant" };
        shared.SetValue(warrant, "Mongrel");                       // as a save from an older client holds it
        Assert.Null(ItemUses.OwnTag(warrant));
        Assert.Equal("Mongrel", ItemUses.Tag(warrant));
    }

    [SkippableFact]
    public void A_marked_item_copied_keeps_TWR_s_own_mark()
    {
        if (shared is null || !ItemUses.HasOwnTags) throw new SkipException("can't run here: shared is null || !ItemUses.HasOwnTags");
        var token = new ItemInstance { Record = "token-t", Name = "Outlaw token" };
        ItemUses.SetTag(token, "outlaw:Kite");
        var copy = typeof(ItemInstance).GetMethod("Copy", Type.EmptyTypes) is { } clone
            ? (ItemInstance)clone.Invoke(token, null)! : null;
        if (copy is null) throw new SkipException("can't run here: copy is null");
        shared.SetValue(copy, "");
        Assert.Equal("outlaw:Kite", ItemUses.Tag(copy));
    }
}
