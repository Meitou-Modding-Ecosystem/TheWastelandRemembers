using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Modding;
using Xunit;

/// <summary>
/// The TWR button on Meitou's native GPU HUD (0.27.1+, <c>ModContext.MeitouUi.AddNavButton</c>). On an older Meitou there is no
/// <c>MeitouUi</c> and nothing is registered; on a newer one the button lands in the HUD's nav buttons and clicking it toggles the window.
/// </summary>
[Collection("settings")]
public sealed class NativeHudButtonWorldTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    [Fact]
    public void The_button_is_registered_where_the_native_HUD_exists_and_skipped_elsewhere()
    {
        var ctx = RecordHotkeyWorldTests.Context();
        bool hasApi = typeof(ModContext).GetProperty("MeitouUi") is not null;
        bool open = false;
        var logged = new List<string>();
        bool added = NativeHudButton.Register(ctx, "twr", "TWR", "tip", () => open, () => open = !open, logged.Add);
        Assert.Equal(hasApi, added);
        if (!hasApi)
        {
            Assert.Empty(logged);
            return;
        }

        var api = typeof(ModContext).GetProperty("MeitouUi")!.GetValue(ctx)!;
        var pending = (IList)api.GetType().GetField("Pending", Any)!.GetValue(api)!;
        // newer Meitou queues the mod's image folder first, when the API is made; the button is the one Register added, the last
        Assert.NotEmpty(pending);

        // Commit it to a HUD host as Meitou does, then press the button the way the Command Dock does.
        var hostType = api.GetType().Assembly.GetType("Meitou.Game.Ui.Hud.ModHudHost");
        Assert.NotNull(hostType);
        // the host needs a running HUD to construct; only its nav-button list matters here
        var host = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(hostType!);
        var field = hostType!.GetField("_navButtons", Any)!;
        field.SetValue(host, Activator.CreateInstance(field.FieldType));
        ((Delegate)pending[^1]!).DynamicInvoke(host);
        var buttons = (IList)field.GetValue(host)!;
        var button = Assert.Single(buttons.Cast<object>());
        var type = button.GetType();
        object? Member(string name) => type.GetProperty(name, Any)?.GetValue(button) ?? type.GetField(name, Any)?.GetValue(button);
        Assert.Equal("TWR", Member("Label"));
        Assert.Equal("tip", Member("Tooltip"));
        var isActive = (Delegate)type.GetProperties(Any).Select(p => p.GetValue(button)).OfType<Delegate>()
            .First(d => d.Method.ReturnType == typeof(bool) || d.GetType().GenericTypeArguments.LastOrDefault() == typeof(bool));
        var onClick = (Delegate)type.GetProperties(Any).Select(p => p.GetValue(button)).OfType<Delegate>()
            .First(d => d.GetType().GetGenericTypeDefinition() == typeof(Action<>));
        Assert.False((bool)isActive.DynamicInvoke([null])!);
        onClick.DynamicInvoke([null]);
        Assert.True(open);
        Assert.True((bool)isActive.DynamicInvoke([null])!);
        onClick.DynamicInvoke([null]);
        Assert.False(open);
    }

    [Fact]
    public void A_context_without_the_native_HUD_api_is_left_alone()
    {
        Assert.False(NativeHudButton.Register(new object(), "twr", "TWR", "tip", () => false, () => { }));
    }
}
