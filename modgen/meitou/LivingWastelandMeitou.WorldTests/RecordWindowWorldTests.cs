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
        public string PageLabel => All().First(n => n.Text.StartsWith("page ", StringComparison.Ordinal)).Text;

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
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear, RecordHost.Off);
        var places = Enumerable.Range(0, 40).Select(i => $"Town {i:00}").ToList();
        var people = Enumerable.Range(0, 30).Select(i => $"Drifter {i:00}").ToList();
        RecordHost.AtlasList = string.Join("\n", ["-- Places --", .. places.Select(p => $"@@p:{p}|{p}  (visited, Border Zone)"), "",
            "-- People --", .. people.Select(p => $"@@w:{p}|{p}, a drifter"), "@@w:Old Bones|Old Bones, a drifter, dead"]);
        RecordHost.AtlasPages = places.ToDictionary(p => "p:" + p, p => $"-- {p} --\nA town. Drifter 03 drinks here.")
            .Concat(people.ToDictionary(p => "w:" + p, p => $"-- {p} --\nSeen around Town 07.")).ToDictionary(p => p.Key, p => p.Value);
        RecordHost.HistoryText = string.Join("\n", Enumerable.Range(1, 60).Reverse().SelectMany(d => new[]
            { $"Day {d}, Squin: Leaf walked a long way.", $"Day {d}, Squin: Ruka's {d}th fight." }));
        RecordHost.Panel = "-- Leaf: Bloodied --\nCombat:   3 kills\n\n-- Ruka --\nCombat:   nothing yet\n\n-- The squad --\nKnown as: no name yet";
        RecordHost.FallenText = "Tom: fell on day 2 at Squin.\n   served less than a day, 0 kills.\nAnn: fell on day 9 at The Hub.\n   served 8 days, 3 kills.\n   \"Avenged by Leaf.\"";
        RecordHost.Members = [new("Leaf", 3, 0, 4, 3, 1, 300, 12), new("Ruka", 9, 2, 6, 6, 0, 900, 4)];
        RecordHost.AtlasPins = new HashSet<string>();
        RecordHost.AtlasSeen = null;
        RecordHost.AtlasNear = new HashSet<string> { "p:Town 07" };
        RecordHost.Off = false;
        return new Restore(() => (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.HistoryText, RecordHost.Panel, RecordHost.FallenText,
            RecordHost.Members, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear, RecordHost.Off) = before);
    }

    sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    [Theory]
    [InlineData(1204)]
    [InlineData(1100)]
    public void The_Faithful_shortcut_shows_both_margins_of_its_plate(float x)
    {
        if (typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiScreenContext") is null) return;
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
    public void A_long_Atlas_folds_to_its_sections_and_remembers_the_page_across_tabs()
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
        Assert.StartsWith("page 1 of ", w.PageLabel);
        w.Click("Next >");
        Assert.StartsWith("page 2 of ", w.PageLabel);

        // another tab and back: the same page, the same folds
        w.Tab("History");
        w.Tab("Atlas");
        Assert.StartsWith("page 2 of ", w.PageLabel);

        // an entry, its See also, and back to the same page of the list
        var row = w.All().First(n => n.Text.StartsWith("Town ", StringComparison.Ordinal) && n.Action.Length > 0);
        w.Click(row);
        Assert.True(w.Has("-- See also --"));
        w.Click(w.Node(t => t.StartsWith("Drifter 03", StringComparison.Ordinal)));
        Assert.Contains(w.All(), n => n.Text == "Seen around Town 07.");
        w.Click("< Back");                                               // the trail: back to the town
        Assert.True(w.Has("A town. Drifter 03 drinks here."));
        StatsUi.Key("Escape");
        w.Draw();
        Assert.StartsWith("page 2 of ", w.PageLabel);
        Assert.True(w.Has("Town 39  (visited, Border Zone)"));
    }

    [Fact]
    public void Searching_near_you_and_the_jump_strip_find_things_without_paging()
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
        w.Click(w.Node(t => t.StartsWith("page 1 of ", StringComparison.Ordinal)));        // the strip: a button a page
        var last = w.All().Where(n => n.Action.Length > 0 && n.Argument.StartsWith('=')).Last();
        w.Click(last);
        Assert.Equal(w.PageLabel.Split(' ')[3], w.PageLabel.Split(' ')[1]);              // "page N of N"
        Assert.DoesNotContain(w.All(), n => n.Argument.StartsWith('='));                // the strip closes once used
        StatsUi.Key("Home");
        w.Draw();
        Assert.StartsWith("page 1 of ", w.PageLabel);
        StatsUi.Key("End");
        w.Draw();
        Assert.Equal(w.PageLabel.Split(' ')[3], w.PageLabel.Split(' ')[1]);
    }

    [Fact]
    public void The_mouse_wheel_turns_the_page_where_Meitou_passes_it_on()
    {
        if (typeof(UiNode).GetProperty("Pointer") is not { } pointer || typeof(UiActionContext).GetProperty("Wheel") is not { } wheel) return;
        using var game = LongGame();
        using var w = new Window();
        w.Tab("History");
        var window = w.All().First(n => n.Action.Length > 0 && n.Children.Count > 10);
        Assert.Contains("Wheel", pointer.GetValue(window)!.ToString());
        Assert.StartsWith("page 1 of ", w.PageLabel);
        w.Run(window.Action, "", c => wheel.SetValue(c, -1f));
        Assert.StartsWith("page 2 of ", w.PageLabel);
        w.Run(window.Action, "", c => wheel.SetValue(c, 1f));
        Assert.StartsWith("page 1 of ", w.PageLabel);
        w.Run(window.Action, "");                                         // a click on the window's empty space: nothing
        Assert.StartsWith("page 1 of ", w.PageLabel);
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
        w.Click("Everyone");
        Assert.True(w.Has("Leaf"));
        Assert.False(w.Has("Squin: Ruka's 60th fight."));
        Assert.True(w.Has("Squin: Leaf walked a long way."));
        Assert.True(w.Has("–  Day 1 (1)") || w.All().Any(n => n.Text.StartsWith("page ", StringComparison.Ordinal)));
        w.Click("Leaf");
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
}
