using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

/// <summary>
/// Checks ui_locales.json, the interface catalogue UiLanguage reads: every Kenshi language is there with the same texts, each keeps the
/// English text's placeholders, and every text the code passes to UiLanguage or a [Setting] has an entry
/// or stands in modgen/locale/ui_waiting.json (new texts waiting for a translator, shown in English until then).
/// </summary>
public class UiLocalesTests
{
    /// <summary>
    /// Kenshi's languages other than English.
    /// </summary>
    static readonly string[] Languages = ["de_DE", "es_ES", "fr_FR", "it_IT", "ja_JP", "ko_KR", "pt_BR", "ru_RU", "uk_UA", "zh_CN"];

    /// <summary>
    /// A C# string literal (not verbatim or interpolated).
    /// </summary>
    static readonly Regex Literal = new("(?<![@$])\"((?:[^\"\\\\]|\\\\.)*)\"");

    /// <summary>
    /// A placeholder such as {0} or {1:N0}.
    /// </summary>
    static readonly Regex Hole = new(@"\{\d+(?::[^}]*)?\}");

    [Fact]
    public void Every_language_has_the_same_texts_without_blanks()
    {
        var catalogue = Catalogue();
        var first = catalogue[Languages[0]].Keys.Order().ToList();

        foreach (string language in Languages)
        {
            Assert.True(catalogue.ContainsKey(language), language);
            Assert.Equal(first, catalogue[language].Keys.Order().ToList());
            Assert.All(catalogue[language], pair => Assert.False(string.IsNullOrWhiteSpace(pair.Value), $"{language}: {pair.Key}"));
        }
    }

    [Fact]
    public void Translations_keep_the_placeholders_and_use_no_dashes_or_semicolons()
    {
        foreach (var (language, texts) in Catalogue().Where(pair => Languages.Contains(pair.Key)))
            foreach (var (english, text) in texts)
            {
                Assert.True(Holes(english).SetEquals(Holes(text)), $"{language} placeholders: {english}");
                Assert.False(Regex.IsMatch(text, "[\u2014\u2013;\uFF1B]"), $"{language} punctuation: {text}");
            }
    }

    [Fact]
    public void Every_text_given_to_UiLanguage_or_a_setting_is_translated()
    {
        var texts = Catalogue()[Languages[0]];
        var source = SourceTexts().ToList();
        Assert.True(source.Count > 200, $"only {source.Count} texts found in the source");
        var waiting = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Path.Combine(ModFolder(), "..", "..", "locale", "ui_waiting.json")))!;
        Assert.Empty(source.Where(text => !texts.ContainsKey(text) && !waiting.Contains(text)));
        Assert.Empty(waiting.Where(text => texts.ContainsKey(text) || !source.Contains(text)));     // translated or gone: take it off the list
    }

    static HashSet<string> Holes(string text) => Hole.Matches(text).Select(m => m.Value).ToHashSet();

    static Dictionary<string, Dictionary<string, string>> Catalogue() =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(Path.Combine(ModFolder(), "ui_locales.json")))!;

    /// <summary>
    /// The literal first arguments of UiLanguage.Text and UiLanguage.Format, and every literal inside a [Setting(...)].
    /// </summary>
    static IEnumerable<string> SourceTexts()
    {
        foreach (string file in Directory.GetFiles(ModFolder(), "*.cs"))
        {
            string source = File.ReadAllText(file);
            foreach (Match call in Regex.Matches(source, "UiLanguage\\.(?:Text|Format)\\(\\s*(\"(?:[^\"\\\\]|\\\\.)*\")\\s*[,)]"))
                yield return Unescape(call.Groups[1].Value);
            foreach (Match setting in Regex.Matches(source, @"\[Setting\((?:[^""\]]|""(?:[^""\\]|\\.)*"")*\)\]"))
                foreach (Match literal in Literal.Matches(setting.Value))
                    if (literal.Groups[1].Value.Trim().Length > 0) yield return Unescape(literal.Value);
        }
    }

    static string Unescape(string literal) => JsonSerializer.Deserialize<string>(literal)!;

    internal static string ModFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "LivingWastelandMeitou", "ui_locales.json"))) return Path.Combine(d.FullName, "LivingWastelandMeitou");
        throw new FileNotFoundException("ui_locales.json");
    }
}
