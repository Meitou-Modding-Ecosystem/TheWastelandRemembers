using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace LivingWasteland.MeitouMod;

/// <summary>What a place's page still says once its ruler is dead or in chains (SWEEP.md F42). No engine types: unit tested.</summary>
public static partial class AtlasText
{
    [GeneratedRegex(@"^(Holy Lord|Emperor|Boss|Lord|Lady|High Inquisitor|Slave Master|Slave Mistress|The|Mad|Big) | the .+$")]
    private static partial Regex Titles();

    [GeneratedRegex(@"(?<=[.!?]) +")]
    private static partial Regex SentenceEnd();

    /// <summary>The name people use: "Phoenix" for Holy Lord Phoenix, "Esata" for Esata the Stone Golem. Big Grim and Dust King stay whole
    /// where the rest alone could mean something else.</summary>
    internal static string Short(string name) =>
        name.StartsWith("Big ", StringComparison.Ordinal) || name is "Elder" ? name : Titles().Replace(name, "");

    /// <summary>The line without the sentences that name someone in <paramref name="gone"/>, nor a "He ..." or "She ..." right after one.
    /// A place called after them ("Tengu's Vault") isn't them.</summary>
    public static string WithoutTheGone(string line, IReadOnlyCollection<string> gone)
    {
        if (gone.Count == 0) return line;
        var kept = new List<string>();
        bool dropped = false;
        foreach (string s in SentenceEnd().Split(line))
        {
            dropped = gone.Any(n => Names(s, n)) || dropped && Regex.IsMatch(s, @"^(He|She|His|Her)\b") || s.Contains(" her head", StringComparison.Ordinal) && dropped;
            if (!dropped) kept.Add(s);
        }
        return string.Join(" ", kept);
    }

    /// <summary>Each person's short name and its pattern, made once: the Atlas asks for every sentence of every page, over and over.</summary>
    static readonly ConcurrentDictionary<string, (string Short, Regex Whole)> patterns = new(StringComparer.Ordinal);

    static bool Names(string sentence, string name)
    {
        var (called, whole) = patterns.GetOrAdd(name, static n => (Short(n), new Regex($@"\b{Regex.Escape(Short(n))}\b(?!'s Vault)")));
        return sentence.Contains(called, StringComparison.Ordinal) && whole.IsMatch(sentence) ||
            name == "Emperor Tengu" && Regex.IsMatch(sentence, @"\bthe Emperor's ear\b") ||
            name == "Esata the Stone Golem" && sentence.Contains("the Queen", StringComparison.Ordinal);
    }
}
