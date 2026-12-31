using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using SimWorld = Meitou.Simulation.World;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>Atlas population cache must follow live town additions and takeovers that rename towns without stopping the Atlas.</summary>
[Collection("display cadence")]
public sealed class AtlasTownRefreshWorldTests
{
    const BindingFlags InstAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static TownData TownRecord(PopulationData data, int siteIndex) => data.Sites[siteIndex].Town;

    static void AddTownViaEngine(PopulationData data, string recordId, string townName, Vector3 pos)
    {
        var existing = data.Sites[0];
        var rec = existing.Record with { Name = townName };
        var site = new TownSite(data.Sites.Count, rec, pos, existing.Zone);
        var m = typeof(PopulationData).GetMethod("SetSite", InstAny)!;
        m.Invoke(data, [site]);
    }

    static void RenameTownViaTakeover(TownSite site, string newName)
    {
        var replacement = site.Town with { Name = newName, NameOverride = true };
        var m = typeof(TownSite).GetMethod("Replace", InstAny)!;
        m.Invoke(site, [replacement]);
    }

    static void EnsureCache(AtlasSystem atlas) =>
        typeof(AtlasSystem).GetMethod("EnsurePopulationCache", InstAny)!.Invoke(atlas, null);

    static object? GetField(AtlasSystem atlas, string name) =>
        typeof(AtlasSystem).GetField(name, InstAny)!.GetValue(atlas);

    static string? OwnerText(AtlasSystem atlas, string town) =>
        (string?)typeof(AtlasSystem).GetMethod("Owner", InstAny)!.Invoke(atlas, [town]);

    static Dictionary<string, int> CallKnown(AtlasSystem atlas, SimWorld world) =>
        (Dictionary<string, int>)typeof(AtlasSystem).GetMethod("Known", InstAny)!.Invoke(atlas, [world])!;

    static PopulationData TwoTownData()
    {
        var a = W.Rec("town-alpha", FcsRecordType.Town, "Alpha");
        a.Ints["type"] = (int)TownType.Town;
        a.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var b = W.Rec("town-beta", FcsRecordType.Town, "Beta");
        b.Ints["type"] = (int)TownType.Town;
        b.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        return W.Data([a, b], [new TownPlacement("i-a", "town-alpha", new Vector3(1000, 150, 1000), null),
            new TownPlacement("i-b", "town-beta", new Vector3(3000, 150, 1000), null)]);
    }

    [SkippableFact]
    public void Atlas_cache_grows_without_error_when_a_town_is_added_mid_world()
    {
        Skip.If(typeof(PopulationData).GetMethod("SetSite", InstAny) is null, "this Meitou can't add a town to a running world");
        var settings = LwMod.Settings;
        bool prevAtlas = settings.Atlas;
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits);
        try
        {
            settings.Atlas = true;
            var data = TwoTownData();
            var atlas = new AtlasSystem(new AtlasTable(), null, data);
            using var world = W.World(atlas);
            world.RunTicks(8);
            EnsureCache(atlas);

            AddTownViaEngine(data, "town-gamma", "Gamma", new Vector3(5000, 150, 1000));
            Assert.Equal(3, data.Sites.Count);

            // Direct Known() call used to index past the cached names array once data.Sites grew.
            CallKnown(atlas, world);

            var names = Assert.IsType<string[]>(GetField(atlas, "siteTownNames"));
            var visited = Assert.IsType<string[]>(GetField(atlas, "siteVisitedKeys"));
            Assert.Equal(3, names.Length);
            Assert.Equal(3, visited.Length);
            Assert.Contains("Gamma", names);

            // Full pass keeps running without tripping Atlas's failed flag.
            world.RunTicks(60);
            Assert.False((bool)GetField(atlas, "failed")!, "Atlas must not set failed after site count grows");
            Assert.False(RecordHost.AtlasList.StartsWith("The Atlas is off", StringComparison.Ordinal), "Atlas should stay active");
        }
        finally
        {
            settings.Atlas = prevAtlas;
            (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits) = before;
        }
    }

    [Fact]
    public void Atlas_cache_refreshes_names_and_owner_cache_when_takeover_renames_town()
    {
        var data = TwoTownData();
        var atlas = new AtlasSystem(new AtlasTable(), null, data);
        using var world = W.World(atlas);
        world.RunTicks(8);
        EnsureCache(atlas);

        // Populate ownerSiteCache for the old name first.
        Assert.False(string.IsNullOrEmpty(OwnerText(atlas, "Alpha")), "initial Owner lookup returns holder text");
        var ownerCache = Assert.IsType<Dictionary<string, int>>(GetField(atlas, "ownerSiteCache"));
        Assert.NotEmpty(ownerCache);

        var oldNames = Assert.IsType<string[]>(GetField(atlas, "siteTownNames"));
        Assert.Contains("Alpha", oldNames);

        RenameTownViaTakeover(data.Sites[0], "Alpha Taken");
        Assert.Equal("Alpha Taken", data.Sites[0].Town.Name);

        EnsureCache(atlas);

        var newNames = Assert.IsType<string[]>(GetField(atlas, "siteTownNames"));
        Assert.Contains("Alpha Taken", newNames);
        Assert.DoesNotContain("Alpha", newNames);
        Assert.Equal(0, ownerCache.Count);
        Assert.False(string.IsNullOrEmpty(OwnerText(atlas, "Alpha Taken")), "Owner lookup by new name works after refresh");
    }

    [Fact]
    public void Atlas_cache_is_created_for_zero_towns_and_reused_when_unchanged()
    {
        var data = W.Data([], []);
        var atlas = new AtlasSystem(new AtlasTable(), null, data);
        using var world = W.World(atlas);
        EnsureCache(atlas);
        var zeroNames = Assert.IsType<string[]>(GetField(atlas, "siteTownNames"));
        var zeroVisited = Assert.IsType<string[]>(GetField(atlas, "siteVisitedKeys"));
        Assert.Empty(zeroNames);
        Assert.Empty(zeroVisited);
        CallKnown(atlas, world);

        var data2 = TwoTownData();
        var atlas2 = new AtlasSystem(new AtlasTable(), null, data2);
        using var world2 = W.World(atlas2);
        EnsureCache(atlas2);
        var names1 = Assert.IsType<string[]>(GetField(atlas2, "siteTownNames"));
        var visited1 = Assert.IsType<string[]>(GetField(atlas2, "siteVisitedKeys"));
        var raw1 = GetField(atlas2, "siteRawTownNames") as string[];
        EnsureCache(atlas2);
        var names2 = Assert.IsType<string[]>(GetField(atlas2, "siteTownNames"));
        var visited2 = Assert.IsType<string[]>(GetField(atlas2, "siteVisitedKeys"));
        Assert.True(ReferenceEquals(names1, names2), "unchanged cache should keep same names array instance");
        Assert.True(ReferenceEquals(visited1, visited2), "unchanged cache should keep same visited array instance");
        if (raw1 is not null)
            Assert.Same(raw1, GetField(atlas2, "siteRawTownNames"));

        // Only the changed entry updates in place when count is unchanged.
        RenameTownViaTakeover(data2.Sites[1], "Beta New");
        EnsureCache(atlas2);
        var names3 = Assert.IsType<string[]>(GetField(atlas2, "siteTownNames"));
        Assert.Same(names1, names3);
        Assert.Equal("Beta New", names3[1]);
    }
}
