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

        public Fixture(IWalkability? walk = null)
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
            Data = W.Data([outlaw, camp, town, W.Rec("land-t", FcsRecordType.BiomeGroup, "The Great Desert")], [new TownPlacement("i-town", town.StringId, new Vector3(2000, 150, 2300), null)]);
            Pop = new PopulationSystem(Data);
            World = walk is null ? W.World(Pop) : new World(new WorldSettings { Seed = 7, Threads = 1, PublishSnapshots = false }, walk, [Pop]);
            LwState.Register(World, State);
            Code = new CampCode(0, outlaw.Name, outlaw.StringId, camp.StringId, ["land-t"]);
            Camps = new OutlawCampsSystem([Code], Pop, Data);
            ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(Camps)!)[0] = [(33, 32)];
            JobsPage.Details = new Dictionary<string, JobDetails>
            {
                [Contract] = new("Fixture outlaw", "Fixture outlaw", 3000, ["United Cities"], TargetRecord: outlaw.StringId),
            };
            LwMod.Log = Lines.Add;
        }

        public void Ground(params (int X, int Z)[] cells) =>
            ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(Camps)!)[0] = [.. cells];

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

    // Rake - Draconus (Steam, 2026-12-28): the log only said "near" a town
    [Fact]
    public void The_job_says_which_side_of_the_town_and_marks_them_on_the_map()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        var atlas = new AtlasSystem(new AtlasTable(), null, f.Data);
        atlas.SlowWorld(f.World);
        f.State.Data = f.Data;
        Assert.Empty(f.Camps.JobMarks(f.World, atlas.Locations));                  // no job, no mark
        f.State.Core.Set(Contract, 1);
        f.Pass();

        Assert.Contains("Last seen east of Fixture town, today.", JobsPage.Row(f.World, f.State.Core, Contract, 1).Destination);
        var band = Assert.Single(f.Bands());
        var mark = Assert.Single(f.Camps.JobMarks(f.World, atlas.Locations));
        Assert.Equal((MarkKind.Job, band.Position.X, band.Position.Y, "Fixture outlaw", 0), (mark.Kind, mark.X, mark.Z, mark.Label, mark.FromLevel));
        Assert.Contains("east of Fixture town", mark.Tooltip);

        // a longer job on its last step says it too (seen on the bench: Mara Tull's Missing Caravan gave no place, only the popup and the map did)
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [Contract] = new("Fixture outlaw", null, 3000, ["United Cities"], Steps: [["Ask someone"]], ReportState: "Fixture outlaw killed by player", TargetRecord: f.Code.Character),
        };
        Assert.Equal("Fixture outlaw · Last seen east of Fixture town, today", JobsPage.Row(f.World, f.State.Core, Contract, 1).Objective);

        f.State.Core.Set(Contract, 0);                                             // dismissed or paid
        Assert.Empty(f.Camps.JobMarks(f.World, atlas.Locations));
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

    // mayamuya and Artichs (Discord, 2026-12-29): with moving camps on the Jobs page said "whereabouts unknown", and no word ever came
    [Fact]
    public void With_moving_camps_on_word_says_where_the_camp_is_and_again_when_it_moves()
    {
        using var f = new Fixture();
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
        void Camps() => typeof(OutlawCampsSystem).GetMethod("Pass", Instance)!.Invoke(f.Camps, [f.World, f.Pop, f.Data]);
        void Word() => typeof(OutlawCampsSystem).GetMethod("CampWord", Instance)!.Invoke(f.Camps, [f.World]);
        int Words() => f.Lines.Count(l => l.StartsWith("contract targets: word on Fixture outlaw", StringComparison.Ordinal));

        Camps();
        Assert.Single(f.Bands());
        Word();
        Assert.Equal(0, Words());                            // no job on them: nobody says a thing
        f.State.Core.Set(Contract, 1);
        Word();
        Word();
        Assert.Equal(1, Words());
        Assert.Contains(f.Lines, l => l.EndsWith("): east of Fixture town", StringComparison.Ordinal));

        f.Ground((36, 32));                                  // their ground for the next stretch is elsewhere
        f.World.GameHours += 2000;
        Camps();
        Camps();
        Word();
        Word();
        Assert.Equal(2, Words());
        Assert.Single(f.Bands());
    }

    // mayamuya and Artichs again: until word comes, the page says which land to head for, or why none will come
    [Fact]
    public void Until_word_comes_the_page_says_where_to_look()
    {
        using var f = new Fixture();
        f.State.Core.Set(Contract, 1);
        f.World.RunTicks(1);
        f.Camps.SlowWorld(f.World);
        string Page() => JobsPage.Row(f.World, f.State.Core, Contract, 1).Destination;
        Assert.StartsWith("Fixture outlaw · keeps to The Great Desert. No word yet of where", Page());
        f.World.Uniques.Captured("outlaw-t", false);
        Assert.StartsWith("Fixture outlaw · locked up or in chains somewhere.", Page());
    }

    // Sonsee (Discord, 2026-12-24): a Hound in Shark offered a bounty, and she was at the other end of the map
    [Theory]
    [InlineData(10)]
    [InlineData(55)]
    public void A_contract_places_the_outlaw_on_the_side_it_was_taken_and_there_again_after_a_load(int takenAt)
    {
        using var f = new Fixture();
        f.Ground((8, 32), (9, 32), (56, 32), (57, 32));
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(0, 150, 100_000));
        var (x, z) = CampRules.CellCentre(takenAt, 32);
        var giver = W.Spawn(f.World, "Giver", W.Bandits, new Vector3(x, 150, z));
        f.World.RunTicks(1);
        f.State.Core.Set(Contract, 1);
        JobsPage.Accepted(f.World, f.State, Contract, giver);
        f.Pass();
        var band = Assert.Single(f.Bands());
        var at = band.Position;
        Assert.InRange(Math.Abs(CampRules.CellOf(at.X, at.Y).X - takenAt), 0, 2);

        f.World.Platoons.Remove(band.Id);       // a save drops a squad that never loaded
        ((HashSet<int>)typeof(OutlawCampsSystem).GetField("targetPresent", Instance)!.GetValue(f.Camps)!).Clear();
        f.Pass();
        Assert.Equal(at, Assert.Single(f.Bands()).Position);
    }

    [Fact]
    public void A_contract_from_an_earlier_build_keeps_the_spot_it_had()
    {
        using var f = new Fixture();
        f.Ground((8, 32), (9, 32), (56, 32), (57, 32));
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(0, 150, 100_000));
        f.State.Core.Set(Contract, 1);
        f.State.Core.RememberJobOffer(Contract, System.Text.Json.JsonSerializer.Serialize(new JobGiver("Hound", "Shark", "Hounds", null)));
        f.Pass();
        var old = (ValueTuple<float, float>?)typeof(OutlawCampsSystem).GetMethod("SpotFor", Instance)!.Invoke(f.Camps,
            [f.World, f.Data, f.Code, (long)(Rng.StableHash("lw:contract target:" + f.Code.Name) & 0x3fff_ffff), OutlawNews.Raiding, null, null]);
        var at = Assert.Single(f.Bands()).Position;
        Assert.Equal(old!.Value, (at.X, at.Y));
    }

    // seen on the real land (roadmap 2.167): camps on ledges nobody can walk to, picked because the ground isn't loaded yet and "walkable" only means dry
    static float Ridges(float x, float z) => MathF.Floor(x / 500) % 2 == 0 ? 400 + 150 * MathF.Sin(x / 25) : 150;

    [Fact]
    public void A_camp_is_put_on_level_ground()
    {
        using var f = new Fixture(new OpenGroundWalkability(Ridges));
        f.State.Core.Set(Contract, 1);
        f.Pass();                                   // reads the towns
        for (long period = 0; period < 30; period++)
        {
            var spot = (ValueTuple<float, float>?)typeof(OutlawCampsSystem).GetMethod("SpotFor", Instance)!.Invoke(f.Camps, [f.World, f.Data, f.Code, period, OutlawNews.Raiding, null, null]);
            Assert.NotNull(spot);
            Assert.True(CampRules.Level(Ridges, spot.Value.Item1, spot.Value.Item2), $"stretch {period}: {spot}");
        }
    }

    [Fact]
    public void A_crew_sets_out_from_level_ground_and_from_any_where_there_is_none()
    {
        using var f = new Fixture(new OpenGroundWalkability(Ridges));
        for (int i = 0; i < 30; i++)
        {
            var at = Pursuit.StartNear(f.World, "crew " + i, (0, 0), [(0, 0)]);
            Assert.NotNull(at);
            Assert.True(CampRules.Level(Ridges, at.Value.X, at.Value.Z), $"crew {i}: {at}");
        }
        using var rough = new Fixture(new OpenGroundWalkability((x, _) => 1e6f + x));
        Assert.NotNull(Pursuit.StartNear(rough.World, "crew", (0, 0), [(0, 0)]));
    }

    [Fact]
    public void Whoever_offers_a_contract_goes_by_where_the_outlaws_squad_is()
    {
        using var f = new Fixture();
        f.Ground((8, 32), (56, 32));
        W.Spawn(f.World, "Leaf", W.Player, new Vector3(0, 150, 100_000));
        var (west, z) = CampRules.CellCentre(8, 32);
        var (east, _) = CampRules.CellCentre(56, 32);
        f.World.RunTicks(1);
        // nobody out: it goes by their regions, as before (this world has no region map, so the distance is unknown)
        Assert.Equal(f.Camps.DistanceToGround(0, east, z), f.Camps.DistanceToOffer(f.World, 0, east, z));

        f.State.Core.Set(Contract, 1);
        f.State.Core.RememberJobOffer(Contract, System.Text.Json.JsonSerializer.Serialize(new JobGiver("Giver", "Town", null, null, Cell: CampRules.CellIndex(west, z))));
        f.Pass();
        f.World.RunTicks(1);
        Assert.True(f.Camps.DistanceToOffer(f.World, 0, west, z) < CampRules.CellSize);
        Assert.True(f.Camps.DistanceToOffer(f.World, 0, east, z) > 40 * CampRules.CellSize);
    }
}
