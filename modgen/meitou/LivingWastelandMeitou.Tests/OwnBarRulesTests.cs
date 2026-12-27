using System.Text.Json;
using LivingWasteland.MeitouMod;
using Xunit;

public class OwnBarRulesTests
{
    static readonly OwnBarTable Table = Load();
    static readonly BarFacts Plain = new("Leaf", "Sage", "Rivergate");

    static OwnBarTable Load()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "content", "_own_bar.json"))) dir = dir.Parent;
        return JsonSerializer.Deserialize<OwnBarTable>(File.ReadAllText(Path.Combine(dir!.FullName, "content", "_own_bar.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    static HashSet<string> Topics(BarFacts now) => Table.Talk!.Where(l => OwnBarRules.Fits(l, now)).Select(l => l.Topic).ToHashSet();

    [Fact]
    public void Only_what_is_true_is_talked_about()
    {
        Assert.Equal(["own"], Topics(Plain));
        Assert.Equal(["fallen", "own"], Topics(Plain with { Fallen = "Bo" }).Order());
        Assert.Equal(["own", "year"], Topics(Plain with { FallenThisTime = "Bo" }).Order());
        Assert.Equal(["own", "rival"], Topics(Plain with { Rival = "Hollin" }).Order());
        Assert.Equal(["beaten", "own"], Topics(Plain with { Beaten = "Hollin" }).Order());
        Assert.Equal(["own", "raid"], Topics(Plain with { Raids = 1 }).Order());
        Assert.Equal(["guests", "own"], Topics(Plain with { Guests = 1 }).Order());
        Assert.Equal(["night", "own"], Topics(Plain with { Night = true }).Order());
        Assert.Equal(["long", "own"], Topics(Plain with { SpeakerDays = 60, PartnerDays = 51 }).Order());
        Assert.Equal(["new", "own"], Topics(Plain with { SpeakerDays = 60, PartnerDays = 1 }).Order());
        Assert.Equal(["own"], Topics(Plain with { SpeakerDays = 1, PartnerDays = 1 }));     // a new game: nobody is the new one
    }

    [Fact]
    public void Every_line_can_come_up_with_every_token_filled_and_none_repeats_while_recent()
    {
        var full = Plain with { Fallen = "Bo", FallenThisTime = "Bo", Rival = "Hollin", Beaten = "Quill", Raids = 2, Guests = 1, Night = true, SpeakerDays = 60, PartnerDays = 60 };
        var seen = new HashSet<int>();
        foreach (var now in new[] { full, full with { PartnerDays = 1 }, full with { Skeleton = true } })
            for (int i = 0; i < 4000; i++)
            {
                int pick = OwnBarRules.Pick(Table.Talk!, now, [], OwnBarRules.Roll(i, 7));
                seen.Add(pick);
                var line = Table.Talk![pick];
                foreach (string text in new[] { line.Say, line.Reply ?? "" })
                    Assert.DoesNotContain("{", OwnBarRules.Fill(line, text, now));
            }
        Assert.Equal(Table.Talk!.Count, seen.Count);
        var others = Enumerable.Range(0, Table.Talk!.Count).Skip(1).ToList();
        Assert.Equal(0, OwnBarRules.Pick(Table.Talk!, Plain, others, 5));
        Assert.Equal(-1, OwnBarRules.Pick(Table.Talk!, Plain, [0, .. others], 5));
    }

    [Fact]
    public void A_skeleton_never_says_it_is_drinking_and_only_a_skeleton_talks_like_one()
    {
        Assert.DoesNotContain(Table.Talk!, l => l.Drink && OwnBarRules.Fits(l, Plain with { Skeleton = true, Night = true, Fallen = "Bo" }));
        Assert.DoesNotContain(Table.Talk!, l => l is { Drink: true, Reply: not null } && OwnBarRules.Fits(l, Plain with { PartnerSkeleton = true, Night = true }));
        Assert.DoesNotContain(Table.Talk!, l => l.Race is not null && OwnBarRules.Fits(l, Plain));
        Assert.Contains(Table.Talk!, l => l.Race is not null && OwnBarRules.Fits(l, Plain with { Skeleton = true }));
    }

    [Fact]
    public void A_reply_names_the_one_who_spoke()
    {
        var line = new BarLine("own", "Evening, {name}.", "Evening, {name}.");
        Assert.Equal("Evening, Sage.", OwnBarRules.Fill(line, line.Say, Plain));
        Assert.Equal("Evening, Leaf.", OwnBarRules.Fill(line, line.Reply!, Plain, reply: true));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, false)]
    [InlineData(2327, false)]
    [InlineData(2328, true)]     // three days short of a year
    [InlineData(2400, true)]
    [InlineData(2472, true)]
    [InlineData(2473, false)]
    [InlineData(4790, true)]
    public void An_anniversary_is_within_three_days_of_a_whole_year(double hours, bool near) =>
        Assert.Equal(near, OwnBarRules.AnniversaryNear(1000, 1000 + hours));

    [Fact]
    public void The_bar_keeps_quiet_for_a_day_after_a_death()
    {
        Assert.False(OwnBarRules.Mourning([], 100));
        Assert.True(OwnBarRules.Mourning([10, 90], 100));
        Assert.False(OwnBarRules.Mourning([10, 76], 100));
    }

    [Fact]
    public void Some_parties_stay_out_and_at_most_two_go_in()
    {
        var counts = Enumerable.Range(0, 300).Select(i => OwnBarRules.Drinkers(6, OwnBarRules.Roll(i, 1))).ToList();
        Assert.InRange(counts.Count(c => c == 0), 60, 140);
        Assert.All(counts, c => Assert.True(c is 0 or 2));
        Assert.All(Enumerable.Range(0, 50), i => Assert.InRange(OwnBarRules.Drinkers(1, OwnBarRules.Roll(i, 2)), 0, 1));
        Assert.Equal(0, OwnBarRules.Drinkers(0, 1));
    }

    [Fact]
    public void People_remark_on_their_own_style_and_nobody_else_does()
    {
        var remarks = Table.Remarks!;
        Assert.Contains("home", string.Join(" ", OwnBarRules.RemarkFor(remarks, "hive", "Western Hive", "Hive Worker Drone")!.Lines));
        Assert.Equal(["Hive"], OwnBarRules.RemarkFor(remarks, "hive", "Nomads", "Hive Prince")!.Races);
        Assert.Null(OwnBarRules.RemarkFor(remarks, "hive", "Nomads", "Greenlander"));
        Assert.Null(OwnBarRules.RemarkFor(remarks, "hive", "Nomads", "Deadhive Worker"));     // a Fogman
        Assert.Null(OwnBarRules.RemarkFor(remarks, "shek", "Western Hive", "Hive Worker Drone"));
        Assert.Null(OwnBarRules.RemarkFor(remarks, "metal", "Nomads", null));
        Assert.All(remarks, r => Assert.True(Table.Styles!.ContainsKey(r.Style) && r.Lines.Count > 0 && (r.Factions ?? r.Races) is { Count: > 0 }));
    }

    [Fact]
    public void Every_building_has_one_style_and_every_landmark_its_own_kind()
    {
        var all = Table.Styles!.SelectMany(s => s.Value).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.All(Table.Bars!, b => Assert.Contains(b, Table.Styles!["swamp"]));
        Assert.Equal(Table.Landmarks!.Count, Table.Landmarks.Select(l => l.Kind).Distinct().Count());
        Assert.All(Table.Landmarks, l => Assert.Contains("{outpost}", l.Line));
        Assert.All(Table.Landmarks.SelectMany(l => l.Buildings), b => Assert.Contains(b, all));
    }
}
