using LivingWasteland.MeitouMod;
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
}
