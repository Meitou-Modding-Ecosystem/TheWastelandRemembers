using System.Numerics;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Xunit;

public sealed class GraveRulesTests
{
    // a piece scaled by 2, turned 90 degrees about the vertical (x goes to -z) and set 5 units along x, 1 up
    static readonly List<float> Row = [0, 0, 2, 5, 0, 2, 0, 1, -2, 0, 0, 0];

    [Fact]
    public void A_layout_row_maps_mesh_points_as_the_preview_did()
    {
        var m = GraveRules.Local(Row);
        Assert.Equal(new Vector3(5, 1, 0), Vector3.Transform(Vector3.Zero, m));
        Assert.Equal(new Vector3(5, 1, -2), Vector3.Transform(Vector3.UnitX, m));     // column 0 of the row is (0, 0, -2)
        Assert.Equal(new Vector3(5, 3, 0), Vector3.Transform(Vector3.UnitY, m));
    }

    [Fact]
    public void A_grave_turned_and_placed_carries_its_pieces_with_it()
    {
        var local = GraveRules.Local([1, 0, 0, 3, 0, 1, 0, 0, 0, 0, 1, 0]);    // a piece 3 units along the grave's x
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var at = Vector3.Transform(Vector3.Zero, GraveRules.World(local, new Vector3(100, 10, 200), turned));
        var expected = new Vector3(100, 10, 200) + Vector3.Transform(new Vector3(3, 0, 0), turned);
        Assert.True(Vector3.Distance(expected, at) < 1e-4f, $"{at} != {expected}");
    }

    [Fact]
    public void A_wrong_row_is_refused() => Assert.Throws<ArgumentException>(() => GraveRules.Local([1, 2, 3]));

    static readonly Dictionary<string, List<GraveLayoutPiece>> Layout = new()
    {
        ["t1"] = [new("Boulder06", Row)],
        ["memorial"] = [new("Ancient Remnant01", Row), new("Boulder03", Row)],
        ["fighter"] = [new("katana04R_bare", Row)],
    };
    static readonly Dictionary<string, string?> Records = new()
        { ["Boulder06"] = "1-x", ["Ancient Remnant01"] = "2-x", ["Boulder03"] = "3-x", ["katana04R_bare"] = "4-x" };

    [Fact]
    public void A_memorial_shows_its_base_and_the_role_piece()
    {
        Assert.Equal(["2-x", "3-x", "4-x"], GraveRules.Pieces("memorial", "fighter", Layout, Records).Select(p => p.Record));
        Assert.Equal(["2-x", "3-x"], GraveRules.Pieces("memorial", null, Layout, Records).Select(p => p.Record));
        Assert.Equal(["2-x", "3-x"], GraveRules.Pieces("memorial", "smith", Layout, Records).Select(p => p.Record));   // no smith rows here
        Assert.Equal(["2-x", "3-x"], GraveRules.Pieces("memorial", "juggler", Layout, Records).Select(p => p.Record));
    }

    [Fact]
    public void Only_a_memorial_takes_a_role()
    {
        Assert.Equal(["1-x"], GraveRules.Pieces("t1", "fighter", Layout, Records).Select(p => p.Record));
    }

    [Fact]
    public void A_piece_without_a_record_is_left_out_and_named()
    {
        var missing = new List<string>();
        var records = new Dictionary<string, string?>(Records) { ["Boulder03"] = null };
        Assert.Equal(["2-x"], GraveRules.Pieces("memorial", null, Layout, records, missing).Select(p => p.Record));
        Assert.Equal(["Boulder03"], missing);
    }

    [Theory]
    [InlineData(true, 80, 10, 10, "skeleton")]
    [InlineData(false, 40, 10, 10, "fighter")]
    [InlineData(false, 10, 40, 10, "smith")]
    [InlineData(false, 10, 10, 40, "farmer")]
    [InlineData(false, 30, 30, 10, "fighter")]       // a tie goes to the blade
    [InlineData(false, 10, 30, 30, "smith")]         // building over farming on a tie
    [InlineData(false, 0, 0, 0, null)]
    public void The_role_follows_the_fallens_best_work(bool skeleton, float fight, float build, float farm, string? role) =>
        Assert.Equal(role, GraveRules.Role(skeleton, fight, build, farm));

    static string Content(string file)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "content", file))) return Path.Combine(d.FullName, "content", file);
        throw new FileNotFoundException(file);
    }

    [Fact]
    public void The_skeleton_limb_leans_far_enough_to_read_against_the_pillar()
    {
        using var layout = JsonDocument.Parse(File.ReadAllText(Content("_grave_layout.json")));
        var row = Assert.Single(layout.RootElement.GetProperty("skeleton").EnumerateArray());
        var local = GraveRules.Local(row.GetProperty("m").EnumerateArray().Select(n => n.GetSingle()).ToArray());
        var shin = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, local));
        var lean = new Vector2(shin.X, shin.Z).Length();
        Assert.InRange(lean, 0.35f, 0.65f);
    }

    [Fact]
    public void Every_piece_in_the_layout_has_a_display_record_and_twelve_numbers()
    {
        using var layout = JsonDocument.Parse(File.ReadAllText(Content("_grave_layout.json")));
        using var graves = JsonDocument.Parse(File.ReadAllText(Content("graves.json")));
        var made = graves.RootElement.GetProperty("clones").EnumerateArray()
            .Where(c => c.GetProperty("kind").GetString() == "building").Select(c => c.GetProperty("name").GetString()).ToHashSet();
        foreach (var key in new[] { "t1", "t2", "memorial" }.Concat(GraveRules.Roles))
        {
            Assert.True(layout.RootElement.TryGetProperty(key, out var rows), $"no layout for {key}");
            Assert.NotEqual(0, rows.GetArrayLength());
            foreach (var row in rows.EnumerateArray())
            {
                Assert.Contains($"TWR grave piece {row.GetProperty("mesh").GetString()}", made);
                Assert.Equal(12, row.GetProperty("m").GetArrayLength());
            }
        }
        Assert.Contains("Stone Grave", made);
        Assert.Contains("Cairn", made);
        Assert.Contains("Memorial", made);
    }
}
