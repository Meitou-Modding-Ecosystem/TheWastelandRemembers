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

    [Fact]
    public void Overview_registers_a_button_that_opens_the_shared_record()
    {
        var ui = typeof(UiRegistration);
        if (ui.GetMethod("AddScreenControls") is null) return;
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
        var wasOff = RecordHost.Off;
        try
        {
            RecordHost.Off = false;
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
            RecordHost.Off = true;
            Assert.Null(Button(narrow));
        }
        finally { (StatsUi.open, RecordHost.Off) = (wasOpen, wasOff); }
    }
}
