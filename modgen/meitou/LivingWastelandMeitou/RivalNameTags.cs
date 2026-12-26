using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// A rival's name over their head, and nothing else (the user, 2026-12-24: a line under it was too much text; roadmap 2.152; Jame, Discord, 2026-12-23: "so many
/// rivals" he had "never met before and cannot discern who they are"). Meitou 0.34 and later (<c>UiRegistration.AddNameTagOverrides</c>), reached by
/// reflection as we build against 0.17.3; before that nothing changes. The game asks on its drawing thread, each frame, for each character in view:
/// the answer comes from a small list the world's thread publishes, never from the world.
/// </summary>
internal static class RivalNameTags
{
    static readonly Vector4 Colour = new(0.87f, 0.5f, 0.36f, 1);

    static readonly MethodInfo? add = typeof(UiRegistration).GetMethods().FirstOrDefault(method =>
        method.Name == "AddNameTagOverrides" && !method.IsStatic && method.GetParameters() is [{ ParameterType: { IsGenericType: true } source }] &&
        source.GetGenericTypeDefinition() == typeof(Func<,>));
    static readonly Delegate? source = BuildSource();
    static readonly IReadOnlyDictionary<CharacterId, string> empty = new Dictionary<CharacterId, string>();
    static volatile IReadOnlyDictionary<CharacterId, string> shown = empty;

    internal static bool Available => source is not null;

    /// <summary>What a server publishes for its players (NetBridge): the same object until one changes.</summary>
    internal static IReadOnlyDictionary<CharacterId, string> Shown => shown;

    internal static void Register(UiRegistration registration)
    {
        if (source is null) return;
        try { add!.Invoke(registration, [source]); }
        catch (Exception e) { LwMod.Log($"rival name tags: unavailable ({e.GetBaseException().Message})"); }
    }

    static Delegate? BuildSource()
    {
        try
        {
            if (add?.GetParameters()[0].ParameterType is not { GenericTypeArguments: [var context, var result] } request ||
                Nullable.GetUnderlyingType(result) is not { } over) return null;
            var input = Expression.Parameter(context, "context");
            var tag = Expression.MemberInit(Expression.New(over),
                Expression.Bind(over.GetProperty("Visible")!, Expression.Constant(true, typeof(bool?))),
                Expression.Bind(over.GetProperty("TextColour")!, Expression.Constant(Colour, typeof(Vector4?))));
            var ask = typeof(RivalNameTags).GetMethod(nameof(Named), BindingFlags.Static | BindingFlags.NonPublic)!;
            return Expression.Lambda(request, Expression.Condition(
                Expression.Call(ask, Expression.Property(input, "Character"), Expression.Property(input, "Own"), Expression.Property(input, "ShowNames")),
                Expression.Convert(tag, result), Expression.Default(result)), input).Compile();
        }
        catch (Exception) { return null; }
    }

    /// <summary>Whether this is a rival to name. The name is compared too: an id is used again once a character unloads.</summary>
    static bool Named(CharacterSnapshot character, bool own, bool showNames) =>
        showNames && !own && LwMod.Settings.RivalNameTags && shown is { Count: > 0 } names && names.TryGetValue(character.Id, out var name) &&
        name == character.Name;

    internal static void Publish(Dictionary<CharacterId, string> next)
    {
        var old = shown;
        if (old.Count == next.Count && next.All(pair => old.TryGetValue(pair.Key, out var name) && name == pair.Value)) return;
        shown = next.Count == 0 ? empty : next;
    }

    /// <summary>A player's game takes the server's names (NetBridge).</summary>
    internal static void Take(IReadOnlyDictionary<CharacterId, string> names) => shown = names;

    internal static void Clear() => shown = empty;
}
