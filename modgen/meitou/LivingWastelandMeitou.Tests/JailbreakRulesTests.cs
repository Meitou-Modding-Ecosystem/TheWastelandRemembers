using LivingWasteland.MeitouMod;
using Xunit;

public sealed class JailbreakRulesTests
{
    [Theory]
    [InlineData(null, "Squin", "Ruka broke out of the cells at Squin.")]
    [InlineData(null, null, "Ruka broke out of the cells.")]
    [InlineData("Leaf", "Squin", "Leaf broke Ruka out of the cells at Squin.")]
    [InlineData("Leaf", null, "Leaf broke Ruka out of the cells.")]
    public void The_history_says_who_opened_the_cage_and_where(string? by, string? place, string line) =>
        Assert.Equal(line, JailbreakRules.Line("Ruka", by, place));

    [Fact]
    public void Each_law_has_its_own_line_and_none_that_a_paid_bounty_would_make_untrue()
    {
        var said = new[] { "The Holy Nation", "United Cities", "Shek Kingdom", "Western Hive" }
            .ToDictionary(f => f, f => Enumerable.Range(0, 60).Select(r => JailbreakRules.Remark(f, (ulong)r)).ToHashSet());
        Assert.Equal([4, 4, 4, 3], said.Values.Select(l => l.Count));
        Assert.DoesNotContain(said.Values.SelectMany(l => l), l => l.Contains("wanted") || l.Contains("guards!"));
        Assert.Empty(Enumerable.Range(0, 9).Select(r => JailbreakRules.Clear(true, (ulong)r)).Intersect(Enumerable.Range(0, 9).Select(r => JailbreakRules.Clear(false, (ulong)r))));
    }
}
