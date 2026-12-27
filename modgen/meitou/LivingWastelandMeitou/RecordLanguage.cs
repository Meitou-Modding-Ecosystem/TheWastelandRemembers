using System.Linq.Expressions;
using System.Reflection;
using Meitou.Game.Ui;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Shows our own records' names and descriptions (items, gear, starts, factions, map papers, the grave pieces' build text) in the game's
/// language, through the game's shown-text source (Meitou 0.23.0 and later, MeitouClient docs/modding.md "Shown text"). The translations are
/// the lines files' entries for those texts (modgen/line_catalogue.py export lists them). Display only: the records keep their English, so
/// saves and the game's decisions are unchanged. A game without the source shows them in English.
/// </summary>
internal static class RecordLanguage
{
    /// <summary>
    /// The string id ending of the records LivingWasteland.mod adds.
    /// </summary>
    internal const string Own = "-LivingWasteland.mod";

    /// <summary>
    /// UiRegistration.AddText(Func&lt;ShownTextContext, string?&gt;), when the game has it.
    /// </summary>
    static readonly MethodInfo? add = typeof(UiRegistration).GetMethods().FirstOrDefault(method =>
        method.Name == "AddText" && !method.IsStatic && method.GetParameters() is [{ ParameterType: { IsGenericType: true } input }] &&
        input.GetGenericTypeDefinition() == typeof(Func<,>) && input.GenericTypeArguments is [var argument, var result] &&
        argument.FullName == "Meitou.Localisation.ShownTextContext" && result == typeof(string));

    /// <summary>
    /// The source handed to the game: our records' texts through <see cref="Translate"/>, null for everything else.
    /// </summary>
    static readonly Delegate? source = BuildSource();

    internal static void Register(UiRegistration registration, Action<string> log)
    {
        if (add is null || source is null) return;
        try
        {
            add.Invoke(registration, [source]);
        }
        catch (Exception error)
        {
            log($"item language: {error.GetBaseException().Message}");
        }
    }

    /// <summary>
    /// The translation of one of our records' texts, or null to keep the game's.
    /// </summary>
    internal static string? Translate(string key, string text) => LineLanguage.RecordText(key, text, Own);

    static Delegate? BuildSource()
    {
        try
        {
            var request = add?.GetParameters().Single().ParameterType;
            var context = request?.GenericTypeArguments[0];
            if (context?.GetProperty("Kind") is not { PropertyType.IsEnum: true } kind || context.GetProperty("Key") is not { } key ||
                context.GetProperty("Text") is not { } text || !Enum.TryParse(kind.PropertyType, "Record", out var record)) return null;

            var input = Expression.Parameter(context, "context");
            var translate = typeof(RecordLanguage).GetMethod(nameof(Translate), BindingFlags.Static | BindingFlags.NonPublic)!;
            return Expression.Lambda(request!,
                Expression.Condition(Expression.Equal(Expression.Property(input, kind), Expression.Constant(record, kind.PropertyType)),
                    Expression.Call(translate, Expression.Property(input, key), Expression.Property(input, text)),
                    Expression.Constant(null, typeof(string))), input).Compile();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
