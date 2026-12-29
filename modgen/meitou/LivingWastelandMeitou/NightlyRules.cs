// The pure part of three features built on hooks Meitou added in v0.20.2-nightly.20261117 (the engine part is NightlyHooks.cs): marks on
// the world map, "Ask for news" in a townsperson's right-click menu, and History lines when a faction changes its mind about the squad.
// No engine types: unit tested.
namespace LivingWasteland.MeitouMod;

public enum MarkKind { Rival, Outlaw, News, Job }

/// <summary>One mark on the world map: a kind, a world point, a label (shown from map zoom 1) and a tooltip (rows split by new lines, a
/// tab between a row's label and value), and the least zoom level it shows at (0 the whole map, 2 the closest).</summary>
public sealed record MapMark(MarkKind Kind, float X, float Z, string Label, string Tooltip, int FromLevel)
{
    public bool Hostile { get; init; }
}

/// <summary>What the squad knows, as map marks. Only what it has been told: never a rival or a camp the Atlas doesn't know.</summary>
public static class MapMarkRules
{
    public const int MaxOutlaws = 12, MaxNews = 8;

    /// <summary>The marker image group of the game's map marker set, and a tint (red, green, blue), per kind.</summary>
    public static (string Group, float R, float G, float B) Look(MarkKind kind) => kind switch
    {
        MarkKind.Rival => ("Character", 0.95f, 0.55f, 0.15f),
        MarkKind.Outlaw => ("Camp", 0.85f, 0.2f, 0.2f),
        MarkKind.Job => ("Camp", 0.95f, 0.75f, 0.2f),
        _ => ("NewDiscovered", 0.95f, 0.85f, 0.35f),
    };

    /// <summary>
    /// Rivals still about (recovering or hunting) at their last known place; outlaw camps the squad has heard of, with what the outlaw is up
    /// to; places of news the squad heard within the last <see cref="NewsBoard.LiveDays"/> days, newest first.
    /// </summary>
    public static List<MapMark> Build(IEnumerable<(string Name, string Phase, float X, float Z, string Grudge)> rivals,
        IEnumerable<(string Name, string Doing, float X, float Z)> outlaws,
        IEnumerable<(string Text, string Place, float X, float Z, double HeardHours)> news, double hoursNow, Func<string, string?>? condition = null)
    {
        var marks = new List<MapMark>();
        foreach (var r in rivals)
            if (r.Phase is "recovering" or "hunting")
                marks.Add(new MapMark(MarkKind.Rival, r.X, r.Z, r.Name,
                    $"\tRival, {(r.Phase == "hunting" ? "hunting your squad" : condition?.Invoke(r.Name) ?? "licking their wounds")}\n\t{Cap(r.Grudge)}", 0)
                { Hostile = r.Phase == "hunting" });
        foreach (var o in outlaws.Take(MaxOutlaws))
            marks.Add(new MapMark(MarkKind.Outlaw, o.X, o.Z, o.Name, $"\tOutlaw's camp, {o.Doing}", 1));
        foreach (var n in news.Where(n => hoursNow - n.HeardHours <= NewsBoard.LiveDays * 24 && hoursNow >= n.HeardHours - 1)
                     .OrderByDescending(n => n.HeardHours).Take(MaxNews))
            marks.Add(new MapMark(MarkKind.News, n.X, n.Z, "", $"\tNews from {n.Place}, day {GameDay.FromHours(n.HeardHours)}\n\t{n.Text}", 1));
        return marks;
    }

    // A tooltip row is "label<tab>value": the engine sets the value against the label with no gap, so they ran together (seen in play:
    // "NewsKnife defeated...", then "Rivalhunting your squad"). Every row is now a value alone, with no label.
    static string Cap(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;

    /// <summary>What an outlaw is up to, as the camp's tooltip says it (OutlawNews moods).</summary>
    public static string Doing(int mood) => mood switch
    {
        OutlawNews.Raiding => "raiding",
        OutlawNews.LyingLow => "lying low",
        OutlawNews.Gathering => "gathering men",
        OutlawNews.Wounded => "licking their wounds",
        _ => "about",
    };
}

/// <summary>"Ask for news": who can be asked, and what they say.</summary>
public static class NewsAskRules
{
    /// <summary>World units (0.1 m) from a town's centre within which its people can be asked: about 400 m.</summary>
    public const float AskRange = 4000;

    public const string Caption = "Ask for news";

    public static bool CanBeAsked(bool hasBody, bool unconscious, bool dead, bool playingDead, bool carried, bool inBed) =>
        WorldKinds.CanSpeak(hasBody, unconscious, dead, playingDead, carried, inBed);

    internal static bool NoConversationNews(string faction, string? record = null) => !WorldKinds.CanShareNews(faction, record);

    static readonly string[] Leads = ["Heard this: {0}", "Word is, {0}", "They're saying {0}", "Not long ago: {0}"];
    static readonly string[] Nothing = ["Nothing much, these days.", "Quiet, lately.", "Haven't heard a thing.", "Same as ever."];
    static readonly string[] AboutYou = ["You'd know better than me: {0}", "Everyone's on about your lot. {0}", "That was you, wasn't it? {0}",
        "Folk won't shut up about you. {0}", "You're the ones, aren't you? {0}", "Your lot's the talk of the place. {0}"];
    static readonly string[] NothingNew = ["Nothing new.", "Nothing you haven't heard.", "Same as the last one told you.", "Ask someone else, I've nothing.",
        "Nothing since the last lot.", "You've heard all I have."];

    /// <summary>Game hours before the same piece of news is told again by someone asked: with only a piece or two about, three people in a row
    /// told the squad the same thing (seen in play). News about the squad itself waits longer.</summary>
    public const double TellAgainAfter = 6, TellOursAgainAfter = 24;

    /// <summary>Whether the menu offers the row: someone not of the squad, not fighting it, near a town.</summary>
    public static bool Offer(bool isPlayer, bool fightsPlayer, float distanceToTown) => !isPlayer && !fightsPlayer && distanceToTown <= AskRange;

    /// <summary>
    /// The answer, and which piece of news it gave (-1: none): the weightiest live piece within <paramref name="reach"/> world units of the
    /// speaker, the newest of equal weight. News that names one of <paramref name="squad"/> (the squad's own deeds, e.g. an arena win) is
    /// told only when there is nothing else, and as news about them ("Everyone's on about your lot."). <paramref name="roll"/> picks the
    /// wording.
    /// </summary>
    public static (string Line, int Index) Answer(IReadOnlyList<(string Text, float X, float Z, int Weight, double Hours)> live, float x, float z,
        float reach, ulong roll, IReadOnlyCollection<string>? squad = null, IReadOnlyList<double>? toldHours = null, double now = 0,
        Func<string, object?[], string>? format = null)
    {
        format ??= (source, arguments) => string.Format(source, arguments);
        bool anyInReach = false;
        int best = -1;
        bool bestOurs = false;
        for (int i = 0; i < live.Count; i++)
        {
            var n = live[i];
            float dx = n.X - x, dz = n.Z - z;
            if (dx * dx + dz * dz > reach * reach) continue;
            anyInReach = true;
            bool ours = Names(n.Text, squad);
            if (toldHours is not null && i < toldHours.Count && now - toldHours[i] < (ours ? TellOursAgainAfter : TellAgainAfter)) continue;   // told lately
            bool better = best < 0 || (bestOurs && !ours)
                || (bestOurs == ours && (n.Weight > live[best].Weight || (n.Weight == live[best].Weight && n.Hours > live[best].Hours)));
            if (better) { best = i; bestOurs = ours; }
        }
        if (best < 0)
        {
            var replies = anyInReach ? NothingNew : Nothing;
            return (format(replies[(int)(roll % (ulong)replies.Length)], []), -1);
        }
        var leads = bestOurs ? AboutYou : Leads;
        return (format(leads[(int)(roll % (ulong)leads.Length)], [bestOurs ? live[best].Text : Uncap(live[best].Text)]), best);
    }

    static readonly string[] Again = ["Like I said, {0}", "As I told you, {0}", "Same as before: {0}"];
    static readonly string[] AboutTown = ["Folk round here say {0}", "What I keep hearing: {0}", "Talk in town is, {0}"];
    // #2939: "Folk round here say Quiet man, soft voice, good hands. Used to be a priest." A line told as someone's own words (in the first
    // person, or opening on a list of short fragments, a sketch of someone) is passed on whole, after a colon, never run into "say ...".
    static readonly string[] HeardInTown = ["What I keep hearing: {0}", "Heard this in town: {0}", "Somebody in town told me this: {0}"];

    static readonly System.Text.RegularExpressions.Regex FirstPerson = new(@"\b(I|I'm|I've|I'd|I'll|me|my)\b");

    /// <summary>A line in the third person that opens on a whole clause: it reads as the end of "Folk round here say ...".</summary>
    internal static bool Clause(string line)
    {
        if (FirstPerson.IsMatch(line)) return false;
        int end = line.IndexOfAny(['.', '!', '?']);
        string first = end < 0 ? line : line[..end];
        var parts = first.Split(", ");
        return parts.Length < 3 || parts.Any(p => p.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 3);
    }

    /// <summary>
    /// The answer when the news board has nothing for the speaker (GossipMemory): what they told the squad themselves lately ("Like I said,
    /// ..."), else what the town has been saying; null when neither (the board's "Haven't heard a thing" stands).
    /// </summary>
    public static string? Fallback(string? ownLine, string? townLine, ulong roll, Func<string, object?[], string>? format = null)
    {
        format ??= (source, arguments) => string.Format(source, arguments);
        if (ownLine is { Length: > 0 } own && !Unanchored(own)) return format(Again[(int)(roll % (ulong)Again.Length)], [Uncap(Plain(own))]);
        if (townLine is { Length: > 0 } town)
        {
            string plain = Plain(town);
            return Clause(plain) ? format(AboutTown[(int)(roll % (ulong)AboutTown.Length)], [Uncap(plain)])
                : format(HeardInTown[(int)(roll % (ulong)HeardInTown.Length)], [plain]);
        }
        return null;
    }

    // play test cr (2026-12-09): "Like I said, the clicking stops when he's about to strike": a bar line about an outlaw, its "he" clear
    // only beside the lines before it. Repeated alone, a line needs a name for its he or she to point at.
    static readonly HashSet<string> Pronouns = new(["he", "he's", "she", "she's", "him", "his", "her", "hers", "he'll", "she'll", "he'd", "she'd"],
        StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> NotNames = new(["I", "I'm", "I've", "I'd", "I'll", "A", "An", "The", "It", "It's", "They", "They're", "We",
        "You", "That", "That's", "This", "There", "There's", "Now", "Each", "Some", "And", "But", "So", "If", "When", "One", "No", "Not",
        "Like", "Same", "As", "What", "Folk", "Word"], StringComparer.Ordinal);

    /// <summary>A line whose he or she has no name in it to point at.</summary>
    public static bool Unanchored(string line)
    {
        var words = line.Split([' ', ',', '.', '!', '?', ';', ':', '"'], StringSplitOptions.RemoveEmptyEntries);
        return words.Any(Pronouns.Contains) && !words.Any(w => char.IsUpper(w[0]) && !Pronouns.Contains(w) && !NotNames.Contains(w));
    }

    // A rumour's own hearsay ("..., I heard.", "Word is, ...") read twice inside the fallback's own (seen in the bx play test: "Folk round
    // here say Teodric Clackjaw took a beating, I heard."). Dropped when it's passed on this way; the rest of the line stays as written.
    static readonly System.Text.RegularExpressions.Regex Hearsay = new(
        @"^(word is|they say|they're saying|heard this),?\s+|,\s*(i heard|so i hear|i hear|they say|people say|so they say|if you're asking)(?=[.!?])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static string Plain(string line)
    {
        string plain = Hearsay.Replace(line, "");
        return plain.Length > 0 ? char.ToUpperInvariant(plain[0]) + plain[1..] : line;
    }

    /// <summary>Whether a text names one of the squad (a whole word: "Knife" in "Knife defeated...", not in "Knifeman").</summary>
    public static bool Names(string text, IReadOnlyCollection<string>? squad)
    {
        if (squad is null) return false;
        foreach (var name in squad)
        {
            if (name.Length < 2) continue;
            for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
            {
                bool start = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                int end = at + name.Length;
                if (start && (end == text.Length || !char.IsLetterOrDigit(text[end]))) return true;
            }
        }
        return false;
    }

    // "Okran's Shield has fallen" keeps its capital; "A caravan of..." after "Word is, " reads "a caravan of..."
    // "The caravan" reads "the caravan", but a name keeps its capital: "The Queen", "The Hub" (play test of bg: "Not long ago: the Queen")
    static string Uncap(string s) => s.Length > 1 && s[0] == 'A' && s[1] == ' ' ? "a" + s[1..]
        : s.Length > 4 && s.StartsWith("The ", StringComparison.Ordinal) && char.IsLower(s[4]) ? "the" + s[3..] : s;
}

/// <summary>A faction changing its mind about the squad (the engine's relation change with its cause), as a History line.</summary>
public static class RelationRules
{
    /// <summary>
    /// The line for a change that crossed one of the game's thresholds (the engine's own notice said so): worse or better, and why. Null for
    /// changes made by a debug command, or a cause we can't name.
    /// </summary>
    public static string? Line(string faction, bool worse, string causeType, string deed)
    {
        string? why = Cause(causeType, deed, worse);
        if (why is null || faction.Length == 0) return null;
        string who = Cap(KeepsakeText.Faction(faction));
        return worse ? $"{who} turned against the squad, {why}." : $"{who} warmed to the squad, {why}.";
    }

    /// <summary>Whether a History line is one of <see cref="Line"/>'s about this faction.</summary>
    public static bool Tells(string line, string faction)
    {
        string who = Cap(KeepsakeText.Faction(faction));
        return line.StartsWith($"{who} turned against the squad, ", StringComparison.Ordinal) || line.StartsWith($"{who} warmed to the squad, ", StringComparison.Ordinal);
    }

    /// <summary>
    /// "before to after" for the log, whole numbers unless they would read the same (play test cr, 2026-12-09: "-30 to -30" for a change
    /// from -29.6 across the -30 threshold); then one decimal.
    /// </summary>
    public static string Span(float before, float after)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        string b = before.ToString("0", c), a = after.ToString("0", c);
        return b != a ? $"{b} to {a}" : $"{before.ToString("0.0", c)} to {after.ToString("0.0", c)}";
    }

    /// <summary>Why, from the engine's cause type and deed kind (as their names).</summary>
    public static string? Cause(string causeType, string deed, bool worse) => causeType switch
    {
        "Deed" => DeedCause(deed, worse),
        "Crime" => "after a crime they saw",
        "Trade" => worse ? "over a captive sold" : "over a slave bought free",
        "Dialogue" => "after words were spoken",
        "WarDeclared" => "now that war is declared",
        "WarEnded" => "now that the war is over",
        _ => null,
    };

    static string DeedCause(string deed, bool worse)
    {
        if (deed.Contains("Kill", StringComparison.OrdinalIgnoreCase)) return worse ? "after a killing" : "after a killing they were glad of";
        if (deed.Contains("Aid", StringComparison.OrdinalIgnoreCase) || deed.Contains("Heal", StringComparison.OrdinalIgnoreCase)) return "after the squad tended their wounded";
        if (deed.Contains("Knock", StringComparison.OrdinalIgnoreCase) || deed.Contains("Hit", StringComparison.OrdinalIgnoreCase))
            return worse ? "after blows were struck" : "after blows struck at their enemies";
        return "for what the squad did";
    }

    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
