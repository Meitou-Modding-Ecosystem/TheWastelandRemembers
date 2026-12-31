using LivingWasteland.MeitouMod;
using Xunit;

[Collection("settings")]
public sealed class StatusLogWorldTests
{
    [Fact]
    public void Checking_unchanged_feature_statuses_does_not_build_a_fresh_panel()
    {
        using var world = W.World();
        try
        {
            ActiveFeatures.Publish(world);
            ActiveFeatures.LogChanges();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 16; i++) ActiveFeatures.LogChanges();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.InRange(allocated, 0, 512);
        }
        finally { ActiveFeatures.Clear(); }
    }

    [Fact]
    public void After_a_load_the_feature_list_is_one_line()
    {
        // #2957 (a player's log): Meitou loads the mod afresh with each save; the whole list was logged again at each load, 715 lines
        var previous = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            using var world = W.World();
            ActiveFeatures.Forget();
            ActiveFeatures.Publish(world);
            Assert.Single(lines, line => line.StartsWith("feature status: ", StringComparison.Ordinal));
            Assert.Contains("Town criers · ", lines[0]);
            lines.Clear();
            ActiveFeatures.Publish(world);
            Assert.Empty(lines);
        }
        finally
        {
            LwMod.Log = previous;
            ActiveFeatures.Clear();
        }
    }

    [Fact]
    public void Feature_statuses_repeat_only_after_a_setting_changes()
    {
        var previous = LwMod.Log;
        bool criers = LwMod.Settings.TownCriers;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            using var first = W.World();
            // Other world tests can publish a status before this one in the same client session.
            LwMod.Settings.TownCriers = false;
            ActiveFeatures.Publish(first);
            lines.Clear();
            LwMod.Settings.TownCriers = true;
            ActiveFeatures.Publish(first);
            Assert.Single(lines, line => line.StartsWith("feature status: Town criers · ", StringComparison.Ordinal));
            lines.Clear();

            ActiveFeatures.Clear();
            using var second = W.World();
            ActiveFeatures.Publish(second);
            Assert.Empty(lines);
            LwMod.Settings.TownCriers = false;
            new LwSystem(null, null, null).SlowWorld(second);
            Assert.Single(lines, line => line == "feature status: Town criers · Off in Settings");
        }
        finally
        {
            LwMod.Settings.TownCriers = criers;
            LwMod.Log = previous;
            ActiveFeatures.Clear();
        }
    }

    [Fact]
    public void Outlaw_status_is_not_repeated_when_the_same_save_loads_again()
    {
        var previous = LwMod.Log;
        var outlaws = LwMod.Outlaws;
        bool changes = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            LwMod.Outlaws = [(31, "Fixture outlaw for status checks")];
            LwMod.Settings.LogChanges = true;
            using var first = W.World();
            using var second = W.World();
            new LwSystem(null, null, null).SlowWorld(first);
            Assert.Single(lines, line => line.StartsWith("outlaw news:", StringComparison.Ordinal));
            var reloaded = new LwSystem(null, null, null);
            reloaded.SlowWorld(second);
            Assert.Single(lines, line => line.StartsWith("outlaw news:", StringComparison.Ordinal));

            int doing = OutlawNews.Doing(second.Seed, 31, second.GameHours);
            int day = Enumerable.Range(1, 30).First(d => OutlawNews.Doing(second.Seed, 31, second.GameHours + d * 24) != doing);
            second.GameHours += day * 24;
            reloaded.SlowWorld(second);
            reloaded.SlowWorld(second);
            Assert.Equal(2, lines.Count(line => line.StartsWith("outlaw news:", StringComparison.Ordinal)));
        }
        finally
        {
            LwMod.Log = previous;
            LwMod.Outlaws = outlaws;
            LwMod.Settings.LogChanges = changes;
        }
    }
}
