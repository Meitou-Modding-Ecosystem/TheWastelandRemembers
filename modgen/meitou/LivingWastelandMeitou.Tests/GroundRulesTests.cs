using LivingWasteland.MeitouMod;
using Xunit;

public sealed class GroundRulesTests
{
    static int Grass(uint pixel) => (int)(pixel & 0xFF) + (int)(pixel >> 8 & 0xFF);

    [Fact]
    public void Paint_never_changes_a_road_or_which_side_of_the_grass_line_a_pixel_is_on()
    {
        for (uint r = 0; r < 256; r += 5)
            for (uint g = 0; g < 256; g += 5)
                foreach (float trodden in new[] { 0.05f, 0.4f, 0.8f, 1f })
                {
                    uint under = r | g << 8 | 40u << 16 | 77u << 24, after = GroundRules.Paint(under, trodden);
                    Assert.Equal(77u, after >> 24);
                    Assert.Equal(Grass(under) > GroundRules.GrassLine, Grass(after) > GroundRules.GrassLine);
                    Assert.True(Grass(after) <= Grass(under), $"{r} {g} {trodden}: {Grass(after)}");
                    Assert.True((after >> 16 & 0xFF) >= 40);
                }
        Assert.Equal(235u, GroundRules.Paint(0x00000050, 1) >> 16);
        Assert.Equal(0, Grass(GroundRules.Paint(0x00000050, 1)));
        Assert.Equal(250u, GroundRules.Paint(250u << 16, 1) >> 16);
    }

    [Fact]
    public void A_patch_is_bare_in_the_middle_ragged_at_the_edge_and_leaves_roads_out()
    {
        int spot = GroundRules.Pack(1000, -2000);
        var (column, row) = GroundRules.Unpack(spot);
        var patch = GroundRules.Patch(spot, (c, r) => c == column + 1 ? 0x10000000u : 0x00000060u)!.Value;
        bool At(int dx, int dz) => patch.Applies[(dz + GroundRules.Reach) * GroundRules.Side + dx + GroundRules.Reach];
        Assert.True(At(0, 0));
        Assert.True(At(0, 3));
        Assert.False(At(1, 0));                                          // the road
        Assert.False(At(-GroundRules.Reach, -GroundRules.Reach));        // the corner
        Assert.Null(GroundRules.Patch(spot, (_, _) => null));
        var middle = GroundRules.Middle(spot);
        Assert.InRange(middle.X - 1000, -36, 36);
        Assert.InRange(middle.Z + 2000, -36, 36);
        Assert.Equal(spot, GroundRules.Pack(middle.X, middle.Z));
    }

    [Fact]
    public void A_camp_on_the_edge_of_the_map_keeps_its_patch_on_it()
    {
        foreach (float v in new[] { -200000f, -147456f, 147456f, 200000f })
        {
            var patch = GroundRules.Patch(GroundRules.Pack(v, v), (_, _) => 0u)!.Value;
            Assert.InRange(patch.Column, 0, GroundRules.Grid - GroundRules.Side);
            Assert.InRange(patch.Row, 0, GroundRules.Grid - GroundRules.Side);
        }
    }

    [Fact]
    public void An_old_camps_ground_stays_bare_for_three_days()
    {
        var ground = default(GroundRules.Ground).At(5, 100);
        Assert.False(ground.StillBare(100));
        ground = ground.At(9, 200);
        Assert.Equal(new(9, 5, 201), ground);
        Assert.Equal(ground, ground.At(9, 230));
        Assert.True(ground.StillBare(200));
        Assert.True(ground.StillBare(271));
        Assert.False(ground.StillBare(272));
        Assert.False(ground.StillBare(150));                             // an earlier save
        Assert.Equal(new(0, 9, 251), ground.At(0, 250));                 // wiped out: the ground stays bare as well
        Assert.Equal(new(9, 0, 251), ground.At(0, 250).At(9, 260));      // and back on the same spot
    }
}
