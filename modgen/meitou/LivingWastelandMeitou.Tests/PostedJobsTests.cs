using LivingWasteland.MeitouMod;
using Xunit;

// Jobs other mods show in the Jobs tab (WastelandApi 11): what is taken, what isn't, and whose they are.
[Collection("posted jobs")]
public sealed class PostedJobsTests : IDisposable
{
    const string Bar = "threeleggedbonedog.mod";
    readonly object world = new();

    public PostedJobsTests() => PostedJobs.Open(world);
    public void Dispose() => PostedJobs.Close();

    static bool Post(string id, string title = "A parcel for the Grayflayers", string source = Bar, string objective = "Keep it hidden for two days.") =>
        PostedJobs.Post(id, title, "A Grayflayer", "The Drowned Rat, outside Rot", objective, "1,000 cats", source, out _, out _);

    [Fact]
    public void A_job_is_posted_updated_and_closed()
    {
        Assert.True(Post("rot.parcel"));
        Assert.Equal(new PostedJob(Bar, "rot.parcel", "A parcel for the Grayflayers", "A Grayflayer", "The Drowned Rat, outside Rot",
            "Keep it hidden for two days.", "1,000 cats"), Assert.Single(PostedJobs.All));
        Assert.True(Post("rot.parcel", objective: "Hand it over."));
        Assert.Equal("Hand it over.", Assert.Single(PostedJobs.All).Objective);
        Assert.True(PostedJobs.Remove("rot.parcel", Bar, out var said));
        Assert.Contains("closed", said);
        Assert.Empty(PostedJobs.All);
        Assert.False(PostedJobs.Remove("rot.parcel", Bar, out _));
    }

    [Fact]
    public void Another_mods_job_is_neither_closed_nor_changed()
    {
        Assert.True(Post("parcel"));
        Assert.False(PostedJobs.Remove("parcel", "other.mod", out _));
        Assert.True(Post("parcel", "Theirs", "other.mod"));
        Assert.Equal(["A parcel for the Grayflayers", "Theirs"], PostedJobs.All.Select(j => j.Title));
        Assert.True(PostedJobs.Remove("parcel", "other.mod", out _));
        Assert.Equal(Bar, Assert.Single(PostedJobs.All).Source);
    }

    [Fact]
    public void Each_mod_has_five_and_a_full_list_can_still_be_updated()
    {
        for (int i = 0; i < PostedJobs.PerSource; i++) Assert.True(Post($"job{i}"));
        Assert.False(PostedJobs.Post("one more", "Too many", "", "", "", "", Bar, out bool changed, out var said));
        Assert.False(changed);
        Assert.Contains("5 of its jobs", said);
        Assert.True(Post("job0", "Another title"));
        Assert.True(Post("one more", source: "other.mod"));
        Assert.True(PostedJobs.Remove("job1", Bar, out _));
        Assert.True(Post("one more"));
    }

    [Theory]
    [InlineData("", "Title", Bar)]
    [InlineData(" ", "Title", Bar)]
    [InlineData("id", "", Bar)]
    [InlineData("id", " \n ", Bar)]
    [InlineData("id", "Title", "")]
    [InlineData(null, null, null)]
    public void A_job_with_no_id_title_or_mod_is_refused_and_says_so_once(string? id, string? title, string? source)
    {
        Assert.False(PostedJobs.Post(id, title, null, null, null, null, source, out _, out var said));
        Assert.NotNull(said);
        Assert.False(PostedJobs.Post(id, title, null, null, null, null, source, out _, out said));
        Assert.Null(said);
        Assert.Empty(PostedJobs.All);
    }

    [Fact]
    public void Only_the_id_the_title_and_the_mod_are_needed_and_the_same_post_again_says_nothing()
    {
        Assert.True(PostedJobs.Post("id", "Title", null, null, null, null, Bar, out bool changed, out var said));
        Assert.True(changed);
        Assert.NotNull(said);
        Assert.True(PostedJobs.Post("id", "Title", null, null, null, null, Bar, out changed, out said));
        Assert.False(changed);
        Assert.Null(said);
    }

    [Fact]
    public void Long_text_is_shortened_and_kept_on_one_line()
    {
        Assert.True(PostedJobs.Post("id", new string('t', 500), "", "", "Two\r\nlines", new string('r', 98) + "😀😀", Bar, out _, out _));
        var job = Assert.Single(PostedJobs.All);
        Assert.Equal(PostedJobs.LongestTitle, job.Title.Length);
        Assert.EndsWith("...", job.Title);
        Assert.Equal("Two lines", job.Objective);
        Assert.False(job.Reward.Any(char.IsSurrogate) && !job.Reward.EnumerateRunes().Any(r => r.Value == 0x1F600));
    }

    [Fact]
    public void A_load_clears_the_list_and_nothing_is_taken_until_the_next_world_runs()
    {
        Assert.True(Post("id"));
        PostedJobs.Open(world);
        Assert.Single(PostedJobs.All);           // the same world: nothing to clear
        PostedJobs.Close();
        Assert.Empty(PostedJobs.All);
        Assert.False(Post("id"));
        PostedJobs.Open(new object());
        Assert.Empty(PostedJobs.All);
        Assert.True(Post("id"));
        PostedJobs.Open(new object());           // Meitou before 0.21 gives no sign of a load: the new world's first tick clears it
        Assert.Empty(PostedJobs.All);
    }

    [Theory]
    [InlineData("threeleggedbonedog.mod", "threeleggedbonedog")]
    [InlineData("The Three-Legged Bonedog", "The Three-Legged Bonedog")]
    [InlineData(".mod", ".mod")]
    public void The_tab_names_the_mod(string source, string shown) => Assert.Equal(shown, PostedJobs.Shown(source));
}
