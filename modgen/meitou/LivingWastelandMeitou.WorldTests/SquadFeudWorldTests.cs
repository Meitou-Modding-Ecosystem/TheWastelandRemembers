using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Xunit;

/// <summary>What the squad's record makes of a raid another mod runs (SWEEP.md F14).</summary>
public sealed class SquadFeudWorldTests
{
    sealed class Commander { public int Faction = W.Bandits, TargetTown; public bool Won; public string Reason = "Losses"; }
    sealed class FakeRaidCommander { readonly IDictionary commanders; public FakeRaidCommander(Commander c) => commanders = new Dictionary<int, Commander> { [7] = c }; public int Count => commanders.Count; }

    [Fact]
    public void A_beaten_raid_is_told_under_the_name_of_the_squads_own_base()
    {
        var data = HuntersWorldTests.Data(other: Meitou.Data.Gameplay.TownType.Town);
        var deeds = new LwDeeds([], data);
        using var world = W.World();
        var town = world.Buildings.AddTown(new(9000, 150, 9000), W.Player, "Rivergate");
        Assert.NotNull(deeds.SiteName(town.Number));                       // the same number also means a vanilla town
        var raids = typeof(CompanionLink).GetMethod("Raids", BindingFlags.Static | BindingFlags.NonPublic)!;
        raids.Invoke(null, [world, new FakeRaidCommander(new() { TargetTown = town.Number }), deeds, new List<string>()]);
        raids.Invoke(null, [world, new FakeRaidCommander2(new() { TargetTown = 99 }), deeds, new List<string>()]);
        Assert.Contains(deeds.Record.HistoryLines(), l => l.EndsWith("raiders were beaten back from Rivergate."));
        Assert.Contains(deeds.Record.HistoryLines(), l => l.EndsWith("raiders were beaten back from your base."));
    }

    sealed class FakeRaidCommander2 { readonly IDictionary commanders; public FakeRaidCommander2(Commander c) => commanders = new Dictionary<int, Commander> { [8] = c }; public int Count => commanders.Count; }
}
