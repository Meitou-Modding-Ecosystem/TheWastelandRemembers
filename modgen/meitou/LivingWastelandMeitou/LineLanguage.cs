using System.Globalization;
using System.Text.Json;

namespace LivingWasteland.MeitouMod;

// What people say, in the game's language: our dialogue lines, barks and the gossip the Atlas listens for. Each language is one file
// beside the DLL, `lines_<code>.json` (`lines_ru_RU.json`), an object from the exact English line, /TOKENS/ and all, to its translation.
// A line with no entry stays English. No file is read for English, so English play is unchanged.
public static class LineLanguage
{
    public const string Prefix = "lines_";
    static IReadOnlyDictionary<string, string> words = new Dictionary<string, string>();

    /// <summary>The loaded language, or null for English and languages with no file.</summary>
    public static string? Language { get; private set; }

    /// <summary>How many lines the loaded file translates (0 for none).</summary>
    public static int Count => words.Count;

    /// <summary>Reads the file for <paramref name="locale"/> from <paramref name="folder"/>: the exact code, else the first file of the same
    /// language part (`de` for `de_AT`). Returns the code read, or null when there is none or the locale is English.</summary>
    public static string? Load(string folder, string? locale)
    {
        words = new Dictionary<string, string>();
        Language = null;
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
        words = table;
        Language = language;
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

    static string Code(string path) => Normalise(Path.GetFileNameWithoutExtension(path)[Prefix.Length..]);

    static string Normalise(string code) => code.Replace('-', '_').ToLowerInvariant();
}
