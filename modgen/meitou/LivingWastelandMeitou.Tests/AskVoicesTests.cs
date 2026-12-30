using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>Ask for news, how people talk (roadmap 2.209).</summary>
public sealed class AskVoicesTests
{
    static readonly AskVoice[] Everyone = [.. from people in Enum.GetValues<AskPeople>() from job in Enum.GetValues<AskJob>() select new AskVoice(people, job)];

    [Theory]
    [InlineData("The Holy Nation", "Greenlander", "Holy Barman", AskPeople.Holy, AskJob.Bar)]
    [InlineData("United Cities", "Scorchlander", "Samurai Gate Guard", AskPeople.Empire, AskJob.Guard)]
    [InlineData("Western Hive", "Hive Worker Drone", "Worker Drone", AskPeople.Hive, AskJob.Any)]
    [InlineData("Traders Guild", "Greenlander", "Caravan guard", AskPeople.None, AskJob.Road)]
    [InlineData("Drifters", "Skeleton", "Skeleton Drifter", AskPeople.Skeleton, AskJob.Road)]
    [InlineData("Drifters", "Hive Worker Drone", "Drifter", AskPeople.None, AskJob.Road)]         // hiveless: no "we"
    [InlineData(null, null, null, AskPeople.None, AskJob.Any)]
    public void People_are_known_by_their_faction_race_and_work(string? faction, string? race, string? record, AskPeople people, AskJob job) =>
        Assert.Equal(new AskVoice(people, job), AskVoice.Of(faction, race, record, enslaved: false) with { Collects = false });

    [Fact]
    public void Somebody_enslaved_whispers_whoever_owns_them()
    {
        var voice = AskVoice.Of("The Holy Nation", "Shek", "Rebirth Slave", enslaved: true);
        Assert.Equal(AskJob.Slave, voice.Job);
        Assert.DoesNotContain(AskLines.Openings(voice), line => line.Contains("Okran", StringComparison.Ordinal));
    }

    // the owner's log: every answer opened with "Word is,"
    [Fact]
    public void Nobody_opens_like_the_last_few_people_asked()
    {
        foreach (var voice in Everyone)
        {
            var pool = AskLines.Openings(voice);
            Assert.True(pool.Distinct().Count() == pool.Count && pool.Count >= 4, $"{voice}: {pool.Count}");
            var memory = new AskMemory();
            var said = new List<string>();
            for (ulong ask = 0; ask < 60; ask++) said.Add(memory.Pick(pool, ask * 7919 % 13));
            for (int i = 1; i < said.Count; i++)
                Assert.DoesNotContain(said[i], said.Skip(Math.Max(0, i - (pool.Count - 1))).Take(Math.Min(i, pool.Count - 1)).TakeLast(AskMemory.Keep));
        }
    }

    [Fact]
    public void Every_line_can_be_said_whole()
    {
        foreach (var voice in Everyone)
        {
            foreach (string line in AskLines.Openings(voice).Concat(AskLines.OpeningsAboutYou(voice)).Concat(AskLines.OpeningsAgain(voice, 1)).Concat(AskLines.OpeningsAgain(voice, 2)))
                Assert.Equal(1, line.Split("{0}").Length - 1);
            foreach (string line in Enumerable.Range(0, 4).SelectMany(n => AskLines.NothingLeft(voice, n, n % 2 == 0)))
                Assert.True(line.Length > 0 && !line.Contains('{'), line);
        }
    }

    [Theory]
    [InlineData("Word is, {0}", "A caravan went missing.", "a caravan went missing.")]
    [InlineData("News? Not much. Though... {0}", "A caravan went missing.", "a caravan went missing.")]
    [InlineData("This one's free. {0}", "A caravan went missing.", "A caravan went missing.")]
    [InlineData("I heard {0}", "The Hub has fallen.", "The Hub has fallen.")]
    [InlineData("I heard {0}", "The siege of Stack is broken.", "the siege of Stack is broken.")]
    public void News_runs_on_only_where_the_opening_does(string opening, string news, string said) => Assert.Equal(said, AskLines.After(opening, news));

    [Fact]
    public void Asked_again_they_say_that_is_all_and_then_lose_patience()
    {
        var barman = new AskVoice(AskPeople.None, AskJob.Bar);
        Assert.Contains("That's all I know.", AskLines.NothingLeft(barman, 1, true));
        Assert.Contains("Do I look like a town crier?", AskLines.NothingLeft(barman, 2, true));
        Assert.Contains("Nothing you haven't heard.", AskLines.NothingLeft(barman, 0, true));
        Assert.Contains("Quiet, lately. Quiet's bad for trade.", AskLines.NothingLeft(barman, 0, false));
    }

    [Fact]
    public void The_question_fits_who_asks_and_how_lately()
    {
        Assert.Contains("What news?", Enumerable.Range(0, 2).SelectMany(n => AskLines.Questions("Shek", null, (ulong)n << 7)));
        Assert.Contains("Heard anything lately?", AskLines.Questions("Greenlander", null, 1 << 7));
        Assert.Contains("Anything else?", AskLines.Questions("Shek", .5, 0));
        Assert.Contains("Anything new since?", AskLines.Questions("Skeleton", 5, 0));
        Assert.Contains("Heard anything lately?", AskLines.Questions("Greenlander", 30, 0));
    }

    [Theory]
    [InlineData("The Holy Nation", "High Inquisitor Seta", true)]
    [InlineData("United Cities", "Empire Bounty Hunter", true)]
    [InlineData("United Cities", "Noble Captain", true)]
    [InlineData("Shek Kingdom", "Shek Warrior", true)]
    [InlineData("United Cities", "Samurai", true)]
    [InlineData("Shek Kingdom", "Barman", false)]
    [InlineData("United Cities", "Empire Peasant", false)]
    public void Whoever_would_collect_a_price_is_known_and_no_soldier_queues_to_pay_tax(string faction, string record, bool collects)
    {
        var voice = AskVoice.Of(faction, "Greenlander", record, enslaved: false);
        Assert.Equal(collects, voice.Collects);
        if (collects) Assert.DoesNotContain(AskLines.Openings(voice), o => o.Contains("my tax", StringComparison.Ordinal) || o.StartsWith("The Paladins", StringComparison.Ordinal));
    }
}
