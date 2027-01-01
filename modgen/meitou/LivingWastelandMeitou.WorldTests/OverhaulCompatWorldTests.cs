using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>
/// Overhauls rename vanilla peoples and towns (Kaizo/UWE: Painted Tribe, Deadcat, Husk ...). TWR's rules and data still call them by their
/// vanilla names; these tests keep raids, war news and the news town list recognising them by alias and base record id.
/// </summary>
[Collection("settings")]
public sealed class OverhaulCompatWorldTests : IDisposable
{
    const string RaidSquad = "test-cannibal-hunters";
    const string PaintedId = "518-gamedata.base";
    static readonly RaidCode[] RaidCodes = [new("hunters", RaidSquad, "Cannibals", 1, 2, "Cannibal Hunters")];
    readonly List<string> towns = OutlawCampsSystem.NewsTowns;
    readonly bool setting = LwMod.Settings.HarassmentRaids;

    public void Dispose()
    {
        OutlawCampsSystem.NewsTowns = towns;
        LwMod.Settings.HarassmentRaids = setting;
    }

    static PopulationData Data(string townId = "50522-rebirth.mod", string townName = "Deadcat")
    {
        var squad = W.Rec(RaidSquad, FcsRecordType.SquadTemplate, "Cannibal hunting party");
        squad.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var painted = W.Rec(PaintedId, FcsRecordType.Faction, "Painted Tribe");
        var town = W.Rec(townId, FcsRecordType.Town, townName);
        town.Ints["type"] = 2;
        town.References["faction"] = [new FcsReference(PaintedId, 0, 0, 0)];
        return W.Data([squad, painted, town], [new TownPlacement("deadcat", townId, new Vector3(50000, 150, 50000), null)]);
    }

    static IEnumerable<Platoon> Parties(SimWorld world) => world.Platoons.All.Where(p => p is not null && p.TemplateId == RaidSquad);

    static (SimWorld World, RaidsSystem Raids) Scene(PopulationData data)
    {
        var raids = new RaidsSystem(RaidCodes, new PopulationSystem(data), data);
        return (W.World(raids), raids);
    }

    [Fact]
    public void Raid_targets_a_renamed_faction_by_alias()
    {
        OutlawCampsSystem.NewsTowns = ["Deadcat"];
        LwMod.Settings.HarassmentRaids = true;
        var (world, raids) = Scene(Data());
        using var running = world;
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        world.GameHours = RaidRules.NextStart(world.Seed, 0, 0) + 1;
        world.RunTicks(301);

        Assert.Single(Parties(world));
        Assert.Equal(1, raids.StateOf(world, 0));
        Assert.Equal(1, raids.TownOf(world, 0));
    }

    [Fact]
    public void Raid_targets_a_renamed_town_by_base_record_id()
    {
        OutlawCampsSystem.NewsTowns = ["Cannibal Capital"];
        TownNames.LearnTownIds(new Dictionary<string, List<string>> { ["Cannibal Capital"] = ["50522-rebirth.mod"] });
        LwMod.Settings.HarassmentRaids = true;
        var (world, raids) = Scene(Data());
        using var running = world;
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        world.GameHours = RaidRules.NextStart(world.Seed, 0, 0) + 1;
        world.RunTicks(301);

        Assert.Single(Parties(world));
        Assert.Equal(1, raids.TownOf(world, 0));
    }

    [Fact]
    public void Raid_still_sets_out_for_a_target_town_the_news_list_does_not_know()
    {
        OutlawCampsSystem.NewsTowns = ["Squin"];
        LwMod.Settings.HarassmentRaids = true;
        var (world, raids) = Scene(Data("unlisted-town", "Karn"));
        using var running = world;
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        world.GameHours = RaidRules.NextStart(world.Seed, 0, 0) + 1;
        world.RunTicks(301);

        Assert.Single(Parties(world));
        Assert.Equal(1, raids.StateOf(world, 0));
        Assert.Equal(0, raids.TownOf(world, 0));      // the word swap falls back to "the border"
        Assert.Contains("Karn", raids.Summary(world));
    }

    [Fact]
    public void War_news_knows_a_renamed_faction_and_its_renamed_town()
    {
        TownNames.LearnTownIds(new Dictionary<string, List<string>> { ["Cannibal Capital"] = ["50522-rebirth.mod"] });
        var data = Data();
        int painted = data.FactionIndex(PaintedId);
        Assert.True(painted >= 0);
        var war = new WarManager { Faction = painted };
        war.Actives.Add(new CampaignInstance
        {
            Faction = painted, Id = 0, CampaignId = "raid", Phase = 0, Target = new CampaignTown { Site = 0, PlayerTown = 0 },
        });
        var population = new PopulationSystem(data);
        typeof(PopulationSystem).GetField("_wars", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(population, new[] { war });

        Assert.True(WarNews.AtWar(population, data, "Cannibals", player: false));
        Assert.True(WarNews.AttackedBy(population, data, "Cannibals", "Cannibal Capital"));
        Assert.True(WarNews.AttackedBy(population, data, "Cannibals", "Deadcat"));
        Assert.False(WarNews.AtWar(population, data, "United Cities", player: false));
        Assert.False(WarNews.AttackedBy(population, data, "Cannibals", "Nowhere"));
    }

    [Fact]
    public void News_town_index_finds_a_renamed_town_by_its_listed_name_or_current_name()
    {
        TownNames.LearnTownIds(new Dictionary<string, List<string>> { ["Cannibal Capital"] = ["50522-rebirth.mod"] });
        OutlawCampsSystem.NewsTowns = ["Cannibal Capital", "Squin"];
        var data = Data();
        Assert.Equal(0, OutlawCampsSystem.NewsTownIndex(data, data.Sites[0]));
        Assert.Equal(0, OutlawCampsSystem.NewsTownIndexByName(data, "Cannibal Capital"));
        Assert.Equal(0, OutlawCampsSystem.NewsTownIndexByName(data, "Deadcat"));
        Assert.Equal(-1, OutlawCampsSystem.NewsTownIndexByName(data, "Nowhere"));
    }
}
