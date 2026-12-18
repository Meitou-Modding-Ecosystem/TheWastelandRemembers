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
}
