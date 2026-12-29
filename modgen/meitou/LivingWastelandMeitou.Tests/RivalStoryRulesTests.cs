using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>Roadmap 2.199 to 2.201: the mark on a rival's limb, and the words.</summary>
public sealed class RivalStoryRulesTests
{
    [Fact]
    public void A_limbs_mark_is_read_back_and_fits_the_item_window()
    {
        var mark = new LimbMark("Hollin", 1, "Beep|x", "Squin", 41);
        var back = LimbMark.Read(mark.Write())!;
        Assert.Equal(mark with { By = "Beep x" }, back);
        Assert.Equal("Hollin's right arm", back.Name);
        Assert.Equal("Hollin lost it to Beep x near Squin on day 41.", back.Lost);
        Assert.Equal("Hollin lost it on day 41.", (mark with { By = "", Place = "" }).Lost);
        Assert.True(LimbMark.Read((mark with { Kept = true }).Write())!.Kept);
        Assert.All(new[] { null, "", "lw:keepsake:v1:Ruka", "lw:limb:v1|", "lw:limb:v1|Hollin|9|a|b|1|" }, text => Assert.Null(LimbMark.Read(text)));
    }

    [Fact]
    public void Nobody_says_they_left_a_rival_alive_who_beat_them_or_never_went_down()
    {
        string[] Said(bool letLive, bool beatUs, int returns) =>
            [.. Enumerable.Range(0, 60).Select(r => RivalStoryRules.SeenComing("Hollin", letLive, beatUs, returns, false, (ulong)r)).Distinct()];
        Assert.Contains("Isn't that the one we left alive?", Said(true, false, 1));
        Assert.DoesNotContain("Isn't that the one we left alive?", Said(false, false, 3));
        Assert.DoesNotContain("Isn't that the one we left alive?", Said(true, true, 3));
        Assert.Contains(Said(false, false, 2), l => l.Contains("Again"));
        Assert.DoesNotContain(Said(false, false, 1), l => l.Contains("Again"));
        Assert.Contains(Enumerable.Range(0, 60), k => BarkLines.Rival("barely survived your squad", 1, 0, k, letLive: true).Contains("walked off"));
        Assert.DoesNotContain(Enumerable.Range(0, 60), k => BarkLines.Rival("barely survived your squad", 1, 0, k).Contains("walked off"));
    }

    [Fact]
    public void A_tale_waits_in_the_record_through_a_save()
    {
        var record = new SquadRecord([]);
        record.FightLook(["Beep", "Leaf", "Ruka"], []);
        record.FoeFell();
        for (int i = 0; i < 6; i++) record.FightLook([], ["Leaf", "Ruka"]);
        var stand = Assert.Single(record.Tales);
        Assert.True(stand.Stand);
        Assert.Equal(("Beep", "Leaf,Ruka"), (stand.Who, string.Join(',', stand.Others)));
        record.AddTale(new(false, "Leaf", 12.5, 4000, []));
        using var save = new MemoryStream();
        record.Write(new BinaryWriter(save));
        save.Position = 0;
        var loaded = new SquadRecord([]);
        loaded.Read(new BinaryReader(save));
        Assert.Equal(record.Tales.Select(t => t.Write(',')).Order(), loaded.Tales.Select(t => t.Write(',')).Order());
        loaded.DropTale(loaded.Tales[0]);
        Assert.Single(loaded.Tales);
        Assert.Contains(Enumerable.Range(0, 9), r => SquadTaleRules.Lines(new(false, "Leaf", 12.5, 4000, []), (ulong)r).Say.StartsWith("4,000 cats. "));
    }

    [Theory]
    [InlineData(true, false, false, false, 60, 30)]
    [InlineData(true, true, false, false, 60, 30)]      // bandages count even from those who took the arm
    [InlineData(true, false, true, false, 0, 90)]       // not once the squad has been through their pack for it
    [InlineData(false, false, false, false, 20, 25)]
    [InlineData(false, true, false, false, 0, 20)]
    [InlineData(true, false, false, true, 0, 0)]        // one change of heart each
    public void Bandages_win_more_hearts_than_walking_away(bool bandaged, bool harmed, bool robbed, bool done, int grateful, int torn)
    {
        var all = Enumerable.Range(0, 100).Select(roll => RivalStoryRules.Choose(bandaged, harmed, robbed, done, roll)).ToList();
        Assert.Equal((grateful, torn, 100 - grateful - torn), (all.Count(m => m == Mind.Grateful), all.Count(m => m == Mind.Torn), all.Count(m => m == Mind.Bitter)));
    }

    [Theory]
    [InlineData(3, 50, 0)]
    [InlineData(4, 50, 33)]
    [InlineData(5, 50, 67)]
    [InlineData(6, 50, 100)]
    [InlineData(40, 50, 100)]
    [InlineData(40, 19, 0)]                   // one in five never does
    [InlineData(4, 20, 33)]
    public void Beaten_often_enough_in_a_row_they_may_give_up(int beaten, int nature, int outOfHundred) =>
        Assert.Equal(outOfHundred, Enumerable.Range(0, 100).Count(roll => RivalStoryRules.GivesUp(beaten, nature, roll)));

    [Fact]
    public void A_rival_who_gave_up_is_talked_about_by_name_and_kept()
    {
        var tale = new SquadTale(false, "Leaf", 12.5, 0, ["Hollin"]) { Rival = true };
        var back = SquadTale.Read(tale.Write('~'), '~')!;
        Assert.Equal((true, false, "Leaf", "Hollin"), (back.Rival, back.Stand, back.Who, Assert.Single(back.Others)));
        var said = Enumerable.Range(0, 3).Select(r => SquadTaleRules.Lines(back, (ulong)r)).ToList();
        Assert.Contains(said, l => l.Say.Contains("Hollin"));
        Assert.DoesNotContain(said, l => l.Say.Contains('{') || l.Reply.Contains('{'));
    }
}
