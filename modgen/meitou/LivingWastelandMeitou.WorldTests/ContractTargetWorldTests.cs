using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>Contract targets (OutlawCamps.Contracts.cs): an open contract on a named outlaw who isn't out in the world places their squad
/// once in their regions, near a town and away from the squad, with word of where; never a second copy, and let go when the contract closes.</summary>
[Collection("settings")]
public sealed class ContractTargetWorldTests
{
    const string Contract = "Contract fixture_outlaw";
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

    sealed class Fixture : IDisposable
    {
        public readonly PopulationData Data;
        public readonly PopulationSystem Pop;
        public readonly World World;
        public readonly OutlawCampsSystem Camps;
        public readonly CampCode Code;
        public readonly LwState State = new();
        public readonly List<string> Lines = [];
        readonly Action<string> previousLog = LwMod.Log;
        readonly IReadOnlyDictionary<string, JobDetails> previousDetails = JobsPage.Details;

        public Fixture()
        {
            var outlaw = W.Rec("outlaw-t", FcsRecordType.Character, "Fixture outlaw");
            outlaw.Bools["unique"] = true;
            var camp = W.Rec("camp-t", FcsRecordType.SquadTemplate, "Fixture band");
            camp.References["leader"] = [new FcsReference(outlaw.StringId, 1, 0, 0)];
            camp.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var town = W.Rec("town-t", FcsRecordType.Town, "Fixture town");
            town.Ints["type"] = 2;
            town.Floats["size radius"] = 300;
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            // the town sits in map cell (32, 32); the outlaw's region is the cell east of it, (33, 32)
            Data = W.Data([outlaw, camp, town], [new TownPlacement("i-town", town.StringId, new Vector3(2000, 150, 2300), null)]);
            Pop = new PopulationSystem(Data);
            World = W.World(Pop);
            LwState.Register(World, State);
            Code = new CampCode(0, outlaw.Name, outlaw.StringId, camp.StringId, []);
            Camps = new OutlawCampsSystem([Code], Pop, Data);
            ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(Camps)!)[0] = [(33, 32)];
            JobsPage.Details = new Dictionary<string, JobDetails>
            {
                [Contract] = new("Fixture outlaw", "Fixture outlaw", 3000, ["United Cities"], TargetRecord: outlaw.StringId),
            };
            LwMod.Log = Lines.Add;
        }

        public void Pass() => typeof(OutlawCampsSystem).GetMethod("ContractTargets", Instance)!.Invoke(Camps, [World, Pop, Data]);

        public List<Platoon> Bands() => World.Platoons.All.Where(p => p is not null && !p.Dead && p.TemplateId == Code.Squad).Select(p => p!).ToList();

        public void Dispose()
        {
            LwMod.Log = previousLog;
            JobsPage.Details = previousDetails;
            World.Dispose();
        }
    }

    [Fact]
    public void An_open_contract_places_the_outlaw_once_with_word_of_where()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));   // far off: the spot is clear
        f.State.Core.Set(Contract, 1);

        f.Pass();
        var band = Assert.Single(f.Bands());
        Assert.True(band.Persistent);
        Assert.Equal(PlatoonState.Unloaded, band.State);
        Assert.Equal((33, 32), CampRules.CellOf(band.Position.X, band.Position.Y));     // in the outlaw's region
        Assert.Contains(f.Lines, l => l.StartsWith("contract targets: Fixture outlaw placed at", StringComparison.Ordinal));
        Assert.Single(f.Lines, l => l.StartsWith("contract targets: word on Fixture outlaw (placed)", StringComparison.Ordinal));
        Assert.Contains(f.Lines, l => l.EndsWith("): east of Fixture town", StringComparison.Ordinal));

        // later passes keep the one band and say nothing more
        f.Pass();
        f.Pass();
        Assert.Single(f.Bands());
        Assert.Single(f.Lines, l => l.StartsWith("contract targets: word on", StringComparison.Ordinal));
        Assert.Single(f.Lines, l => l.Contains("placed at", StringComparison.Ordinal));
    }

    [Fact]
    public void No_contract_no_band_and_a_closed_contract_lets_the_band_go()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        f.Pass();
        Assert.Empty(f.Bands());

        f.State.Core.Set(Contract, 1);
        f.Pass();
        var band = Assert.Single(f.Bands());
        f.State.Core.Set(Contract, 2);           // paid
        f.Pass();
        Assert.False(band.Persistent);
        Assert.Contains(f.Lines, l => l.Contains("no open contract on Fixture outlaw now", StringComparison.Ordinal));
        f.Pass();
        Assert.Single(f.Bands());               // never placed again for a closed contract
    }

    // SWEEP.md F32: a longer job that ends with an outlaw places them too, from its last step before them
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]        // the last person to ask
    [InlineData(4, true)]        // the outlaw
    [InlineData(99, false)]      // done
    public void A_longer_job_places_its_outlaw_when_their_turn_is_near(int step, bool placed)
    {
        using var f = new Fixture();
        const string job = "Quest long";
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [job] = new("A long job", null, 13000, ["Tech Hunters"], [["a"], ["b"], ["c"]], ReportState: "Fixture outlaw killed by player", TargetRecord: f.Code.Character),
        };
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        f.State.Core.Set(job, step);
        f.Pass();
        Assert.Equal(placed ? 1 : 0, f.Bands().Count);
        Assert.Equal(placed, f.Lines.Any(l => l.StartsWith("contract targets: word on Fixture outlaw (placed)", StringComparison.Ordinal)));
    }

    // SWEEP.md F1: nobody posts a new contract on the dead, on one of the squad, or on someone already in a cell or in chains
    [Fact]
    public void An_outlaw_who_is_dead_caught_or_one_of_yours_is_not_wanted_any_more()
    {
        using var f = new Fixture();
        string who = f.Code.Character;
        Assert.True(f.Camps.StillWanted(f.World, who));
        var book = (CampBook)typeof(OutlawCampsSystem).GetFields(Instance).Single(x => x.FieldType == typeof(CampBook)).GetValue(f.Camps)!;
        book.Custody[who] = OutlawHold.Enslaved;
        Assert.False(f.Camps.StillWanted(f.World, who));
        book.Custody.Remove(who);
        var joined = W.Spawn(f.World, f.Code.Name, W.Player, new Vector3(-60000, 150, -60000));
        f.World.Uniques.Bind(who, joined);
        f.World.RunTicks(1);
        Assert.False(f.Camps.StillWanted(f.World, who));
        f.World.Uniques.Died(who, false);
        Assert.False(f.Camps.StillWanted(f.World, who));
    }

    [Fact]
    public void An_outlaw_already_out_is_not_copied_and_word_gives_where_they_are()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        var roaming = new Platoon { Id = f.World.Platoons.NextId(), Origin = -1, Key = 7, TemplateId = f.Code.Squad, Position = new Vector2(30000, 30000) };
        f.World.Platoons.Add(roaming);
        f.State.Core.Set(Contract, 1);

        f.Pass();
        Assert.Same(roaming, Assert.Single(f.Bands()));
        Assert.False(roaming.Persistent);       // the engine's own band is left to its rules
        Assert.Single(f.Lines, l => l.StartsWith("contract targets: word on Fixture outlaw (already out)", StringComparison.Ordinal));
        Assert.DoesNotContain(f.Lines, l => l.Contains("placed at", StringComparison.Ordinal));
    }

    [Fact]
    public void Never_placed_in_sight_of_the_squad()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(6900, 150, 2300));      // in the middle of the outlaw's only cell
        f.State.Core.Set(Contract, 1);
        f.Pass();
        f.Pass();
        Assert.Empty(f.Bands());
        Assert.Single(f.Lines, l => l.Contains("is near the squad; placed once it's clear", StringComparison.Ordinal));
    }

    [Fact]
    public void A_dead_or_jailed_outlaw_is_not_placed()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        f.World.Uniques.Died(f.Code.Character, byPlayer: false, faction: W.Bandits);
        f.State.Core.Set(Contract, 1);
        f.Pass();
        Assert.Empty(f.Bands());
    }

    [Fact]
    public void A_placed_band_lost_this_session_waits_a_day()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        f.State.Core.Set(Contract, 1);
        f.Pass();
        var band = Assert.Single(f.Bands());
        f.Pass();                                // seen this session
        Assert.True(f.World.Platoons.Remove(band.Id));
        f.Pass();
        f.Pass();
        Assert.Empty(f.Bands());
        f.World.GameHours += CampRules.Regroup + 1;
        f.Pass();
        Assert.Single(f.Bands());
        Assert.Single(f.Lines, l => l.StartsWith("contract targets: word on", StringComparison.Ordinal));   // word once per contract
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void Off_when_moving_camps_are_on_or_the_setting_is_off(bool camps, bool targets, bool places)
    {
        var settings = LwMod.Settings;
        var old = (settings.OutlawCamps, settings.ContractTargets);
        try
        {
            (settings.OutlawCamps, settings.ContractTargets) = (camps, targets);
            Assert.Equal(places, OutlawCampsSystem.PlacesContractTargets);
        }
        finally { (settings.OutlawCamps, settings.ContractTargets) = old; }
    }
}
