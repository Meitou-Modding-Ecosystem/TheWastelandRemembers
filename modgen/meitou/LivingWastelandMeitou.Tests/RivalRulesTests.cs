using LivingWasteland.MeitouMod;
using Xunit;
using O = LivingWasteland.MeitouMod.RivalRules.Outcome;

public class RivalRulesTests
{
    [Theory]
    [InlineData("Renamed Fogmen", "18893-rebirth.mod", null, "", true)]
    [InlineData("Thrall Masters", null, null, "", true)]
    [InlineData("Skeleton Legion", null, "Skeleton No-Head MkII", "", true)]
    [InlineData("Dust Bandits", null, null, "96399-rebirth.mod", true)]
    [InlineData("Painted Tribe", "518-gamedata.base", null, "", false)]
    [InlineData("Southern Hive", null, "Hive Soldier Drone", "", true)]
    [InlineData("Western Hive", null, "Hive Worker Drone", "", true)]
    [InlineData("Southern Hive", null, "Hive Prince", "", false)]
    [InlineData("Dust Bandits", null, "Hive Soldier Drone", "", false)]
    public void Rival_eligibility_recognizes_mindless_factions_and_records(string faction, string? record, string? race, string character, bool excluded)
        => Assert.Equal(excluded, RivalRules.Mindless(faction, record, race, character));

    [Theory]
    [InlineData(40f, 16f)]
    [InlineData(100f, 40f)]
    public void A_rivals_blood_floor_scales_with_their_race(float racialMinimum, float floor)
        => Assert.Equal(floor, RivalRules.BloodFloor(racialMinimum));

    // NopeGuy072 (2026-12-14): a shielded part survives any one blow under three quarters of its health, and always has flesh for a feeding
    // beast to bite, so a beast's passes never add up to a death (MedicalState: destroyed below Stun - MaxHp; bitten above 1.1 x Stun - MaxHp)
    [Theory]
    [InlineData(0f, 100f)]
    [InlineData(40f, 100f)]
    [InlineData(200f, 60f)]
    public void A_shielded_part_survives_a_heavy_blow_and_stays_biteable(float stun, float maxHp)
    {
        float flesh = RivalRules.ShieldFloor(stun, maxHp);
        Assert.False(flesh - 0.74f * maxHp - stun < -maxHp);
        Assert.True(flesh - 1.1f * stun > -maxHp);
    }

    [Fact]
    public void A_recovering_rival_who_gets_up_and_is_knocked_down_again_is_not_counted()
    {
        // seen in play: the rival's timer reset and "got away again" after each knock-down while they were still licking their wounds
        double last = double.MinValue;
        for (int i = 0; i < 5; i++) Assert.Equal(O.None, RivalRules.OnFightEnd(hunting: false, won: true, now: 100 + i * 0.3, last));
    }

    [Fact]
    public void A_hunting_rival_who_loses_gets_away_once_per_fight()
    {
        double last = double.MinValue;
        Assert.Equal(O.GotAway, RivalRules.OnFightEnd(true, true, 200, last));
        last = 200;
        Assert.Equal(O.None, RivalRules.OnFightEnd(true, true, 200.5, last));   // they got up again: the same fight
        Assert.Equal(O.None, RivalRules.OnFightEnd(true, true, 211, last));
        Assert.Equal(O.GotAway, RivalRules.OnFightEnd(true, true, 213, last));  // a new meeting
    }

    [Fact]
    public void Beating_the_squad_counts_in_either_phase_but_once_per_fight()
    {
        Assert.Equal(O.BeatSquad, RivalRules.OnFightEnd(false, false, 50, double.MinValue));
        Assert.Equal(O.BeatSquad, RivalRules.OnFightEnd(true, false, 50, double.MinValue));
        Assert.Equal(O.None, RivalRules.OnFightEnd(true, false, 51, 50));
    }

    // Bric3d's log (Meitou #2380): the squad never went down and gate guards had the rival out cold, yet he "beat your squad".
    [Fact]
    public void An_unwon_fight_is_the_rivals_win_only_with_the_squad_down_and_the_rival_up()
    {
        Assert.Equal(O.BeatSquad, RivalRules.OnFightEnd(true, false, 50, double.MinValue, squadDown: true, rivalUp: true));
        Assert.Equal(O.None, RivalRules.OnFightEnd(true, false, 50, double.MinValue, squadDown: false, rivalUp: true));
        Assert.Equal(O.None, RivalRules.OnFightEnd(true, false, 50, double.MinValue, squadDown: true, rivalUp: false));
    }
}

public class LeftAloneTests
{
    [Fact]
    public void A_named_leader_is_left_alone_by_name_and_faction()
    {
        var left = new LeftAlone();
        Assert.True(left.Add("Zokaa the Scarred", "Shek Kingdom"));
        Assert.True(left.Covers("zokaa the scarred", "SHEK KINGDOM"));
        Assert.False(left.Covers("Zokaa the Scarred", "Dust Bandits"));    // the same generated name in another faction is someone else
        Assert.False(left.Add(" Zokaa the Scarred ", "Shek Kingdom"));     // already there
        Assert.False(left.Add("", "Shek Kingdom"));
    }

    [Fact]
    public void An_empty_faction_covers_the_name_in_any_faction()
    {
        var left = new LeftAlone();
        left.Add("Old Sorrow", "");
        Assert.True(left.Covers("Old Sorrow", "Dust Bandits"));
        Assert.True(left.Covers("Old Sorrow", ""));
        Assert.False(left.Covers("Young Sorrow", "Dust Bandits"));
    }

    // Rent & Ruin's debt collectors return weekly, a bigger crew each time they're beaten: that mod's story, not a TWR rival.
    [Fact]
    public void Another_mods_debt_collectors_are_never_rivals()
    {
        Assert.True(RivalRules.AnotherModsCrew("Debt Collectors"));
        Assert.False(RivalRules.AnotherModsCrew("Dust Bandits"));
        Assert.False(RivalRules.AnotherModsCrew(""));
        Assert.True(RivalRules.AnotherModsCrew("Renamed by another mod", "101-RentAndRuin.mod"));
    }

    [Fact]
    public void Road_news_says_who_a_plainly_named_rival_is()
    {
        Assert.Equal("Fitch, who lost a leg to your squad,", RivalRules.InTheNews("Fitch", "lost a leg to your squad"));
        Assert.Equal("Fitch Crutch", RivalRules.InTheNews("Fitch Crutch", "lost a leg to your squad"));
        Assert.True(RivalRules.HasEpithet("Wick " + RivalRules.Epithet(false, false, true, true, true, [], 1)));
        Assert.False(RivalRules.HasEpithet("Crutch"));
    }

    [Fact]
    public void Two_rivals_the_squad_made_the_same_way_are_not_called_the_same()
    {
        Assert.Equal("the Unbowed", RivalRules.Epithet(false, false, true, false, false, [], 0));
        Assert.Equal("the Unbroken", RivalRules.Epithet(false, false, true, false, false, ["Flint the Unbowed"], 4));
        Assert.Equal("the Unbroken", RivalRules.Epithet(false, false, true, false, false, [], 1));            // Flint is long gone, but the story isn't
        Assert.Equal("One-Arm", RivalRules.Epithet(true, true, true, true, true, ["Flint Short-Sleeve"], 3));
    }

    [Fact]
    public void A_death_goes_into_the_history_where_the_blow_was_struck()
    {
        var record = new SquadRecord([]);
        record.Note("The squad left home.", 900, "Squin");
        record.Note("A fight with 5 down.", 100, "the wilds");
        record.Note("Leaf's first kill.", 99.1, "the wilds", ["leaf-key"]);
        Assert.Equal(["The squad left home.", "Leaf's first kill.", "A fight with 5 down."], record.History.Select(h => h.Text));
        Assert.Equal(["leaf-key"], record.HistoryKeysNewestFirst()[1]);
    }
}
