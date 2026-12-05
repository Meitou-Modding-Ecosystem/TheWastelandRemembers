using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Content;
using Meitou.Data;
using Meitou.Modding;
using Meitou.Simulation;
using Xunit;

[Collection("settings")]
public sealed class RecordHotkeyWorldTests
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    internal static ModContext Context()
    {
        var ctor = typeof(ModContext).GetConstructors(Instance).Single();
        var args = ctor.GetParameters();
        var info = new ModInfo("Living Wasteland", "LivingWasteland.mod", default);
        var manifest = new CodeModManifest("livingwasteland", 2, ["LivingWastelandMeitou.dll"], "LivingWasteland.MeitouMod.LwMod");
        var mod = args[0].ParameterType.GetConstructors(Instance).Single().Invoke([info, manifest]);
        var registry = Activator.CreateInstance(args[1].ParameterType, nonPublic: true);
        return (ModContext)ctor.Invoke([mod, registry, new GameDatabase(), W.Data([]), (Func<World?>)(() => null), null]);
    }

    [Fact]
    public void New_Wasteland_settings_prefer_the_native_record_key()
    {
        Assert.True(new LwSettings().NativeRecordHotkey);
    }

    [Fact]
    public void A_claimed_default_uses_a_free_key_and_keeps_a_saved_unbind()
    {
        if (typeof(ModContext).GetMethod("AddKeyAction") is not { } add) return;
        var ctx = Context();
        var assembly = add.ReturnType.Assembly;
        var bindingsType = assembly.GetType("Meitou.Game.Host.Input.InputBindings", throwOnError: true)!;
        var keyType = assembly.GetType("Meitou.Game.Host.Input.Key", throwOnError: true)!;
        var set = bindingsType.GetMethod("Set")!;
        var number = set.GetParameters()[0].ParameterType;
        var binding = set.GetParameters()[1].ParameterType.GetElementType()!;
        object MakeKey(string name) => binding.GetMethod("Of", [keyType])!.Invoke(null, [Enum.Parse(keyType, name)])!;
        object DefaultAction(int n) => Enum.ToObject(number, n);
        var harmony = new HarmonyLib.Harmony("test.recordhotkey.defaults");
        string savedKey = RecordHotkey.Key;
        try
        {
            RecordHotkey.Key = "U";
            Assert.True(RecordHotkey.Install(ctx, harmony, _ => { }, useNative: true));
            var pending = typeof(ModContext).GetProperty("Pending", Instance)!.GetValue(ctx)!;
            var list = pending.GetType().GetProperty("KeyActions", Instance)!.GetValue(pending)!;
            var action = Assert.Single(((IEnumerable)list).Cast<object>());
            action.GetType().GetProperty("Action", Instance)!.SetValue(action,
                bindingsType.GetField("FirstModAction", BindingFlags.Public | BindingFlags.Static)!.GetValue(null));
            var bindings = Activator.CreateInstance(bindingsType)!;
            var occupied = DefaultAction(1);
            var keys = Array.CreateInstance(binding, 1);
            keys.SetValue(MakeKey("U"), 0);
            set.Invoke(bindings, [occupied, keys]);
            var use = bindingsType.GetMethod("UseModActions")!;
            var actionKeys = action.GetType().GetProperty("Keys")!;
            use.Invoke(bindings, [list, new Dictionary<string, Dictionary<string, string>>
                { ["livingwasteland"] = new() { ["squad-record"] = "" } }]);
            Assert.Empty((IEnumerable)actionKeys.GetValue(action)!);
            Assert.Null(RecordHotkey.TakeNotice());
            use.Invoke(bindings, [list, null]);
            Assert.Equal(MakeKey("N"), Assert.Single(((IEnumerable)actionKeys.GetValue(action)!).Cast<object>()));
            Assert.Equal(MakeKey("U"), Assert.Single(((IEnumerable)bindingsType.GetMethod("Get")!
                .Invoke(bindings, [occupied])!).Cast<object>()));
            Assert.Equal("Squad record now uses N. Change it in Settings > Controls.", RecordHotkey.TakeNotice());
            use.Invoke(bindings, [list, null]);
            Assert.Null(RecordHotkey.TakeNotice());
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            RecordHotkey.Key = savedKey;
        }
    }

    [Theory]
    [InlineData("N")]
    [InlineData("Off")]
    public void Native_record_action_uses_the_initial_key_and_respects_search(string key)
    {
        var logs = new List<string>();
        if (typeof(ModContext).GetMethod("AddKeyAction") is null)
        {
            Assert.False(RecordHotkey.TryRegisterNative(null!, logs.Add));
            Assert.Contains("using the legacy hotkey", Assert.Single(logs));
            return;
        }

        var ctx = Context();
        var prior = (RecordHotkey.Key, StatsUi.open, UiInput.Typing, RecordHost.Off);
        try
        {
            RecordHotkey.Key = key;
            StatsUi.open = UiInput.Typing = RecordHost.Off = false;
            Assert.True(RecordHotkey.TryRegisterNative(ctx, logs.Add), string.Join(", ", logs));
            var pending = typeof(ModContext).GetProperty("Pending", Instance)!.GetValue(ctx)!;
            var actions = (IEnumerable)pending.GetType().GetProperty("KeyActions", Instance)!.GetValue(pending)!;
            var action = Assert.Single(actions.Cast<object>());
            Assert.Equal("squad-record", action.GetType().GetProperty("Name")!.GetValue(action));
            var defaults = ((IEnumerable)action.GetType().GetProperty("Defaults")!.GetValue(action)!).Cast<object>();
            if (key == "Off") Assert.Empty(defaults);
            else
            {
                var binding = Assert.Single(defaults);
                Assert.Equal(key, binding.GetType().GetProperty("Key")!.GetValue(binding)!.ToString());
            }

            var press = action.GetType().GetMethod("Press", Instance)!;
            var input = press.GetParameters()[0].ParameterType.GetConstructors().Single().Invoke(
                [null, Array.Empty<CharacterId>(), 0L, (Action<SimCommand>)(_ => throw new InvalidOperationException())]);
            press.Invoke(action, [input]);
            Assert.True(StatsUi.open);
            UiInput.Typing = true;
            press.Invoke(action, [input]);
            Assert.True(StatsUi.open);
            UiInput.Typing = false;
            press.Invoke(action, [input]);
            Assert.False(StatsUi.open);
            RecordHost.Off = true;
            press.Invoke(action, [input]);
            Assert.False(StatsUi.open);
            Assert.False((bool)action.GetType().GetProperty("Faulted", Instance)!.GetValue(action)!);
        }
        finally { (RecordHotkey.Key, StatsUi.open, UiInput.Typing, RecordHost.Off) = prior; }
    }
}
