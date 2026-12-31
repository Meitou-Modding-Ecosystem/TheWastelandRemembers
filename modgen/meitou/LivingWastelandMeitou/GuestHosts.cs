// Which squads are another mod's guests, by the start of their shared tag (Platoon.ModTag): two mods TWR knows, and any that says so through
// WastelandApi.HostGuests (version 9). No engine types: unit tested. BathhouseGuests does the engine side.
namespace LivingWasteland.MeitouMod;

/// <summary>
/// The tag prefixes of parties other mods host. What mods add lasts until the game is closed and is never saved, so a mod asks on every start.
/// Read from inside dialogue checks, so the list is replaced whole and never changed in place.
/// </summary>
internal static class GuestHosts
{
    /// <summary>Shorter prefixes are refused: one or two letters would claim other mods' parties too.</summary>
    internal const int ShortestPrefix = 8;

    static readonly string[] known = ["bathhouse.customers.", "house.of.pancakes.guests."];
    static readonly object gate = new();
    static volatile (string Prefix, bool BarTalk, string Source)[] asked = [];

    internal static IReadOnlyList<(string Prefix, bool BarTalk, string Source)> Asked => asked;

    /// <summary>Why a prefix can't be taken, or null.</summary>
    internal static string? Refusal(string? prefix) =>
        string.IsNullOrWhiteSpace(prefix) ? "the tag prefix is empty"
        : prefix.Count(c => !char.IsWhiteSpace(c)) < ShortestPrefix ? $"the tag prefix is shorter than {ShortestPrefix} characters"
        : prefix.StartsWith("lw:", StringComparison.Ordinal) ? "that is TWR's own mark"
        : null;

    /// <summary>Takes a prefix <see cref="Refusal"/> allows. The same prefix again only updates it. True when anything changed.</summary>
    internal static bool Add(string prefix, bool barTalk, string source)
    {
        lock (gate)
        {
            var now = asked;
            int at = Array.FindIndex(now, h => h.Prefix == prefix);
            if (at >= 0 && now[at].BarTalk == barTalk) return false;
            var next = at >= 0 ? [.. now] : new (string, bool, string)[now.Length + 1];
            now.CopyTo(next, 0);
            next[at >= 0 ? at : now.Length] = (prefix, barTalk, source);
            asked = next;
            return true;
        }
    }

    static readonly HashSet<(string, string)> refusals = [];

    /// <summary>Whether this refusal is news to the log: a mod may try again every tick.</summary>
    internal static bool FirstRefusal(string source, string why) { lock (gate) return refusals.Count < 100 && refusals.Add((source, why)); }

    static bool Known(string tag)
    {
        foreach (var prefix in known)
            if (tag.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>A party some mod is hosting.</summary>
    internal static bool Hosted(string? tag) => !string.IsNullOrEmpty(tag) && (Known(tag) || AskedFor(tag));

    /// <summary>A party hosted by a mod that asked, not one of the two TWR knows.</summary>
    internal static bool AskedFor(string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return false;
        foreach (var host in asked)
            if (tag.StartsWith(host.Prefix, StringComparison.Ordinal)) return !Known(tag);
        return false;
    }

    /// <summary>A hosted party that may still say bar talk. The longest matching prefix decides; never the two TWR knows, whoever asks.</summary>
    internal static bool TalksInBars(string? tag)
    {
        if (string.IsNullOrEmpty(tag) || Known(tag)) return false;
        int longest = 0;
        bool talks = false;
        foreach (var host in asked)
            if (host.Prefix.Length > longest && tag.StartsWith(host.Prefix, StringComparison.Ordinal))
                (longest, talks) = (host.Prefix.Length, host.BarTalk);
        return talks;
    }

    /// <summary>For tests.</summary>
    internal static void Clear()
    {
        lock (gate) { asked = []; refusals.Clear(); }
    }
}
