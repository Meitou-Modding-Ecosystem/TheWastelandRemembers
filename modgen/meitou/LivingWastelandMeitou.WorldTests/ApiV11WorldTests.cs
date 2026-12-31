using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// WastelandApi version 11: other mods' jobs in the Jobs tab (The Three-Legged Bonedog's favors), called as the bar calls it, by reflection.
[Collection("settings")]
public sealed class ApiV11WorldTests : IDisposable
{
    const string Bar = "threeleggedbonedog.mod";
    static readonly Type Api = typeof(LwMod).Assembly.GetType("LivingWasteland.MeitouMod.WastelandApi")!;
    readonly List<string> lines = [];
    readonly Action<string> log = LwMod.Log;
    readonly JobRow[] rows = JobsPage.Rows;

    public ApiV11WorldTests() { LwMod.Log = lines.Add; PostedJobs.Close(); JobsPage.Rows = []; }
    public void Dispose() { LwMod.Log = log; PostedJobs.Close(); JobsPage.Rows = rows; }

    static bool Post(string id = "rot.parcel", string objective = "Keep it hidden for two days. Someone may come asking.") =>
        (bool)Api.GetMethod("PostJob", Enumerable.Repeat(typeof(string), 7).ToArray())!.Invoke(null,
            [id, "A parcel for the Grayflayers", "A Grayflayer", "The Drowned Rat, outside Rot", objective, "1,000 cats", Bar])!;

    static bool Close(string id = "rot.parcel", string source = Bar) => (bool)Api.GetMethod("CloseJob", [typeof(string), typeof(string)])!.Invoke(null, [id, source])!;

    static SimWorld Game(out LwSystem system)
    {
        system = new LwSystem(null, null, W.Data([]));
        return W.World(system, new LwDeedsSystem([], W.Data([])));
    }

    [Fact]
    public void The_bars_favor_shows_in_the_tab_and_leaves_our_own_jobs_alone()
    {
        Assert.True(WastelandApi.Version >= 11);
        Assert.False(Post());                                    // no world yet
        Assert.False(Close());
        using var world = Game(out _);
        world.RunTicks(2);
        var state = LwState.For(world);
        state.Core.Set("Quest ours", 1);
        state.PublishSummary(world);
        var ours = Assert.Single(JobsPage.Rows);
        int limit = state.Get(LwMod.JobVariable);
        string revision = $"{state.Core.JobRevision("Quest ours")}";

        for (int i = 0; i < 5; i++) Assert.True(Post($"job{i}"));
        Assert.False(Post("job5"));
        Assert.Equal(6, JobsPage.Rows.Length);
        Assert.Equal(ours, JobsPage.Rows[0]);
        var row = JobsPage.Rows[1];
        Assert.Equal(("job0", "A parcel for the Grayflayers", "A Grayflayer", "The Drowned Rat, outside Rot", "Keep it hidden for two days. Someone may come asking.",
            "1,000 cats", "threeleggedbonedog"), (row.Id, row.Title, row.Giver, row.Destination, row.Objective, row.Pay, row.From));
        Assert.Equal((limit, revision), (state.Get(LwMod.JobVariable), $"{state.Core.JobRevision("Quest ours")}"));
        Assert.Equal("Quest ours", Assert.Single(state.Core.OpenJobs()).Name);
        Assert.Equal(ours, Assert.Single(state.JobRows));

        Assert.True(Post("job0", "Hand it over."));
        Assert.Equal("Hand it over.", JobsPage.Rows[1].Objective);
        Assert.False(Close("job0", "other.mod"));
        Assert.Equal(6, JobsPage.Rows.Length);
        Assert.False(JobsPage.Dismiss(world, state, new DismissJob(state, "job0", 0, 0) { Tick = world.Tick }));     // no way to give it up here
        for (int i = 0; i < 5; i++) Assert.True(Close($"job{i}"));
        Assert.Equal(ours, Assert.Single(JobsPage.Rows));
        Assert.Contains(lines, l => l.Contains("posted the job job0"));
        Assert.Contains(lines, l => l.Contains("updated the job job0"));
        Assert.Contains(lines, l => l.Contains("closed the job job0"));
        Assert.Contains(lines, l => l.Contains("not taken") && l.Contains("job5"));
    }

    [Fact]
    public void A_posted_job_outlasts_the_tabs_refresh_and_goes_with_the_next_game()
    {
        using (var world = Game(out _))
        {
            world.RunTicks(2);
            Assert.True(Post());
            world.RunTicks(60);
            Assert.Single(JobsPage.Rows);
        }
        WorldReady.Ready(W.World(), true);                         // the engine's signal once a save has loaded
        Assert.False(Post());
        using var next = Game(out _);
        next.RunTicks(20);
        Assert.Empty(JobsPage.Rows);
        Assert.True(Post());
        Assert.Single(JobsPage.Rows);
    }

    [Fact]
    public void A_finished_favor_sent_through_Note_is_in_History()
    {
        using var world = Game(out _);
        world.RunTicks(61);
        const string text = "The squad kept a parcel hidden for the Grayflayers, and nobody found it.";
        Assert.True((bool)Api.GetMethod("Note", [typeof(string)])!.Invoke(null, [text])!);
        Assert.Contains(LwDeeds.For(world)!.Record.History, h => h.Text == text);
        world.RunTicks(120);
        Assert.Contains("kept a parcel hidden for the Grayflayers", RecordHost.HistoryText);
    }
}
