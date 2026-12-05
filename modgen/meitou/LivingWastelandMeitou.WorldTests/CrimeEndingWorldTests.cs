using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Meitou 0.26.3 (VlcekM/MeitouClient#1987): a cleared bounty says why and where. Skipped on older clients.</summary>
[Collection("settings")]
public sealed class CrimeEndingWorldTests
{
    static readonly Vector3 Squin = new(20000, 150, 20000);

    // true on clients with the ending members (and then CrimeEndings must have found them), false on older ones
    static bool Native
    {
        get
        {
            bool native = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent")?.GetProperty("EndReason") is not null;
            Assert.Equal(native, CrimeEndings.Available);
            return native;
        }
    }

    static (SimWorld World, LwDeeds Deeds, int Site, int Law, CharacterId Leaf, CharacterId Local) Scene()
    {
        var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
        var world = W.World(new LwDeedsSystem([], data));
        var leaf = W.Spawn(world, "Leaf", W.Player, Squin);
        var local = W.Spawn(world, "Local", W.Bandits, Squin);
        world.RunTicks(2);
        int site = Enumerable.Range(0, data.Sites.Count).First(i => data.Sites[i].Town.Name == "Squin");
        var deeds = LwDeeds.For(world)!;
        deeds.Heat.AddCrime("Squin", deeds.FactionName(W.Bandits), 20);
        deeds.Heat.AddBlood("Squin", deeds.FactionName(W.Bandits), 6);
        return (world, deeds, site, W.Bandits, leaf, local);
    }

    // all by reflection: the tests also build against Meitou releases whose crime notice is older
    static object Notice(SimWorld world, string kind, CharacterId culprit, int faction, string reason, int site)
    {
        var type = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent")!;
        var parameters = type.GetConstructors().Single(c => c.GetParameters().Length == 7).GetParameters();
        object notice = Activator.CreateInstance(type, world.Tick, Enum.Parse(parameters[1].ParameterType, kind), culprit,
            Activator.CreateInstance(parameters[3].ParameterType), faction, 500, CharacterId.None)!;
        type.GetProperty("EndReason")!.SetValue(notice, Enum.Parse(type.GetProperty("EndReason")!.PropertyType, reason));
        var town = type.GetProperty("EndTown")!.PropertyType;
        type.GetProperty("EndTown")!.SetValue(notice, town.GetMethod("OfSite")!.Invoke(null, [site]));
        return notice;
    }

    [Theory]
    [InlineData("PaidFine", "Leaf paid a fine at Squin and the bounty was dropped.")]
    [InlineData("Bailed", "Leaf was bailed out of the cells at Squin.")]
    [InlineData("SentenceServed", "Leaf served their sentence at Squin and was let go.")]
    public void A_settled_bounty_halves_that_towns_crime_heat_and_is_recorded(string reason, string line)
    {
        if (!Native) return;
        var (world, deeds, site, law, leaf, _) = Scene();
        using var _w = world;
        LifecycleWatch.Crime(world, Notice(world, "Cleared", leaf, law, reason, site));
        Assert.Equal(16, deeds.Heat.Here("Squin"), 3); // crime 20 -> 10, blood 6 stays
        Assert.Contains(deeds.Record.History, h => h.Text == line);
    }

    [Fact]
    public void A_debt_settled_with_another_law_leaves_the_towns_heat_but_is_recorded()
    {
        if (!Native) return;
        var (world, deeds, site, _, leaf, _) = Scene();
        using var _w = world;
        LifecycleWatch.Crime(world, Notice(world, "Cleared", leaf, W.Player, "PaidFine", site));
        Assert.Equal(26, deeds.Heat.Here("Squin"), 3);
        Assert.Contains(deeds.Record.History, h => h.Text == "Leaf paid a fine at Squin and the bounty was dropped.");
    }

    [Theory]
    [InlineData("Cleared", "Pardoned", true)]
    [InlineData("Cleared", "Dialogue", true)]
    [InlineData("Lapsed", "TimerElapsed", true)]
    [InlineData("Cleared", "PaidFine", false)]
    public void Other_endings_and_other_peoples_bounties_change_nothing(string kind, string reason, bool squadmate)
    {
        if (!Native) return;
        var (world, deeds, site, law, leaf, local) = Scene();
        using var _w = world;
        int notes = deeds.Record.History.Count;
        LifecycleWatch.Crime(world, Notice(world, kind, squadmate ? leaf : local, law, reason, site));
        Assert.Equal(26, deeds.Heat.Here("Squin"), 3);
        Assert.Equal(notes, deeds.Record.History.Count);
    }
}
