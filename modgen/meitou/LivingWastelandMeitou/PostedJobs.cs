// Jobs other mods show in the Jobs tab (WastelandApi.PostJob, version 11; asked by The Three-Legged Bonedog, whose gangs ask favors).
// Display only: nothing here pays, times, saves, or counts toward the job limit. No engine types: unit tested.
namespace LivingWasteland.MeitouMod;

internal sealed record PostedJob(string Source, string Id, string Title, string Giver, string Place, string Objective, string Reward);

/// <summary>
/// The posted jobs of the running game. Open from a world's first tick until the next one is ready: a post before that is refused, so a mod
/// posts again after every load and nothing of a removed mod stays behind.
/// </summary>
internal static class PostedJobs
{
    internal const int PerSource = 5, LongestId = 100, LongestSource = 60, LongestTitle = 80, LongestDetail = 100, LongestObjective = 240;

    static readonly object gate = new();
    static readonly HashSet<string> refusals = new(StringComparer.Ordinal);
    static object? world;
    static volatile PostedJob[] jobs = [];

    internal static IReadOnlyList<PostedJob> All => jobs;

    /// <summary>A world has started ticking (<paramref name="state"/>: its LwState). Another world's jobs go.</summary>
    internal static void Open(object state)
    {
        lock (gate)
        {
            if (ReferenceEquals(world, state)) return;
            world = state;
            jobs = [];
            refusals.Clear();
            updated.Clear();
        }
    }

    /// <summary>A game is loading or a new one starts: everything goes, and nothing is taken until <see cref="Open"/>.</summary>
    internal static void Close()
    {
        lock (gate) { world = null; jobs = []; }
    }

    static readonly HashSet<string> updated = [];                          // whose first change is in the log: a countdown posted each tick would fill it

    /// <summary>Adds a job, or updates the one this source posted under the same id. <paramref name="changed"/>: the list is another one now;
    /// <paramref name="said"/>: a line for the log, null when there is nothing new to say (the same post or refusal again).</summary>
    internal static bool Post(string? id, string? title, string? giver, string? place, string? objective, string? reward, string? source,
        out bool changed, out string? said)
    {
        (changed, said) = (false, null);
        string from = (source ?? "").Trim(), key = (id ?? "").Trim();
        var job = new PostedJob(from, key, Short(title, LongestTitle), Short(giver, LongestDetail), Short(place, LongestDetail),
            Short(objective, LongestObjective), Short(reward, LongestDetail));
        lock (gate)
        {
            if (world is null) return false;
            int at = Find(key, from);
            string? refused = from.Length == 0 ? "no source" : from.Length > LongestSource ? $"the source is longer than {LongestSource} letters"
                : key.Length == 0 ? "no id" : key.Length > LongestId ? $"the id is longer than {LongestId} letters"
                : job.Title.Length == 0 ? "no title"
                : at < 0 && jobs.Count(j => Same(j.Source, from)) >= PerSource ? $"{PerSource} of its jobs are listed already" : null;
            if (refused is not null)
            {
                if (refusals.Count < 200 && refusals.Add($"{from}|{key}|{refused}"))
                    said = $"api: job not taken from {(from.Length == 0 ? "another mod" : Short(from, LongestSource))}: {refused} ({Short(key, LongestId)})";
                return false;
            }
            if (at >= 0 && jobs[at] == job) return true;
            var next = at >= 0 ? [.. jobs] : new PostedJob[jobs.Length + 1];
            jobs.CopyTo(next, 0);
            next[at >= 0 ? at : jobs.Length] = job;
            jobs = next;
            changed = true;
            if (at < 0 || updated.Add($"{from}|{key}")) said = $"api: {from} {(at >= 0 ? "updated" : "posted")} the job {key}: \"{job.Title}\"";
            return true;
        }
    }

    /// <summary>Takes a source's own job off the list. False when it has none of that id.</summary>
    internal static bool Remove(string? id, string? source, out string? said)
    {
        said = null;
        string from = (source ?? "").Trim(), key = (id ?? "").Trim();
        lock (gate)
        {
            int at = Find(key, from);
            if (at < 0) return false;
            said = $"api: {from} closed the job {key}: \"{jobs[at].Title}\"";
            jobs = [.. jobs.Where((_, i) => i != at)];
            return true;
        }
    }

    /// <summary>The source as the tab shows it: a mod's file name without its ending.</summary>
    internal static string Shown(string source) =>
        source.Length > 4 && source.EndsWith(".mod", StringComparison.OrdinalIgnoreCase) ? source[..^4] : source;

    static int Find(string id, string source) => Array.FindIndex(jobs, j => j.Id == id && Same(j.Source, source));

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);     // file names

    /// <summary>One line of at most <paramref name="longest"/> letters.</summary>
    static string Short(string? text, int longest)
    {
        string line = string.Join(' ', new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= longest) return line;
        int end = longest - 3;
        if (char.IsHighSurrogate(line[end - 1])) end--;
        return line[..end].TrimEnd() + "...";
    }
}
