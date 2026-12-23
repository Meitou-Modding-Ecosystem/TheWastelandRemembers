using LivingWasteland.MeitouMod;
using Xunit;

// Which parties are another mod's guests, by their tag (WastelandApi.HostGuests, version 9).
public sealed class GuestHostsTests : IDisposable
{
    public GuestHostsTests() => GuestHosts.Clear();
    public void Dispose() => GuestHosts.Clear();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("          ")]
    [InlineData("bar.")]
    [InlineData("a       b")]
    [InlineData("lw:courier:")]
    public void A_prefix_that_would_claim_too_much_is_refused(string? prefix) => Assert.NotNull(GuestHosts.Refusal(prefix));

    [Fact]
    public void Asking_again_changes_nothing_and_the_last_answer_on_bar_talk_counts()
    {
        Assert.Null(GuestHosts.Refusal("my.tavern."));
        Assert.False(GuestHosts.Hosted("my.tavern.4"));
        Assert.True(GuestHosts.Add("my.tavern.", true, "tavern"));
        Assert.False(GuestHosts.Add("my.tavern.", true, "tavern"));
        Assert.Single(GuestHosts.Asked);
        Assert.True(GuestHosts.Hosted("my.tavern.4") && GuestHosts.TalksInBars("my.tavern.4"));
        Assert.True(GuestHosts.Add("my.tavern.", false, "tavern"));
        Assert.Single(GuestHosts.Asked);
        Assert.True(GuestHosts.Hosted("my.tavern.4"));
        Assert.False(GuestHosts.TalksInBars("my.tavern.4"));
        foreach (string? other in new[] { null, "", "my.tavern", "My.Tavern.4", "x.my.tavern.4" })
            Assert.False(GuestHosts.Hosted(other) || GuestHosts.TalksInBars(other));
    }

    [Theory]
    [InlineData("bathhouse.customers.", "bathhouse.customers.17")]
    [InlineData("bathhouse", "bathhouse.customers.17")]
    [InlineData("house.of.pancakes.", "house.of.pancakes.guests.4")]
    public void Nobody_can_change_how_bathhouse_and_pancakes_guests_are_treated(string prefix, string tag)
    {
        Assert.True(GuestHosts.Hosted(tag));
        GuestHosts.Add(prefix, true, "someone");
        Assert.True(GuestHosts.Hosted(tag));
        Assert.False(GuestHosts.TalksInBars(tag) || GuestHosts.AskedFor(tag));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_longest_matching_prefix_decides(bool narrowFirst)
    {
        var both = new[] { ("my.tavern.", false), ("my.tavern.regulars.", true) };
        foreach (var (prefix, talks) in narrowFirst ? both.Reverse() : both) GuestHosts.Add(prefix, talks, "tavern");
        Assert.True(GuestHosts.TalksInBars("my.tavern.regulars.2"));
        Assert.False(GuestHosts.TalksInBars("my.tavern.2"));
    }
}
