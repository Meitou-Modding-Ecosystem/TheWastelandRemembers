using System.Numerics;
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Data.World;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Xunit;

/// <summary>The play-test "spawn a test captive" command's name lookup (the spawn itself runs only in PLAYTEST builds).</summary>
public sealed class TestCaptiveWorldTests
{
    static readonly CampCode[] Camps =
    [
        new(0, "Orsa Quillon", "orsa-record", "dust squad", ["Desert"],
            Successor: new SuccessorCode("Benna Quillon", "benna-record", "benna squad")),
        new(1, "Orrin Vask", "orrin-record", "slavers", ["Desert"]),
    ];

    [Theory]
    [InlineData("queen", PrisonerCases.WesternQueen)]
    [InlineData("  Hive Queen ", PrisonerCases.WesternQueen)]
    [InlineData("orsa quillon", "orsa-record")]
    [InlineData("Benna Quillon", "benna-record")]
    [InlineData("ORRIN VASK", "orrin-record")]
    public void A_typed_name_finds_the_outlaw_successor_or_queen(string typed, string record)
    {
        Assert.Equal(record, TestCaptive.Resolve(typed, Camps)?.Record);
    }

    [Theory]
    [InlineData("Orsa")]
    [InlineData("Dust King")]
    [InlineData("")]
    public void A_partial_or_unknown_name_finds_no_one(string typed)
    {
        Assert.Null(TestCaptive.Resolve(typed, Camps));
    }

    [Theory]
    [InlineData(0f, -30f)]
    [InlineData(-10f, -30f)]
    [InlineData(-50f, -50f)]
    public void A_test_captives_faction_is_set_hostile_enough_for_a_recovery_party(float start, float expected)
    {
        var data = W.Data([W.Rec("dust", FcsRecordType.Faction, "Dust Bandits")]);
        using var world = W.World(new LwSystem(null, null, data));
        int dust = data.FactionIndex("dust");
        data.Relations.Add(dust, W.Player, start - data.Relations.Get(dust, W.Player));
        var captive = W.Spawn(world, "Rennik Salt", dust, default);
        world.RunTicks(2);
        string said = TestCaptive.MakeHostile(world, captive);
        Assert.Equal(expected, data.Relations.Get(dust, W.Player));
        Assert.Equal(start > expected, said.Contains("Dust Bandits"));
    }

    [SkippableTheory]
    [InlineData(false)]     // the last of a town's squad, her guards all dead: no party of her own
    [InlineData(true)]      // spawned by the row: no town either
    public void A_captive_on_their_own_gets_a_party_the_game_keeps(bool spawned)
    {
        if (typeof(PopulationSystem).GetMethod("SplitOffMember", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is null)
            throw new SkipException("can't run here: this Meitou splits no one off");
        var village = W.Rec("hive-village", FcsRecordType.Town, "Hive Village");
        village.References["faction"] = [new FcsReference("hive", 0, 0, 0)];
        var queen = W.Rec(PrisonerCases.WesternQueen, FcsRecordType.Character, "The Queen");
        queen.Bools["unique"] = true;
        var data = OutpostWorldTests.Data([W.Rec("hive", FcsRecordType.Faction, "Western Hive"), queen, village],
            [new TownPlacement("hive-origin", village.StringId, new Vector3(50000, 150, 50000), null)]);
        int hive = data.FactionIndex("hive");
        var population = new PopulationSystem(data);
        using var world = W.World(new LwSystem(null, null, data), population);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "nobody", Faction = hive, Town = spawned ? -1 : 0 };
        world.Squads.Add(squad);
        var captive = W.Spawn(world, "The Queen", hive, OutpostWorldTests.At, squad: squad.Id);
        squad.Members.Add(captive);
        squad.Leader = captive;
        world.RunTicks(2);
        var cold = world.Characters.Cold(captive.Slot)!;
        Assert.True(spawned ? TestCaptive.GiveRoad(world, captive, PrisonerCases.WesternQueen) : EscortStandIns.GiveRoad(world, cold, captive));
        var road = Assert.Single(world.Platoons.All, p => p is not null);
        Assert.Equal(road.SquadId, cold.SquadId);
        Assert.True(EscortStandIns.Eligible(road, hive));
        Assert.True(EscortStandIns.SameLoadedWard(world, road, captive, cold));
    }

    [SkippableFact]
    public void A_test_captive_carries_the_bounty_their_record_gives()
    {
        if (!typeof(DebugSpawn).GetConstructors().Any(c => c.GetParameters().Length == 4))
            throw new SkipException("can't run here: the row itself needs 0.23 or newer");
        var outlaw = W.Rec("r-Borun Vahl", FcsRecordType.Character, "Borun Vahl");
        (outlaw.Ints["bounty chance"], outlaw.Ints["bounty amount"]) = (101, 6000);
        outlaw.References["bounty factions"] = [new FcsReference("empire", 0, 0, 0)];
        var empire = W.Rec("empire", FcsRecordType.Faction, "United Cities");
        empire.Bools["assigns bounties"] = empire.Bools["offers bounties"] = true;
        var data = W.Data([outlaw, empire]);
        using var world = W.World(new LwSystem(null, null, data));
        var captive = W.Spawn(world, "Borun Vahl", W.Bandits, default);
        world.RunTicks(2);
        Assert.Null(world.Characters.Cold(captive.Slot)!.Bounties);
        TestCaptive.GiveBounty(world, captive);
        var ledger = world.Characters.Cold(captive.Slot)!.Bounties;
        Assert.Equal(6000, Assert.Single(ledger!.Entries).Amount);
        TestCaptive.GiveBounty(world, captive);                                 // once
        Assert.Equal(6000, Assert.Single(ledger.Entries).Amount);
    }

    [Theory]
    [InlineData("rennik-t", "dust")]
    [InlineData("brin-t", "ninjas")]
    [InlineData("someone else", null)]
    [InlineData(PrisonerCases.WesternQueen, "hive")]
    public void A_test_captive_belongs_to_their_gangs_faction(string record, string? faction)
    {
        FcsRecord gang(string id, string of)
        {
            var g = W.Rec(id, FcsRecordType.SquadTemplate, id);
            g.References["faction"] = [new FcsReference(of, 0, 0, 0)];
            return g;
        }
        var data = W.Data([gang("gang-1", "dust"), gang("gang-2", "ninjas"), W.Rec("hive", FcsRecordType.Faction, "Western Hive")]);
        CampCode[] camps = [new(0, "Rennik Salt", "rennik-t", "gang-1", [], Successor: new("Brin Salt", "brin-t", "gang-2"))];
        Assert.Equal(faction, TestCaptive.GangFaction(data, record, camps));
    }
}
