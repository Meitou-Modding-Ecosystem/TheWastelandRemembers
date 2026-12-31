using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Xunit;

[Collection("settings")]
public sealed class RecordOverviewWorldTests
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [SkippableFact]
    public void Overview_registers_a_button_that_opens_the_shared_record()
    {
        var ui = typeof(UiRegistration);
        if (ui.GetMethod("AddScreenControls") is null) throw new SkipException("can't run here: ui.GetMethod('AddScreenControls') is null");
        var hostType = ui.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var constructor = Assert.Single(ui.GetConstructors(Members));
        using var registration = (UiRegistration)constructor.Invoke([host, "record-overview-test",
            .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        new StatsUi().Register(registration);

        var screens = hostType.GetProperty("Screens", Members)!.GetValue(host)!;
        var entries = (IEnumerable)screens.GetType().GetField("_entries", Members)!.GetValue(screens)!;
        var entry = Assert.Single(entries.Cast<object>(), e => e.GetType().GetProperty("Screen")!.GetValue(e) as string == "overview" &&
            e.GetType().GetProperty("Anchor")!.GetValue(e) as string == "TabsMain");
        Assert.Equal("Right", entry.GetType().GetProperty("Placement")!.GetValue(entry)!.ToString());
        var build = (Delegate)entry.GetType().GetProperty("Build")!.GetValue(entry)!;

        var frameCtor = Assert.Single(typeof(UiFrameContext).GetConstructors(Members));
        var frame = (UiFrameContext)frameCtor.Invoke([host, default(UiMode), 1280, 720, new UiBindings()]);
        var contextType = build.GetType().GenericTypeArguments[0];
        var contextCtor = Assert.Single(contextType.GetConstructors(Members));
        UiNode? Button(UiRect anchor) => (UiNode?)build.DynamicInvoke(contextCtor.Invoke([
            null, "TabsMain", anchor, null, frame, .. contextCtor.GetParameters().Skip(5).Select(_ => (object?)null)]));

        var narrow = new UiRect(60, 50, 700, 620);
        var wide = new UiRect(100, 50, 1130, 620);
        bool wasOpen = StatsUi.open;
        try
        {
            StatsUi.open = false;
            var button = Assert.IsType<UiNode>(Button(narrow));
            Assert.Equal("Squad record", button.Text);
            var right = button.Placement.Resolve(narrow with { X = narrow.X + narrow.Width });
            Assert.True(right.X >= narrow.X + narrow.Width && right.X + right.Width <= 1280);
            var fallback = Assert.IsType<UiNode>(Button(wide)).Placement.Resolve(wide with { X = wide.X + wide.Width });
            Assert.True(fallback.Y + fallback.Height <= wide.Y && fallback.X + fallback.Width <= 1280);
            Assert.Null(Button(new UiRect(0, 0, 1280, 720)));

            var actions = (IDictionary)hostType.GetField("_actions", Members)!.GetValue(host)!;
            var item = actions[button.Action]!;
            var handler = (Action<UiActionContext>)item.GetType().GetField("Item2")!.GetValue(item)!;
            handler(new(frame, ""));
            handler(new(frame, ""));
            Assert.True(StatsUi.open);
        }
        finally { StatsUi.open = wasOpen; }
    }

    /// <summary>Jame (Discord, 2026-12-26): "That UI button is gone", then found the TWR button at the bottom of the screen; the owner heard that no
    /// place in the settings brought the top one back. While the TWR button shows, a place the player picked must still count.</summary>
    [SkippableTheory]
    [InlineData("Auto", true, false)]
    [InlineData("Auto", false, true)]
    [InlineData("Top, by Feedback", true, true)]       // it did nothing while the TWR button showed (the owner, 2026-12-29)
    [InlineData("Top, beside Feedback", true, false)]  // the old default, still in people's settings files
    [InlineData("Top, beside Feedback", false, true)]
    [InlineData("Top right, lower", true, true)]
    [InlineData("Top right", true, true)]
    [InlineData("Top left, lower", true, true)]
    [InlineData("Top left", true, true)]
    [InlineData("Hidden", true, false)]
    [InlineData("Hidden", false, false)]
    public void The_top_button_goes_where_the_player_put_it(string position, bool twrButtonShows, bool shown)
    {
        var ui = typeof(UiRegistration);
        if (ui.Assembly.GetType("Meitou.Game.Ui.UiHost") is not { } hostType) throw new SkipException("can't run here: no UiHost");
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var constructor = Assert.Single(ui.GetConstructors(Members));
        using var registration = (UiRegistration)constructor.Invoke([host, "record-place-test",
            .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        var record = new StatsUi();
        record.Register(registration);
        var frameCtor = Assert.Single(typeof(UiFrameContext).GetConstructors(Members));
        var frame = (UiFrameContext)frameCtor.Invoke([host, default(UiMode), 1280, 720, new UiBindings()]);
        var seen = typeof(StatsUi).GetField("hudButtonSeen", BindingFlags.Static | BindingFlags.NonPublic)!;
        string before = StatsUi.Position;
        bool wasOpen = StatsUi.open;
        object? wasSeen = seen.GetValue(null);
        try
        {
            StatsUi.open = false;
            new LwSettings { RecordButton = position };
            seen.SetValue(null, twrButtonShows ? Environment.TickCount64 + 60_000 : long.MinValue / 2);
            var root = (UiNode)typeof(StatsUi).GetMethod("BuildFrame", Members)!.Invoke(record, [frame])!;
            Assert.Equal(shown, root.Children.Any(c => c.Text == "Squad record"));
        }
        finally { (StatsUi.Position, StatsUi.open) = (before, wasOpen); seen.SetValue(null, wasSeen); }
    }

    [SkippableFact]
    public void Hud_puts_a_square_button_just_above_the_build_button()
    {
        var ui = typeof(UiRegistration);
        if (ui.GetMethod("AddScreenControls") is null) throw new SkipException("can't run here: ui.GetMethod('AddScreenControls') is null");
        var hostType = ui.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var constructor = Assert.Single(ui.GetConstructors(Members));
        using var registration = (UiRegistration)constructor.Invoke([host, "record-hud-test",
            .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        new StatsUi().Register(registration);

        var screens = hostType.GetProperty("Screens", Members)!.GetValue(host)!;
        var entries = (IEnumerable)screens.GetType().GetField("_entries", Members)!.GetValue(screens)!;
        var entry = Assert.Single(entries.Cast<object>(), e => e.GetType().GetProperty("Screen")!.GetValue(e) as string == "hud" &&
            e.GetType().GetProperty("Anchor")!.GetValue(e) as string == "BuildButton");
        Assert.Equal("Above", entry.GetType().GetProperty("Placement")!.GetValue(entry)!.ToString());
        var build = (Delegate)entry.GetType().GetProperty("Build")!.GetValue(entry)!;

        var frameCtor = Assert.Single(typeof(UiFrameContext).GetConstructors(Members));
        var frame = (UiFrameContext)frameCtor.Invoke([host, default(UiMode), 1280, 720, new UiBindings()]);
        var contextType = build.GetType().GenericTypeArguments[0];
        var contextCtor = Assert.Single(contextType.GetConstructors(Members));
        UiNode? Button(UiRect anchor) => (UiNode?)build.DynamicInvoke(contextCtor.Invoke([
            null, "BuildButton", anchor, null, frame, .. contextCtor.GetParameters().Skip(5).Select(_ => (object?)null)]));

        var hammer = new UiRect(1220, 450, 50, 50);
        string look = StatsUi.Look;
        try
        {
            OutpostMemories.LineShownAt = long.MinValue / 2;   // another test may have shown the outpost panel's row just now
            // the vanilla look: the button sits on the build button's rusted plate, wider and taller than it and centred on it
            StatsUi.Look = "Vanilla";
            var plate = Assert.IsType<UiNode>(Button(hammer));
            var onPlate = Assert.Single(plate.Children);
            Assert.Equal("TWR", onPlate.Text);
            var plated = plate.Placement.Resolve(hammer with { Y = hammer.Y - hammer.Height });
            Assert.True(plated.Width > hammer.Width && plated.Height > hammer.Height - 3);
            Assert.Equal(hammer.X + hammer.Width / 2, plated.X + plated.Width / 2, 0.01);
            var inner = onPlate.Placement.Resolve(plated);
            Assert.Equal(hammer.X, inner.X, 0.01);
            Assert.Equal(hammer.Width, inner.Width, 0.01);
            // play test cr: the build button's size, centred on its plate, and the plate rests on the build button's plate (same margin)
            Assert.Equal(hammer.Height, inner.Height, 0.01);
            Assert.Equal(plated.Y + plated.Height / 2, inner.Y + inner.Height / 2, 0.01);
            float margin = (plated.Height - inner.Height) / 2;
            Assert.Equal(hammer.Y - margin, plated.Y + plated.Height, 0.01);
            // while the outpost panel shows its history row (a row taller, over this spot) the button steps aside
            OutpostMemories.LineShownAt = Environment.TickCount64;
            Assert.Null(Button(hammer));
            OutpostMemories.LineShownAt = long.MinValue / 2;

            StatsUi.Look = "Plain";
            var button = Assert.IsType<UiNode>(Button(hammer));
            Assert.Equal("TWR", button.Text);
            var placed = button.Placement.Resolve(hammer with { Y = hammer.Y - hammer.Height });
            Assert.Equal(hammer.X, placed.X);
            Assert.Equal(hammer.Width, placed.Width);
            Assert.Equal(hammer.Y - hammer.Height, placed.Y);                                  // the same square, one up
            Assert.True(placed.Y + placed.Height < hammer.Y && placed.Y + placed.Height > hammer.Y - 10);
            Assert.Null(Button(new UiRect(1220, 20, 50, 50)));        // no room above: nothing
            StatsUi.ShowHudButton = false;                              // the setting hides it
            Assert.Null(Button(hammer));
            StatsUi.ShowHudButton = true;
        }
        finally { StatsUi.ShowHudButton = true; StatsUi.Look = look; }
    }
}
