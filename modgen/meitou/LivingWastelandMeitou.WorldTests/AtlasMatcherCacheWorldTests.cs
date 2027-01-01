using System.Reflection;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>The Atlas matcher is built from the table's templates and the loaded language's translations, and is shared across loads.</summary>
[Collection("settings")]
public sealed class AtlasMatcherCacheWorldTests
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string Subject = "Rennik Salt";
    const string Template = "The road to Squin is rough.";
    const string German = "Die Straße nach Squin ist rau.";

    static AtlasMatcher? MatcherOf(AtlasSystem atlas) =>
        (AtlasMatcher?)typeof(AtlasSystem).GetProperty("Matcher", Any)?.GetValue(atlas);

    static AtlasTable Table(string template = Template, string subject = Subject) => new(Lines: [[subject, template]]);

    [Fact]
    public void Two_loads_with_the_same_table_share_the_same_matcher()
    {
        var table = Table();
        var first = new AtlasSystem(table, null, null);
        var firstMatcher = MatcherOf(first);
        Assert.NotNull(firstMatcher);
        Assert.Equal(Subject, firstMatcher!.Match(Template));

        var second = new AtlasSystem(table, null, null);
        var secondMatcher = MatcherOf(second);
        Assert.Same(firstMatcher, secondMatcher);
        Assert.Equal(Subject, secondMatcher!.Match(Template));
    }

    [Fact]
    public void Prewarm_builds_the_matcher_for_the_next_load()
    {
        var table = Table();
        var prepare = typeof(AtlasSystem).GetMethod("Prepare", Any);
        Assert.NotNull(prepare);
        prepare!.Invoke(null, [table]);

        var atlas = new AtlasSystem(table, null, null);
        var matcher = MatcherOf(atlas);
        Assert.NotNull(matcher);
        Assert.Equal(Subject, matcher!.Match(Template));
    }

    [Fact]
    public void Different_tables_keep_their_own_matchers_and_rules()
    {
        const string OtherSubject = "Brin Salt";
        const string OtherTemplate = "The road to Admag is rough.";
        var first = MatcherOf(new AtlasSystem(Table(), null, null));
        var second = MatcherOf(new AtlasSystem(Table(OtherTemplate, OtherSubject), null, null));
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.Equal(Subject, first!.Match(Template));
        Assert.Null(first.Match(OtherTemplate));
        Assert.Equal(OtherSubject, second!.Match(OtherTemplate));
        Assert.Null(second.Match(Template));
    }

    [Fact]
    public void Changing_the_language_rebuilds_the_matcher_for_both_forms()
    {
        var table = Table();
        try
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
            var english = new AtlasSystem(table, null, null);
            var englishMatcher = MatcherOf(english);
            Assert.NotNull(englishMatcher);
            Assert.Equal(Subject, englishMatcher!.Match(Template));

            LineLanguage.Use(new Dictionary<string, string> { [Template] = German }, "de_DE");
            var german = new AtlasSystem(table, null, null);
            var germanMatcher = MatcherOf(german);
            Assert.NotNull(germanMatcher);
            Assert.NotSame(englishMatcher, germanMatcher);
            Assert.Same(germanMatcher, MatcherOf(english));
            Assert.Equal(Subject, germanMatcher!.Match(German));
            Assert.Equal(Subject, germanMatcher.Match(Template));
            Assert.Null(englishMatcher.Match(German));

            LineLanguage.Use(new Dictionary<string, string>(), null);
            var reset = MatcherOf(german);
            Assert.NotNull(reset);
            Assert.NotSame(germanMatcher, reset);
            Assert.Equal(Subject, reset!.Match(Template));
            Assert.Null(reset.Match(German));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void Loading_a_language_file_rebuilds_the_matcher()
    {
        var table = Table();
        var folder = Directory.CreateTempSubdirectory("lw-atlas-language-");
        try
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
            var english = MatcherOf(new AtlasSystem(table, null, null));
            Assert.NotNull(english);
            Assert.Equal(Subject, english!.Match(Template));

            File.WriteAllText(Path.Combine(folder.FullName, "lines_de_DE.json"),
                JsonSerializer.Serialize(new Dictionary<string, string> { [Template] = German }));
            Assert.Equal("de_DE", LineLanguage.Load(folder.FullName, "de_DE"));

            var german = MatcherOf(new AtlasSystem(table, null, null));
            Assert.NotNull(german);
            Assert.NotSame(english, german);
            Assert.Equal(Subject, german!.Match(German));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
            folder.Delete(recursive: true);
        }
    }
}
