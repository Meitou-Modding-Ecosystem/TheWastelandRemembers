using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LivingWasteland.MeitouMod;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Xunit;

/// <summary>The Meitou interface style (the default since 0.27.1) draws mod windows and its HUD with classes of its own. The owner's screenshots of
/// 20261231do: a setting under the mouse, the box below still saying "Point at a setting", and no TWR button above the build button.</summary>
[Collection("settings")]
public sealed class MeitouStyleWorldTests
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string Id = "twr.test.meitou-style";

    static MethodBase Game(string type, string method) =>
        typeof(UiRegistration).Assembly.GetType(type)?.GetMethods(All).FirstOrDefault(m => m.Name == method && m.DeclaringType!.FullName == type)
        ?? throw new SkipException($"can't run here: no {type}.{method}");

    // The hooks run before the engine's own code, which has nothing to draw on here and stops at once.
    static void Call(MethodBase method, params (int At, object Value)[] given)
    {
        var args = method.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
        foreach (var (at, value) in given) args[at] = value;
        try { method.Invoke(method.IsStatic ? null : RuntimeHelpers.GetUninitializedObject(method.DeclaringType!), args); }
        catch (TargetInvocationException) { }
    }

    static void With(MethodBase target, Action act)
    {
        var harmony = new Harmony(Id);
        if (target.DeclaringType!.GetMethods(All).FirstOrDefault(m => m.Name == "Draw") is { } whole) harmony.Unpatch(whole, HarmonyPatchType.Prefix);
        harmony.Unpatch(target, HarmonyPatchType.Prefix);     // what other tests' copies of the helper left there
        try { UiInput.Install(harmony, _ => { }); act(); }
        finally { harmony.UnpatchAll(Id); typeof(UiInput).GetField("dockAt", All)!.SetValue(null, long.MinValue / 2); }
    }

    [SkippableFact]
    public void The_mouse_is_known_when_the_meitou_style_draws_the_window()
    {
        var draw = Game("Meitou.Game.Ui.Hud.MeitouControlPainter", "Draw");
        int mouse = Array.FindIndex(draw.GetParameters(), p => p.ParameterType == typeof(Vector2));
        With(draw, () =>
        {
            Call(draw, (mouse, new Vector2(613, 541)));
            Assert.True(UiInput.HasMouse);
            Assert.Equal(new Vector2(613, 541), UiInput.Mouse);
            Call(draw, (mouse, new Vector2(-1, -1)));         // the loading screen has none
            Assert.Equal(new Vector2(613, 541), UiInput.Mouse);
        });
    }

    [SkippableTheory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void The_twr_button_sits_above_the_meitou_styles_build_button(bool setting, bool shown)
    {
        var build = Game("Meitou.Game.Ui.Hud.CommandDock", "DrawBuildButton");
        var hostType = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var constructor = Assert.Single(typeof(UiRegistration).GetConstructors(All), c => !c.IsStatic);
        using var registration = (UiRegistration)constructor.Invoke([host, "meitou-style-test",
            .. constructor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        var record = new StatsUi();
        record.Register(registration);
        var frame = (UiFrameContext)Assert.Single(typeof(UiFrameContext).GetConstructors(All), c => !c.IsStatic)
            .Invoke([host, default(UiMode), 1920, 1080, new UiBindings()]);
        var seen = typeof(StatsUi).GetField("hudButtonSeen", All)!;
        var before = (StatsUi.ShowHudButton, StatsUi.Position, StatsUi.open, OutpostMemories.LineShownAt, seen.GetValue(null));
        List<UiNode> Drawn() => [.. ((UiNode)typeof(StatsUi).GetMethod("BuildFrame", All)!.Invoke(record, [frame])!).Children];
        With(build, () =>
        {
            try
            {
                Assert.True(UiInput.FindsBuildButton);
                (StatsUi.ShowHudButton, StatsUi.Position, StatsUi.open, OutpostMemories.LineShownAt) = (setting, "Auto", false, long.MinValue / 2);
                seen.SetValue(null, long.MinValue / 2);
                var hammer = new UiRect(1848, 787, 54, 42);
                Call(build, (2, hammer));
                Assert.DoesNotContain(Drawn(), n => n.Text == "TWR");                // the HUD isn't drawn
                var dock = Game("Meitou.Game.Ui.Hud.CommandDock", "Draw");
                object Placed(bool visible)
                {
                    var type = dock.GetParameters()[2].ParameterType;
                    var placement = Activator.CreateInstance(type, nonPublic: true)!;
                    type.GetProperty("Visible")!.SetValue(placement, visible);
                    return placement;
                }
                Call(dock, (2, Placed(false)));
                Assert.DoesNotContain(Drawn(), n => n.Text == "TWR");                // hidden by the player
                Call(dock, (2, Placed(true)));                                       // a paused game: the kept picture of the dock, no button drawn
                var drawn = Drawn();
                var twr = drawn.SingleOrDefault(n => n.Text == "TWR");
                Assert.Equal(shown, twr is not null);
                Assert.Equal(!shown, drawn.Any(n => n.Text == "Squad record"));      // one button at a time on Auto
                if (twr is null) return;
                var at = twr.Placement.Resolve(new UiRect(0, 0, 1920, 1080));
                Assert.Equal((hammer.X, hammer.Width, hammer.Height), (at.X, at.Width, at.Height));
                Assert.True(at.Y + at.Height < hammer.Y && at.Y + at.Height > hammer.Y - 10);
                Call(build, (2, new UiRect(1848, 4, 54, 38)));                       // the dock at the top of the screen
                var under = Drawn().Single(n => n.Text == "TWR").Placement.Resolve(new UiRect(0, 0, 1920, 1080));
                Assert.InRange(under.Y, 252, 262);
                OutpostMemories.LineShownAt = Environment.TickCount64;               // the town panel is over this spot
                Assert.DoesNotContain(Drawn(), n => n.Text == "TWR");
            }
            finally { (StatsUi.ShowHudButton, StatsUi.Position, StatsUi.open, OutpostMemories.LineShownAt) = (before.Item1, before.Item2, before.Item3, before.Item4); seen.SetValue(null, before.Item5); }
        });
    }

    [Theory]
    [InlineData(true, "   ")]
    [InlineData(false, "")]
    public void An_atlas_pages_wrapped_lines_start_where_the_first_does(bool hang, string start)
    {
        var rows = new List<ViewRow> { new(RowKind.Text, "Three caravans have stopped paying her with their lives, and her band camps a few nights at a time.") };
        var wrapped = (List<ViewRow>)typeof(StatsUi).GetMethod("WrapRows", All)!.Invoke(null, [rows, 40, hang])!;
        Assert.True(wrapped.Count > 1);
        Assert.All(wrapped.Skip(1), row => Assert.True(row.Text.StartsWith(start, StringComparison.Ordinal) && char.IsLetter(row.Text[start.Length])));
    }
}
