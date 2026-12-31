// The window's scrolling lists and its text box: Meitou's own ScrollView and TextBox nodes (0.23 and later, so on every Meitou we support).
// Our DLL is compiled against 0.17.3, which has neither, so the kinds and the calls that read and set the offset are found by name.
using System.Reflection;
using Meitou.Game.Ui;

namespace LivingWasteland.MeitouMod;

internal static class ScrollPane
{
    /// <summary>The width of Meitou's scroll bar, pixels (UiHost.ScrollBarWidth): the same at every screen size.</summary>
    internal const float Bar = 14;

    static readonly UiNodeKind scrollView = Enum.TryParse<UiNodeKind>("ScrollView", out var kind) ? kind : UiNodeKind.Panel;
    static readonly UiNodeKind textBox = Enum.TryParse<UiNodeKind>("TextBox", out var kind) ? kind : UiNodeKind.Button;
    static readonly MethodInfo? offset = typeof(UiRegistration).GetMethod("ScrollOffset", [typeof(string)]);
    static readonly MethodInfo? scrollTo = typeof(UiRegistration).GetMethod("ScrollTo", [typeof(string), typeof(float)]);
    static readonly PropertyInfo? step = typeof(UiNode).GetProperty("ScrollStep"), maxLength = typeof(UiNode).GetProperty("MaxLength"),
        typed = typeof(UiActionContext).GetProperty("Text");

    internal static bool Available => offset is not null && scrollTo is not null;

    /// <summary>How far down a list is scrolled, pixels.</summary>
    internal static float Offset(UiRegistration reg, string id) => offset?.Invoke(reg, [id]) is float at ? at : 0;

    internal static void To(UiRegistration reg, string id, float at) => scrollTo?.Invoke(reg, [id, Math.Max(0, at)]);

    /// <summary>A list <paramref name="content"/> pixels tall in a view of <paramref name="h"/>. Its rows go in Children, placed from the top of
    /// the list; the spacer at its end keeps the bar right while only the rows in sight are there.</summary>
    internal static UiNode Make(string id, string spacer, float x, float y, float w, float h, float content, float scrollStep, string action)
    {
        var node = new UiNode(id, scrollView) { Placement = new UiPlacement(w, h, x, y), Pickable = true, Action = action };
        step?.SetValue(node, scrollStep);
        node.Children.Add(new UiNode(spacer) { Placement = new UiPlacement(1, 1, 0, Math.Max(0, content - 1)), Pickable = false });
        return node;
    }

    internal static UiNode Box(string id, float x, float y, float w, float h, string style, string text, string action)
    {
        var node = new UiNode(id, textBox) { Placement = new UiPlacement(w, h, x, y), Pickable = true, Style = style, Text = text, Action = action };
        maxLength?.SetValue(node, 60);
        return node;
    }

    /// <summary>What a text box holds after the change that ran its action.</summary>
    internal static string Typed(UiActionContext context) => typed?.GetValue(context) as string ?? "";
}
