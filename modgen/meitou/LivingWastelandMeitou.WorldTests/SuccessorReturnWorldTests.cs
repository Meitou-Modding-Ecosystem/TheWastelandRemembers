using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F6 (the user, 2026-12-22): a successor waits before taking over, longer for an outlaw in a cell than for a dead one, and
/// steps down once the outlaw is out and hasn't been caught again within a few hours.</summary>
[Collection("settings")]
public sealed class SuccessorReturnWorldTests : IDisposable
{
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Contract = "Contract next_successor_contract";
    static readonly MethodInfo pass = typeof(OutlawCampsSystem).GetMethod("Successors", Instance)!;

    readonly PopulationData data;
    readonly PopulationSystem pop;
    readonly World world;
    readonly OutlawCampsSystem camps;
    readonly LwState state = new();
    readonly Action<string> log = LwMod.Log;
    readonly IReadOnlyDictionary<string, JobDetails> details = JobsPage.Details;

    public SuccessorReturnWorldTests()
    {
        var old = W.Rec("old", FcsRecordType.Character, "Old");
        var next = W.Rec("next", FcsRecordType.Character, "Next");
        old.Bools["unique"] = next.Bools["unique"] = true;
        var gang = W.Rec("gang", FcsRecordType.SquadTemplate, "Gang");
        gang.References["leader"] = [new FcsReference("next", 1, 0, 0)];
        gang.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var town = W.Rec("town-t", FcsRecordType.Town, "Fixture town");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 300;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        data = W.Data([old, next, gang, town], [new TownPlacement("i-town", "town-t", new Vector3(2000, 150, 2300), null)]);
        pop = new PopulationSystem(data);
        world = W.World(pop);
        LwState.Register(world, state);
        camps = new OutlawCampsSystem([new CampCode(0, "Old", "old", "old-squad", [], Successor: new("Next", "next", "gang"))], pop, data);
        ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(camps)!)[0] = [(33, 32)];
        W.Spawn(world, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        world.GameHours = 24;
        LwMod.Log = _ => { };
    }

    public void Dispose()
    {
        LwMod.Log = log;
        JobsPage.Details = details;
        world.Dispose();
    }

    void After(double hours) { world.GameHours += hours; pass.Invoke(camps, [world, pop, data]); }
    void Jail() => world.Uniques.Captured("old", byPlayer: false);
    void Free() => world.Uniques.Freed("old");
    bool Leads => camps.SuccessorLeads(world, 0);
    List<Platoon> Gang => world.Platoons.All.Where(p => p is not null && !p.Dead && p.TemplateId == "gang").Select(p => p!).ToList();

    void TakeOver()
    {
        Jail();
        After(0);
        After(121);
        Assert.True(Leads);
    }

    /// <summary>Whoever offers a contract on the successor went by where the old outlaw's leftover men were (review 2026-12-28).</summary>
    [Fact]
    public void A_contract_on_the_successor_goes_by_where_the_successor_is()
    {
        Jail();
        After(1);
        After(OutlawCampsSystem.SuccessorJailedHours + 1);
        Assert.True(Leads);
        var men = Assert.Single(world.Platoons.All, p => p is { Dead: false, TemplateId: "gang" });
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 9, TemplateId = "old-squad", Faction = W.Bandits,
            Position = men.Position + new Vector2(200_000, 0) });
        world.RunTicks(1);
        Assert.True(camps.DistanceToOffer(world, 0, men.Position.X, men.Position.Y) < 1000);
        Assert.True(camps.DistanceToOffer(world, 0, men.Position.X + 200_000, men.Position.Y) > 100_000);
    }

    [Theory]
    [InlineData(UniqueState.Dead, 71, false)]
    [InlineData(UniqueState.Dead, 73, true)]
    [InlineData(UniqueState.Imprisoned, 119, false)]
    [InlineData(UniqueState.Imprisoned, 121, true)]
    public void The_gang_waits_longer_for_someone_who_may_get_out(UniqueState how, double hours, bool takesOver)
    {
        if (how == UniqueState.Dead) world.Uniques.Died("old", byPlayer: false);
        else Jail();
        After(0);
        After(hours);
        Assert.Equal(takesOver, Leads);
        Assert.Equal(takesOver ? 1 : 0, Gang.Count);
    }

    [Fact]
    public void Free_for_six_hours_the_outlaw_has_the_gang_back()
    {
        TakeOver();
        Free();
        After(1);
        After(5);
        Assert.True(Leads);
        world.TakeMessages();
        After(2);
        Assert.False(Leads);
        Assert.Equal("alive", camps.ApiRows(world)[0]["Status"]);
        Assert.Equal("", camps.ApiRows(world)[0]["Successor"]);
        Assert.False(Assert.Single(Gang).Persistent);
        Assert.Contains(world.TakeMessages(), m => m.Contains("Old is out and has the gang back. Next stepped down."));
        After(200);
        Assert.False(Leads);

        // lost again: the same wait, the same gang, no second one
        Jail();
        After(1);
        After(100);
        Assert.False(Leads);
        After(24);
        Assert.True(Leads);
        Assert.True(Assert.Single(Gang).Persistent);
    }

    [Fact]
    public void Caught_again_within_the_hours_nothing_changes_and_the_next_time_out_counts_afresh()
    {
        TakeOver();
        Free();
        After(1);
        After(4);
        Jail();
        After(1);
        Free();
        After(3);
        After(5);
        Assert.True(Leads);
        After(2);
        Assert.False(Leads);
    }

    [Fact]
    public void A_contract_on_the_successor_is_finished_first()
    {
        JobsPage.Details = new Dictionary<string, JobDetails> { [Contract] = new("Next", "Next", 900, ["United Cities"], TargetRecord: "next") };
        TakeOver();
        state.Core.Set(Contract, 1);
        Free();
        After(1);
        After(30);
        Assert.True(Leads);
        state.Core.Set(Contract, 2);
        After(1);
        Assert.False(Leads);
    }

    [Fact]
    public void A_successor_who_is_dead_takes_over_nothing_the_next_time()
    {
        TakeOver();
        world.Uniques.Died("next", byPlayer: false);
        foreach (var p in Gang) p.Dead = true;
        Free();
        After(1);
        After(7);
        Jail();
        After(1);
        After(200);
        Assert.False(Leads);
        Assert.Empty(Gang);
        Assert.Equal(0, state.Core.Get("@succup 0"));
    }

    // roadmap 2.164: Recruitable Prisoners lets a caged outlaw join the squad
    [Fact]
    public void An_outlaw_who_joins_the_squad_leaves_the_gang_to_the_second()
    {
        world.Uniques.Bind("old", W.Spawn(world, "Old", W.Player, new Vector3(-60000, 150, -60100)));
        After(0);
        After(121);
        Assert.True(Leads);
        Assert.Single(Gang);
        Assert.Equal("joined", camps.ApiRows(world)[0]["Status"]);
    }

    [Fact]
    public void A_second_who_joins_the_squad_leads_no_gang()
    {
        TakeOver();
        world.Uniques.Bind("next", W.Spawn(world, "Next", W.Player, new Vector3(-60000, 150, -60100)));
        foreach (var p in Gang) p.Dead = true;
        ((HashSet<int>)typeof(OutlawCampsSystem).GetField("remadeSuccessors", Instance)!.GetValue(camps)!).Clear();   // as after a load
        After(1);
        Assert.False(Leads);
        Assert.Empty(Gang);
    }
}
