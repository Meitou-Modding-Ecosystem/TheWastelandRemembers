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
    public void A_damaged_file_leaves_every_line_english()
    {
        var folder = Directory.CreateTempSubdirectory("twr-lines-");
        try
        {
            LineLanguage.Use(new Dictionary<string, string> { ["Hello"] = "Hallo" }, "de_DE");
            File.WriteAllText(Path.Combine(folder.FullName, "lines_ru_RU.json"), """{"Hello": "При""");
            Assert.ThrowsAny<System.Text.Json.JsonException>(() => LineLanguage.Load(folder.FullName, "ru_RU"));
            Assert.Null(LineLanguage.Language);
            Assert.Equal("Hello", LineLanguage.Text("Hello"));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
            folder.Delete(recursive: true);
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
    public void A_search_finds_a_line_by_the_words_the_player_sees_or_the_english()
    {
        LineLanguage.Use(new Dictionary<string, string> { ["{0} fell at {1}"] = "{0} fiel in {1}", ["People"] = "Leute" }, "de_DE");
        try
        {
            var sections = new List<ViewSection> { new("People", [new ViewItem("Beep fell at Squin", []), new ViewItem("Hob", [])]) };
            Assert.Single(Assert.Single(RecordView.Search(sections, "fiel")).Items);
            Assert.Single(Assert.Single(RecordView.Search(sections, "fell")).Items);
            Assert.Equal(2, Assert.Single(RecordView.Search(sections, "leute")).Items.Count);
            Assert.Empty(RecordView.Search(sections, "nichts"));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void Two_sentences_are_not_taken_for_a_name_and_a_factions_the_goes()
    {
        LineLanguage.Use(new Dictionary<string, string>
        {
            ["{0} died {1}."] = "{0} starb {1}.", ["Word on the road: {0}"] = "Man hört: {0}", ["{0} is now held by {1}."] = "{0} wird jetzt von {1} gehalten.",
            ["The Holy Nation"] = "Die Heilige Nation", ["Dust Bandits"] = "Staubbanditen",
        }, "de_DE");
        try
        {
            foreach (string whole in new[] { "Ruka is dead. The grudge died with them.", "Word on the road: Ruka is hunting you." })
                Assert.Equal(whole, LineLanguage.Shown(whole));
            Assert.Equal("Hub wird jetzt von Die Heilige Nation gehalten.", LineLanguage.Shown("Hub is now held by the Holy Nation."));
            Assert.Equal("Hub wird jetzt von Staubbanditen gehalten.", LineLanguage.Shown("Hub is now held by the Dust Bandits."));
            Assert.Equal("Hub wird jetzt von Heilige Nation gehalten.", LineLanguage.Shown("Hub is now held by the Heilige Nation."));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void A_sentence_with_no_translation_is_not_half_translated_by_a_template_that_fits_by_chance()
    {
        LineLanguage.Use(new Dictionary<string, string> { ["{0}, day {1}."] = "{0}, Tag {1}.", ["{0} was hired by {1}."] = "{1} hat {0} angeheuert." }, "de_DE");
        try
        {
            const string role = "Guards its home in shifts, day and night.";
            Assert.Equal(role, LineLanguage.Shown(role));
            Assert.Equal("Hollin of the Red Hand, Tag 4.", LineLanguage.Shown("Hollin of the Red Hand, day 4."));
            Assert.Equal("Squin hat Mora, Hob, Beep, Ruka and Oren angeheuert.", LineLanguage.Shown("Mora, Hob, Beep, Ruka and Oren was hired by Squin."));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    /// <summary>
    /// Rows and labels of the Squad record that came out half English in some languages, or with a page's numbers mixed up ("第1/页2"), in the
    /// pictures of 2026-12-27: no English word is left in any shipped file, and both page numbers stand where the language wants them.
    /// </summary>
    [Theory]
    [InlineData("de_DE")] [InlineData("es_ES")] [InlineData("fr_FR")] [InlineData("it_IT")] [InlineData("ja_JP")]
    [InlineData("ko_KR")] [InlineData("pt_BR")] [InlineData("ru_RU")] [InlineData("uk_UA")] [InlineData("zh_CN")]
    public void Every_language_shows_its_counts_and_pages(string lang)
    {
        string file = Path.Combine(UiLocalesTests.ModFolder(), $"lines_{lang}.json");
        LineLanguage.Use(LineLanguage.Read(File.ReadAllText(file)), lang);
        try
        {
            foreach (string row in new[] { "Combat:   36 damage dealt   1 fight (1 won, 0 last stands)", "Combat:   7 damage dealt   1 fight (1 won, 1 last stand)" })
                Assert.DoesNotMatch("fight|\\bwon|last stand|dealt", LineLanguage.Shown(row));
            string page = LineLanguage.Shown("page 1 of 2");
            if (lang != "fr_FR") Assert.DoesNotContain("page 1", page);
            Assert.Matches("(1.+2|2.+1)[^12]*$", page);
            if (lang == "zh_CN") Assert.Equal("第1/2页", page);
        }
        finally { LineLanguage.Use(new Dictionary<string, string>(), null); }
    }

    /// <summary>
    /// The Squad record's rows as a Spanish game drew them on the bench, 2026-12-27: these stayed English although their pieces had translations.
    /// The table is the shipped Spanish file.
    /// </summary>
    [Theory]
    [InlineData("Combat:   1 kill (1 leader, 1 named)   36 damage dealt   2 fights (1 won, 0 last stands)",
        "Combate:   1 muerte (1 líder, 1 con nombre)   36 de daño causado   2 combates (1 ganados, 0 últimas resistencias)")]
    [InlineData("Travel:   walked 3.4 km", "Viajes:   recorrió 3.4 km a pie")]
    [InlineData("  the Hard Hand: 75 kills", "  la Mano Dura: 75 muertes")]
    [InlineData("  the Headsman: 25 of the fallen finished off", "  el Verdugo: 25 caídos rematados")]
    [InlineData("  Narko: kill Holy Lord Phoenix", "  Narko: matar a Santo Señor Fénix")]
    [InlineData("Since you last looked: 17 Atlas entries new or changed.", "Desde la última vez que miraste: 17 entradas del Atlas nuevas o cambiadas.")]
    [InlineData("–  Day 1 (3)", "–  Día 1 (3)")]
    [InlineData("-- Members --", "-- Miembros --")]
    [InlineData("Everyone  v", "Todos  v")]
    [InlineData("Sort: Map order", "Orden: Orden del mapa")]
    [InlineData("Borun Vahl, a roaming berserker", "Borun Vahl, un berserker errante")]
    [InlineData("Paga: 6,000 cats (base) · Shek Kingdom", "Paga: 6,000 cats (base) · Reino Shek")]
    [InlineData("Hobbs talks about many kills", "Hobbs talks about many kills")]            // a count's phrase needs a count
    [InlineData("Ruka: gone, they say", "Ruka: gone, they say")]
    public void Rows_put_together_from_pieces_are_translated_piece_by_piece(string english, string spanish)
    {
        string file = Path.Combine(UiLocalesTests.ModFolder(), "lines_es_ES.json");
        LineLanguage.Use(LineLanguage.Read(File.ReadAllText(file)), "es_ES");
        try
        {
            Assert.Equal(spanish, LineLanguage.Shown(english));
        }
        finally
        {
            LineLanguage.Use(new Dictionary<string, string>(), null);
        }
    }

    [Fact]
    public void A_job_too_long_for_its_line_takes_two()
    {
        const string job = "Mister Tuppence ist tot, und nicht durch deine Hand. Jetzt bringt nur noch die Leiche Geld, also bring sie her oder lass den Auftrag fallen";
        Assert.Single(TextWrap.Lines(job, TextWrap.Letters(job, 640, 646), 2));
        var lines = TextWrap.Lines(job, TextWrap.Letters(job, 660, 646), 2);
        Assert.Equal(2, lines.Count);
        Assert.Equal(job, string.Join(" ", lines));
    }

    /// <summary>Seen in a picture of the record: "12 limbs cut off 2566 damage dealt", its gaps gone because the line's end had gone to the next row.</summary>
    [Fact]
    public void A_wrapped_row_keeps_the_gaps_between_its_parts()
    {
        const string row = "Combat:   20 kills (4 leaders)   30 knockouts   12 limbs cut off   2566 damage dealt";
        Assert.Equal(["Combat:   20 kills (4 leaders)   30 knockouts   12 limbs cut off", "2566 damage dealt"], TextWrap.Lines(row, 70, 3));
        Assert.Equal([row], TextWrap.Lines(row, 90, 3));
        Assert.Equal(["a b", "c"], TextWrap.Lines(" a b     c ", 5, 3));
    }

    [Fact]
    public void A_tab_with_a_long_name_takes_room_from_the_short_ones()
    {
        Assert.Equal([100f, 100, 100], TextWrap.Shares([10, 20, 30], 300));                      // everything fits: even, as before
        var shares = TextWrap.Shares([40, 60, 160], 300);
        Assert.Equal(160, shares[2]);
        Assert.Equal(300, shares.Sum(), 2);
        Assert.True(shares[0] >= 40 && shares[1] >= 60);
        Assert.Equal([50f, 100, 150], TextWrap.Shares([100, 200, 300], 300));                    // too long for the row: all give up the same part
    }

    [Theory]
    [InlineData(50, 100, 1)]
    [InlineData(100, 100, 0.9f)]        // a little air each side
    [InlineData(400, 100, 0.6f)]        // no smaller than this: unreadable otherwise
    [InlineData(0, 100, 1)]             // a Meitou that can't measure
    public void A_buttons_letters_shrink_until_the_text_fits(float text, float width, float scale) =>
        Assert.Equal(scale, TextWrap.FitScale(text, width), 3);

    [Fact]
    public void English_play_shows_built_lines_unchanged()
    {
        LineLanguage.Use(new Dictionary<string, string>(), null);
        const string line = "Day 3, Squin: Beep fell at Squin";
        Assert.Same(line, LineLanguage.Shown(line));
    }
}
