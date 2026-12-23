namespace LivingWasteland.MeitouMod;

/// <summary>The table in <c>content/_own_bar.json</c>: Building Variety's bars, its landmarks, what squadmates say over a drink, and what
/// visitors say about a building in their own people's style (roadmap 2.111 to 2.113).</summary>
public sealed record OwnBarTable(List<string>? Bars = null, List<Landmark>? Landmarks = null, List<BarLine>? Talk = null,
    Dictionary<string, List<string>>? Styles = null, List<StyleRemark>? Remarks = null);

/// <summary>A building worth a line in History, once per outpost and kind. <paramref name="Page"/> is the start of its Atlas line.</summary>
public sealed record Landmark(string Kind, List<string> Buildings, string Line, string Page);

/// <summary>Something a squadmate says in the squad's own bar, and what another says back.</summary>
public sealed record BarLine(string Topic, string Say, string? Reply = null, bool Drink = false, string? Race = null);

/// <summary>What people of these factions, or of a race whose name holds one of these words, say about a style.</summary>
public sealed record StyleRemark(string Style, List<string> Lines, List<string>? Factions = null, List<string>? Races = null);

/// <summary>What is true in the bar now, for picking a line. A null or zero leaves its subject out.</summary>
public sealed record BarFacts(string Speaker, string Partner, string Town, bool Skeleton = false, bool PartnerSkeleton = false,
    double SpeakerDays = 0, double PartnerDays = 0, string? Fallen = null, string? FallenThisTime = null, string? Rival = null,
    string? Beaten = null, int Raids = 0, int Guests = 0, bool Night = false);

/// <summary>Who says what in the squad's own bar, and which visitors take a seat. No engine types: unit tested.</summary>
public static class OwnBarRules
{
    public const double Year = 100 * 24;         // vanilla's year is 100 days (Anniversaries)
    public const double QuietAfterDeath = 24;    // no bar talk at all this soon after a death
    const double NearAnniversary = 3 * 24;
    const double LongService = 50, NewHere = 5, OldHand = 20;

    static readonly Dictionary<string, int> weights = new(StringComparer.Ordinal)
        { ["own"] = 3, ["night"] = 1, ["fallen"] = 2, ["year"] = 8, ["rival"] = 2, ["beaten"] = 1, ["raid"] = 2, ["long"] = 2, ["new"] = 4, ["guests"] = 4 };

    public static bool Fits(BarLine line, BarFacts now) =>
        !(line.Drink && (now.Skeleton || line.Reply is not null && now.PartnerSkeleton)) &&
        (line.Race is null || line.Race == "Skeleton" && now.Skeleton) &&
        line.Topic switch
        {
            "own" => true,
            "night" => now.Night,
            "fallen" => now.Fallen is not null,
            "year" => now.FallenThisTime is not null,
            "rival" => now.Rival is not null,
            "beaten" => now.Beaten is not null,
            "raid" => now.Raids > 0,
            "long" => now.SpeakerDays >= LongService && now.PartnerDays >= LongService,
            "new" => now.PartnerDays < NewHere && now.SpeakerDays >= OldHand,
            "guests" => now.Guests > 0,
            _ => false,
        };

    /// <summary>The index of the line to say, or -1: a subject first (weighted), then one of its lines; none of the <paramref name="recent"/> ones.</summary>
    public static int Pick(IReadOnlyList<BarLine> lines, BarFacts now, IReadOnlyCollection<int> recent, ulong roll)
    {
        var topics = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        for (int i = 0; i < lines.Count; i++)
            if (!recent.Contains(i) && Fits(lines[i], now))
                if (topics.TryGetValue(lines[i].Topic, out var list)) list.Add(i);
                else topics[lines[i].Topic] = [i];
        if (topics.Count == 0) return -1;
        int left = (int)(roll % (ulong)topics.Keys.Sum(t => weights[t]));
        foreach (var (topic, list) in topics)
            if ((left -= weights[topic]) < 0) return list[(int)(roll / 1009 % (ulong)list.Count)];
        return -1;
    }

    public static string Fill(BarLine line, string text, BarFacts now, bool reply = false) => text
        .Replace("{name}", reply ? now.Speaker : now.Partner)
        .Replace("{fallen}", line.Topic == "year" ? now.FallenThisTime : now.Fallen)
        .Replace("{rival}", line.Topic == "beaten" ? now.Beaten : now.Rival)
        .Replace("{town}", now.Town);

    /// <summary>Whether the bar keeps quiet for someone who died within the last day.</summary>
    public static bool Mourning(IEnumerable<double> deaths, double now) => deaths.Any(d => now - d < QuietAfterDeath);

    /// <summary>Whether <paramref name="death"/> was one or more whole years ago, give or take three days.</summary>
    public static bool AnniversaryNear(double death, double now)
    {
        double elapsed = now - death, past = elapsed % Year;
        return elapsed >= Year - NearAnniversary && (past <= NearAnniversary || past >= Year - NearAnniversary);
    }

    /// <summary>How many of a visiting party go in for a drink: nobody from about a third of them, two from larger ones.</summary>
    public static int Drinkers(int members, ulong roll) => members <= 0 || roll % 3 == 0 ? 0 : members >= 5 ? 2 : 1;

    /// <summary>The remark for a visitor at a building of <paramref name="style"/>: their faction's own first, then their race's.</summary>
    public static StyleRemark? RemarkFor(IReadOnlyList<StyleRemark> remarks, string style, string faction, string? race) =>
        remarks.FirstOrDefault(r => r.Style == style && r.Factions?.Contains(faction) == true) ??
        remarks.FirstOrDefault(r => r.Style == style && race is not null && r.Races?.Any(race.Contains) == true);

    public static ulong Roll(params ReadOnlySpan<long> parts)
    {
        ulong h = 14695981039346656037;
        foreach (long part in parts) h = (h ^ (ulong)part) * 1099511628211;
        return (h ^ h >> 31) * 0x9E3779B97F4A7C15 >> 7;
    }
}
