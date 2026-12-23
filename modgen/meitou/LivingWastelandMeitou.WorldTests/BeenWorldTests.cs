using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Xunit;

// "You've been in the red grass" to a squad that had never left The Hub (the test bench, 2026-12-23).
[Collection("settings")]
public sealed class BeenWorldTests
{
    [Fact]
    public void The_hour_somebody_was_last_in_a_region_is_kept_and_only_theirs()
    {
        var file = new FcsFile();
        file.Records.AddRange([W.Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), W.Rec("60-t", FcsRecordType.Faction, "Dust Bandits"),
            W.Rec("plains", FcsRecordType.BiomeGroup, "Cannibal Plains"), W.Rec("hub", FcsRecordType.BiomeGroup, "Border Zone")]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        var groups = BiomeGroupData.LoadAll(db);
        int plains = groups.FindIndex(g => g.Id == "plains"), hub = groups.FindIndex(g => g.Id == "hub");
        var cells = new int[WeatherAreas.Cells * WeatherAreas.Cells];
        Array.Fill(cells, hub);
        var there = new Vector3(20000, 150, 20000);
        var (x, z) = CampRules.CellOf(there.X, there.Z);
        cells[z * WeatherAreas.Cells + x] = plains;
        var data = PopulationData.Create(db, [], biomes: new BiomeMap(groups, cells));
        var before = Been.Regions;
        Been.Regions = ["plains"];
        try
        {
            var system = new LwSystem(null, null, data);
            using var world = W.World(system);
            world.GameHours = 100;
            W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            W.Spawn(world, "Stranger", data.FactionIndex("60-t"), there);  // somebody else's walk is not the squad's
            world.RunTicks(320);
            var core = LwState.For(world).Core;
            Assert.Equal(int.MaxValue, Been.DaysSince(core, ["plains"], world.GameHours));
            W.Spawn(world, "Reed", W.Player, there);
            world.RunTicks(320);
            Assert.Equal(0, Been.DaysSince(core, ["plains", "elsewhere"], world.GameHours));
            Assert.Equal(3, Been.DaysSince(core, ["plains"], world.GameHours + 73));
            Assert.Equal(int.MaxValue, Been.DaysSince(core, ["elsewhere"], world.GameHours));
            Assert.DoesNotContain(core.Ordered(), n => n.Name.Contains("hub"));
        }
        finally { Been.Regions = before; }
    }
}
