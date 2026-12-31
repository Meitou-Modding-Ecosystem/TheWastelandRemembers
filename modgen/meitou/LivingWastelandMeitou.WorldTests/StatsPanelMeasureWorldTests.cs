using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Xunit;

/// <summary>MeasuredWidth / NoticeWidth / overlay Build must survive a Measurer that throws non-ArgumentException exceptions.</summary>
[Collection("settings")]
public sealed class StatsPanelMeasureWorldTests : IDisposable
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    readonly object? host;
    readonly UiRegistration? registration;
    readonly UiFrameContext? frame;
    readonly PropertyInfo? measurerProp;
    readonly StatsUi ui = new("measurer-test");
    readonly MethodInfo? build = typeof(StatsUi).GetMethod("Build", Any);
    readonly MethodInfo? measuredWidth = typeof(StatsUi).GetMethod("MeasuredWidth", StaticAny);

    readonly bool prevOpen;
    readonly bool prevTyping;
    readonly List<Notices.Notice> prevShown;
    readonly List<object> prevSent;
    readonly object? prevNoticesRecent;
    readonly int prevShownCount;

    public StatsPanelMeasureWorldTests()
    {
        var hostType = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", false);
        measurerProp = hostType?.GetProperty("Measurer", Any);
        if (hostType is not null && measurerProp is not null && measuredWidth is not null && typeof(UiFrameContext).GetMethod("Measure") is not null)
        {
            host = Activator.CreateInstance(hostType, nonPublic: true)!;
            var ctor = Assert.Single(typeof(UiRegistration).GetConstructors(Any));
            registration = (UiRegistration)ctor.Invoke([host, "measurer-test",
                .. ctor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            ui.Register(registration);
            var frameCtor = Assert.Single(typeof(UiFrameContext).GetConstructors(Any));
            frame = (UiFrameContext)frameCtor.Invoke([host, default(UiMode), 1600, 900, new UiBindings()]);
        }

        prevOpen = StatsUi.open;
        prevTyping = UiInput.Typing;
        prevShown = new List<Notices.Notice>((List<Notices.Notice>)typeof(Notices).GetField("shown", StaticAny)!.GetValue(null)!);
        prevSent = ((System.Collections.IList)typeof(Notices).GetField("sent", StaticAny)!.GetValue(null)!).Cast<object>().ToList();
        prevNoticesRecent = typeof(Notices).GetField("recent", StaticAny)!.GetValue(null)!;
        prevShownCount = (int)typeof(Notices).GetField("shownCount", StaticAny)!.GetValue(null)!;
    }

    public void Dispose()
    {
        StatsUi.open = prevOpen;
        UiInput.Typing = prevTyping;
        var shown = (List<Notices.Notice>)typeof(Notices).GetField("shown", StaticAny)!.GetValue(null)!;
        shown.Clear();
        shown.AddRange(prevShown);
        var sent = (System.Collections.IList)typeof(Notices).GetField("sent", StaticAny)!.GetValue(null)!;
        sent.Clear();
        foreach (var item in prevSent) sent.Add(item);
        typeof(Notices).GetField("recent", StaticAny)!.SetValue(null, prevNoticesRecent);
        typeof(Notices).GetField("shownCount", StaticAny)!.SetValue(null, prevShownCount);
        registration?.Dispose();
    }

    static IEnumerable<UiNode> All(UiNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var inner in All(child)) yield return inner;
    }

    [SkippableFact]
    public void MeasuredWidth_catches_measurer_failures_and_NoticeWidth_uses_length_fallback()
    {
        Skip.If(measurerProp is null || frame is null || measuredWidth is null, "this Meitou has no UiFrameContext.Measure / UiHost.Measurer");
        float s = 1f, screenW = 1600f;
        string text = "boom notice";
        float expectedFallback = Math.Min(screenW * 0.5f, text.Length * 9.5f * s + 28 * s);

        foreach (var failure in new Exception[]
        {
            new InvalidOperationException("boom"),
            new NullReferenceException("null inside measurer"),
            new InvalidOperationException("wrapped"),   // even a directly thrown reflection-shaped wrapper must not drop notices
        })
        {
            measurerProp.SetValue(host, (Func<string, string, float, Vector2>)((_, _, _) => throw failure));
            Assert.Equal(0f, (float)measuredWidth.Invoke(null, [frame, text, 0.9f])!);
            Assert.Equal(expectedFallback, StatsUi.NoticeWidth(frame, text, screenW, s));
        }

        // A working measurer is still used: UiHost.Measurer takes (font, text, scale).
        measurerProp.SetValue(host, (Func<string, string, float, Vector2>)((_, t, scale) => new Vector2(t.Length * 10f * scale, 12f)));
        Assert.Equal(4 * 10f * 0.9f, (float)measuredWidth.Invoke(null, [frame, "abcd", 0.9f])!, 4);
        Assert.Equal(36f + 28f, StatsUi.NoticeWidth(frame, "abcd", screenW, s), 4);
    }

    [SkippableFact]
    public void Build_keeps_window_and_notice_overlay_when_Measurer_throws_InvalidOperationException()
    {
        Skip.If(measurerProp is null || frame is null || measuredWidth is null || build is null, "this Meitou has no UiFrameContext.Measure / UiHost.Measurer");
        measurerProp.SetValue(host, (Func<string, string, float, Vector2>)((_, _, _) => throw new InvalidOperationException("boom")));

        StatsUi.open = true;
        var openRoot = (UiNode)build.Invoke(ui, [frame])!;
        Assert.DoesNotContain(All(openRoot), n => n.Text.Contains("couldn't be drawn", StringComparison.Ordinal));
        Assert.True(All(openRoot).Count(n => n.Kind == UiNodeKind.Button) > 5, "window tabs should draw, not the fallback shell");

        StatsUi.open = false;
        Notices.Controls("Measured fallback notice");
        Assert.True(Notices.HasAny);
        var closedRoot = (UiNode)build.Invoke(ui, [frame])!;
        Assert.Contains(All(closedRoot), n => n.Text == "Measured fallback notice");
    }
}
