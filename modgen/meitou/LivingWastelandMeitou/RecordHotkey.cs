// A key that opens and closes the Squad record window (the "Record hotkey" setting; shared by the Living Wasteland helper and Squad Record).
// The native Controls action is opt-in on builds that expose it. The fallback is a Harmony postfix on PlayerInterface.UiKey(key, ctrl,
// shift): it acts only when the interface did not take the key (__result false: edit boxes,
// Esc and the game's windows come first) and only on the bare key and while the HUD shows, so it runs before the game's key bindings without stealing a used one.
// The default keys (U, N, O) are bound by neither Kenshi's default controls nor Meitou. The method is looked up by name in one place; if it
// is missing or the patch fails, the hotkey is off with one log line and the button still works. Only the window's open flag is touched.
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

public static class RecordHotkey
{
    public static readonly string[] Keys = ["U", "N", "O", "Off"];
    public static volatile string Key = Keys[0];
    static (object Action, string Preferred)? nativeDefault;
    static string? pendingNotice;
    static int noticed;

    /// <summary>PlayerInterface.UiKey(key, ctrl, shift), looked up by name in one place (the hotkey and the search box's typing use it); null
    /// when it is not there in that form.</summary>
    public static MethodInfo? UiKeyMethod()
    {
        var target = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("Meitou.Game.PlayerInterface", false))
            .FirstOrDefault(t => t is not null)
            ?.GetMethod("UiKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return target is not null && target.ReturnType == typeof(bool) && target.GetParameters() is [{ Name: "key" }, { Name: "ctrl" }, { Name: "shift" }]
            ? target : null;
    }

    /// <summary>Installs the Settings input and one hotkey path.</summary>
    public static bool Install(ModContext context, Harmony harmony, Action<string> log, bool useNative)
    {
        UiInput.Install(harmony, log);
        if (useNative && TryRegisterNative(context, log))
        {
            InstallDefaultFallback(harmony, log);
            return true;
        }
        try
        {
            if (UiKeyMethod() is not { } target)
            {
                log("record hotkey: PlayerInterface.UiKey(key, ctrl, shift) not found; the hotkey is off (the button still works)");
                return false;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(RecordHotkey).GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic)));
            return true;
        }
        catch (Exception e)
        {
            log($"record hotkey: patching failed ({e.GetBaseException().Message}); the hotkey is off (the button still works)");
            return false;
        }
    }

    internal static bool TryRegisterNative(ModContext context, Action<string> log)
    {
        try
        {
            var add = typeof(ModContext).GetMethod("AddKeyAction");
            if (add?.GetParameters() is not
                [{ ParameterType: var name }, { ParameterType: var label },
                 { ParameterType: var pressed }, { ParameterType: var bindings }] ||
                name != typeof(string) || label != typeof(string) || !pressed.IsGenericType ||
                pressed.GetGenericTypeDefinition() != typeof(Action<>) || bindings.GetElementType() is not { } binding ||
                !bindings.IsSZArray)
            {
                log("record hotkey: native Controls action unavailable; using the legacy hotkey");
                return false;
            }

            string preferred = Key;
            bool hasDefault = preferred != "Off" && Keys.Contains(preferred);
            var defaults = Array.CreateInstance(binding, hasDefault ? 1 : 0);
            if (hasDefault)
            {
                var keyType = binding.Assembly.GetType("Meitou.Game.Host.Input.Key", throwOnError: true)!;
                var of = binding.GetMethod("Of", BindingFlags.Public | BindingFlags.Static, [keyType])
                    ?? throw new MissingMethodException(binding.FullName, "Of(Key)");
                defaults.SetValue(of.Invoke(null, [Enum.Parse(keyType, preferred)]), 0);
            }

            var press = typeof(RecordHotkey).GetMethod(nameof(NativePress), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(pressed.GetGenericArguments()[0]).CreateDelegate(pressed);
            if (add.Invoke(context, ["squad-record", "Toggle Squad record", press, defaults]) is { } action && hasDefault)
                nativeDefault = (action, preferred);
        }
        catch (Exception e)
        {
            log($"record hotkey: native registration failed ({e.GetBaseException().Message}); using the legacy hotkey");
            return false;
        }
        log("record hotkey: registered in Settings > Controls");
        return true;
    }

    static void InstallDefaultFallback(Harmony harmony, Action<string> log)
    {
        try
        {
            if (nativeDefault is not { } registration) return;
            var bindings = registration.Action.GetType().Assembly.GetType("Meitou.Game.Host.Input.InputBindings");
            if (bindings?.GetMethod("UseModActions") is { } use)
                harmony.Patch(use, postfix: new HarmonyMethod(typeof(RecordHotkey)
                    .GetMethod(nameof(AfterModBindings), BindingFlags.Static | BindingFlags.NonPublic)));
        }
        catch (Exception e)
        {
            log($"record hotkey: could not install a default key fallback ({e.GetBaseException().Message})");
        }
    }

    // Meitou lays out saved and default keys for all mods before this runs. Check its own map before assigning anything.
    static void AfterModBindings(object __instance, IEnumerable __0, IReadOnlyDictionary<string, Dictionary<string, string>>? __1)
    {
        if (nativeDefault is not { } registration || !__0.Cast<object>().Contains(registration.Action)) return;
        var action = registration.Action;
        try
        {
            var type = action.GetType();
            if (type.GetProperty("Keys")?.GetValue(action) is not IEnumerable keys || keys.Cast<object>().Any() ||
                type.GetProperty("Owner")?.GetValue(action) is not string owner ||
                __1?.TryGetValue(owner, out var saved) == true && saved.ContainsKey("squad-record")) return;

            var map = __instance.GetType();
            var holder = map.GetMethod("Holder", BindingFlags.Instance | BindingFlags.NonPublic);
            var set = map.GetMethod("Set");
            var number = type.GetProperty("Action")?.GetValue(action);
            if (holder is null || set is null || number is null) return;
            var binding = holder.GetParameters()[0].ParameterType;
            var key = type.Assembly.GetType("Meitou.Game.Host.Input.Key", throwOnError: true)!;
            var of = binding.GetMethod("Of", [key])!;
            var reserved = map.GetMethod("Reserved")!;
            var hostKey = map.GetMethod("HostKey")!;
            foreach (string name in Keys)
            {
                if (name == "Off" || name == registration.Preferred) continue;
                var candidate = of.Invoke(null, [Enum.Parse(key, name)]);
                if (reserved.Invoke(null, [candidate]) is true || hostKey.Invoke(null, [candidate]) is true ||
                    holder.Invoke(__instance, [candidate, number]) is not null) continue;
                var replacement = Array.CreateInstance(binding, 1);
                replacement.SetValue(candidate, 0);
                set.Invoke(__instance, [number, replacement]);
                ShowFallbackOnce($"Squad record now uses {name}. Change it in Settings > Controls.");
                return;
            }
            ShowFallbackOnce("Set a Squad record key in Settings > Controls.");
        }
        catch (Exception e)
        {
            RecordHost.Log($"record hotkey: fallback failed ({e.GetBaseException().Message})");
        }
    }

    static void ShowFallbackOnce(string message)
    {
        if (Interlocked.Exchange(ref noticed, 1) != 0) return;
        RecordHost.Log($"record hotkey: {message}");
        Volatile.Write(ref pendingNotice, message);
    }

    internal static string? TakeNotice() => Interlocked.Exchange(ref pendingNotice, null);

    static void NativePress<T>(T _)
    {
        if (UiInput.Typing) return;                                    // a letter for a text box
        StatsUi.open = !StatsUi.open;
    }

    static PropertyInfo? visible;

    static void Postfix(object __instance, object key, bool ctrl, bool shift, ref bool __result)
    {
        if (__result || ctrl || shift || UiInput.Typing) return;
        visible ??= __instance.GetType().GetProperty("UiVisible");
        if (visible?.GetValue(__instance) is false) return;          // the HUD is hidden (photo mode, a menu): leave the window be
        string want = Key;
        if (want == "Off" || key?.ToString() != want) return;
        StatsUi.open = !StatsUi.open;
        __result = true;
    }
}
