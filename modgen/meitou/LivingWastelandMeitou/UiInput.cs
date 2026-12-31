// What the Squad record window needs from the game's input that the mod UI API does not give (shared by the Living Wasteland helper and
// Squad Record; installed with the hotkey, RecordHotkey.cs):
// * The mouse, for the Settings tab's hover descriptions: a Harmony prefix on Draw of both UI painters (Meitou.Game...UiPainter.Draw(controls,
//   width, height, mouse, ...)), the call that already decides which button is under the mouse, keeps the last real position (the loading
//   screen passes -1, -1). Read only; the argument is found by its type, so a reordered signature still works.
// * Keys for the open window: PgUp, PgDn, Home, End and Esc (StatsUi.TakesKey); the game skips them meanwhile. Home and End are the search
//   box's while it has the keys. The box itself is Meitou's own text box, so it takes every alphabet, and the game holds its shortcuts back.
// Anything not found switches that part off with one log line: no hover boxes (clicking a setting's name still shows its description), or
// no keys (the wheel and the scroll bar still work).
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;

namespace LivingWasteland.MeitouMod;

public static class UiInput
{
    static float mx = -1, my = -1;
    public static bool HasMouse { get; private set; }
    public static Vector2 Mouse => new(mx, my);

    /// <summary>Whether a text box has the keys (the game's own flag, PlayerInterface.UiEditing), ours or the game's.</summary>
    public static bool Typing
    {
        get => typing || game is not null && editing?.GetValue(game) is true;
        internal set => typing = value;                                         // world tests, which have no PlayerInterface
    }
    static volatile bool typing;
    static object? game;
    static PropertyInfo? editing;
    static readonly object gate = new();
    static string query = "";
    public static string Query { get { lock (gate) return query; } set { lock (gate) query = value ?? ""; } }

    /// <summary>Patches the painter (mouse) and the key handler (typing); each part that fails is off with a log line.</summary>
    public static void Install(Harmony harmony, Action<string> log)
    {
        // the Meitou interface style (the default since 0.27.1) draws every mod window with a painter of its own, so the Faithful one alone left
        // the box under the settings empty there (the owner, 2026-12-31)
        int painters = 0;
        foreach (string name in (string[])["Meitou.Game.Rendering.Ui.UiPainter", "Meitou.Game.Ui.Hud.MeitouControlPainter"])
            try
            {
                var draw = GameType(name)?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(m => m.Name == "Draw" && m.GetParameters().Any(p => p.ParameterType == typeof(Vector2)));
                if (draw is null) continue;
                // Prefer a typed positional prefix so every frame avoids Harmony boxing all arguments into object[].
                int mouseIndex = Array.FindIndex(draw.GetParameters(), p => p.ParameterType == typeof(Vector2));
                string prefixName = mouseIndex is >= 0 and <= 7 ? "DrawPrefix" + mouseIndex : nameof(DrawPrefix);
                harmony.Patch(draw, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic)));
                painters++;
            }
            catch (Exception e) { log($"settings hover: patching {name} failed ({e.GetBaseException().Message})"); }
        if (painters == 0) log("settings hover: no UI painter was found; hover descriptions are off (click a setting's name instead)");

        try
        {
            var dock = GameType("Meitou.Game.Ui.Hud.CommandDock");
            var build = dock?.GetMethod("DrawBuildButton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var whole = dock?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "Draw" && m.GetParameters() is [_, _, { Name: "placement" }, ..]);
            if (build?.GetParameters() is [_, _, { } at, ..] && at.ParameterType == typeof(UiRect) && whole is not null)
            {
                dockVisible = whole.GetParameters()[2].ParameterType.GetProperty("Visible");
                harmony.Patch(whole, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(nameof(DockPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(build, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(nameof(BuildButtonPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                FindsBuildButton = true;
            }
        }
        catch (Exception e) { log($"squad record: the HUD's build button could not be followed ({e.GetBaseException().Message}); the TWR button goes in the column"); }

        try
        {
            if (RecordHotkey.UiKeyMethod() is { } ui)
            {
                harmony.Patch(ui, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(nameof(KeyPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                editing = ui.DeclaringType?.GetProperty("UiEditing", BindingFlags.Instance | BindingFlags.Public);
            }
            else log("squad record: the key handler was not found; PgUp, PgDn, Home, End and Esc are the game's while the window is open");
        }
        catch (Exception e) { log($"squad record: patching the key handler failed ({e.GetBaseException().Message}); PgUp, PgDn, Home, End and Esc are the game's"); }
    }

    /// <summary>Whether the Meitou style's HUD tells us where it draws its build button. It takes no mod buttons round it, so ours goes by this.</summary>
    internal static bool FindsBuildButton { get; private set; }
    static UiRect? buildButton;
    static long dockAt = long.MinValue / 2;
    static PropertyInfo? dockVisible;
    /// <summary>Where that HUD drew its build button within the last second (a slow frame must not make ours blink), or null.</summary>
    internal static UiRect? BuildButton => Environment.TickCount64 - dockAt < 1000 ? buildButton : null;
    static void BuildButtonPrefix(UiRect __2) => buildButton = __2;
    // the HUD keeps a picture of the dock while nothing on it changes (a paused game), and draws no button of its own then: its place still holds
    static void DockPrefix(object __2) { if (dockVisible?.GetValue(__2) is not false) dockAt = Environment.TickCount64; }

    /// <summary>One of the game's types: by its full name in the current source, else any type of that name (a listing that cannot load every type
    /// still gives the ones it could).</summary>
    static Type? GameType(string full)
    {
        string name = full[(full.LastIndexOf('.') + 1)..];
        var asms = AppDomain.CurrentDomain.GetAssemblies();
        foreach (var a in asms)
            if (a.GetType(full, false) is { } t) return t;
        foreach (var a in asms)
        {
            if (a.GetName().Name is not { } n || !n.StartsWith("Meitou", StringComparison.Ordinal)) continue;
            Type?[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch { continue; }
            if (types.FirstOrDefault(t => t?.Name == name) is { } found) return found;
        }
        return null;
    }

    static void RecordMouse(Vector2 v)
    {
        if (v.X >= 0 && v.Y >= 0) { mx = v.X; my = v.Y; HasMouse = true; }
    }

    static void DrawPrefix0(Vector2 __0) => RecordMouse(__0);
    static void DrawPrefix1(Vector2 __1) => RecordMouse(__1);
    static void DrawPrefix2(Vector2 __2) => RecordMouse(__2);
    static void DrawPrefix3(Vector2 __3) => RecordMouse(__3);
    static void DrawPrefix4(Vector2 __4) => RecordMouse(__4);
    static void DrawPrefix5(Vector2 __5) => RecordMouse(__5);

    static void DrawPrefix6(Vector2 __6) => RecordMouse(__6);
    static void DrawPrefix7(Vector2 __7) => RecordMouse(__7);

    static void DrawPrefix(object[] __args)
    {
        foreach (var a in __args)
            if (a is Vector2 v)
            {
                RecordMouse(v);
                return;
            }
    }

    /// <summary>False (the key is ours, the game skips it) for the keys the open window scrolls with and steps back with.</summary>
    static bool KeyPrefix(object __instance, object key, bool ctrl, ref bool __result)
    {
        game = __instance;
        if (ctrl || !StatsUi.open) return true;
        string k = key?.ToString() ?? "";
        if (!StatsUi.TakesKey(k) || k is "Home" or "End" && Typing) return true;
        StatsUi.Key(k);
        __result = true;
        return false;
    }
}
