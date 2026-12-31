// Apprenticeship's masters in TWR's talk (Meitou-Modding-Ecosystem/Apprenticeship, its MastersApi version 1, read by reflection: TWR needs
// no Apprenticeship and Apprenticeship needs no TWR). Each living master who is in the game is talked about in the towns around where they
// are: a rumour on the news board every few days (bar talk, asking for news, the Atlas's News list), and a page of their own in the Atlas
// (filled in by what the squad hears). Nothing is said about a master the game hasn't placed yet, or one who has died (Apprenticeship
// reports the death itself).
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class MastersLink
{
    /// <summary>A master as MastersApi.Rows() gives them.</summary>
    internal sealed record Master(string Id, string Name, IReadOnlyList<string> Skills, string Region, string Place, bool InGame, bool Alive,
        bool Settled);

    internal const string Kind = "master-rumour", Source = "twr.masters";
    const int EveryDays = 5;

    /// <summary>Where the rows come from: Apprenticeship's API, found on first use; tests put their own here.</summary>
    internal static Func<IEnumerable<IReadOnlyDictionary<string, object>>?> Rows = Live;

    static MethodInfo? rows;
    static int assembliesSeen = -1;
    static readonly HashSet<(string Id, int Day)> told = [];
    static World? seen;

    static IEnumerable<IReadOnlyDictionary<string, object>>? Live()
    {
        if (rows is null)
        {
            var all = AppDomain.CurrentDomain.GetAssemblies();
            if (all.Length == assembliesSeen) return null;      // mods load in any order: look again only when another has loaded
            assembliesSeen = all.Length;
            var api = all.FirstOrDefault(a => a.GetName().Name == "Apprenticeship")?.GetType("Apprenticeship.MastersApi");
            rows = api?.GetMethod("Rows", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            if (rows is null) return null;
            LwMod.Log("masters: Apprenticeship's masters API found; TWR's towns will talk about its masters once they are in the game");
        }
        return rows.Invoke(null, null) as IEnumerable<IReadOnlyDictionary<string, object>>;
    }

    /// <summary>The masters, read safely: a row missing a field, or an API that throws, gives none.</summary>
    internal static List<Master> Read()
    {
        try
        {
            if (Rows() is not { } all) return [];
            var list = new List<Master>();
            foreach (var r in all)
            {
                if (Text(r, "Id") is not { Length: > 0 } id || Text(r, "Name") is not { Length: > 0 } name) continue;
                var skills = (Text(r, "Skills") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                list.Add(new(id, name, skills, Text(r, "Region") ?? "", Text(r, "Place") ?? "", Flag(r, "InGame"), Flag(r, "Alive"), Flag(r, "Settled")));
            }
            return list;
        }
        catch (Exception e)
        {
            Rows = () => null;
            LwMod.Log($"masters: stopped reading Apprenticeship's masters ({e.GetBaseException().Message})");
            return [];
        }
    }

    static string? Text(IReadOnlyDictionary<string, object> r, string key) => r.TryGetValue(key, out var v) ? v as string : null;
    static bool Flag(IReadOnlyDictionary<string, object> r, string key) => r.TryGetValue(key, out var v) && v is true;

    /// <summary>Once a news pass: each master who is in the game and alive gets a rumour where they are every few game days (staggered,
    /// so they don't all come at once), and a page in the Atlas.</summary>
    internal static void Gossip(World world, NewsSystem news)
    {
        if (!ReferenceEquals(seen, world)) { seen = world; told.Clear(); }
        var masters = Read();
        if (masters.Count == 0) return;
        int day = (int)(world.GameHours / 24);
        var atlas = AtlasSystem.For(world);
        for (int i = 0; i < masters.Count; i++)
        {
            var m = masters[i];
            if (!m.InGame || !m.Alive || m.Place.Length == 0 || m.Skills.Count == 0) continue;
            atlas?.AddPerson(m.Name, Person(m));
            if ((day + i * 2) % EveryDays != 0 || !told.Add((m.Id, day))) continue;
            if (news.Report(Kind, m.Place, "", Rumour(m, day), 30, Source) && LwMod.Settings.LogChanges)
                LwMod.Log($"masters: a rumour of {m.Name} at {m.Place}");
        }
    }

    /// <summary>The master's Atlas entry: what they teach and where.</summary>
    internal static AtlasPerson Person(Master m) => new(
        Epithet: "master of " + Subjects(m.Skills, "and"), Place: m.Place, Region: m.Region,
        About: m.Settled
            ? $"Said to be the best there is at {Subjects(m.Skills, "and")}. Left {Lower(m.Region)} and settled at {m.Place}. Takes students, for a price."
            : $"Said to be the best there is at {Subjects(m.Skills, "and")}. Lives at {m.Place}, {Lower(m.Region)}, a hard road from anywhere. Takes students, for a price.");

    /// <summary>What the towns say of a master; the wording turns over with the day.</summary>
    internal static string Rumour(Master m, int day)
    {
        string what = Subjects(m.Skills, "or");
        if (m.Settled)
            return (day / EveryDays % 2) == 0
                ? $"{m.Name} teaches {what} at {m.Place} these days. Came in from {Lower(m.Region)} and stayed."
                : $"If you want to learn {what}, {m.Name}'s at {m.Place} now. Doesn't come cheap.";
        return (day / EveryDays % 3) switch
        {
            0 => $"They say {m.Name} out at {m.Place} can teach {what} better than anyone living. Costs a fortune, mind.",
            1 => $"If it's {Subject(m.Skills[0])} you're after, there's {m.Name} at {m.Place}. Long way to go for a lesson.",
            _ => $"{m.Name}'s the best at {what} there is, so I'm told. Lives at {m.Place}, in {Lower(m.Region)}. Mad to go looking.",
        };
    }

    internal static string Subjects(IReadOnlyList<string> skills, string join) => skills.Count switch
    {
        0 => "",
        1 => Subject(skills[0]),
        _ => string.Join(", ", skills.Take(skills.Count - 1).Select(Subject)) + $" {join} " + Subject(skills[^1]),
    };

    static string Subject(string skill) => skill == "Melee Defence" ? "melee defence" : TeachingFeed.Subject(skill);

    static string Lower(string region) => region.StartsWith("The ", StringComparison.Ordinal) ? "the " + region[4..] : region;
}
