// What the Squad record window needs from the game's input that the mod UI API does not give (shared by the Living Wasteland helper and
// Squad Record; installed with the hotkey, RecordHotkey.cs):
// * The mouse, for the Settings tab's hover descriptions: a Harmony prefix on the UI painter's Draw (Meitou.Game...UiPainter.Draw(controls,
//   width, height, mouse, ...)), the call that already decides which button is under the mouse, keeps the last real position (the loading
//   screen passes -1, -1). Read only; the argument is found by its type, so a reordered signature still works.
// * Keys for the open window: PgUp, PgDn, Home, End and Esc (StatsUi.TakesKey); the game skips them meanwhile.
// * Typing, for the window's search boxes: while the box is active, a Harmony prefix on PlayerInterface.UiKey takes letters, digits,
//   space and backspace for the query before anything else sees them (so "i" does not open the inventory); Enter or Esc ends typing, Esc
//   going no further. The game's text-focus flag (UiEditing) reads true meanwhile, so photo mode (P), chords and camera keys stay still.
// Anything not found switches that part off with one log line: no hover boxes (clicking a setting's name still shows its description), or
// no typing (the search box then says so).
using System.Numerics;
using System.Reflection;
using HarmonyLib;

namespace LivingWasteland.MeitouMod;

public static class UiInput
{
    static float mx = -1, my = -1;
    public static bool HasMouse { get; private set; }
    public static Vector2 Mouse => new(mx, my);

    public static volatile bool Typing;
    public static bool CanType { get; private set; }
    static readonly object gate = new();
    static string query = "";
    public static string Query { get { lock (gate) return query; } set { lock (gate) query = value ?? ""; } }

    /// <summary>Patches the painter (mouse) and the key handler (typing); each part that fails is off with a log line.</summary>
    public static void Install(Harmony harmony, Action<string> log)
    {
        try
        {
            var draw = Painter()?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "Draw" && m.GetParameters().Any(p => p.ParameterType == typeof(Vector2)));
            if (draw is null) log("settings hover: the UI painter was not found; hover descriptions are off (click a setting's name instead)");
            else
            {
                // Prefer a typed positional prefix so every frame avoids Harmony boxing all arguments into object[].
                int mouseIndex = Array.FindIndex(draw.GetParameters(), p => p.ParameterType == typeof(Vector2));
                string prefixName = mouseIndex is >= 0 and <= 5 ? "DrawPrefix" + mouseIndex : nameof(DrawPrefix);
                harmony.Patch(draw, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic)));
            }
        }
        catch (Exception e) { log($"settings hover: patching failed ({e.GetBaseException().Message}); hover descriptions are off"); }

        try
        {
            if (RecordHotkey.UiKeyMethod() is { } ui)
            {
                harmony.Patch(ui, prefix: new HarmonyMethod(typeof(UiInput).GetMethod(nameof(KeyPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                CanType = true;
                // seen in play (bv, 0.24): P typed into the box opened photo mode, which the game checks before the UI gets the key. The game
                // skips photo mode, hotkey chords and camera keys while one of its own text fields has focus (PlayerInterface.UiEditing,
                // read in 0.24.0); a postfix says the same while our box takes typing. Absent on a Meitou without it: one log line.
                if (ui.DeclaringType?.GetProperty("UiEditing", BindingFlags.Instance | BindingFlags.Public)?.GetGetMethod() is { } editing)
                    harmony.Patch(editing, postfix: new HarmonyMethod(typeof(UiInput).GetMethod(nameof(EditingPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                else log("settings search: this Meitou has no text-focus flag; P and camera keys may still act while typing");
            }
            else log("settings search: the key handler was not found; typing in the search box is off");
        }
        catch (Exception e) { log($"settings search: patching failed ({e.GetBaseException().Message}); typing in the search box is off"); }
    }

    /// <summary>The UI painter's type: by its name in the current source, else any type of that name (a listing that cannot load every type
    /// still gives the ones it could).</summary>
    static Type? Painter()
    {
        var asms = AppDomain.CurrentDomain.GetAssemblies();
        foreach (var a in asms)
            if (a.GetType("Meitou.Game.Rendering.Ui.UiPainter", false) is { } t) return t;
        foreach (var a in asms)
        {
            if (a.GetName().Name is not { } n || !n.StartsWith("Meitou", StringComparison.Ordinal)) continue;
            Type?[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch { continue; }
            if (types.FirstOrDefault(t => t?.Name == "UiPainter") is { } found) return found;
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

    static void DrawPrefix(object[] __args)
    {
        foreach (var a in __args)
            if (a is Vector2 v)
            {
                RecordMouse(v);
                return;
            }
    }

    /// <summary>The game's "a text field has focus" flag, also true while the search box takes typing.</summary>
    static void EditingPostfix(ref bool __result)
    {
        if (Typing && StatsUi.open) __result = true;
    }

    /// <summary>False (the key is ours, the game skips it) while the search box takes typing.</summary>
    static bool KeyPrefix(object key, bool ctrl, ref bool __result)
    {
        if (ctrl || !StatsUi.open) return true;
        string k = key?.ToString() ?? "";
        if (!Typing)
        {
            // the open window pages with PgUp, PgDn, Home and End, and Esc steps back (an Atlas entry to the list, then closes it)
            if (!StatsUi.TakesKey(k)) return true;
            StatsUi.Key(k);
            __result = true;
            return false;
        }
        lock (gate)
        {
            if (k.Length == 1 && k[0] is >= 'A' and <= 'Z') query = (query + char.ToLowerInvariant(k[0]))[..Math.Min(query.Length + 1, 40)];
            else if (k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1])) query = (query + k[1])[..Math.Min(query.Length + 1, 40)];
            else if (k == "Space") { if (query.Length > 0 && query[^1] != ' ' && query.Length < 40) query += " "; }
            else if (k == "Backspace") { if (query.Length > 0) query = query[..^1]; }
            else if (k is "Enter" or "Escape") Typing = false;
            else return true;                                               // anything else (F keys, arrows...) is the game's
        }
        __result = true;
        return false;
    }
}
