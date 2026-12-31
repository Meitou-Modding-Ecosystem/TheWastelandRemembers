using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Atlas.Owner must be safe before any Known()/SlowWorld pass and must not serve stale ownerSiteCache entries.</summary>
[Collection("settings")]
public sealed class AtlasOwnerCacheWorldTests
{
    const BindingFlags InstAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static string? OwnerText(AtlasSystem atlas, string town) =>
        (string?)typeof(AtlasSystem).GetMethod("Owner", InstAny)!.Invoke(atlas, [town]);

    static PopulationData TwoTownData()
    {
        var a = W.Rec("town-alpha", FcsRecordType.Town, "Alpha");
        a.Ints["type"] = (int)TownType.Town;
        a.References["faction"] = [new FcsReference("204-gamedata.base", 0, 0, 0)];
        var b = W.Rec("town-beta", FcsRecordType.Town, "Beta");
        b.Ints["type"] = (int)TownType.Town;
        b.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        return W.Data([a, b], [new TownPlacement("i-a", "town-alpha", new Vector3(1000, 150, 1000), null),
            new TownPlacement("i-b", "town-beta", new Vector3(3000, 150, 1000), null)]);
    }

    static void AddTownLikeOther(PopulationData data, string townName, Vector3 pos)
    {
        var existing = data.Sites[1]; // Beta: held by "60-t" (Dust Bandits)
        var rec = existing.Record with { Name = townName };
        var site = new TownSite(data.Sites.Count, rec, pos, existing.Zone);
        typeof(PopulationData).GetMethod("SetSite", InstAny)!.Invoke(data, [site]);
        Assert.Equal(3, data.Sites.Count);
    }

    [Fact]
    public void Owner_called_before_Known_or_SlowWorld_initializes_population_cache()
    {
        var data = TwoTownData();
        var atlas = new AtlasSystem(new AtlasTable(), null, data);

        string? owner = OwnerText(atlas, "Alpha");
        Assert.False(string.IsNullOrEmpty(owner));
        string holder = data.Factions[data.SiteFactions[0]].Name;
        Assert.Contains(holder, owner);

        var names = typeof(AtlasSystem).GetField("siteTownNames", InstAny)!.GetValue(atlas) as string[];
        Assert.NotNull(names);
        Assert.Equal(data.Sites.Count, names.Length);

        using var world = W.World(atlas);
        var known = (Dictionary<string, int>)typeof(AtlasSystem).GetMethod("Known", InstAny)!.Invoke(atlas, [world])!;
        Assert.NotNull(known);
        Assert.Equal(owner, OwnerText(atlas, "Alpha"));
        Assert.Equal(owner, OwnerText(atlas, "Alpha"));
        Assert.Same(names, typeof(AtlasSystem).GetField("siteTownNames", InstAny)!.GetValue(atlas));
    }

    [SkippableFact]
    public void Owner_drops_cached_miss_after_a_town_is_added_without_waiting_for_Known()
    {
        Skip.If(typeof(PopulationData).GetMethod("SetSite", InstAny) is null, "this Meitou can't add a town to a running world");
        var data = TwoTownData();
        var atlas = new AtlasSystem(new AtlasTable(), null, data);
        using var world = W.World(atlas);   // never run SlowWorld ticks

        // Prime a cached miss for "Gamma" while the town does not exist yet.
        Assert.Null(OwnerText(atlas, "Gamma"));

        AddTownLikeOther(data, "Gamma", new Vector3(5000, 150, 1000));

        // Direct Owner() call before Known()/SlowWorld must not return the stale cached -1 site index.
        string? owner = OwnerText(atlas, "Gamma");
        Assert.False(string.IsNullOrEmpty(owner), "Owner must not serve a stale cached miss after a town is added");
        string expectedHolder = data.Factions[data.SiteFactions[2]].Name;
        Assert.Contains(expectedHolder, owner);

        var names = Assert.IsType<string[]>(typeof(AtlasSystem).GetField("siteTownNames", InstAny)!.GetValue(atlas));
        Assert.Equal(3, names.Length);
    }
}
