using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LivingWasteland.MeitouMod;

// What people say, in the game's language: our dialogue lines, barks and the gossip the Atlas listens for. Each language is one file
// beside the DLL, `lines_<code>.json` (`lines_ru_RU.json`), an object from the exact English line, /TOKENS/ and all, to its translation.
// A line with no entry stays English. No file is read for English, so English play is unchanged.
public static class LineLanguage
{
    public const string Prefix = "lines_";
    static IReadOnlyDictionary<string, string> words = new Dictionary<string, string>();
    static int revision;

    /// <summary>The loaded language, or null for English and languages with no file.</summary>
    public static string? Language { get; private set; }

    /// <summary>Changes whenever <see cref="Load"/> or <see cref="Use"/> replaces the loaded language, so derived caches can refresh.</summary>
    internal static int Revision => revision;

    /// <summary>How many lines the loaded file translates (0 for none).</summary>
    public static int Count => words.Count;

    /// <summary>Reads the file for <paramref name="locale"/> from <paramref name="folder"/>: the exact code, else the first file of the same
    /// language part (`de` for `de_AT`). Returns the code read, or null when there is none or the locale is English.</summary>
    public static string? Load(string folder, string? locale)
    {
        revision++;
        words = new Dictionary<string, string>();
        Language = null;
        templates = null;
        lock (shown) shown.Clear();
        if (string.IsNullOrEmpty(locale) || Normalise(locale).StartsWith("en", StringComparison.Ordinal) || !Directory.Exists(folder))
            return null;
        string? path = Find(folder, locale);
        if (path is null) return null;
        words = Read(File.ReadAllText(path));
        Language = Path.GetFileNameWithoutExtension(path)[Prefix.Length..];
        return Language;
    }

    /// <summary>The file that serves <paramref name="locale"/>, or null.</summary>
    internal static string? Find(string folder, string locale)
    {
        string code = Normalise(locale);
        string language = code.Split('_', 2)[0];
        var files = Directory.GetFiles(folder, Prefix + "*.json").Order(StringComparer.Ordinal).ToList();
        return files.FirstOrDefault(f => Code(f) == code) ?? files.FirstOrDefault(f => Code(f).Split('_', 2)[0] == language);
    }

    /// <summary>The English-to-translation pairs of a file's text, blank translations left out.</summary>
    public static Dictionary<string, string> Read(string json)
    {
        var table = JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? [];
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (english, translated) in table)
            if (!string.IsNullOrWhiteSpace(english) && !string.IsNullOrWhiteSpace(translated)) result[english] = translated;
        return result;
    }

    /// <summary>Uses <paramref name="table"/> as the loaded language (tests).</summary>
    internal static void Use(IReadOnlyDictionary<string, string> table, string? language)
    {
        revision++;
        words = table;
        Language = language;
        templates = null;
        lock (shown) shown.Clear();
    }

    /// <summary>The translation of <paramref name="line"/>, matched exactly or with its outer spaces trimmed (kept), else the line.</summary>
    public static string Text(string line)
    {
        if (words.Count == 0 || string.IsNullOrEmpty(line)) return line;
        if (words.TryGetValue(line, out var exact)) return exact;
        string trimmed = line.Trim();
        if (trimmed.Length == line.Length || !words.TryGetValue(trimmed, out var inner)) return line;
        int start = line.IndexOf(trimmed, StringComparison.Ordinal);
        return line[..start] + inner + line[(start + trimmed.Length)..];
    }

    /// <summary>
    /// The translation of a text of one of our own records (string id ending <paramref name="own"/>), or null to keep the game's: other mods'
    /// records, and texts the lines files don't have.
    /// </summary>
    public static string? RecordText(string key, string text, string own)
    {
        if (!key.EndsWith(own, StringComparison.Ordinal) || text.Length == 0) return null;
        string translated = Text(text);
        return translated == text ? null : translated;
    }

    /// <summary>Every text of <paramref name="lines"/> through <see cref="Text"/>; the same list when nothing changes.</summary>
    public static IReadOnlyList<string> Texts(IReadOnlyList<string> lines)
    {
        if (words.Count == 0 || lines.Count == 0) return lines;
        string[]? changed = null;
        for (int i = 0; i < lines.Count; i++)
        {
            string t = Text(lines[i]);
            if (ReferenceEquals(t, lines[i]) || t == lines[i]) continue;
            changed ??= [.. lines];
            changed[i] = t;
        }
        return changed is null ? lines : changed;
    }

    /// <summary>A line built from a template with {0} holes: the template translated, then filled. A translation whose holes don't fit
    /// falls back to the English template.</summary>
    public static string Format(string template, params object?[] arguments)
    {
        string translated = Text(template);
        try { return string.Format(CultureInfo.CurrentCulture, translated, arguments); }
        catch (FormatException) when (!ReferenceEquals(translated, template))
        {
            return string.Format(CultureInfo.CurrentCulture, template, arguments);
        }
    }

    /// <summary>The template and, when it has one, its translation (the Atlas listens for both).</summary>
    public static IEnumerable<string> BothForms(string template)
    {
        yield return template;
        string t = Text(template);
        if (t != template) yield return t;
    }

    #region Shown text

    /// <summary>The most shown texts kept with their translations; the window and the panels ask for the same few every frame.</summary>
    const int ShownCache = 4096;

    /// <summary>How deep a hole's text is itself matched against the templates ("Day {0}, {1}: {2}" holding "{0} fell {1}").</summary>
    const int Depth = 3;

    /// <summary>A template must have at least this many letters outside its holes to be tried, so "{0}, {1}" or "{0} of {1}" never match.</summary>
    const int MinimumLetters = 3;

    static readonly Dictionary<string, string> shown = new(StringComparer.Ordinal);
    static List<Template>? templates;
    static readonly Regex Hole = new(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.CultureInvariant);

    /// <summary>A lines-file entry with {0} holes: the text the mod's code builds around names, places and numbers.</summary>
    sealed record Template(string English, string Translated, Regex Match, string Longest, int Letters, int[] Holes);

    /// <summary>
    /// A text the mod built in code, in the game's language: matched exactly first (<see cref="Text"/>), else against the entries with {0}
    /// holes, the one with the most fixed text winning, and the words in each hole (a place, a faction, another built line) translated the same
    /// way; numbers and names with no entry stay as they are. A text of several lines that matches no entry whole is done line by line.
    /// Display only: the mod keeps and reads its texts in English.
    /// </summary>
    public static string Shown(string text)
    {
        if (words.Count == 0 || string.IsNullOrEmpty(text)) return text;
        lock (shown)
            if (shown.TryGetValue(text, out var known)) return known;
        string result = Shown(text, Depth);
        lock (shown)
        {
            if (shown.Count >= ShownCache) shown.Clear();
            shown[text] = result;
        }
#if PLAYTEST
        if (result == text && text.Count(char.IsLetter) > 1) LwMod.Log($"no translation: {text.ReplaceLineEndings(" / ")}");
#endif
        return result;
    }

    /// <summary>Every text of <paramref name="lines"/> through <see cref="Shown(string)"/>.</summary>
    public static IReadOnlyList<string> ShownAll(IReadOnlyList<string> lines) =>
        words.Count == 0 || lines.Count == 0 ? lines : [.. lines.Select(line => Shown(line))];

    /// <summary>What a search box looks in for a text: the English and, when the player sees another, that too.</summary>
    public static string Searched(string text)
    {
        string seen = Shown(text);
        return seen == text ? text : text + " " + seen;
    }

    /// <summary>The interface catalogue's word for a text (UiLanguage.Text), for a heading the window frames ("-- The squad --").</summary>
    internal static Func<string, string>? Interface;

    static string Shown(string text, int depth)
    {
        string exact = Text(text);
        if (!ReferenceEquals(exact, text) && exact != text) return exact;
        if (Interface?.Invoke(text) is { } said && said != text) return said;
        // "the Headsman: 25 of the fallen finished off": a name we know, then its text. Before the templates, or "{0} of the fallen finished off" takes the name for its number
        if (depth > 0 && Pair.Match(text.Trim()) is { Success: true } named && words.TryGetValue(named.Groups["name"].Value, out var known))
            return text[..^text.TrimStart().Length] + $"{known}: {Shown(named.Groups["text"].Value, depth - 1)}";
        if (Matched(text, depth) is { } built) return built.Text;
        if (Framed(text, depth) is { } framed) return framed;
        if (depth > 0 && Joined(text, depth - 1) is { } joined) return joined;
        if (!text.Contains('\n')) return text;
        return string.Join("\n", text.Split('\n').Select(line => line.Length == 0 ? line : Shown(line, depth)).ToArray());
    }

    /// <summary>The window's own marks around a text: a section's "-- Places --", a fold's count "Places (3)", an earned title's "* ".</summary>
    static readonly Regex Frame = new(@"^(?<lead>\s*(?:-- |\* |[\u2013+]  )?)(?<text>.+?)(?<tail> --| \(\d+\))?$", RegexOptions.CultureInvariant);

    /// <summary>The text inside the window's marks translated, the marks kept; null when there are none or the inside has no entry.</summary>
    static string? Framed(string text, int depth)
    {
        if (Frame.Match(text) is not { Success: true } m || (m.Groups["lead"].Value.Trim().Length == 0 && !m.Groups["tail"].Success)) return null;
        string inside = m.Groups["text"].Value;
        string shown = Shown(inside, depth);
        return shown == inside ? null : m.Groups["lead"].Value + shown + m.Groups["tail"].Value;
    }

    static readonly Regex Aside = new(@"^(?<text>.+?)(?<gap> +)\((?<aside>.+)\)$", RegexOptions.CultureInvariant),
        Pair = new(@"^(?<name>[^:]+): (?<text>.+)$", RegexOptions.CultureInvariant),
        Pointer = new(@"^(?<text>.+)(?<mark>  [v^])$", RegexOptions.CultureInvariant);

    /// <summary>
    /// A row the window puts together from pieces, each translated by itself: counts with wide gaps ("Combat:   1 kill   2 fights"), an aside
    /// ("1 kill (1 leader, 1 named)"), a name and its text ("the Hard Hand: 75 kills"), a menu button's arrow. Null when no piece has a translation.
    /// </summary>
    static string? Joined(string text, int depth)
    {
        string result = text;
        string trimmed = text.Trim();
        if (trimmed.Contains("   ", StringComparison.Ordinal))
            result = text.Replace(trimmed, string.Join("   ", trimmed.Split("   ").Select(piece => piece.Length == 0 ? piece : Shown(piece, depth))), StringComparison.Ordinal);
        else if (text.Contains(" · ", StringComparison.Ordinal))
            result = string.Join(" · ", text.Split(" · ").Select(piece => Shown(piece, depth)));
        else if (Pointer.Match(text) is { Success: true } menu)
            result = Shown(menu.Groups["text"].Value, depth) + menu.Groups["mark"].Value;
        else if (Aside.Match(text) is { Success: true } a)
        {
            string aside = a.Groups["aside"].Value;
            var parts = aside.Split(", ");
            aside = parts.All(part => char.IsAsciiDigit(part.FirstOrDefault())) ? string.Join(", ", parts.Select(part => Shown(part, depth))) : Shown(aside, depth);
            result = $"{Shown(a.Groups["text"].Value, depth)}{a.Groups["gap"].Value}({aside})";
        }
        else if (Pair.Match(text) is { Success: true } p && Shown(p.Groups["name"].Value, depth) is var name && name != p.Groups["name"].Value)
            result = $"{name}: {Shown(p.Groups["text"].Value, depth)}";
        else if (text.LastIndexOf(", ", StringComparison.Ordinal) is > 0 and int comma && Text(text[(comma + 2)..]) is var told && told != text[(comma + 2)..])
            result = $"{Shown(text[..comma], depth)}, {told}";                           // "Borun Vahl, a roaming berserker"
        return result == text ? null : result;
    }

    /// <summary>A translated piece and how many of the English letters the catalogue covered (to pick between templates that all fit).</summary>
    readonly record struct Built(string Text, int Covered);

    /// <summary>
    /// The translation of the template that covers most of the text, filled with the hole texts, or null when none fits. Several templates can
    /// fit one text ("Day {0}, {1}: {2}" and "{0} fell {1}" both fit a History line): each is tried with its holes translated, and the one
    /// leaving the fewest English letters wins.
    /// </summary>
    static Built? Matched(string text, int depth)
    {
        if (depth <= 0) return null;
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return null;

        Built? best = null;
        int tried = 0;
        // a row of pieces set apart by wide gaps is done piece by piece (Joined), unless an entry has the gap itself: "{0} ({1} won, {2})" would
        // take "36 damage dealt   1 fight" for a name
        bool row = trimmed.Contains("   ", StringComparison.Ordinal);
        foreach (var t in Templates())
        {
            if (row && !t.English.Contains("   ", StringComparison.Ordinal)) continue;
            if (!trimmed.Contains(t.Longest, StringComparison.Ordinal) || Try(t, trimmed) is not { } m) continue;
            if (Fill(t, m, depth - 1) is not { } built) continue;
            if (best is not { } b || built.Covered > b.Covered) best = built;
            if (++tried == Candidates) break;
        }
        if (best is not { } found) return null;

        int start = text.IndexOf(trimmed, StringComparison.Ordinal);
        return found with { Text = text[..start] + found.Text + text[(start + trimmed.Length)..] };
    }

    /// <summary>How many fitting templates are weighed for one text, the most fixed letters first.</summary>
    const int Candidates = 6;

    static Match? Try(Template t, string text)
    {
        try
        {
            return t.Match.Match(text) is { Success: true } m ? m : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>A hole holds a name, a place or a number. One left with this many ordinary (lower-case) English words is a sentence with no
    /// translation, so the template fits by chance: "Guards its home in shifts, day and night." isn't "{0}, day {1}." The whole text stays English.</summary>
    const int ProseWords = 4;

    static int Ordinary(string piece) => piece.Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(word => char.IsAsciiLetterLower(word[0]));

    /// <summary>Whether a piece holds the end of one sentence and more, or is a short sentence itself: "Ruka is dead. The grudge", "Ruka is hunting you."</summary>
    static bool Sentence(string piece) =>
        piece.Contains(". ", StringComparison.Ordinal) || (piece.Length > 0 && ".!?".Contains(piece[^1]) && Ordinary(piece) >= 2);

    /// <summary>The translation with each {n} replaced by the translated text the English held there, or null when a hole holds a whole
    /// English sentence.</summary>
    static Built? Fill(Template t, Match m, int depth)
    {
        var pieces = new Dictionary<int, string>();
        int covered = t.Letters, ordinary = 0;                     // ordinary: English words left over in all the holes together
        for (int i = 0; i < t.Holes.Length; i++)
        {
            int hole = t.Holes[i];
            if (pieces.ContainsKey(hole)) continue;
            var piece = Piece(m.Groups[i + 1].Value, depth);
            if (piece.Covered == 0 && (Sentence(piece.Text) || (ordinary += Ordinary(piece.Text)) >= ProseWords)) return null;
            pieces[hole] = piece.Text;
            covered += piece.Covered;
        }
        string text = Hole.Replace(t.Translated, h =>
            pieces.TryGetValue(int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture), out var p) ? p : h.Value);
        return new Built(text, covered);
    }

    /// <summary>A hole's text translated: numbers kept, then an exact entry, then a template.</summary>
    static Built Piece(string piece, int depth)
    {
        if (piece.Length == 0 || double.TryParse(piece, NumberStyles.Any, CultureInfo.InvariantCulture, out _)) return new(piece, 0);
        string exact = Text(piece);
        if (exact != piece || words.ContainsKey(piece)) return new(exact, piece.Count(char.IsLetter));       // a name can be the same in both
        // KeepsakeText.Faction's "the", before a faction's name: English ("the Holy Nation") or already the game's own ("the Heilige Nation")
        if (piece.StartsWith("the ", StringComparison.Ordinal) && piece.Length > 4 && char.IsUpper(piece[4]))
        {
            string name = piece[4..];
            foreach (string known in new[] { "The " + name, name })
                if (Text(known) is var said && said != known) return new(said, name.Count(char.IsLetter));
            if (Matched(piece, depth) is null) return new(name, 0);
        }
        return Matched(piece, depth) ?? new(piece, 0);
    }

    /// <summary>The loaded file's templates, most fixed letters first (built once per language).</summary>
    static List<Template> Templates()
    {
        if (templates is { } ready) return ready;
        var list = new List<Template>();
        foreach (var (english, translated) in words)
            if (Build(english, translated) is { } t) list.Add(t);
        list.Sort((a, b) => b.Letters.CompareTo(a.Letters));
        templates = list;
        return list;
    }

    static Template? Build(string english, string translated)
    {
        var holes = Hole.Matches(english);
        if (holes.Count == 0) return null;
        var literals = Hole.Split(english).Where((_, i) => i % 2 == 0).ToArray();
        int letters = literals.Sum(l => l.Count(char.IsLetter));
        if (letters < MinimumLetters) return null;

        // a hole with a number's format ("{0:0} kills") only takes a number, so a short count never fits a sentence that happens to end the same way
        var pattern = new System.Text.StringBuilder("^");
        for (int i = 0; i < literals.Length; i++)
        {
            pattern.Append(Regex.Escape(literals[i]));
            if (i < holes.Count) pattern.Append(holes[i].Value.Contains(':') ? @"(-?\d[\d.,\s]*?)" : "(.*?)");
        }
        pattern.Append('$');
        string longest = literals.MaxBy(l => l.Length)!;
        int[] order = [.. holes.Select(h => int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture))];
        var regex = new Regex(pattern.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        return new Template(english, translated, regex, longest, letters, order);
    }

    #endregion

    static string Code(string path) => Normalise(Path.GetFileNameWithoutExtension(path)[Prefix.Length..]);

    static string Normalise(string code) => code.Replace('-', '_').ToLowerInvariant();
}
