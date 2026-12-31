using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>Roadmap 2.223: the rival who keeps count.</summary>
public sealed class TallyRulesTests
{
    static readonly Tally Six = new(3, 0, 1, 0, 6);

    [Fact]
    public void The_list_reads_like_a_list()
    {
        Assert.Equal("three beatings, an arm and six friends", TallyRules.Items(Six));
        Assert.Equal("two beatings", TallyRules.Items(new(2, 0, 0, 0, 0)));
        Assert.Equal("one beating, two arms, a leg and a friend", TallyRules.Items(new(1, 4, 2, 1, 1)));
        Assert.Equal("21 beatings", TallyRules.Items(new(21, 0, 0, 0, 0)));
    }

    [Theory]
    [InlineData(1, 1, 9, false)]     // beaten once: anybody
    [InlineData(2, 0, 1, false)]
    [InlineData(2, 1, 1, true)]
    [InlineData(4, 0, 0, true)]
    public void A_list_starts_only_with_enough_to_put_on_it(int lost, int arms, int friends, bool starts) =>
        Assert.Equal(starts, TallyRules.Starts(new(lost, 0, arms, 0, friends)));

    [Fact]
    public void Every_greeting_has_a_number_and_none_that_is_not_so()
    {
        for (ulong roll = 0; roll < 40; roll++)
        {
            Assert.Contains("ix ", TallyRules.Greeting(Six, roll));
            Assert.DoesNotContain("to me", TallyRules.Greeting(Six, roll));                                   // never won
            Assert.DoesNotContain("friend", TallyRules.Greeting(Six with { Friends = 0 }, roll));
            Assert.DoesNotContain("of mine", TallyRules.Greeting(Six with { Friends = 0 }, roll));
            Assert.DoesNotContain("bandages", TallyRules.Square(false, roll));
        }
        Assert.Contains(Enumerable.Range(0, 40), r => TallyRules.Greeting(Six with { Won = 1 }, (ulong)r) == "Three to you, one to me. I'm catching up.");
    }

    [Fact]
    public void Over_each_of_theirs_another_line()
    {
        var said = Enumerable.Range(0, TallyRules.FallenLines).Select(n => TallyRules.Fallen(Six, n)).ToList();
        Assert.Equal(TallyRules.FallenLines, said.Distinct().Count());
        Assert.All(said, l => Assert.Contains("ix", l));
        Assert.Equal("That's one! I'm counting!", TallyRules.Fallen(Six with { Friends = 1 }, 0));
    }
}
