using System.Linq.Expressions;
using System.Reflection;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// The TWR (or REC) button on Meitou's native GPU HUD (Meitou 0.27.1+, ModApi 7: <c>ModContext.MeitouUi.AddNavButton</c>, Command Dock
/// column 1). In the Meitou UI mode, the default, that HUD skips other mods' screen controls on the <c>hud</c> screen, so our square
/// button above the build button (<see cref="StatsUi"/>) does not show there; this one does. The Faithful mode keeps the old button.
/// Reached by reflection: the DLL is built against Meitou 0.17.3, where none of this exists, and it is skipped there.
/// </summary>
public static class NativeHudButton
{
    /// <summary>
    /// Registers the button on <paramref name="context"/>'s <c>MeitouUi</c>, if it has one. <paramref name="isActive"/> lights the
    /// button (the window is open); <paramref name="onClick"/> opens or closes the window. Returns whether it was registered.
    /// </summary>
    public static bool Register(object context, string id, string label, string tooltip, Func<bool> isActive, Action onClick,
        Action<string>? log = null)
    {
        try
        {
            var api = context.GetType().GetProperty("MeitouUi")?.GetValue(context);
            var add = api is null ? null : FindAddNavButton(api.GetType());
            if (add is null) return false;
            var ps = add.GetParameters();
            add.Invoke(api, [id, label, Wrap(ps[2].ParameterType, isActive), Wrap(ps[3].ParameterType, onClick), tooltip]);
            log?.Invoke($"native HUD: {label} button added to the Command Dock");
            var rowsKept = api!.GetType().Assembly.GetType("Meitou.Game.Ui.Hud.DockButtons")?.GetField("MaxRows", Any)?.GetRawConstantValue() as int?;
            inSight = null;
            if (rowsKept is { } rows) inSight = Watch(api, id, rows);
            return true;
        }
        catch (Exception error)
        {
            log?.Invoke($"native HUD: {label} button unavailable ({error.GetBaseException().Message})");
            return false;
        }
    }

    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    static Func<bool>? inSight;

    /// <summary>
    /// Whether our button is among those the Command Dock shows. Since 0.48 it shows two mods' buttons and scrolls the rest out of sight, but
    /// still asks each whether it is lit, so being asked no longer means being seen (the owner, 2026-12-26: no Squad record button anywhere,
    /// whatever its setting).
    /// </summary>
    public static bool InSight => inSight?.Invoke() ?? true;

    /// <summary>
    /// Looks up our place among the dock's window buttons on the HUD host <paramref name="api"/>'s registrations are committed to. False when
    /// it can't be told: a second button is better than none.
    /// </summary>
    static Func<bool> Watch(object api, string id, int rows)
    {
        object? host = null;
        if (api.GetType().GetField("Pending", Any)?.GetValue(api) is System.Collections.IList pending &&
            pending.GetType().GenericTypeArguments is [var commit])
        {
            var arg = Expression.Parameter(commit.GenericTypeArguments[0], "host");
            Action<object> keep = h => host = h;
            pending.Add(Expression.Lambda(commit, Expression.Invoke(Expression.Constant(keep), Expression.Convert(arg, typeof(object))), arg).Compile());
        }
        return () =>
        {
            try
            {
                if (host?.GetType().GetField("_navButtons", Any)?.GetValue(host) is not System.Collections.IEnumerable buttons) return false;
                int place = 0;
                foreach (object button in buttons)
                {
                    object? Of(string name) => button.GetType().GetProperty(name, Any)?.GetValue(button);
                    if (Of("Faulted") is true) continue;
                    if (Of("Id") is string its && its == id) return place < rows;
                    place++;
                }
            }
            catch (Exception) { }
            return false;
        };
    }

    /// <summary>
    /// <c>AddNavButton(string id, string label, Func&lt;MeitouHudContext, bool&gt; isActive, Action&lt;MeitouHudContext&gt; onClick,
    /// string? tooltip)</c> on <paramref name="api"/>, or null when that shape is not there.
    /// </summary>
    public static MethodInfo? FindAddNavButton(Type api) => api.GetMethods().FirstOrDefault(m =>
        m.Name == "AddNavButton" && m.GetParameters() is [var a, var b, var c, var d, var e] &&
        a.ParameterType == typeof(string) && b.ParameterType == typeof(string) && e.ParameterType == typeof(string) &&
        c.ParameterType.IsGenericType && c.ParameterType.GetGenericTypeDefinition() == typeof(Func<,>) &&
        c.ParameterType.GenericTypeArguments[1] == typeof(bool) &&
        d.ParameterType.IsGenericType && d.ParameterType.GetGenericTypeDefinition() == typeof(Action<>) &&
        d.ParameterType.GenericTypeArguments[0] == c.ParameterType.GenericTypeArguments[0]);

    /// <summary>
    /// A delegate of <paramref name="delegateType"/> (one argument, the HUD context, which we ignore) that calls <paramref name="body"/>.
    /// </summary>
    public static Delegate Wrap(Type delegateType, Delegate body)
    {
        var arg = Expression.Parameter(delegateType.GenericTypeArguments[0], "hud");
        var call = Expression.Invoke(Expression.Constant(body), Array.Empty<Expression>());
        return Expression.Lambda(delegateType, call, arg).Compile();
    }
}
