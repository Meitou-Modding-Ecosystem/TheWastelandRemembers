using LivingWasteland.MeitouMod;
using Xunit;

[Collection("line language")]
public class LineLanguageTests
{
    [Fact]
    public void A_language_file_is_found_by_exact_code_then_by_language_and_english_reads_none()
    {
        var folder = Directory.CreateTempSubdirectory("twr-lines-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "lines_de_DE.json"), """{"Hello, /PLAYERNAME/.": "Hallo, /PLAYERNAME/.", "Blank": ""}""");
            File.WriteAllText(Path.Combine(folder.FullName, "lines_pt_BR.json"), """{"Hello": "Olá"}""");

            Assert.Equal("de_DE", LineLanguage.Load(folder.FullName, "de-de"));
            Assert.Equal("Hallo, /PLAYERNAME/.", LineLanguage.Text("Hello, /PLAYERNAME/."));
            Assert.Equal("Blank", LineLanguage.Text("Blank"));
            Assert.Equal("pt_BR", LineLanguage.Load(folder.FullName, "pt_PT"));
            Assert.Null(LineLanguage.Load(folder.FullName, "en_GB"));
            Assert.Equal("Hello", LineLanguage.Text("Hello"));
            Assert.Null(LineLanguage.Load(folder.FullName, "ru_RU"));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Lines_keep_their_outer_spaces_and_untranslated_lists_stay_the_same_object()
    {
        LineLanguage.Use(new Dictionary<string, string> { ["Go well."] = "Ступай с миром.", ["{0} owes you."] = "{0} тебе должен." }, "ru_RU");
        try
        {
            Assert.Equal(" Ступай с миром. ", LineLanguage.Text(" Go well. "));
            IReadOnlyList<string> none = ["Unknown line"];
            Assert.Same(none, LineLanguage.Texts(none));
            Assert.Equal(["Ступай с миром.", "Unknown line"], LineLanguage.Texts(["Go well.", "Unknown line"]));
            Assert.Equal("Rusty тебе должен.", LineLanguage.Format("{0} owes you.", "Rusty"));
            Assert.Equal(["Go well.", "Ступай с миром."], LineLanguage.BothForms("Go well."));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void Only_our_own_records_texts_are_translated()
    {
        LineLanguage.Use(new Dictionary<string, string> { ["Okran's Token"] = "Знак Окрана" }, "ru_RU");
        try
        {
            Assert.Equal("Знак Окрана", LineLanguage.RecordText("4400-LivingWasteland.mod", "Okran's Token", "-LivingWasteland.mod"));
            Assert.Null(LineLanguage.RecordText("4400-rebirth.mod", "Okran's Token", "-LivingWasteland.mod"));
            Assert.Null(LineLanguage.RecordText("4401-LivingWasteland.mod", "Unknown item", "-LivingWasteland.mod"));
            Assert.Null(LineLanguage.RecordText("4402-LivingWasteland.mod", "", "-LivingWasteland.mod"));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void A_translation_with_broken_holes_falls_back_to_the_english_template()
    {
        LineLanguage.Use(new Dictionary<string, string> { ["{0} owes you {1} cats."] = "{0} тебе должен {2}." }, "ru_RU");
        try
        {
            Assert.Equal("Rusty owes you 5 cats.", LineLanguage.Format("{0} owes you {1} cats.", "Rusty", 5));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void Built_lines_are_matched_to_their_templates_with_places_and_lines_inside_translated()
    {
        LineLanguage.Use(new Dictionary<string, string>
        {
            ["Day {0}, {1}: {2}"] = "Tag {0}, {1}: {2}",
            ["{0} fell {1}"] = "{0} fiel {1}",
            ["{0} fell {1}, killed by {2}"] = "{0} fiel {1}, getötet von {2}",
            ["at Squin"] = "in Squin",
            ["Squin"] = "Squin",
            ["{0} kills in {1} days with the squad."] = "{0} Kills in {1} Tagen beim Trupp.",
            ["Word on the road: {0}"] = "Unterwegs hört man: {0}",
            ["{0}, {1}"] = "{0} und {1}",
            ["Go well."] = "Mach's gut.",
        }, "de_DE");
        try
        {
            Assert.Equal("Tag 3, Squin: Beep fiel in Squin", LineLanguage.Shown("Day 3, Squin: Beep fell at Squin"));
            Assert.Equal("Beep fiel in Squin, getötet von Hob", LineLanguage.Shown("Beep fell at Squin, killed by Hob"));
            Assert.Equal("12 Kills in 4 Tagen beim Trupp.", LineLanguage.Shown("12 kills in 4 days with the squad."));
            Assert.Equal("Unterwegs hört man: Mach's gut.", LineLanguage.Shown("Word on the road: Go well."));
            Assert.Equal("  Beep fiel in Squin\nMach's gut.", LineLanguage.Shown("  Beep fell at Squin\nGo well."));
            Assert.Equal("Hob, Beep", LineLanguage.Shown("Hob, Beep"));
            Assert.Equal("Something else entirely", LineLanguage.Shown("Something else entirely"));
            Assert.Equal(["Mach's gut.", "Hob"], LineLanguage.ShownAll(["Go well.", "Hob"]));
            Assert.Equal("-- Mach's gut. --", LineLanguage.Shown("-- Go well. --"));
            Assert.Equal("Mach's gut. (3)", LineLanguage.Shown("Go well. (3)"));
            Assert.Equal("* Mach's gut.", LineLanguage.Shown("* Go well."));
            Assert.Equal("-- Hob --", LineLanguage.Shown("-- Hob --"));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void English_play_shows_built_lines_unchanged()
    {
        LineLanguage.Use(new Dictionary<string, string>(), null);
        const string line = "Day 3, Squin: Beep fell at Squin";
        Assert.Same(line, LineLanguage.Shown(line));
    }
}
