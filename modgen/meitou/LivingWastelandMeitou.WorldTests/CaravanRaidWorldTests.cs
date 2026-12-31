using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>Roadmap 2.135 item 3: a caravan PZA's Supply Lines reports raided is put down to the named outlaw raiding on that road.</summary>
[Collection("settings")]
public sealed class CaravanRaidWorldTests : IDisposable
{
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Raided = "A supply caravan carrying food near Heft was raided (12 lost)";
    static readonly Vector3 Heft = new(2000, 150, 2300), Far = new(CampRules.CellSize * 6.5f, 150, 2300);

    readonly World world;
    readonly OutlawCampsSystem camps;
    readonly NewsSystem news;
    readonly LwState state = new();
    readonly List<string> lines = [];
    readonly Action<string> log = LwMod.Log;
    readonly (string, IReadOnlyDictionary<string, string>, IReadOnlyDictionary<string, string>) pages = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits);
    readonly bool atlas = LwMod.Settings.Atlas;
    readonly bool before = LwMod.Settings.CaravanCulprits, otherNews = LwMod.Settings.OtherModsNews;

    public CaravanRaidWorldTests()
    {
        LwMod.Settings.CaravanCulprits = LwMod.Settings.OtherModsNews = LwMod.Settings.Atlas = true;
        var records = new List<FcsRecord>();
        foreach (var (id, name) in new[] { ("boss", "Rennik"), ("next", "Next") })
        {
            var who = W.Rec(id, FcsRecordType.Character, name);
            who.Bools["unique"] = true;
            who.Ints["bounty amount"] = 1000;
            records.Add(who);
        }
        var gang = W.Rec("gang", FcsRecordType.SquadTemplate, "Gang");
        gang.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        records.Add(gang);
        foreach (var (id, name) in new[] { ("town-h", "Heft"), ("town-f", "Far") })
        {
            var town = W.Rec(id, FcsRecordType.Town, name);
            town.Ints["type"] = (int)Meitou.Data.Gameplay.TownType.Town;
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            records.Add(town);
        }
        var data = W.Data([.. records], [new TownPlacement("h", "town-h", Heft, null), new TownPlacement("f", "town-f", Far, null)]);
        var pop = new PopulationSystem(data);
        news = new NewsSystem(data);
        camps = new OutlawCampsSystem([new CampCode(0, "Rennik", "boss", "gang", [], Successor: new("Next", "next", "gang"))], pop, data);
        world = W.World(pop, news, camps, new AtlasSystem(new AtlasTable(People: new() { ["Rennik"] = new(Id: "boss", Epithet: "a dust boss", Outlaw: true) }), null, null));
        LwState.Register(world, state);
        // Rennik's ground is halfway along the road from Heft to Far
        ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(camps)!)[0] = [(35, 32)];
        W.Spawn(world, "Leaf", W.Player, new Vector3(-90000, 150, -90000));
        SupplyLinesLink.Bind(_ => null, node => node == "town:h" ? "town:f" : null);
        world.RunTicks(2);
        LwMod.Log = lines.Add;
        Until(OutlawNews.Raiding);
    }

    public void Dispose()
    {
        LwMod.Log = log;
        (LwMod.Settings.CaravanCulprits, LwMod.Settings.OtherModsNews) = (before, otherNews);
        LwMod.Settings.Atlas = atlas;
        (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits) = pages;
        SupplyLinesLink.Reset();
        world.Dispose();
    }

    void Until(int doing)
    {
        do world.GameHours = (OutlawNews.Period(0, world.GameHours) + 1) * OutlawNews.Stretch + 1; while (OutlawNews.Doing(world.Seed, 0, world.GameHours) != doing);
    }

    string Report(string node = "town:h", string kind = CaravanRaidRules.Kind, string source = CaravanRaidRules.Source, string faction = "Traders Guild")
    {
        Assert.True(news.ReportAtNode(node, kind, faction, Raided, 55, source));
        return lines.Last(l => l.StartsWith("news:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_outlaw_raiding_on_the_road_gets_the_blame_and_a_bigger_price()
    {
        double grown = camps.GrowthOf(world, 0);
        Assert.Contains("Word is Rennik was behind it.", Report());
        Assert.Equal(Math.Min(1, grown + 0.1), camps.GrowthOf(world, 0), 6);
        Assert.Single(lines, l => l.StartsWith("caravan raid:", StringComparison.Ordinal));
    }

    [Fact]
    public void Once_the_squad_hears_it_the_outlaws_atlas_page_says_so()
    {
        Report();
        world.RunTicks(200);
        Assert.DoesNotContain(RecordHost.AtlasPages.Values, p => p.Contains("Rennik's lot"));
        W.Spawn(world, "Ruka", W.Player, Heft + Vector3.UnitX * 20);
        world.RunTicks(200);
        string page = RecordHost.AtlasPages.Values.First(p => p.Contains("-- Rennik, a dust boss --"));
        Assert.Contains("Word is Rennik was behind it.\" (Heft, day", page);
    }

    [Fact]
    public void Nobody_is_blamed_twice_in_one_spell_of_raiding()
    {
        Report();
        world.GameHours += 13;                      // past the news board's own twelve hours for the same place, still the same spell
        Assert.DoesNotContain("Rennik", Report());
        Assert.Equal(1, OutlawCampsSystem.CaravansOf(world, "boss"));
    }

    [Fact]
    public void Nobody_is_blamed_when_the_road_misses_their_ground_or_they_are_doing_something_else()
    {
        Assert.DoesNotContain("Rennik", Report(node: "town:f"));
        Until(OutlawNews.LyingLow);
        Assert.DoesNotContain("Rennik", Report());
        Assert.Equal(0, OutlawCampsSystem.CaravansOf(world, "boss"));
    }

    [Fact]
    public void Other_news_and_other_mods_are_left_as_they_wrote_them()
    {
        // but for the count in brackets, which nobody says (2.170)
        Assert.EndsWith("was raided.\" (weight 55)", Report(kind: "supply-route-cut"));
        Assert.EndsWith("was raided.\" (weight 55)", Report(source: "someone-else"));
    }

    [Fact]
    public void Nobody_guesses_when_the_squad_was_there_to_see_it()
    {
        W.Spawn(world, "Ruka", W.Player, new Vector3(CampRules.CellSize * 3.5f, 150, 2300));
        world.RunTicks(1);
        Assert.DoesNotContain("Rennik", Report());
    }

    [Theory]
    [InlineData("60-t")]
    [InlineData("bandits")]
    public void They_do_not_raid_their_own_people(string faction) =>
        Assert.DoesNotContain("Rennik", Report(faction: faction == "60-t" ? faction : W.Data([]).Factions[W.Bandits].Name));

    [Fact]
    public void A_dead_outlaw_is_not_blamed_and_the_successor_who_leads_is()
    {
        world.Uniques.Died("boss", false);
        Assert.DoesNotContain("Rennik", Report());
        var core = LwState.For(world).Core;
        core.Set((string)typeof(OutlawCampsSystem).GetMethod("UpKey", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [0])!, 1);
        core.Set((string)typeof(OutlawCampsSystem).GetMethod("AtKey", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [0])!, (int)world.GameHours + 1);
        Until(OutlawNews.Raiding);
        double grown = camps.SuccessorGrowth(world, 0);
        Assert.Contains("Word is Next was behind it.", Report());
        Assert.Equal(Math.Min(1, grown + 0.1), camps.SuccessorGrowth(world, 0), 6);
        Assert.Equal(0, OutlawCampsSystem.CaravansOf(world, "boss"));
    }

    [Fact]
    public void The_setting_turns_it_off()
    {
        LwMod.Settings.CaravanCulprits = false;
        Assert.DoesNotContain("Rennik", Report());
    }
}
