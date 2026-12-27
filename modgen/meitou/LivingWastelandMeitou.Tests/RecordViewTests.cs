using LivingWasteland.MeitouMod;
using Xunit;

// The squad record window's view of its text (RecordView.cs): a long game (100 days, an Atlas of 25 pages) should stay easy to get round.
public sealed class RecordViewTests
{
    const string AtlasList = """
        -- Places --
        @@p:Squin|Squin  (visited, Border Zone)
        @@p:The Hub|The Hub  (visited, Border Zone)
        @@p:Admag|Admag  (on your map, The Great Desert)

        -- Rivals --
        @@r:Grit|Grit (out looking for your squad)
        @@r:Shale|Shale (dead)

        -- People --
        @@w:Tinfist|Tinfist, leader of the Anti-Slavers
        @@w:Lord Phoenix|Lord Phoenix, Holy Lord, dead
        @@w:Ripper|? Ripper, someone talked about
        """;

    static List<ViewRow> Rows(string text, ViewOptions? options = null) => RecordView.Rows(RecordView.Parse(text), options ?? new ViewOptions());

    [Fact]
    public void A_search_keeps_matching_rows_under_their_section_and_whole_sections_by_title()
    {
        var rows = RecordView.Rows(RecordView.Parse(AtlasList), new ViewOptions { Query = "hub" });
        Assert.Equal(["-- Places --", "The Hub  (visited, Border Zone)"], rows.Select(r => r.Text));

        var people = RecordView.Rows(RecordView.Parse(AtlasList), new ViewOptions { Query = "people" });
        Assert.Equal(4, people.Count);

        // words may be split between the section and the row, and a link's key counts
        Assert.Single(RecordView.Rows(RecordView.Parse(AtlasList), new ViewOptions { Query = "rivals grit" }), r => r.Kind == RowKind.Link);
        Assert.Empty(RecordView.Rows(RecordView.Parse(AtlasList), new ViewOptions { Query = "nowhere" }));
    }

    [Fact]
    public void A_section_with_nothing_yet_counts_none()
    {
        var rows = Rows("-- Places --\nNo places yet.\n\n-- Factions --\n@@f:Drifters|Drifters  (neutral)", new ViewOptions { Foldable = true });
        Assert.Equal(["Places (0)", "Factions (1)"], rows.Where(r => r.Kind == RowKind.Fold).Select(r => r.Text));
    }

    [Fact]
    public void Folded_sections_show_a_header_with_a_count_and_a_search_opens_them()
    {
        var shut = new ViewOptions { Foldable = true, DefaultOpen = (_, _) => false };
        var rows = Rows(AtlasList, shut);
        Assert.Equal(["Places (3)", "Rivals (2)", "People (3)"], rows.Where(r => r.Kind == RowKind.Fold).Select(r => r.Text));
        Assert.DoesNotContain(rows, r => r.Kind == RowKind.Link);

        var opened = Rows(AtlasList, new ViewOptions { Foldable = true, DefaultOpen = (_, _) => false, Folds = new Dictionary<string, bool> { ["Rivals"] = true } });
        Assert.Equal(2, opened.Count(r => r.Kind == RowKind.Link));

        var searched = Rows(AtlasList, new ViewOptions { Foldable = true, DefaultOpen = (_, _) => false, Query = "squin" });
        Assert.Contains(searched, r => r.Kind == RowKind.Link && r.Key == "p:Squin");
    }

    [Fact]
    public void The_Atlas_moves_finished_business_to_Closed_and_copies_pins_to_the_top()
    {
        var sections = RecordView.Atlas(AtlasList, RecordView.AtlasSort.MapOrder, pins: new HashSet<string> { "p:Admag" });
        Assert.Equal([RecordView.Pinned, "Places", "Rivals", "People", RecordView.Closed], sections.Select(s => s.Title));
        Assert.Equal(["@@r:Shale|Shale (dead)", "@@w:Lord Phoenix|Lord Phoenix, Holy Lord, dead"], sections[^1].Items.Select(i => i.Head));
        Assert.Contains(sections[2].Items, i => i.Head.StartsWith("@@r:Grit"));
        Assert.Contains(sections[1].Items, i => i.Head.StartsWith("@@p:Admag"));       // a pin is a copy: the row stays in its place too

        // Closed starts shut, a long section starts shut, a short one and the pins start open
        Assert.False(RecordView.AtlasOpen(0, sections[^1]));
        Assert.True(RecordView.AtlasOpen(0, sections[0]));
        Assert.False(RecordView.AtlasOpen(0, new ViewSection("Places", [.. Enumerable.Range(0, 7).Select(i => new ViewItem($"@@p:{i}|{i}", []))])));
    }

    [Theory]
    [InlineData("Tinfist, leader of the Anti-Slavers", false)]
    [InlineData("Lord Phoenix, Holy Lord, dead", true)]
    [InlineData("Ugly Bob, outlaw, killed by your squad", true)]
    [InlineData("Ugly Bob, outlaw, taken by your squad, in chains", true)]
    [InlineData("Grit (dead)", true)]
    [InlineData("Grit (joined your squad)", true)]
    [InlineData("Grit (licking their wounds)", false)]
    [InlineData("Deadcat  (visited, The Swamp)", false)]
    public void Finished_business_is_known_by_its_row(string label, bool closed) => Assert.Equal(closed, RecordView.IsClosed(label));

    [Fact]
    public void Near_you_keeps_only_the_rows_near_the_squad()
    {
        var sections = RecordView.Atlas(AtlasList, RecordView.AtlasSort.MapOrder, near: new HashSet<string> { "p:Squin", "w:Tinfist" });
        Assert.Equal(["@@p:Squin|Squin  (visited, Border Zone)", "@@w:Tinfist|Tinfist, leader of the Anti-Slavers"],
            sections.SelectMany(s => s.Items).Select(i => i.Head));
    }

    [Fact]
    public void Sorting_A_to_Z_ignores_the_question_mark_of_someone_only_talked_about_and_new_first_puts_new_rows_first()
    {
        var az = RecordView.Atlas(AtlasList, RecordView.AtlasSort.Alphabetical).Single(s => s.Title == "People");
        Assert.Equal(["@@w:Ripper|? Ripper, someone talked about", "@@w:Tinfist|Tinfist, leader of the Anti-Slavers"], az.Items.Select(i => i.Head));
        var fresh = RecordView.Atlas(AtlasList, RecordView.AtlasSort.NewFirst, isNew: k => k == "p:Admag").Single(s => s.Title == "Places");
        Assert.Equal("@@p:Admag|Admag  (on your map, The Great Desert)", fresh.Items[0].Head);
    }

    [Fact]
    public void Links_carry_their_new_and_pinned_marks()
    {
        var rows = Rows(AtlasList, new ViewOptions { IsNew = k => k == "w:Ripper", IsPinned = k => k == "p:Squin" });
        Assert.True(rows.Single(r => r.Key == "w:Ripper").New);
        Assert.True(rows.Single(r => r.Key == "p:Squin").Pinned);
        Assert.False(rows.Single(r => r.Key == "p:Admag").New);
    }

    [Fact]
    public void A_row_is_new_when_its_label_changes_or_more_is_heard_but_not_when_a_sighting_line_ticks_on()
    {
        int before = RecordView.Fingerprint("Grit (out looking for your squad)", "-- Grit --\nSeen 3 hours ago.\n\"Grit was in Squin.\" (day 4)");
        Assert.Equal(before, RecordView.Fingerprint("Grit (out looking for your squad)", "-- Grit --\nSeen 5 hours ago.\n\"Grit was in Squin.\" (day 4)"));
        Assert.NotEqual(before, RecordView.Fingerprint("Grit (licking their wounds)", "-- Grit --\n\"Grit was in Squin.\" (day 4)"));
        Assert.NotEqual(before, RecordView.Fingerprint("Grit (out looking for your squad)", "-- Grit --\n\"Grit was in Squin.\" (day 4)\n\"And the Hub.\" (day 5)"));
    }

    [Fact]
    public void History_groups_by_day_and_folds_a_line_repeated_back_to_back()
    {
        string[] lines =
        [
            "Day 12, Squin: Beep's first kill.",
            "Day 12, Squin: A fight with 4 down. Beep came through it.",
            "Day 12, Squin: A fight with 4 down. Beep came through it.",
            "Day 12, Squin: A fight with 4 down. Beep came through it.",
            "Day 9, : The squad remembered the world it left behind.",
            "Day 9, The Hub: Ruka fell at The Hub, killed by Grit.",
        ];
        var days = RecordView.HistoryByDay(lines);
        Assert.Equal(["Day 12", "Day 9"], days.Select(d => d.Title));
        Assert.Equal(["Squin: Beep's first kill.", "Squin: A fight with 4 down. Beep came through it. (3 times)"], days[0].Items.Select(i => i.Head));
        Assert.Equal("The squad remembered the world it left behind.", days[1].Items[0].Head);

        // the newest days start open, older ones shut
        var rows = RecordView.Rows(days, new ViewOptions { Foldable = true, DefaultOpen = (i, _) => i < 1 });
        Assert.Equal([true, false], rows.Where(r => r.Kind == RowKind.Fold).Select(r => r.Open));
    }

    [Fact]
    public void History_filters_by_member_and_by_kind()
    {
        string[] lines =
        [
            "Day 12, Squin: Beep's first kill.",
            "Day 11, Squin: The squad became known as the Grave-Fillers.",
            "Day 10, The Hub: Ruka fell at The Hub, killed by Grit.",
            "Day 8, Squin: Squin now has you marked as wanted.",
        ];
        Assert.Equal([lines[0]], RecordView.FilterHistory(lines, "beep", null));
        Assert.Equal([lines[1]], RecordView.FilterHistory(lines, null, "Titles"));
        Assert.Equal([lines[2]], RecordView.FilterHistory(lines, null, "Deaths"));
        Assert.Equal([lines[3]], RecordView.FilterHistory(lines, null, "Towns"));
        Assert.Contains(lines[0], RecordView.FilterHistory(lines, null, "Fights"));
        Assert.Equal(lines, RecordView.FilterHistory(lines, "", null));
    }

    [Fact]
    public void Since_you_last_looked_counts_the_newer_lines()
    {
        string[] history = ["Day 5: c", "Day 4: b", "Day 3: a"];
        Assert.Equal(0, RecordView.NewSince(history, null));
        Assert.Equal(0, RecordView.NewSince(history, "Day 5: c"));
        Assert.Equal(2, RecordView.NewSince(history, "Day 3: a"));
        Assert.Equal(3, RecordView.NewSince(history, "Nothing yet."));
    }

    [Fact]
    public void The_fallen_are_cards_with_their_lines_kept_together()
    {
        const string fallen = """
            Ruka: fell on day 9 at The Hub, killed by Grit.
               served 8 days, 3 kills.
               "Avenged by Beep."
            Tom: fell on day 2 at Squin.
               served less than a day, 0 kills.
            """;
        var rows = RecordView.Rows(RecordView.Parse(fallen, indented: true), new ViewOptions { Cards = true });
        Assert.Equal([RowKind.CardHead, RowKind.CardBody, RowKind.CardQuote, RowKind.Blank, RowKind.CardHead, RowKind.CardBody], rows.Select(r => r.Kind));
        Assert.Equal([0, 0, 0, -1, 1, 1], rows.Select(r => r.Group));
        Assert.Equal("\"Avenged by Beep.\"", rows[2].Text);

        // five rows to a page would split the second card: it goes whole onto the next page instead
        Assert.Equal([0, 4], RecordView.Pages(rows, 5));
        Assert.Equal([0, 4], RecordView.Pages(rows, 3));
    }

    [Fact]
    public void A_page_does_not_end_on_a_header_or_start_with_a_blank()
    {
        var rows = new List<ViewRow>
        {
            new(RowKind.Text, "a"), new(RowKind.Text, "b"), new(RowKind.Blank, ""), new(RowKind.Fold, "Rivals (2)", "Rivals", true),
            new(RowKind.Link, "x", "r:x"), new(RowKind.Link, "y", "r:y"),
        };
        Assert.Equal([0, 3], RecordView.Pages(rows, 4));
        Assert.Equal([0], RecordView.Pages(rows, 10));
        Assert.Equal([0], RecordView.Pages([], 10));
        // a card longer than a page is split rather than stuck
        var tall = Enumerable.Range(0, 5).Select(i => new ViewRow(RowKind.CardBody, $"{i}", Group: 0)).ToList();
        Assert.Equal([0, 2, 4], RecordView.Pages(tall, 2));

        // 60 days of History, the older ones shut: their headers fill whole pages (they once gave a page of one row each)
        var days = RecordView.HistoryByDay(Enumerable.Range(1, 60).Reverse().Select(d => $"Day {d}, Squin: walked."));
        var folded = RecordView.Rows(days, new ViewOptions { Foldable = true, DefaultOpen = (i, _) => i < 3 });
        Assert.Equal(3 * 3 + 57, folded.Count);                          // three open days (header, line, gap), then 57 headers back to back
        Assert.Equal([0, 20, 40, 60], RecordView.Pages(folded, 20));
    }

    [Fact]
    public void See_also_names_other_entries_the_page_mentions_whole_words_only()
    {
        string page = "-- Tinfist, leader of the Anti-Slavers --\nFound at Spring, Shem.\nHe hates Lord Phoenix. Squinting at the Hub.";
        string[] keys = ["p:Spring", "w:Lord Phoenix", "p:Squin", "w:Tinfist", "f:Anti-Slavers", "p:The Hub", "o:12"];
        var also = RecordView.SeeAlso(page, keys, "w:Tinfist");
        Assert.Equal(["f:Anti-Slavers", "p:Spring", "w:Lord Phoenix"], also.Select(a => a.Key));
    }

    [Fact]
    public void Earned_titles_and_the_welcome_get_their_own_rows()
    {
        var rows = Rows("!!#The Wasteland Remembers\n!!This window keeps your squad's story.\n-- Members --\n* Bloodied: win a fight  [Beep]\n  Butcher: 50 kills");
        Assert.Equal([RowKind.WelcomeHead, RowKind.Welcome, RowKind.Blank, RowKind.Section, RowKind.Earned, RowKind.Text], rows.Select(r => r.Kind));
    }

    [Fact]
    public void The_members_table_sorts_by_a_column_and_turns_round()
    {
        RecordView.MemberRow[] rows =
        [
            new("Beep", 12, 3, 9, 8, 2, 900, 41.5),
            new("Ruka", 30, 1, 20, 18, 5, 2400, 12),
            new("anna", 0, 0, 1, 0, 1, 10, 80),
        ];
        Assert.Equal(["anna", "Beep", "Ruka"], RecordView.Sort(rows, 0, false).Select(r => r.Name));
        Assert.Equal(["Ruka", "Beep", "anna"], RecordView.Sort(rows, 1, false).Select(r => r.Name));
        Assert.Equal(["anna", "Beep", "Ruka"], RecordView.Sort(rows, 1, true).Select(r => r.Name));
        Assert.Equal(["anna", "Beep", "Ruka"], RecordView.Sort(rows, 6, false).Select(r => r.Name));
        Assert.Equal("8 of 9", RecordView.Cell(rows[0], 3));
        Assert.Equal("41.5 km", RecordView.Cell(rows[0], 6));
    }

    [Fact]
    public void MemberChoicesTellTwoSquadmatesOfOneNameApart()
    {
        static RecordView.MemberRow M(string name, string key) => new(name, 0, 0, 0, 0, 0, 0, 0, key);
        var choices = RecordView.MemberChoices([M("Takao", "Takao (2)"), M("Hungry", "Hungry"), M("Takao", "Takao"), M("Bark", "Bark")]);
        Assert.Equal(["Bark", "Hungry", "Takao (1)", "Takao (2)"], choices.Select(c => c.Label));
        Assert.Equal(["Bark", "Hungry", "Takao", "Takao (2)"], choices.Select(c => c.Key));   // the first to join is (1)
        Assert.Empty(RecordView.MemberChoices([]));
    }

    [Fact]
    public void HistoryFiltersByKeysWhereLinesHaveThemAndByNameWhereNot()
    {
        string[] lines = ["Day 9, Squin: Takao's first kill.", "Day 8, Squin: Takao's first kill.", "Day 7, Squin: Takao and Bark found a cat.",
            "Day 6, Squin: Bark found a cat."];
        string[][] keys = [["Takao (2)"], ["Takao"], [], ["Bark"]];
        var first = new RecordView.MemberChoice("Takao", "Takao (1)", "Takao");
        var second = new RecordView.MemberChoice("Takao (2)", "Takao (2)", "Takao");
        Assert.Equal([lines[1], lines[2]], RecordView.FilterHistory(lines, keys, first, null));
        Assert.Equal([lines[0], lines[2]], RecordView.FilterHistory(lines, keys, second, null));
        Assert.Equal(lines, RecordView.FilterHistory(lines, keys, null, null));
        Assert.Equal(3, RecordView.FilterHistory(lines, [], first, null).Count());   // no keys (an older build's list): by name
    }

    [Fact]
    public void A_key_listed_twice_keeps_its_first_label_instead_of_throwing()
    {
        // Kalen's log (2026-12-19): two factions named Drifters stopped the Atlas tab from drawing
        string list = "-- Factions --\n@@f:Drifters|Drifters  (Wary)\n@@f:Drifters|Drifters  (Hostile)\n@@f:Hounds|Hounds  (Neutral)";
        var labels = RecordView.LinkLabels(list);
        Assert.Equal(2, labels.Count);
        Assert.Equal(RecordView.Links(list).First().Label, labels["f:Drifters"]);
    }
}
