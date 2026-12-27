using LivingWasteland.MeitouMod;
using Xunit;

// Roadmap 2.148 (Meitou #3428): squadmates carried off, and a faction's change of heart within a day.
public class TakingRulesTests
{
    [Fact]
    public void The_words_say_who_was_taken_by_whom_and_who_got_them_back()
    {
        Assert.Equal("The Fogmen carried Wingwang off.", TakingRules.Taken("Wingwang", "Fogmen"));
        Assert.Equal("Ruka got Wingwang back from the Fogmen.", TakingRules.Ended("Wingwang", "Fogmen", "Ruka", false));
        Assert.Equal("Wingwang got away from the Holy Nation.", TakingRules.Ended("Wingwang", "The Holy Nation", "Wingwang", true));
        Assert.Equal("The Fogmen carried Wingwang off, but didn't get far.", TakingRules.Ended("Wingwang", "Fogmen", null, false));
        Assert.Equal("Wingwang is out of the hands of the Slave Traders.", TakingRules.Ended("Wingwang", "Slave Traders", null, true));
    }

    [Fact]
    public void Who_is_in_whose_hands_survives_a_save()
    {
        var record = new SquadRecord([]);
        record.SetTaken("Wingwang", "Fogmen");
        record.SetTaken("Burn", "Cannibals");
        record.SetTaken("Burn", null);
        using var saved = new MemoryStream();
        using (var w = new BinaryWriter(saved, System.Text.Encoding.UTF8, leaveOpen: true)) record.Write(w);
        saved.Position = 0;
        var loaded = new SquadRecord([]);
        Assert.True(loaded.Read(new BinaryReader(saved)));
        Assert.Equal("Fogmen", loaded.TakenBy("Wingwang"));
        Assert.Null(loaded.TakenBy("Burn"));
        loaded.ResetImportedWorld();                                     // another world: nobody of the squad is in anyone's hands there
        Assert.False(loaded.AnyTaken);
    }

    [Fact]
    public void Lines_taken_back_leave_the_others_and_their_keys()
    {
        var record = new SquadRecord([]);
        string turned = RelationRules.Line("Dust Bandits", true, "Deed", "Hit")!, warmed = RelationRules.Line("Dust Bandits", false, "Deed", "Aid")!;
        record.Note(turned, 10, "Stack", ["Leaf"]);
        record.Note(turned, 90, "Stack", ["Ruka"]);
        record.Note(RelationRules.Line("Shek Kingdom", true, "Crime", "")!, 91, "Squin", ["Bangs"]);
        Assert.True(record.TakeBack(t => RelationRules.Tells(t, "Dust Bandits"), 92, 24));
        record.Note(warmed, 92, "Stack", ["Burn"]);
        Assert.Equal([10d, 91, 92], record.History.Select(h => h.Hours));
        Assert.Equal(["Leaf", "Bangs", "Burn"], record.HistoryKeys.Select(k => k.Single()));
        Assert.False(record.TakeBack(t => RelationRules.Tells(t, "Dust"), 92, 24));
    }

    [Fact]
    public void An_offers_giver_is_replaced_only_while_the_job_is_open()
    {
        var core = new LwCore();
        core.RememberJobOffer("Quest de_name", "one");
        Assert.Null(core.JobOffer("Quest de_name"));
        core.Set("Quest de_name", 1);
        core.RememberJobOffer("Quest de_name", "none yet", replace: true);
        Assert.Null(core.JobOffer("Quest de_name"));
        core.RememberJobOffer("Quest de_name", "one");
        core.RememberJobOffer("Quest de_name", "two");
        Assert.Equal("one", core.JobOffer("Quest de_name"));
        core.RememberJobOffer("Quest de_name", "three", replace: true);
        Assert.Equal("three", core.JobOffer("Quest de_name"));
        core.Set("Quest de_name", 99);
        Assert.Null(core.JobOffer("Quest de_name"));
    }
}
