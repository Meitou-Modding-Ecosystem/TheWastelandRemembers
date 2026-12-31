// What the squad record window shows of a tab's text: searched, grouped, folded, sorted and cut into pages. The text itself is built in the
// tick (RecordHost); this only arranges it. Pure: no engine types, unit tested (RecordViewTests). StatsPanel.cs draws the rows.
//
// The text's own marks: "-- Title --" starts a section, "@@key|label" is a row that opens an Atlas page, "!!" / "!!#" the new-game
// welcome, "* " an earned title, and (on the Fallen tab) a line indented three spaces belongs to the entry above it.
using System.Text.RegularExpressions;

namespace LivingWasteland.MeitouMod;

public enum RowKind { Text, Section, Fold, Link, Welcome, WelcomeHead, Blank, Earned, CardHead, CardBody, CardQuote, Note }

/// <summary>One drawn row. <see cref="Key"/>: the Atlas key of a link, the section of a fold header. <see cref="Group"/>: the card (or
/// entry) the row belongs to, so a page never splits it; -1 for none.</summary>
public readonly record struct ViewRow(RowKind Kind, string Text, string Key = "", bool Open = false, bool New = false, bool Pinned = false, int Group = -1);

public sealed record ViewItem(string Head, List<string> More)
{
    public IEnumerable<string> Lines => More.Prepend(Head);
}

public sealed record ViewSection(string? Title, List<ViewItem> Items);

public sealed class ViewOptions
{
    public string Query { get; init; } = "";
    /// <summary>Sections fold open and shut (a header row with a count).</summary>
    public bool Foldable { get; init; }
    /// <summary>Whether a section starts open: its place among the titled sections, the section. Null: open.</summary>
    public Func<int, ViewSection, bool>? DefaultOpen { get; init; }
    /// <summary>Sections the player opened or shut, by title.</summary>
    public IReadOnlyDictionary<string, bool>? Folds { get; init; }
    /// <summary>The Fallen tab: each entry a card.</summary>
    public bool Cards { get; init; }
    public Func<string, bool>? IsNew { get; init; }
    public Func<string, bool>? IsPinned { get; init; }
}

public static class RecordView
{
    // ---- reading the text ----

    public static bool IsHeader(string line) => line.Length >= 6 && line.StartsWith("-- ", StringComparison.Ordinal) && line.EndsWith(" --", StringComparison.Ordinal);

    /// <summary>The text in sections of items. With <paramref name="indented"/>, a line indented three spaces joins the item above it.</summary>
    public static List<ViewSection> Parse(string text, bool indented = false)
    {
        var sections = new List<ViewSection> { new(null, []) };
        ViewItem? item = null;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0) { item = null; continue; }
            if (IsHeader(line))
            {
                sections.Add(new(line[3..^3], []));
                item = null;
                continue;
            }
            if (indented && item is not null && line.StartsWith("   ", StringComparison.Ordinal)) { item.More.Add(line); continue; }
            item = new ViewItem(line, []);
            sections[^1].Items.Add(item);
        }
        if (sections[0].Items.Count == 0) sections.RemoveAt(0);
        return sections;
    }

    public static string[] Words(string query) => query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What a search reads of a line: a link's label and the name in its key, without the marks.</summary>
    static string Searchable(string line)
    {
        if (line.StartsWith("@@", StringComparison.Ordinal) && line.IndexOf('|') is > 2 and var bar) return line[(bar + 1)..] + " " + line[2..bar];
        if (line.StartsWith("!!#", StringComparison.Ordinal)) return line[3..];
        return line.StartsWith("!!", StringComparison.Ordinal) ? line[2..] : line;
    }

    /// <summary>The sections cut to what the search finds: a section whose title has every word keeps all of it; otherwise an item stays
    /// when each word is in it or in its section's title.</summary>
    public static List<ViewSection> Search(List<ViewSection> sections, string query)
    {
        var words = Words(query);
        if (words.Length == 0) return sections;
        var kept = new List<ViewSection>();
        foreach (var section in sections)
        {
            string title = LineLanguage.Searched(section.Title ?? "");
            if (title.Length > 0 && words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase))) { kept.Add(section); continue; }
            var items = section.Items.Where(item => words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                item.Lines.Any(l => LineLanguage.Searched(Searchable(l)).Contains(w, StringComparison.OrdinalIgnoreCase)))).ToList();
            if (items.Count > 0) kept.Add(section with { Items = items });
        }
        return kept;
    }

    // ---- rows ----

    /// <summary>"No places yet.": said in place of a list, so no count of it ("Places (1)" with nothing under it, 2026-12-23).</summary>
    static bool Placeholder(string head) => !head.StartsWith("@@", StringComparison.Ordinal) && head.EndsWith(" yet.", StringComparison.Ordinal);

    /// <summary>The rows to draw: searched, then each section under its header (a fold header when foldable; a search opens every
    /// section it keeps).</summary>
    public static List<ViewRow> Rows(List<ViewSection> sections, ViewOptions options)
    {
        var rows = new List<ViewRow>();
        bool searching = Words(options.Query).Length > 0;
        var shown = Search(sections, options.Query);
        int titled = 0, card = 0;
        bool shut = false;           // the last section was a shut fold: the next header follows it with no gap
        foreach (var section in shown)
        {
            if (section.Title is { } title)
            {
                if (rows.Count > 0 && !shut) rows.Add(new(RowKind.Blank, ""));
                shut = false;
                if (options.Foldable)
                {
                    bool open = searching || (options.Folds is not null && options.Folds.TryGetValue(title, out var set) ? set
                        : options.DefaultOpen?.Invoke(titled, section) ?? true);
                    titled++;
                    rows.Add(new(RowKind.Fold, $"{title} ({section.Items.Count(i => !Placeholder(i.Head))})", title, open));
                    if (!open) { shut = true; continue; }
                }
                else rows.Add(new(RowKind.Section, $"-- {title} --"));
            }
            foreach (var item in section.Items)
            {
                if (options.Cards && item.More.Any())                     // "No one has died." is no card
                {
                    if (card > 0 || rows.Count > 0) rows.Add(new(RowKind.Blank, "", Group: -1));
                    rows.Add(new(RowKind.CardHead, item.Head, Group: card));
                    foreach (var more in item.More)
                    {
                        string t = more.Trim();
                        rows.Add(new(t.StartsWith('"') ? RowKind.CardQuote : RowKind.CardBody, t, Group: card));
                    }
                    card++;
                    continue;
                }
                foreach (var line in item.Lines) rows.Add(Row(line, options));
            }
        }
        return rows;
    }

    static ViewRow Row(string line, ViewOptions options)
    {
        if (line.StartsWith("@@", StringComparison.Ordinal) && line.IndexOf('|') is > 2 and var bar)
        {
            string key = line[2..bar];
            return new(RowKind.Link, line[(bar + 1)..], key, New: options.IsNew?.Invoke(key) == true, Pinned: options.IsPinned?.Invoke(key) == true);
        }
        if (line.StartsWith("!!#", StringComparison.Ordinal)) return new(RowKind.WelcomeHead, line[3..]);
        if (line.StartsWith("!!", StringComparison.Ordinal)) return new(RowKind.Welcome, line[2..]);
        if (line.StartsWith("* ", StringComparison.Ordinal)) return new(RowKind.Earned, line);
        return new(RowKind.Text, line);
    }

    /// <summary>Where each page starts, <paramref name="perPage"/> rows at most: a page does not end on a header, does not split a card
    /// that fits on one page, and does not start with a blank row.</summary>
    public static List<int> Pages(IReadOnlyList<ViewRow> rows, int perPage)
    {
        perPage = Math.Max(1, perPage);
        var starts = new List<int>();
        int start = 0;
        while (start < rows.Count && rows[start].Kind == RowKind.Blank) start++;
        if (start >= rows.Count) return [0];
        while (start < rows.Count)
        {
            starts.Add(start);
            int end = start + perPage;
            if (end >= rows.Count) break;
            if (rows[end].Group >= 0 && rows[end - 1].Group == rows[end].Group)
            {
                int first = end;
                while (first > start && rows[first - 1].Group == rows[end].Group) first--;
                if (first > start) end = first;
            }
            // a header whose rows would start the next page goes with them (shut sections' headers stay where they fall)
            if (end - 1 > start && rows[end - 1].Kind is RowKind.Section or RowKind.Fold && rows[end].Kind is not (RowKind.Blank or RowKind.Section or RowKind.Fold))
                end--;
            while (end < rows.Count && rows[end].Kind == RowKind.Blank) end++;
            start = end;
        }
        return starts;
    }

    // ---- History ----

    static readonly Regex DayLine = new(@"^Day (\d+), ([^:]*): (.*)$", RegexOptions.CultureInvariant);

    /// <summary>The kinds of History entry the filter steps through, each found by its words (an entry can be more than one kind).</summary>
    public static readonly (string Name, string[] Words)[] HistoryKinds =
    [
        ("Fights", ["fight", "kill", "finished off", "last one standing", "squad leader", "ambush", "attack", "raid", "beat", "knocked", "lost an arm", "lost a leg", "amputated", "came through"]),
        ("Deaths", ["fell at", "fell in", "died", "avenged", "memorial", "buried", "bled out", "starved"]),
        ("Titles", ["became known as", "goes by", "title"]),
        ("Jobs", ["job", "contract", "bounty", "cargo", "escort", "guild", "paid", "donated", "reward", "delivered"]),
        ("Towns", ["town", "marked as", "hired", "heat", "wanted", "handed", "held by", "taken over"]),
    ];

    public static bool IsKind(string line, string kind) =>
        HistoryKinds.FirstOrDefault(k => k.Name == kind).Words is { } words && words.Any(w => line.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>History lines ("Day 4, Squin: ...", newest first) cut to one member and one kind; null or empty for all.</summary>
    public static IEnumerable<string> FilterHistory(IEnumerable<string> lines, string? member, string? kind) =>
        lines.Where(l => (string.IsNullOrEmpty(member) || l.Contains(member, StringComparison.OrdinalIgnoreCase)) &&
                         (string.IsNullOrEmpty(kind) || IsKind(l, kind)));

    /// <summary>
    /// History lines cut to one squadmate and one kind, by the member keys each line was saved with (<paramref name="keys"/>, in the same
    /// order) where it has them, so two squadmates of one name are apart; a line without keys (older, or naming a shared name) goes by the
    /// name in its text. Keys that don't line up with the lines (another count) are ignored.
    /// </summary>
    public static IEnumerable<string> FilterHistory(IReadOnlyList<string> lines, IReadOnlyList<string[]> keys, MemberChoice? member, string? kind)
    {
        bool aligned = keys.Count == lines.Count;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (!string.IsNullOrEmpty(kind) && !IsKind(line, kind)) continue;
            if (member is not null)
            {
                string[] about = aligned ? keys[i] : [];
                if (about.Length > 0 ? !about.Contains(member.Key, StringComparer.Ordinal)
                    : !SquadRecord.Mentions(line, member.Name)) continue;
            }
            yield return line;
        }
    }

    /// <summary>A squadmate in History's member drop-down: their record key, the label shown and their name as History lines write it.</summary>
    public sealed record MemberChoice(string Key, string Label, string Name);

    /// <summary>
    /// The squadmates History's member drop-down lists after Everyone, alphabetical; two of one name are told apart as "Takao (1)" and
    /// "Takao (2)" in the order they joined the record (roadmap 2.90). Bric3d (Discord, 2026-12-11): the old cycling button bounced
    /// between his two Takaos and never got back to everyone.
    /// </summary>
    public static List<MemberChoice> MemberChoices(IEnumerable<MemberRow> members)
    {
        var rows = members.Where(m => !string.IsNullOrEmpty(m.Name))
            .Select(m => (Key: m.Key.Length > 0 ? m.Key : m.Name, m.Name)).DistinctBy(m => m.Key, StringComparer.Ordinal).ToList();
        var choices = new List<MemberChoice>();
        foreach (var group in rows.GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
        {
            var same = group.OrderBy(m => KeyOrder(m.Key, m.Name)).ThenBy(m => m.Key, StringComparer.Ordinal).ToList();
            for (int i = 0; i < same.Count; i++)
                choices.Add(new(same[i].Key, same.Count == 1 ? same[i].Name : $"{same[i].Name} ({i + 1})", same[i].Name));
        }
        return [.. choices.OrderBy(c => c.Label, StringComparer.OrdinalIgnoreCase)];
    }

    // "Takao" joined first, then "Takao (2)", "Takao (3)" (SquadRecord.KeyFor); a renamed member keeps the key of their first name
    static int KeyOrder(string key, string name) =>
        key == name ? 1 : key.EndsWith(')') && key.LastIndexOf(" (", StringComparison.Ordinal) is int open and > 0 &&
        int.TryParse(key.AsSpan(open + 2, key.Length - open - 3), out int n) ? n : int.MaxValue;

    /// <summary>History in sections by day ("Day 87"), the place before each entry, and an entry repeated back to back within a day folded
    /// into one ("(3 times)"). Lines that are not dated stay at the top.</summary>
    public static List<ViewSection> HistoryByDay(IEnumerable<string> lines)
    {
        var sections = new List<ViewSection>();
        var loose = new ViewSection(null, []);
        ViewSection? day = null;
        string? last = null;
        int repeat = 1;
        void Flush()
        {
            if (day is null || last is null) return;
            day.Items.Add(new(repeat == 1 ? last : $"{last} ({(repeat == 2 ? "twice" : $"{repeat} times")})", []));
            last = null;
            repeat = 1;
        }
        foreach (var raw in lines)
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var m = DayLine.Match(line);
            if (!m.Success) { loose.Items.Add(new(line, [])); continue; }
            string title = $"Day {m.Groups[1].Value}";
            string entry = m.Groups[2].Value.Trim() is { Length: > 0 } place ? $"{place}: {m.Groups[3].Value}" : m.Groups[3].Value;
            if (day?.Title != title)
            {
                Flush();
                day = new ViewSection(title, []);
                sections.Add(day);
            }
            if (entry == last) { repeat++; continue; }
            Flush();
            last = entry;
        }
        Flush();
        if (loose.Items.Count > 0) sections.Insert(0, loose);
        return sections;
    }

    /// <summary>How many History lines are newer than <paramref name="lastTop"/> (the newest line when the player last looked); 0 when the
    /// player has not looked yet. Newest first, so that is the line's place; when it is gone (the oldest drop off), all of them.</summary>
    public static int NewSince(IReadOnlyList<string> lines, string? lastTop)
    {
        if (lastTop is null) return 0;
        for (int i = 0; i < lines.Count; i++) if (lines[i] == lastTop) return i;
        return lines.Count;
    }

    // ---- the Atlas ----

    /// <summary>A row about someone dead, in chains or now one of the squad: finished business.</summary>
    public static bool IsClosed(string label) =>
        label.Contains(", dead", StringComparison.Ordinal) || label.Contains(", killed by your squad", StringComparison.Ordinal) ||
        label.Contains(", in chains", StringComparison.Ordinal) || label.EndsWith("(dead)", StringComparison.Ordinal) ||
        label.EndsWith("(in chains)", StringComparison.Ordinal) || label.EndsWith("(joined your squad)", StringComparison.Ordinal);

    public enum AtlasSort { MapOrder, Alphabetical, NewFirst }

    public static readonly string[] SortNames = ["Map order", "A to Z", "New first"];

    public const string Pinned = "Pinned", Closed = "Closed";

    static string LinkKey(string line) => line.StartsWith("@@", StringComparison.Ordinal) && line.IndexOf('|') is > 2 and var bar ? line[2..bar] : "";
    static string LinkLabel(string line) => line.IndexOf('|') is > 2 and var bar ? line[(bar + 1)..] : line;

    /// <summary>The Atlas list arranged: finished business moved to a Closed section at the end, pinned rows copied to the top, only the rows
    /// near the squad when <paramref name="near"/> is given, each section sorted.</summary>
    public static List<ViewSection> Atlas(string list, AtlasSort sort, ISet<string>? pins = null, ISet<string>? near = null, Func<string, bool>? isNew = null)
    {
        var sections = Parse(list);
        var closed = new ViewSection(Closed, []);
        var pinned = new ViewSection(Pinned, []);
        var arranged = new List<ViewSection>();
        foreach (var section in sections)
        {
            var items = new List<ViewItem>();
            foreach (var item in section.Items)
            {
                string key = LinkKey(item.Head);
                if (near is not null && (key.Length == 0 || !near.Contains(key))) continue;
                if (key.Length > 0 && pins?.Contains(key) == true) pinned.Items.Add(item);
                if (key.Length > 0 && IsClosed(LinkLabel(item.Head))) closed.Items.Add(item);
                else items.Add(item);
            }
            if (items.Count > 0) arranged.Add(section with { Items = Sorted(items, sort, isNew) });
        }
        if (closed.Items.Count > 0) arranged.Add(closed with { Items = Sorted(closed.Items, sort, isNew) });
        if (pinned.Items.Count > 0) arranged.Insert(0, pinned with { Items = Sorted(pinned.Items, sort, isNew) });
        return arranged;
    }

    static List<ViewItem> Sorted(List<ViewItem> items, AtlasSort sort, Func<string, bool>? isNew) => sort switch
    {
        AtlasSort.Alphabetical => [.. items.OrderBy(i => LinkLabel(i.Head).TrimStart('?', ' '), StringComparer.OrdinalIgnoreCase)],
        AtlasSort.NewFirst when isNew is not null => [.. items.OrderBy(i => isNew(LinkKey(i.Head)) ? 0 : 1)],
        _ => items,
    };

    /// <summary>The Atlas sections that start open: the pinned rows, and any section of six rows or fewer, but never the closed ones.</summary>
    public static bool AtlasOpen(int index, ViewSection section) =>
        section.Title == Pinned || (section.Title != Closed && section.Items.Count <= 6);

    /// <summary>What marks an Atlas entry as changed: its row (a new fate, a visit, a new standing) and how many things the squad has heard
    /// of it. Not the whole page, whose "seen 3 hours ago" lines change all the time. FNV-1a, the same in every run.</summary>
    public static int Fingerprint(string label, string? page)
    {
        int heard = 0;
        if (page is not null)
            foreach (var line in page.Split('\n'))
                if (line.StartsWith('"')) heard++;
        uint hash = 2166136261;
        foreach (char c in $"{label}|{heard}") { hash ^= c; hash *= 16777619; }
        return (int)hash;
    }

    /// <summary>The (key, label) of each Atlas row.</summary>
    public static IEnumerable<(string Key, string Label)> Links(string list)
    {
        foreach (var raw in list.Split('\n'))
            if (LinkKey(raw.TrimEnd('\r')) is { Length: > 0 } key) yield return (key, LinkLabel(raw.TrimEnd('\r')));
    }

    /// <summary>Each Atlas row's label by key. A key listed twice keeps its first label: Kenshi has factions that share a name (several
    /// "Drifters"), and a repeated key once stopped the Atlas tab from drawing (Kalen, Steam comment 2026-12-19).</summary>
    public static Dictionary<string, string> LinkLabels(string list)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, label) in Links(list)) labels.TryAdd(key, label);
        return labels;
    }

    /// <summary>Other Atlas entries a page names (places, people, factions, rivals), in the order it names them, at most
    /// <paramref name="max"/>: the page's "See also".</summary>
    public static List<(string Key, string Name)> SeeAlso(string page, IEnumerable<string> keys, string self, int max = 8)
    {
        var found = new List<(int At, string Key, string Name)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        string selfName = self.Length > 2 ? self[2..] : self;
        foreach (var key in keys)
        {
            if (key == self || key.Length < 6 || key[1] != ':' || key[0] is not ('p' or 'w' or 'f' or 'r')) continue;
            string name = key[2..];
            if (name == selfName || !names.Add(name)) continue;
            if (WholeWord(page, name) is >= 0 and var at) found.Add((at, key, name));
        }
        return [.. found.OrderBy(f => f.At).Take(max).Select(f => (f.Key, f.Name))];
    }

    static int WholeWord(string text, string name)
    {
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            bool before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            int end = at + name.Length;
            bool after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after) return at;
        }
        return -1;
    }

    // ---- the members' table ----

    public sealed record MemberRow(string Name, int Kills, int Knockouts, int Fights, int FightsWon, int Downed, double Damage, double Km,
        string Key = "");

    public static readonly string[] Columns = ["Name", "Kills", "KOs", "Fights won", "Downed", "Damage", "Travelled"];

    public static string Cell(MemberRow r, int column) => column switch
    {
        0 => r.Name, 1 => $"{r.Kills}", 2 => $"{r.Knockouts}", 3 => $"{r.FightsWon} of {r.Fights}", 4 => $"{r.Downed}",
        5 => $"{r.Damage:0}", _ => $"{r.Km:0.0} km",
    };

    /// <summary>The members by a column: names A to Z, numbers highest first; <paramref name="flip"/> turns it round.</summary>
    public static List<MemberRow> Sort(IEnumerable<MemberRow> rows, int column, bool flip)
    {
        IOrderedEnumerable<MemberRow> sorted = column switch
        {
            1 => rows.OrderByDescending(r => r.Kills), 2 => rows.OrderByDescending(r => r.Knockouts),
            3 => rows.OrderByDescending(r => r.FightsWon), 4 => rows.OrderByDescending(r => r.Downed),
            5 => rows.OrderByDescending(r => r.Damage), 6 => rows.OrderByDescending(r => r.Km),
            _ => rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase),
        };
        var list = sorted.ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (flip) list.Reverse();
        return list;
    }
}
