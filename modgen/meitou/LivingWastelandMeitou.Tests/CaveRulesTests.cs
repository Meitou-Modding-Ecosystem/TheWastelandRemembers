using LivingWasteland.MeitouMod;
using Xunit;

public sealed class CaveRulesTests
{
    static CaveRow Cave(string id, string kind = "Empty", float x = 0, bool occupied = false, bool taken = false) => new(id, kind, x, 0, x + 50, 0, occupied, taken);

    [Fact]
    public void Nobody_settles_before_the_fourth_day()
    {
        Assert.False(CaveRules.MaySettle(0));
        Assert.False(CaveRules.MaySettle(71.9));
        Assert.True(CaveRules.MaySettle(72));
    }

    [Fact]
    public void A_claim_is_made_again_every_day_and_after_an_older_save()
    {
        Assert.False(CaveRules.ClaimDue(100, 123.9));
        Assert.True(CaveRules.ClaimDue(100, 124));
        Assert.True(CaveRules.ClaimDue(100, 90));
    }

    [Fact]
    public void Only_a_free_cave_on_their_ground_with_nobody_near_will_do()
    {
        var caves = new[] { Cave("lived in", occupied: true), Cave("another mod's", taken: true), Cave("a town", "Town"), Cave("too near", x: 1), Cave("elsewhere", x: 2), Cave("theirs", "Den", 3) };
        Assert.Equal("theirs", CaveRules.Pick(caves, "Anyone", c => c.X != 2, c => c.X != 1)?.Id);
        Assert.Null(CaveRules.Pick(caves[..5], "Anyone", c => c.X != 2, c => c.X != 1));
    }

    [Fact]
    public void An_empty_cave_comes_before_a_cleared_one_and_the_order_of_the_list_does_not_matter()
    {
        var caves = new[] { Cave("a", "Hideout"), Cave("b"), Cave("c"), Cave("d", "Den"), Cave("e") };
        var first = CaveRules.Pick(caves, "Someone", _ => true, _ => true);
        Assert.Equal("Empty", first?.Kind);
        Assert.Equal(first, CaveRules.Pick(caves.Reverse(), "Someone", _ => true, _ => true));
    }

    [Fact]
    public void The_book_reads_back_and_an_older_save_has_none()
    {
        var homes = new Dictionary<string, CaveHome> { ["7-t"] = new("cave-1", 1, 2, 3, 4, 80.5) { GuestsHeld = true, Kept = [new("box", "bread", 4, 20, "")] } };
        var stream = new MemoryStream();
        CaveRules.Write(new BinaryWriter(stream), homes);
        stream.Position = 0;
        var read = new Dictionary<string, CaveHome> { ["old"] = new("x", 0, 0, 0, 0, 0) };
        CaveRules.Read(new BinaryReader(stream), read);
        Assert.Equal(homes["7-t"] with { Pieces = read["7-t"].Pieces, Kept = read["7-t"].Kept }, Assert.Single(read).Value);
        Assert.Equal(homes["7-t"].Kept, read["7-t"].Kept);
        CaveRules.Read(new BinaryReader(new MemoryStream()), read);
        Assert.Empty(read);
    }

    // a round room of radius 120 around the deep spot, a passage 60 wide to the entrance at (0, 0), rock everywhere else
    static readonly CaveHome Home = new("cave-1", 0, 0, 600, 0, 80);
    static float Hollow(float x, float z) =>
        (x - 600) * (x - 600) + z * z < 120 * 120 || x is > 0 and < 600 && MathF.Abs(z) < 30 ? 50 : x <= 0 ? 55 : 400;

    [Fact]
    public void Furniture_stands_on_the_floor_apart_and_off_the_path()
    {
        var used = new List<(float X, float Z)>();
        while (used.Count < 7 && CaveRules.Spot(Home, used, Hollow) is { } at) used.Add(at);
        Assert.Equal(7, used.Count);
        Assert.All(used, u => Assert.Equal(50, Hollow(u.X, u.Z)));
        Assert.All(used, u => Assert.False(u.X < 600 && MathF.Abs(u.Z) < 30, $"{u} is in the way"));
        foreach (var a in used)
            foreach (var b in used)
                if (a != b) Assert.True(MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)) > 40, $"{a} and {b}");
    }

    [Fact]
    public void Nothing_stands_where_there_is_no_room_or_the_height_cannot_be_read()
    {
        Assert.Null(CaveRules.Spot(Home, [], (x, z) => MathF.Abs(x - 600) + MathF.Abs(z) < 30 ? 50 : 400));
        Assert.Null(CaveRules.Spot(Home, [], (_, _) => float.NaN));
        Assert.Null(CaveRules.Beside(Home, 0, (_, _) => float.NaN));
        Assert.Null(CaveRules.Doorstep(Home, (x, _) => x * 5));
    }

    [Fact]
    public void The_lamp_is_outside_beside_the_way_in()
    {
        var at = Assert.NotNull(CaveRules.Doorstep(Home, Hollow));
        Assert.True(at.X < 0 && MathF.Abs(at.Z) >= 30);
    }

    [Theory]
    [InlineData(600, 0, true)]
    [InlineData(700, 60, true)]
    [InlineData(50, 0, true)]
    [InlineData(-30, 0, false)]
    [InlineData(-2000, 0, false)]
    [InlineData(600, 900, false)]
    [InlineData(1500, 0, false)]
    public void In_the_cave_or_out_of_it(float x, float z, bool inside) => Assert.Equal(inside, CaveRules.Indoors(Home, x, z));

    [Fact]
    public void The_book_keeps_what_stands_there_and_the_note()
    {
        var homes = new Dictionary<string, CaveHome> { ["7-t"] = Home with { NoteTaken = true, Pieces = ["a", "b"] }, ["8-t"] = Home };
        var stream = new MemoryStream();
        CaveRules.Write(new BinaryWriter(stream), homes);
        CaveRules.Write(new BinaryWriter(stream), new Dictionary<string, CaveHome> { ["cave-9"] = Home });
        stream.Position = 0;
        var reader = new BinaryReader(stream);
        var read = new Dictionary<string, CaveHome>();
        CaveRules.Read(reader, read);
        Assert.Equal(["a", "b"], read["7-t"].Pieces);
        Assert.True(read["7-t"].NoteTaken);
        Assert.False(read["8-t"].NoteTaken);
        CaveRules.Read(reader, read);
        Assert.Equal(["cave-9"], read.Keys);
    }
}
