using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Xunit;

/// <summary>Kalen's log (Steam comment, 2026-12-19): Kenshi has several factions called "Drifters"; met twice, the Atlas listed the name
/// twice and the Atlas tab stopped drawing. One row per name now.</summary>
[Collection("display cadence")]
public sealed class AtlasSameNameWorldTests
{
    [Fact]
    public void Two_factions_with_one_name_get_one_atlas_row()
    {
        var settings = LwMod.Settings;
        var previous = settings.Atlas;
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits);
        try
        {
            settings.Atlas = true;
            var data = W.Data([W.Rec("drift-a", FcsRecordType.Faction, "Drifters"), W.Rec("drift-b", FcsRecordType.Faction, "Drifters")], []);
            var atlas = new AtlasSystem(new AtlasTable(), null, data);
            using var world = W.World(atlas);
            world.Player.Meet(data.FactionIndex("drift-a"));
            world.Player.Meet(data.FactionIndex("drift-b"));
            world.RunTicks(8);
            Assert.Single(RecordView.Links(RecordHost.AtlasList), l => l.Key == "f:Drifters");
            Assert.True(RecordHost.AtlasPages.ContainsKey("f:Drifters"));
        }
        finally
        {
            settings.Atlas = previous;
            (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits) = before;
        }
    }
}
