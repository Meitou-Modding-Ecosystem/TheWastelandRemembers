using LivingWasteland.MeitouMod;
using Xunit;

// Roadmap 2.135 item 3: a named outlaw is blamed for a Supply Lines caravan raided on their ground.
public class CaravanRaidRulesTests
{
    [Fact]
    public void A_road_covers_every_map_cell_it_runs_through_once()
    {
        float c = CampRules.CellSize;
        var cells = CaravanRaidRules.Cells((c * .5f, c * .5f), (c * 3.5f, c * .5f));
        Assert.Equal([(32, 32), (33, 32), (34, 32), (35, 32)], cells.OrderBy(x => x.X));
        Assert.Equal([(32, 32)], CaravanRaidRules.Cells((c * .5f, c * .5f), (c * .5f, c * .5f)));
    }

    [Theory]
    [InlineData(50, 30, 30)]
    [InlineData(-30, 40, 50)]
    [InlineData(130, 40, 50)]
    public void How_far_someone_is_from_the_road(float x, float z, float expected) =>
        Assert.Equal(expected, CaravanRaidRules.Distance((x, z), (0, 0), (100, 0)), 3);

    [Theory]
    [InlineData("A caravan near Heft was raided (12 lost)", "Rennik", "A caravan near Heft was raided (12 lost). Word is Rennik was behind it.")]
    [InlineData("A caravan was raided.", "Tchik of Seven Voices", "A caravan was raided. Word is Tchik of Seven Voices was behind it.")]
    public void The_news_says_whose_lot_it_was(string text, string name, string expected) =>
        Assert.Equal(expected, CaravanRaidRules.Blame(text, name));
}
