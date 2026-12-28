using LivingWasteland.MeitouMod;
using Xunit;

public class TroubleTests
{
    static Exception Thrown()
    {
        try { throw new InvalidOperationException("outer", new KeyNotFoundException("no such\ntown")); }
        catch (Exception e) { return e; }
    }

    [Fact]
    public void Names_the_kind_of_the_root_error_on_one_line()
    {
        Assert.Equal("KeyNotFoundException: no such town", Trouble.Of(Thrown(), stack: false));
    }

    [Fact]
    public void Where_it_happened_goes_on_the_lines_below()
    {
        Exception caught;
        try { throw new InvalidOperationException("bad"); } catch (Exception e) { caught = e; }
        string text = Trouble.Of(caught);
        Assert.StartsWith("InvalidOperationException: bad" + Environment.NewLine, text);
        Assert.Contains(nameof(Where_it_happened_goes_on_the_lines_below), text);
    }
}
