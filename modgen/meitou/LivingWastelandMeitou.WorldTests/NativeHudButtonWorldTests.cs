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
        // Meitou 0.47.0 (mod API 10) puts an entry of its own before the mod's, for the mod's image folder
        var ours = pending.Cast<Delegate>().First(d => d.Method.DeclaringType?.DeclaringType != api.GetType() || !d.Method.Name.Contains("ctor"));

        // Commit it to a HUD host as Meitou does, then press the button the way the Command Dock does.
        var hostType = api.GetType().Assembly.GetType("Meitou.Game.Ui.Hud.ModHudHost");
        Assert.NotNull(hostType);
        // the host needs a running HUD to construct; only its nav-button list matters here
        var host = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(hostType!);
        var field = hostType!.GetField("_navButtons", Any)!;
        field.SetValue(host, Activator.CreateInstance(field.FieldType));
        ours.DynamicInvoke(host);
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

    /// <summary>The owner, 2026-12-26: no Squad record button anywhere, whatever its setting. The dock shows two mods' buttons and scrolls the
    /// rest away (Meitou 0.48+), and ours counted as shown while it was scrolled away, so the button on the screen hid as well.</summary>
    [SkippableTheory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void The_button_on_the_screen_only_gives_way_to_a_dock_button_in_sight(int othersFirst, bool inSight)
    {
        Skip.If(typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.Hud.DockButtons") is null, "can't run here: this Meitou's dock doesn't scroll");
        var ctx = RecordHotkeyWorldTests.Context();
        var api = typeof(ModContext).GetProperty("MeitouUi")!.GetValue(ctx)!;
        var pending = (IList)api.GetType().GetField("Pending", Any)!.GetValue(api)!;
        pending.Clear();
        for (int i = 0; i < othersFirst; i++) Assert.True(NativeHudButton.Register(ctx, "other" + i, "O" + i, "", () => false, () => { }));
        Assert.True(NativeHudButton.Register(ctx, "twr", "TWR", "tip", StatsUi.NativeButtonActive, () => { }));
        Assert.False(NativeHudButton.InSight);          // no HUD yet

        var hostType = api.GetType().Assembly.GetType("Meitou.Game.Ui.Hud.ModHudHost")!;
        var host = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(hostType);
        var field = hostType.GetField("_navButtons", Any)!;
        field.SetValue(host, Activator.CreateInstance(field.FieldType));
        foreach (var commit in pending.Cast<Delegate>().ToList()) commit.DynamicInvoke(host);
        Assert.Equal(inSight, NativeHudButton.InSight);

        var seen = typeof(StatsUi).GetField("hudButtonSeen", BindingFlags.NonPublic | BindingFlags.Static)!;
        seen.SetValue(null, long.MinValue / 2);
        StatsUi.NativeButtonActive();
        Assert.Equal(inSight, (long)seen.GetValue(null)! > 0);
    }

    [Fact]
    public void A_context_without_the_native_HUD_api_is_left_alone()
    {
        Assert.False(NativeHudButton.Register(new object(), "twr", "TWR", "tip", () => false, () => { }));
    }
}
