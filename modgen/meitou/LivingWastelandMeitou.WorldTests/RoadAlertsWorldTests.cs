using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Xunit;

// Strawma's setting (public #74 and #75): "Word on the road alerts" off keeps the screen quiet and everything else as it was.
[Collection("settings")]
public sealed class RoadAlertsWorldTests
{
    static void With(bool on, Action act)
    {
        bool before = LwMod.Settings.RoadAlerts;
        LwMod.Settings.RoadAlerts = on;
        try { act(); }
        finally { LwMod.Settings.RoadAlerts = before; }
    }

    [Fact]
    public void They_are_on_unless_turned_off() => Assert.True(new LwSettings().RoadAlerts);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void News_is_heard_either_way_and_shown_only_when_on(bool on) => With(on, () =>
    {
        var stack = new Vector3(10000, 150, 10000);
        var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", stack, null)]);
        var news = new NewsSystem(data);
        using var world = W.World(news);
        W.Spawn(world, "Ruka", W.Player, stack + new Vector3(500, 0, 0));
        W.Spawn(world, "Stack local", W.Bandits, stack + new Vector3(2000, 0, 0));
        world.RunTicks(2);
        Assert.True(news.Report("siege-began", "Stack", "Shek Kingdom", "", 70, "test"));
        world.TakeMessages();
        world.RunTicks(61);
        Assert.Equal(on, world.TakeMessages().Any(m => m.StartsWith("Word on the road", StringComparison.Ordinal)));
        Assert.Single(news.AtlasRows());
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_rival_who_lost_the_trail_is_shown_only_when_on(bool on) => With(on, () =>
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        W.Spawn(world, "Trail rival", W.Bandits, new Vector3(500, 150, 0));
        rivals.Read(W.SavedRival("Trail rival", "lost an arm", 1, 500, 0, next: 0));
        var log = new List<string>();
        var previous = LwMod.Log;
        try { LwMod.Log = log.Add; world.RunTicks(421); }
        finally { LwMod.Log = previous; }
        Assert.Contains(log, e => e.Contains("lost your trail"));                  // it happened, and the log has it
        Assert.Equal(on, world.TakeMessages().Any(m => m.Contains("lost your trail")));
    });

    // from the review before dm: men on their way to the squad left no trace at all with the alerts off
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_nothing_else_tells_goes_into_History_when_off(bool on) => With(on, () =>
    {
        var deeds = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(deeds);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        world.RunTicks(2);
        world.PostRoadAlert("Word on the road: people are coming.", keep: true);
        world.PostRoadAlert("Word on the road: told elsewhere.");
        var history = string.Join("\n", deeds.Deeds.Record.History.Select(h => h.Text));
        Assert.Equal(!on, history.Contains("People are coming."));
        Assert.DoesNotContain("old elsewhere", history);
        Assert.Equal(on ? 2 : 0, world.TakeMessages().Count(m => m.StartsWith("Word on the road", StringComparison.Ordinal)));
    });
}
