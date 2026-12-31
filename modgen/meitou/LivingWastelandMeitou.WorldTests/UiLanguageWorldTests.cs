using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Content;
using Meitou.Simulation;
using System.Text.Json;
using Meitou.Modding;
using Xunit;

[Collection("settings")]
public sealed class UiLanguageWorldTests
{
    [Fact]
    public void Exact_locale_wins_and_missing_labels_fall_back_to_language_then_english()
    {
        var loader = typeof(LwMod).Assembly.GetType("LivingWasteland.MeitouMod.UiLanguage");
        Assert.NotNull(loader);
        var read = loader.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(read);
        const string text = """
            {
              "de": { "Squad record": "Truppakte", "Titles": "Titel", "Fallen": "Gefallene" },
              "de_DE": { "Squad record": "Truppchronik", "Titles": "" },
              "es": { "Fallen": "Caídos" }
            }
            """;
        var exact = Assert.IsType<Dictionary<string, string>>(read.Invoke(null, [text, "DE-de"]));
        Assert.Equal("Truppchronik", exact["Squad record"]);
        Assert.Equal("Titel", exact["Titles"]);
        Assert.Equal("Gefallene", exact["Fallen"]);
        Assert.False(exact.ContainsKey("History"));
        Assert.Empty(Assert.IsType<Dictionary<string, string>>(read.Invoke(null, [text, "en_GB"])));
    }

    [SkippableFact]
    public void A_real_mod_context_registers_the_shared_catalogue_when_supported()
    {
        var translate = typeof(ModContext).GetMethod("Tr", [typeof(string)]);
        var locale = typeof(ModContext).GetProperty("Language");
        if (translate is null || locale is null) throw new SkipException("can't run here: translate is null || locale is null");
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var create = Assert.Single(typeof(ModContext).GetConstructors(all));
        var parameters = create.GetParameters();
        var load = Assert.Single(parameters[0].ParameterType.GetConstructors(all));
        var data = W.Data([]);
        var folder = Directory.CreateTempSubdirectory("twr-locale-");
        var info = new ModInfo("twr-locale-test", Path.Combine(folder.FullName, "locale-test.mod"), default);
        var manifest = new CodeModManifest("twr-locale-test", 2, ["test.dll"], typeof(LwMod).FullName!);
        var loaded = load.Invoke([info, manifest]);
        var registry = Activator.CreateInstance(parameters[1].ParameterType, nonPublic: true);
        var context = W.NewContext(create, loaded, registry, data.Db, data, (Func<World?>)(() => null), null);
        var catalogue = new Dictionary<string, Dictionary<string, string>>
        {
            [(string)locale.GetValue(context)!] = new()
            {
                ["Wasteland Remembers: squad record"] = "Fixture caption",
                ["Melee Defence"] = "Fixture skill",
                ["Lighter checks"] = "Fixture light",
                ["Off in Settings"] = "Fixture off",
                ["History"] = "Fixture chronicle history",
                ["Nothing much, these days."] = "Fixture news",
                ["Quiet, lately."] = "Fixture news",
                ["Haven't heard a thing."] = "Fixture news",
                ["Same as ever."] = "Fixture news",
                ["{0:N0} cats (base)"] = "Base cats: {0:N0}",
                ["Report to {0}"] = "{0} takes the report",
                ["Lost the item? Ask an eligible giver for another."] = "Fixture replacement instructions",
                ["{0}   {1} {2}"] = "{2} in {1} for {0}",
                ["{0} earned a title"] = "{malformed}",
            }
        };
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, UiLanguage.FileName), JsonSerializer.Serialize(catalogue));
            UiLanguage.Register(context);
            Assert.Equal("Fixture caption", UiLanguage.Text("Wasteland Remembers: squad record"));
            Assert.Equal("Fixture caption", translate.Invoke(context, ["Wasteland Remembers: squad record"]));
            Assert.Equal("English fallback", UiLanguage.Text("English fallback"));
            const string job = "Quest fixture";
            var priorJobs = JobsPage.Details;
            try
            {
                JobsPage.Details = new Dictionary<string, JobDetails>
                {
                    [job] = new("Sealed Note", null, 200, ["Mongrel"], [["Mongrel"]], Replacement: true),
                };
                using var world = W.World();
                var core = LwState.For(world).Core;
                var delivery = JobsPage.Row(world, core, job, 1);
                Assert.Equal("Base cats: 200", delivery.Pay);
                Assert.Equal("Fixture replacement instructions", delivery.Replacement);
                Assert.Equal("Mongrel takes the report", JobsPage.Row(world, core, job, 2).Destination);
            }
            finally { JobsPage.Details = priorJobs; }
            var priorChronicle = (LwMod.Settings.ChronicleChapters, RecordHost.Chronicle);
            try
            {
                LwMod.Settings.ChronicleChapters = true;
                RecordHost.Chronicle = [("History", "Fixture squadmate")];
                var chronicle = StatsUi.ChronicleHtml();
                Assert.Contains("<h2>Fixture chronicle history</h2>", chronicle);
                Assert.Contains("<h2>History</h2><div class=\"lines\">Fixture squadmate</div>", chronicle);
            }
            finally { (LwMod.Settings.ChronicleChapters, RecordHost.Chronicle) = priorChronicle; }
            var news = new NewsSystem(null);
            using (var world = W.World(news))
            {
                var speaker = W.Spawn(world, "Local", W.Bandits, default);
                var priorLog = LwMod.Log;
                var lines = new List<string>();
                try
                {
                    LwMod.Log = lines.Add;
                    world.RunTicks(2);
                    news.AnswerAsk(world, speaker);
                    Assert.Contains("ask for news: Local said \"Fixture news\"", lines);
                }
                finally { LwMod.Log = priorLog; }
            }
            bool lighter = LwMod.Settings.LighterChecks;
            try
            {
                LwMod.Settings.LighterChecks = false;
                using var world = W.World();
                ActiveFeatures.Publish(world);
                Assert.Contains("Fixture light · Fixture off", ActiveFeatures.Lines());
            }
            finally
            {
                ActiveFeatures.Clear();
                LwMod.Settings.LighterChecks = lighter;
            }
            var skill = typeof(Notices).GetMethod("SkillLine", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(skill);
            Assert.Equal("12 in Fixture skill for Beep", skill.Invoke(null, ["Beep", "Melee Defence", 12]));
            var format = typeof(UiLanguage).GetMethod("Format", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(format);
            Assert.Equal("Beep earned a title", format.Invoke(null, ["{0} earned a title", new object?[] { "Beep" }]));
        }
        finally
        {
            folder.Delete(recursive: true);
            UiLanguage.Register(context);
        }
    }
}
