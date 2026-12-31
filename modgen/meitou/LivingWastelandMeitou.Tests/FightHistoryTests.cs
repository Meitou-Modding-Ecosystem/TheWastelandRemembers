using LivingWasteland.MeitouMod;
using Xunit;

public class FightHistoryTests
{
    static readonly TitleRule[] Rules = [new("vet", "the Veteran", "member", "fights", null, null, 2), new("last", "Last One Standing", "member", "last_stands", null, null, 1)];

    static void Quiet(SquadRecord r, params string[] down)
    {
        for (int i = 0; i < 5; i++) r.FightLook([], down);
    }

    [Fact]
    public void AFightCountsForEveryoneWhoFoughtWhenItEnds()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana", "Bo"], []);
        r.Knockout("Ana");
        Assert.True(r.InFight);
        r.FightLook([], []);
        Assert.Equal(0, r.Member("Ana").Fights);
        Quiet(r);
        Assert.False(r.InFight);
        Assert.Equal((1, 1), (r.Member("Ana").Fights, r.Member("Ana").FightsWon));
        Assert.Equal((1, 1), (r.Member("Bo").Fights, r.Member("Bo").FightsWon));
    }

    [Fact]
    public void ALostFightIsWrittenDownAndNotWon()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana"], []);
        r.Downed("Ana");
        Quiet(r, "Ana");
        Assert.Equal((1, 0), (r.Member("Ana").Fights, r.Member("Ana").FightsWon));
        Assert.Contains(r.History, h => h.Text.StartsWith("A fight went badly"));
    }

    [Fact]
    public void TheSamePeopleGoingDownAgainTheSameDayIsOneLine()
    {
        // "A fight went badly: Rane The Giant went down." seven times in three days, four of them in one (Meitou #4578)
        var r = new SquadRecord(Rules);
        void Lose(double hours, string who)
        {
            r.Hours = hours;
            r.FightLook([who], []);
            r.Downed(who);
            Quiet(r, who);
            Quiet(r);
        }
        int Lines(string who) => r.History.Count(h => h.Text == $"A fight went badly: {who} went down.");
        Lose(100, "Ana"); Lose(106, "Ana"); Lose(110, "Bo");
        Assert.Equal((1, 1), (Lines("Ana"), Lines("Bo")));
        Lose(131, "Ana");
        Assert.Equal(2, Lines("Ana"));
        Assert.Equal(3, r.Member("Ana").Fights);       // the fights still count
    }

    [Fact]
    public void TheFirstToFinishOffTheFallenSpeaksForTheDay()
    {
        // six of them, one line each, in one afternoon (Meitou #4578)
        var r = new SquadRecord(Rules) { Hours = 100 };
        foreach (var who in new[] { "Ana", "Bo", "Cy" }) r.Executed(who);
        Assert.Single(r.History, h => h.Text.Contains("finished off one of the fallen"));
        Assert.Equal(1, r.Member("Cy").Executions);
        r.Hours = 130;
        r.Executed("Di");
        Assert.Equal(2, r.History.Count(h => h.Text.Contains("finished off one of the fallen")));
    }

    [Fact]
    public void TheOnlyOneStandingInAWonFightOfThreeGetsALastStand()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana", "Bo", "Cy"], []);
        r.Kill("Ana", "Dust Bandits", false, null);
        r.Downed("Bo");
        r.Downed("Cy");
        r.FightLook([], ["Bo", "Cy"]);
        var said = new List<string>();
        for (int i = 0; i < 4; i++) said.AddRange(r.FightLook([], ["Bo", "Cy"]));
        Assert.Equal(1, r.Member("Ana").LastStands);
        Assert.Contains("Ana is now known as Last One Standing.", said);
        Assert.Contains(r.History, h => h.Text == "Ana was the last one standing.");
    }

    // Meitou #3871: "Soto was the last one standing." and "A fight with 13 down. Soto came through it." for one fight
    [Fact]
    public void ABigFightWithALastStandIsOneLine()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana", "Bo", "Cy"], []);
        for (int i = 0; i < 4; i++) r.Knockout("Ana");
        r.Downed("Bo");
        r.Downed("Cy");
        for (int i = 0; i < 5; i++) r.FightLook([], ["Bo", "Cy"]);
        Assert.Equal(1, r.Member("Ana").LastStands);
        Assert.Equal("A fight with 4 down. Ana was the last one standing.", Assert.Single(r.History, h => h.Text.StartsWith("A fight") || h.Text.EndsWith("the last one standing.")).Text);
    }

    [Fact]
    public void HistoryKeepsPlaceAndDayAndShowsNewestFirst()
    {
        var r = new SquadRecord(Rules);
        r.Hours = 30;
        r.Place = "Squin";
        r.Kill("Ana", "Dust Bandits", false, null);
        r.Hours = 80;
        r.Place = "the wilds";
        r.LimbLost("Bo");
        var lines = r.HistoryLines();
        Assert.Equal("Day 3, the wilds: Bo lost a limb.", lines[0]);
        Assert.Equal("Day 1, Squin: Ana's first kill.", lines[1]);
    }

    [Fact]
    public void HistoryAndFightsSurviveSaveAndLoad()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana"], []);
        r.Knockout("Ana");
        Quiet(r);
        r.Note("Stack now has you marked as wanted.");
        var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) r.Write(w);
        ms.Position = 0;
        var back = new SquadRecord(Rules);
        using (var rd = new BinaryReader(ms)) back.Read(rd);
        Assert.Equal(r.History, back.History);
        Assert.Equal(1, back.Member("Ana").Fights);
    }

    [Fact]
    public void HistoryIsCapped()
    {
        var r = new SquadRecord(Rules);
        for (int i = 0; i < SquadRecord.MaxHistory + 20; i++) r.Note($"n{i}");
        Assert.Equal(SquadRecord.MaxHistory, r.History.Count);
        Assert.Equal("n20", r.History[0].Text);
    }

    [Fact]
    public void A_squadmate_dying_elsewhere_does_not_turn_a_won_fight_into_a_loss()
    {
        // from a review of the code: Died puts the dead in the fight's Down list even if they never fought, and comparing counts made one
        // fighter standing plus one unrelated death read as a loss
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana"], []);
        r.Knockout("Ana");
        r.Died("Bo", 10, "the wilds", null, null, null);            // Bo was elsewhere
        Quiet(r);
        Assert.Equal((1, 1), (r.Member("Ana").Fights, r.Member("Ana").FightsWon));
        Assert.DoesNotContain(r.History, h => h.Text.StartsWith("A fight went badly"));
    }

    // Meitou #3643: a squad of 14 was named in full after every fight. Fails on di's code.
    [Theory]
    [InlineData(6, "A, B, C, D, E and F")]
    [InlineData(7, "A, B, C, D, E and 2 others")]
    public void A_big_squad_is_not_named_in_full_after_every_fight(int size, string said) =>
        Assert.Equal(said, SquadRecord.NamesInShort(Enumerable.Range(0, size).Select(i => ((char)('A' + i)).ToString()).ToList()));

    [Fact]    // roadmap 2.152
    public void A_persons_story_is_every_line_of_them_since_it_began()
    {
        var r = new SquadRecord(Rules);
        r.Note("Kell hired a guard.", 10, "Squin");                      // another Kell, before the grudge
        r.Note("Kell (Vagrants) lost an arm to your squad (Ana) and swore to come back for it.", 60, "the wilds");
        r.Note("Kellan's first kill.", 70, "the wilds");
        r.Note("Kell came looking for the squad.", 90, "Squin");
        Assert.Equal(2, r.StoryOf("Kell", 60, 10).Count);
        Assert.EndsWith("Squin: Kell came looking for the squad.", Assert.Single(r.StoryOf("Kell", 60, 1)));
        Assert.Empty(r.StoryOf("", 0, 10));
    }

    [Fact]
    public void Everyone_who_fought_down_is_still_a_loss()
    {
        var r = new SquadRecord(Rules);
        r.FightLook(["Ana"], []);
        r.Knockout("Ana");
        r.Died("Ana", 10, "the wilds", null, null, null);
        Quiet(r, "Ana");
        Assert.Equal((1, 0), (r.Member("Ana").Fights, r.Member("Ana").FightsWon));
    }

    // Meitou #3428 (2026-12-22): 131 lines in 37 days, 80 of them everyday fights and strangers patched up; past 300 the oldest line went
    // first, whatever it was. Fails on dh's code.
    [Fact]
    public void Past_the_cap_everyday_lines_go_before_the_stories()
    {
        var r = new SquadRecord([]);
        r.Note("Arlo Twice-Born swore to come back for it.");
        r.Note("A fight with 11 down. Ruka came through it.");
        r.Note("Cafrune kept Escaped Servant from bleeding out.");
        r.Note("The squad traded blows and came away without a win.");
        for (int i = 0; i < SquadRecord.MaxHistory - 1; i++) r.Note($"story {i}");
        Assert.Equal(SquadRecord.MaxHistory, r.History.Count);
        Assert.Equal("Arlo Twice-Born swore to come back for it.", r.History[0].Text);
        Assert.DoesNotContain(r.History, h => SquadRecord.Routine(h.Text));
        r.Note("one more");
        Assert.Equal("story 0", r.History[0].Text);                     // nothing routine left: the oldest goes, as before
        Assert.Equal(r.History.Count, r.HistoryKeys.Count);
    }

    [Fact]
    public void The_same_line_is_known_as_said_for_a_day()
    {
        var r = new SquadRecord([]) { Hours = 100 };
        r.Note("Cafrune kept Escaped Servant from bleeding out.");
        Assert.True(r.SaidLately("Cafrune kept Escaped Servant from bleeding out.", 101, 24));
        Assert.False(r.SaidLately("Cafrune kept Escaped Servant from bleeding out.", 125, 24));
        Assert.False(r.SaidLately("Cafrune kept Hungry bandit from bleeding out.", 101, 24));
    }

    // Meitou #4182 (2026-12-28): a squad of about ninety, and 82 of its 159 lines were first kills. Past 300 the first rival would have gone
    // to keep them. Fails on dk's code.
    [Fact]
    public void Past_the_cap_first_kills_go_before_the_stories()
    {
        var r = new SquadRecord([]);
        r.Note("Ivo swore to come back for it.");
        r.Note("Ana's first kill.");
        r.Note("Ana took a first kill from Ivo, and was never the same.");
        for (int i = 0; i < SquadRecord.MaxHistory - 2; i++) r.Note($"story {i}");
        Assert.Equal(SquadRecord.MaxHistory, r.History.Count);
        Assert.Equal("Ivo swore to come back for it.", r.History[0].Text);
        Assert.Equal("Ana took a first kill from Ivo, and was never the same.", r.History[1].Text);
        Assert.Equal(r.History.Count, r.HistoryKeys.Count);
    }

    // Meitou #4182: five of the squad patched up one "Guerrero Shek" within a minute, and History had five lines of it. Fails on dk's code.
    [Fact]
    public void One_rescue_by_several_hands_is_one_line()
    {
        var r = new SquadRecord([]) { Hours = 100 };
        Assert.False(r.RescueTold("Ana", "Guerrero Shek", 100));
        r.Note("Ana kept Guerrero Shek from bleeding out.");
        Assert.True(r.RescueTold("Bo", "Guerrero Shek", 100.02));       // another pair of hands on the same rescue
        Assert.False(r.RescueTold("Bo", "Shek", 100.02));               // the end of the name isn't the name
        Assert.False(r.RescueTold("Bo", "Hungry bandit", 100.02));
        Assert.False(r.RescueTold("Bo", "Guerrero Shek", 101.5));       // a later rescue, by someone else: its own line
        Assert.True(r.RescueTold("Ana", "Guerrero Shek", 101.5));       // the same words are still one line a day
        Assert.False(r.RescueTold("Ana", "Guerrero Shek", 124.5));
    }
}
