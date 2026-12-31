using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Xunit;

// The squad record window drawn with the real Meitou UI types, for a long game: an Atlas of 40 places and 30 people, 60 days of History.
// Clicks go through the registered actions as the game would send them.
[Collection("settings")]
public sealed class RecordWindowWorldTests
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    sealed class Window : IDisposable
    {
        readonly object host;
        readonly UiRegistration registration;
        readonly UiFrameContext frame;
        readonly IDictionary actions;
        readonly StatsUi ui = new();
        readonly MethodInfo build = typeof(StatsUi).GetMethod("Build", Members)!;
        public UiNode Root = null!;

        public Window()
        {
            var type = typeof(UiRegistration);
            var hostType = type.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
            host = Activator.CreateInstance(hostType, nonPublic: true)!;
            var constructor = Assert.Single(type.GetConstructors(Members));
            registration = (UiRegistration)constructor.Invoke([host, "record-window-test",
                .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            ui.Register(registration);
            var frameCtor = Assert.Single(typeof(UiFrameContext).GetConstructors(Members));
            frame = (UiFrameContext)frameCtor.Invoke([host, default(UiMode), 1280, 720, new UiBindings()]);
            actions = (IDictionary)hostType.GetField("_actions", Members)!.GetValue(host)!;
            StatsUi.open = true;
            Draw();
        }

        public void Draw() => Root = (UiNode)build.Invoke(ui, [frame])!;

        /// <summary>Forgets the rows the open tab keeps (What's active keeps them a second).</summary>
        public void Forget() => typeof(StatsUi).GetField("viewKey", Members)!.SetValue(ui, null);

        /// <summary>Meitou's own layout of every contribution, as the game does each frame after our build; the errors it reports
        /// (a failing contribution is left out whole, which a throw inside our build can't show).</summary>
        public List<string> Arrange()
        {
            var errors = new List<string>();
            var hostType = host.GetType();
            var diagnostic = hostType.GetEvent("Diagnostic")!;
            var handler = Delegate.CreateDelegate(diagnostic.EventHandlerType!, errors,
                typeof(RecordWindowWorldTests).GetMethod(nameof(Collect), BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(diagnostic.EventHandlerType!.GetMethod("Invoke")!.GetParameters()[0].ParameterType));
            diagnostic.AddEventHandler(host, handler);
            try
            {
                var slots = new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, 1280, 720) };
                var laid = (ICollection)hostType.GetMethod("Arrange", [typeof(UiMode), typeof(int), typeof(int), typeof(UiBindings), typeof(IReadOnlyDictionary<string, UiRect>)])!
                    .Invoke(host, [default(UiMode), 1280, 720, new UiBindings(), slots])!;
                if (laid.Count < 10) errors.Add($"only {laid.Count} controls laid out");
            }
            finally { diagnostic.RemoveEventHandler(host, handler); }
            return errors;
        }

        public UiNode? DrawBuildShortcut(UiRect anchor)
        {
            var contextType = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiScreenContext");
            if (contextType is null) return null;
            var constructor = Assert.Single(contextType.GetConstructors(Members));
            var context = constructor.Invoke([null, "BuildButton", anchor, null, frame,
                .. constructor.GetParameters().Skip(5).Select(_ => (object?)null)]);
            return (UiNode?)typeof(StatsUi).GetMethod("BuildShortcut", Members)!.Invoke(ui, [context]);
        }

        public IEnumerable<UiNode> All(UiNode? from = null)
        {
            foreach (var child in (from ?? Root).Children)
            {
                yield return child;
                foreach (var inner in All(child)) yield return inner;
            }
        }

        public UiNode Node(Func<string, bool> text) => All().First(n => text(n.Text));
        public UiNode Node(string text) => Node(t => t == text);
        public bool Has(string text) => All().Any(n => n.Text == text);

        /// <summary>The open tab's list, and how far down it is scrolled as Meitou keeps it.</summary>
        public UiNode List => All().Single(n => n.Kind.ToString() == "ScrollView");
        public float Offset => ScrollPane.Offset(registration, List.Id);
        public void Key(string key) { StatsUi.Key(key); Draw(); Arrange(); Draw(); }

        public UiStyle Style(string role) => ((Dictionary<string, UiStyle>)typeof(StatsUi).GetField("dressed", Members)!.GetValue(ui)!)
            [(string)typeof(StatsUi).GetMethod("Style", Members)!.Invoke(ui, [role, 1f])!];

        public void Run(string action, string argument, Action<UiActionContext>? edit = null)
        {
            var item = actions[action]!;
            var handler = (Action<UiActionContext>)item.GetType().GetField("Item2")!.GetValue(item)!;
            var context = new UiActionContext(frame, argument);
            edit?.Invoke(context);
            handler(context);
            Draw();
        }

        public void Click(UiNode node) => Run(node.Action, node.Argument);
        public void Click(string text) => Click(Node(text));
        public void Tab(string name) => Click(All().First(n => n.Text == name && n.Action.Length > 0 && n.Argument.Length > 0));

        public void Dispose()
        {
            StatsUi.open = false;
            UiInput.Query = "";
            registration.Dispose();
        }
    }

    static IDisposable LongGame()
    {
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.HistoryText, RecordHost.Panel, RecordHost.FallenText,
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear);
        var places = Enumerable.Range(0, 40).Select(i => $"Town {i:00}").ToList();
        var people = Enumerable.Range(0, 30).Select(i => $"Drifter {i:00}").ToList();
        RecordHost.AtlasList = string.Join("\n", ["-- Places --", .. places.Select(p => $"@@p:{p}|{p}  (visited, Border Zone)"), "",
            "-- People --", .. people.Select(p => $"@@w:{p}|{p}, a drifter"), "@@w:Old Bones|Old Bones, a drifter, dead"]);
        RecordHost.AtlasPages = places.ToDictionary(p => "p:" + p, p => $"-- {p} --\nA town. Drifter 03 drinks here.")
            .Concat(people.ToDictionary(p => "w:" + p, p => $"-- {p} --\nSeen around Town 07.")).ToDictionary(p => p.Key, p => p.Value);
        RecordHost.HistoryText = string.Join("\n", Enumerable.Range(1, 60).Reverse().SelectMany(d => new[]
            { $"Day {d}, Squin: Leaf walked a long way.", $"Day {d}, Squin: Ruka's {d}th fight." }));
        RecordHost.LocalPanel = null;
        RecordHost.Panel = "-- Leaf: Bloodied --\nCombat:   3 kills\n\n-- Ruka --\nCombat:   nothing yet\n\n-- The squad --\nKnown as: no name yet";
        RecordHost.FallenText = "Tom: fell on day 2 at Squin.\n   served less than a day, 0 kills.\nAnn: fell on day 9 at The Hub.\n   served 8 days, 3 kills.\n   \"Avenged by Leaf.\"";
        RecordHost.Members = [new("Leaf", 3, 0, 4, 3, 1, 300, 12), new("Ruka", 9, 2, 6, 6, 0, 900, 4)];
        RecordHost.AtlasPins = new HashSet<string>();
        RecordHost.AtlasSeen = null;
        RecordHost.AtlasNear = new HashSet<string> { "p:Town 07" };
        return new Restore(() => (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.HistoryText, RecordHost.Panel, RecordHost.FallenText,
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear) = before);
    }

    static void Collect<T>(List<string> errors, T diagnostic) => errors.Add(diagnostic?.ToString() ?? "");

    sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    [SkippableTheory]
    [InlineData(1204)]
    [InlineData(1100)]
    public void The_Faithful_shortcut_shows_both_margins_of_its_plate(float x)
    {
        if (typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiScreenContext") is null) throw new SkipException("can't run here: typeof(UiRegistration).Assembly.GetType('Meitou.Game.Ui.UiScreenContext') is null");
        using var game = LongGame();
        using var w = new Window();
        var anchor = new UiRect(x, 615, 72, 52);
        var plate = Assert.IsType<UiNode>(w.DrawBuildShortcut(anchor));
        var bounds = plate.Placement.Resolve(anchor with { Y = anchor.Y - anchor.Height });
        Assert.InRange(bounds.X, 0, 1280 - bounds.Width);
        var button = Assert.Single(plate.Children).Placement.Resolve(bounds);
        Assert.Equal(bounds.X + bounds.Width / 2, button.X + button.Width / 2);
        Assert.Equal(bounds.Y + bounds.Height / 2, button.Y + button.Height / 2);
    }

    [Fact]
    public void A_long_Atlas_folds_to_its_sections_and_remembers_its_place_across_tabs()
    {
        using var game = LongGame();
        using var w = new Window();
        w.Tab("Atlas");
        // 70 rows would be pages of buttons; folded, they are three headers (finished business in Closed)
        Assert.True(w.Has("+  Places (40)"));
        Assert.True(w.Has("+  People (30)"));
        Assert.True(w.Has("+  Closed (1)"));
        Assert.DoesNotContain(w.All(), n => n.Text.StartsWith("Town ", StringComparison.Ordinal));

        w.Click("+  Places (40)");
        Assert.True(w.Has("–  Places (40)"));
        Assert.True(w.Has("Town 00  (visited, Border Zone)"));
        Assert.Empty(w.Arrange());
        Assert.Equal(0, w.Offset);
        w.Key("PageDown");
        float down = w.Offset;
        Assert.True(down > 100, $"scrolled {down}");

        // another tab and back: where it was, with the same folds
        w.Tab("History");
        Assert.Equal(0, w.Offset);
        w.Tab("Atlas");
        Assert.Equal(down, w.Offset);

        // an entry, its See also, and back to the same place in the list
        var row = w.All().First(n => n.Text.StartsWith("Town ", StringComparison.Ordinal) && n.Action.Length > 0);
        w.Click(row);
        Assert.True(w.Has("-- See also --"));
        w.Click(w.Node(t => t.StartsWith("Drifter 03", StringComparison.Ordinal)));
        Assert.Contains(w.All(), n => n.Text == "Seen around Town 07.");
        w.Click("< Back");                                               // the trail: back to the town
        Assert.True(w.Has("A town. Drifter 03 drinks here."));
        StatsUi.Key("Escape");
        w.Draw();
        Assert.Equal(down, w.Offset);
        w.Key("End");
        Assert.True(w.Has("Town 39  (visited, Border Zone)"));

        w.Tab("History");                                                // only the rows near the view are built
        Assert.False(w.Has("+  Day 1 (2)"));
        w.Key("End");
        Assert.True(w.Has("+  Day 1 (2)"));
        Assert.False(w.Has("–  Day 60 (2)"));
    }

    [Fact]
    public void Searching_and_near_you_find_things_and_start_at_the_top()
    {
        using var game = LongGame();
        using var w = new Window();
        w.Tab("Atlas");
        UiInput.Query = "drifter 2";
        w.Draw();
        Assert.True(w.Has("Drifter 20, a drifter"));
        Assert.DoesNotContain(w.All(), n => n.Text.StartsWith("Town ", StringComparison.Ordinal) && n.Action.Length > 0);
        UiInput.Query = "";

        w.Click("Near you");
        Assert.True(w.Has("Town 07  (visited, Border Zone)"));
        Assert.False(w.Has("Town 08  (visited, Border Zone)"));
        w.Click("Near you");

        w.Click("+  Places (40)");
        w.Key("End");
        float end = w.Offset;
        Assert.True(end > 100);
        w.Key("PageDown");
        Assert.Equal(end, w.Offset);                                      // no further than the end
        UiInput.Query = "town";                                           // a new search starts at the top
        w.Draw();
        Assert.Equal(0, w.Offset);
        w.Key("End");
        w.Key("Home");
        Assert.Equal(0, w.Offset);
    }

    // the search box is Meitou's own text box: any alphabet, and its text runs the action
    [SkippableFact]
    public void The_search_box_takes_what_is_typed_and_clears()
    {
        if (typeof(UiActionContext).GetProperty("Text") is not { } typed || typeof(UiActionContext).GetProperty("Kind") is not { } kind)
            throw new SkipException("can't run here: this Meitou has no text boxes");
        using var game = LongGame();
        using var w = new Window();
        w.Tab("Atlas");
        var box = w.All().Single(n => n.Kind.ToString() == "TextBox");
        Assert.True(w.Has("Search the Atlas"));
        w.Run(box.Action, "", c => { typed.SetValue(c, "Drifter 1é"); kind.SetValue(c, Enum.Parse(kind.PropertyType, "Text")); });
        Assert.Equal("Drifter 1é", UiInput.Query);
        Assert.False(w.Has("Search the Atlas"));
        w.Run(box.Action, "", c => kind.SetValue(c, Enum.Parse(kind.PropertyType, "Submit")));    // Enter changes nothing
        Assert.Equal("Drifter 1é", UiInput.Query);
        w.Click("Clear");
        Assert.Equal("", UiInput.Query);
    }

    // a long squad list used to be pages of rows, and more than ten squads never showed at all
    [Fact]
    public void The_record_table_scrolls_through_the_whole_squad()
    {
        using var game = LongGame();
        RecordHost.Members = [.. Enumerable.Range(0, 60).Select(i => RecordHost.Members[0] with { Name = $"Hand {i:00}" })];
        using var w = new Window();
        w.Tab("Record");
        w.Click("Table");
        Assert.True(w.Has("Hand 00"));
        w.Key("End");
        Assert.True(w.Has("Hand 59"));
    }

    [Fact]
    public void History_is_grouped_by_day_and_filters_by_member_and_kind()
    {
        using var game = LongGame();
        using var w = new Window();
        w.Tab("History");
        Assert.True(w.Has("–  Day 60 (2)"));
        Assert.True(w.Has("+  Day 57 (2)"));                            // the newest three days open, older ones shut
        Assert.True(w.Has("Squin: Ruka's 60th fight."));
        // the member drop-down (roadmap 2.89): Everyone, then each squadmate; a pick closes it and filters
        w.Click("Everyone  v");
        Assert.True(w.Has("Everyone  ^"));
        Assert.True(w.Has("Leaf") && w.Has("Ruka") && w.Has("Everyone"));
        w.Click("Leaf");
        Assert.True(w.Has("Leaf  v"));
        Assert.False(w.Has("Ruka"));                                    // closed
        Assert.False(w.Has("Squin: Ruka's 60th fight."));
        Assert.True(w.Has("Squin: Leaf walked a long way."));
        w.Click("Leaf  v");
        w.Click("Everyone");                                            // back to everyone
        Assert.True(w.Has("Everyone  v"));
        Assert.True(w.Has("Squin: Ruka's 60th fight."));
        w.Click("Everyone  v");
        StatsUi.Key("Escape");                                          // Esc closes the list, not the window
        w.Draw();
        Assert.True(w.Has("Everyone  v"));
        Assert.True(StatsUi.open);
        w.Click("Everyone  v");
        w.Click("Ruka");
        w.Click("All kinds");
        Assert.True(w.Has("Fights"));
        Assert.True(w.Has("Squin: Ruka's 60th fight."));
        Assert.False(w.Has("Squin: Leaf walked a long way."));
    }

    [Fact]
    public void The_fallen_are_cards_the_record_has_a_table_and_since_you_last_looked()
    {
        using var game = LongGame();
        using var w = new Window();
        w.Tab("Fallen");
        Assert.True(w.Has("Tom: fell on day 2 at Squin."));
        Assert.True(w.Has("\"Avenged by Leaf.\""));

        w.Tab("Record");
        w.Click("Table");
        Assert.True(w.Has("Kills"));
        Assert.True(w.Has("6 of 6"));
        w.Click("Kills");
        var names = w.All().Where(n => n.Text is "Leaf" or "Ruka").Select(n => n.Text).ToList();
        Assert.Equal(["Ruka", "Leaf"], names);
        w.Click("Leaf");                                                // a name opens that member's block, found by the search
        Assert.True(w.Has("-- Leaf: Bloodied --"));
        Assert.False(w.Has("-- Ruka --"));
        Assert.Equal("leaf", UiInput.Query);
        UiInput.Query = "";

        // close, a new day's History, open again: the record says what is new
        StatsUi.open = false;
        w.Draw();
        RecordHost.HistoryText = "Day 61, Squin: Leaf earned a title.\n" + RecordHost.HistoryText;
        StatsUi.open = true;
        w.Draw();
        w.Draw();
        Assert.True(w.Has("Since you last looked: 1 new line in History."));
        Assert.True(w.Has("   Day 61, Squin: Leaf earned a title."));
    }

    // NopeGuy072 (Discord, 2026-12-12/13): opening the rightmost tab, What's active, left the window invisible and the top button gone
    // until Esc. Every tab must draw its own page, never the failure note. grizz (Discord, 2026-12-20, build de): the same with the panel
    // icons off, players' default: each running feature still got an image node, with a null image, and Meitou's layout read its length.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_tab_draws_its_page_with_the_panel_icons_on_or_off(bool panelIcons)
    {
        using var game = LongGame();
        var field = typeof(PanelLines).GetField("statusIcon", BindingFlags.Static | BindingFlags.NonPublic)!;
        var icon = field.GetValue(null);
        bool icons = LwMod.Settings.PanelIcons;
        var png = Path.Combine(AppContext.BaseDirectory, "twr-active-test.png");
        File.WriteAllBytes(png, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        field.SetValue(null, png);
        LwMod.Settings.PanelIcons = panelIcons;
        try
        {
            using var w = new Window();
            foreach (var tab in new[] { "Record", "Titles", "History", "Fallen", "Atlas", "Jobs", "Squads", "Settings", "What’s active" })
            {
                w.Tab(tab);
                Assert.False(w.All().Any(n => n.Text.EndsWith("page couldn't be drawn.", StringComparison.Ordinal)),
                    $"{tab}: {string.Join(" | ", w.All().Select(n => n.Text).Where(t => t.Length > 0).Take(8))}");
                Assert.Empty(w.Arrange().Select(e => $"{tab}: {e}"));
            }
            // What's active as a real game shows it: every feature's system started, then none (all "unavailable")
            var systemsField = typeof(ActiveFeatures).GetField("systems", BindingFlags.Static | BindingFlags.NonPublic)!;
            var features = (Array)typeof(ActiveFeatures).GetField("Features", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var names = features.Cast<object>().SelectMany(f => f.GetType().GetProperties().Where(p => p.PropertyType == typeof(string))
                .Select(p => p.GetValue(f) as string)).OfType<string>().Where(n => n.StartsWith("lw-", StringComparison.Ordinal)).ToHashSet();
            try
            {
                foreach (var started in new[] { names, new HashSet<string>() })
                {
                    systemsField.SetValue(null, started);
                    StatsUi.open = false;
                    w.Draw();
                    StatsUi.open = true;
                    w.Draw();
                    Assert.True(w.All().Any(n => n.Text == "What’s active"), $"{started.Count}: " + string.Join(" | ", w.All().Select(n => n.Text).Where(t => t.Length > 0).Take(12)));
                    w.Tab("What’s active");
                    w.Forget();
                    w.Draw();
                    Assert.True(w.All().Any(n => n.Text.Contains(" · ", StringComparison.Ordinal)),
                        string.Join(" | ", w.All().Select(n => n.Text).Where(t => t.Length > 0).Take(40)));
                    Assert.False(w.All().Any(n => n.Text.EndsWith("page couldn't be drawn.", StringComparison.Ordinal)));
                    Assert.Empty(w.Arrange());
                    if (Enum.TryParse<UiNodeKind>("Image", out var image))
                    {
                        if (started.Count > 0 && panelIcons) Assert.Contains(w.All(), n => n.Kind == image);   // the "on" icon beside each running feature
                        if (!panelIcons) Assert.DoesNotContain(w.All(), n => n.Kind == image);
                    }
                }
            }
            finally { ActiveFeatures.Clear(); }
        }
        finally
        {
            field.SetValue(null, icon);
            LwMod.Settings.PanelIcons = icons;
        }
    }

    static IDisposable EmptyGame()
    {
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.HistoryText, RecordHost.Panel, RecordHost.FallenText,
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear);
        RecordHost.AtlasList = "";
        RecordHost.AtlasPages = new Dictionary<string, string>();
        RecordHost.HistoryText = "";
        RecordHost.Panel = "";
        RecordHost.FallenText = "";
        RecordHost.Members = [];
        RecordHost.AtlasPins = new HashSet<string>();
        RecordHost.AtlasSeen = null;
        RecordHost.AtlasNear = new HashSet<string>();
        return new Restore(() => (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.HistoryText, RecordHost.Panel, RecordHost.FallenText,
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear) = before);
    }

    // grizz (2026-12-20): after NopeGuy072's fix the window still vanished on What's active with the icons off. Every tab, laid out by
    // Meitou as the game does, in every state the icons and the feature list can be in, a long game and a new one, with and without a
    // search: nothing Meitou reports, never the failure note, and the tab bar still there afterwards (the window didn't vanish).
    [Theory]
    [InlineData("on", true, true, "Vanilla")]
    [InlineData("on", false, false, "Vanilla")]
    [InlineData("off", true, true, "Vanilla")]
    [InlineData("off", false, false, "Vanilla")]
    [InlineData("missing", true, false, "Vanilla")]
    [InlineData("missing", false, true, "Vanilla")]
    [InlineData("on", true, true, "Plain")]
    [InlineData("on", false, false, "Plain")]
    [InlineData("off", true, true, "Plain")]
    [InlineData("off", false, false, "Plain")]
    [InlineData("missing", true, false, "Plain")]
    [InlineData("missing", false, true, "Plain")]
    [InlineData("on", true, true, "Framed")]
    [InlineData("on", false, false, "Framed")]
    [InlineData("off", true, true, "Framed")]
    [InlineData("off", false, false, "Framed")]
    [InlineData("missing", true, false, "Framed")]
    [InlineData("missing", false, true, "Framed")]
    public void Every_tab_lays_out_whatever_the_icons_features_and_game(string icons, bool longGame, bool allStarted, string look)
    {
        string wasLook = StatsUi.Look;
        StatsUi.Look = look;
        using var game = longGame ? LongGame() : EmptyGame();
        var field = typeof(PanelLines).GetField("statusIcon", BindingFlags.Static | BindingFlags.NonPublic)!;
        var icon = field.GetValue(null);
        bool wasOn = LwMod.Settings.PanelIcons;
        var png = Path.Combine(AppContext.BaseDirectory, "twr-active-sweep.png");
        File.WriteAllBytes(png, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        field.SetValue(null, icons == "missing" ? null : png);
        LwMod.Settings.PanelIcons = icons != "off";
        var systemsField = typeof(ActiveFeatures).GetField("systems", BindingFlags.Static | BindingFlags.NonPublic)!;
        var features = (Array)typeof(ActiveFeatures).GetField("Features", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var names = features.Cast<object>().SelectMany(f => f.GetType().GetProperties().Where(p => p.PropertyType == typeof(string))
            .Select(p => p.GetValue(f) as string)).OfType<string>().Where(n => n.StartsWith("lw-", StringComparison.Ordinal)).ToHashSet();
        systemsField.SetValue(null, allStarted ? names : new HashSet<string>());
        try
        {
            using var w = new Window();
            foreach (string query in new[] { "", "zzz" })
            {
                UiInput.Query = query;
                foreach (var tab in new[] { "Record", "Titles", "History", "Fallen", "Atlas", "Jobs", "Squads", "Settings", "What’s active" })
                {
                    w.Tab(tab);
                    w.Forget();
                    for (int frame = 0; frame < 3; frame++)
                    {
                        w.Draw();
                        string where = $"{icons}/{longGame}/{allStarted}/'{query}'/{tab}";
                        Assert.False(w.All().Any(n => n.Text.EndsWith("page couldn't be drawn.", StringComparison.Ordinal)), where);
                        Assert.Empty(w.Arrange().Select(e => $"{where}: {e}"));
                        Assert.True(w.All().Any(n => n.Text == "What’s active"), $"{where}: the tab bar is gone");
                    }
                }
                // closed and opened again, as grizz did: it comes back on the same tab, still drawn
                StatsUi.open = false;
                w.Draw();
                StatsUi.open = true;
                w.Draw();
                Assert.Empty(w.Arrange());
                Assert.True(w.All().Any(n => n.Text == "What’s active"));
            }
        }
        finally
        {
            UiInput.Query = "";
            StatsUi.Look = wasLook;
            ActiveFeatures.Clear();
            field.SetValue(null, icon);
            LwMod.Settings.PanelIcons = wasOn;
        }
    }

    // Vanilla look on the bench, 2026-12-31: the row under the mouse wrote its name in the hover colour, dark on dark. Meitou does that to a
    // button with a hover colour and no background at all.
    [Theory]
    [InlineData("Vanilla")]
    [InlineData("Framed")]
    [InlineData("Plain")]
    public void The_row_under_the_mouse_keeps_its_ink(string look)
    {
        using var game = LongGame();
        string was = StatsUi.Look;
        try
        {
            StatsUi.Look = look;
            using var w = new Window();
            foreach (string role in new[] { "row", "tickRow", "fold", "button", "tab", "tabOn" })
            {
                var style = w.Style(role);
                Assert.True(style.Hover is null || style.Background.W > 0 || style.Skin.Length > 0, $"{look}: {role}");
            }
        }
        finally { StatsUi.Look = was; }
    }

    // Roadmap 2.136: the framed look keeps every tab's content inside its frame, under a parchment band with the title written as a heading.
    [Fact]
    public void The_framed_look_draws_its_frame_first_and_keeps_the_page_inside_it()
    {
        using var game = LongGame();
        string look = StatsUi.Look;
        try
        {
            StatsUi.Look = "Framed";
            using var w = new Window();
            foreach (var (tab, title) in new[] { ("Record", "Squad Record"), ("Fallen", "Squad Record: The Fallen"), ("Squads", "Squads: Roles"), ("Atlas", "Atlas") })
            {
                w.Tab(tab);
                Assert.Contains(w.All(), n => n.Text == title && n.Kind == UiNodeKind.Label);
                var win = w.All().First(n => n.Children.Count > 5 && n.Children[0].Style?.StartsWith("f-frameShadow") == true || n.Children.Any(c => c.Text == title));
                static (float Left, float Top, float Right, float Bottom) Box(UiNode n) => (n.Placement.Left.Pixels, n.Placement.Top.Pixels,
                    n.Placement.Left.Pixels + n.Placement.Width.Pixels, n.Placement.Top.Pixels + n.Placement.Height.Pixels);
                var body = Box(win.Children[3]);
                foreach (var node in win.Children.Skip(4))
                {
                    var at = Box(node);
                    Assert.True(at.Left >= body.Left - 0.5f && at.Top >= body.Top - 0.5f && at.Right <= body.Right + 0.5f && at.Bottom <= body.Bottom + 0.5f,
                        $"{tab}: \"{node.Text}\" at {at}, outside {body}");
                }
            }
            StatsUi.Look = "Vanilla";
            w.Draw();
            Assert.DoesNotContain(w.All(), n => n.Text == "Squad Record");
        }
        finally { StatsUi.Look = look; }
    }

    // The guard behind every tab: a node string left null (Meitou's layout reads Image, Portrait, Tooltip, Text and Style without a
    // null check) becomes empty before Meitou sees it, so one bad node can no longer take the whole window down.
    [Fact]
    public void A_null_node_string_is_drawn_empty_instead_of_hiding_the_window()
    {
        var reg = typeof(UiRegistration);
        var hostType = reg.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var constructor = Assert.Single(reg.GetConstructors(Members));
        using var registration = (UiRegistration)constructor.Invoke([host, "null-node-test",
            .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        var kind = Enum.TryParse<UiNodeKind>("Image", out var image) ? image : UiNodeKind.Label;
        var root = new UiNode(registration.Key("root"));
        var bad = new UiNode(registration.Key("bad"), kind);
        int nulled = 0;
        foreach (var name in new[] { "Image", "Text", "Tooltip", "Style" })
            if (typeof(UiNode).GetProperty(name) is { CanWrite: true } prop && prop.PropertyType == typeof(string))
            {
                prop.SetValue(bad, null);
                nulled++;
            }
        root.Children.Add(bad);
        Assert.True(nulled >= 2);                                   // Text and Style on every Meitou the mod supports
        Assert.Equal(nulled, StatsUi.Sanitize(root));
        foreach (var p in typeof(UiNode).GetProperties().Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0))
            Assert.NotNull(p.GetValue(bad));
        Assert.Equal(0, StatsUi.Sanitize(root));
    }

    // Two kinds of null string in one window, frame after frame: each is logged once, not every frame (the old guard logged on each
    // change of kind, so two kinds alternated and wrote two lines a frame).
    [Fact]
    public void Two_kinds_of_null_string_are_logged_once_each_not_every_frame()
    {
        var log = RecordHost.Log;
        var logged = new List<string>();
        try
        {
            RecordHost.Log = l => { if (l.Contains("drawn empty")) logged.Add(l); };
            var reg = typeof(UiRegistration);
            var host = Activator.CreateInstance(reg.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!, nonPublic: true)!;
            var constructor = Assert.Single(reg.GetConstructors(Members));
            using var registration = (UiRegistration)constructor.Invoke([host, "null-log-test",
                .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            for (int frame = 0; frame < 5; frame++)
            {
                var root = new UiNode(registration.Key("root"));
                var a = new UiNode(registration.Key("a"), UiNodeKind.Label);
                var b = new UiNode(registration.Key("b"), UiNodeKind.Button);
                typeof(UiNode).GetProperty("Text")!.SetValue(a, null);
                typeof(UiNode).GetProperty("Style")!.SetValue(b, null);
                root.Children.Add(a);
                root.Children.Add(b);
                Assert.Equal(2, StatsUi.Sanitize(root));
            }
            Assert.True(logged.Count <= 2, $"{logged.Count} lines for two kinds over five frames");
        }
        finally { RecordHost.Log = log; }
    }

    // A de log (2026-12-21): a fault in the overlay's build reached Meitou's UiHost, which logged it every frame (19,645 lines). Our guard
    // logs it once and draws nothing instead.
    [Fact]
    public void An_overlay_that_fails_every_frame_is_logged_once()
    {
        var log = RecordHost.Log;
        var logged = new List<string>();
        try
        {
            RecordHost.Log = logged.Add;
            var told = new HashSet<string>();
            var reg = typeof(UiRegistration);
            var host = Activator.CreateInstance(reg.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!, nonPublic: true)!;
            var constructor = Assert.Single(reg.GetConstructors(Members));
            using var registration = (UiRegistration)constructor.Invoke([host, "guard-test",
                .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            var empty = new UiNode(registration.Key("root"));
            for (int frame = 0; frame < 5; frame++)
                Assert.Same(empty, StatsUi.Guarded(() => throw new NullReferenceException(), () => empty, told));
            Assert.Single(logged);
            var drawn = new UiNode(registration.Key("drawn"));
            Assert.Same(drawn, StatsUi.Guarded(() => drawn, () => empty, told));
        }
        finally { RecordHost.Log = log; }
    }
}
