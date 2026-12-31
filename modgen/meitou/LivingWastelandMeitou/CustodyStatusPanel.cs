using System.Linq.Expressions;
using System.Reflection;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class CustodyStatusPanel
{
    static readonly MethodInfo? registerValue = typeof(UiRegistration).GetMethod("AddCharacterStatusValue");
    static readonly MethodInfo? registerStatus = typeof(UiRegistration).GetMethod("AddCharacterStatus");
    static readonly Delegate? valueSource = Bind(registerValue, ownStatus: false);
    static readonly Delegate? statusSource = Bind(registerStatus, ownStatus: true);
    static readonly Lazy<Type?> adapter = new(() => (valueSource is not null || statusSource is not null) &&
        typeof(World).Assembly.GetType("Meitou.Simulation.ISnapshotSource") is { } hook
        ? ObserverEmit.BuildSnapshotSource(hook, typeof(CustodyStatusPanel).GetMethod(nameof(Publish))!, "CustodyStatusSnapshot")
        : null);

    internal static Type? Adapter => adapter.Value;

    static Delegate? Bind(MethodInfo? register, bool ownStatus)
    {
        if (register?.GetParameters() is not [var parameter] ||
            parameter.ParameterType.GenericTypeArguments is not [var context, var output] ||
            context.GetProperty("Character") is not { } character || context.GetProperty("Snapshot") is not { } snapshot ||
            snapshot.PropertyType.GetProperty("Extras") is not { } extras) return null;
        var input = Expression.Parameter(context, "context");
        var read = typeof(CustodyStatusPanel).GetMethod(nameof(Value), BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            var value = Expression.Call(read, Expression.Property(input, character),
                Expression.Property(Expression.Property(input, snapshot), extras));
            if (!ownStatus) return output == typeof(string) ? Expression.Lambda(parameter.ParameterType, value, input).Compile() : null;

            if (output.GetConstructor([typeof(string), typeof(string), typeof(string)]) is not { } constructor) return null;
            var text = Expression.Variable(typeof(string), "text");
            var translate = typeof(UiLanguage).GetMethod(nameof(UiLanguage.Text), BindingFlags.NonPublic | BindingFlags.Static)!;
            var create = Expression.New(constructor,
                Expression.Call(translate, Expression.Constant("Squad custody")), text,
                Expression.Call(translate, Expression.Constant("Your squad is holding this prisoner in a cage.")));
            var body = Expression.Block([text], Expression.Assign(text, value),
                Expression.Condition(Expression.Equal(text, Expression.Constant(null, typeof(string))), Expression.Default(output), create));
            return Expression.Lambda(parameter.ParameterType, body, input).Compile();
        }
        catch (ArgumentException) { return null; }
    }

    internal static void Register(UiRegistration registration)
    {
        if (Adapter is null) return;
        RegisterSource(registerValue, valueSource);
        RegisterSource(registerStatus, statusSource);

        void RegisterSource(MethodInfo? method, Delegate? source)
        {
            if (source is null) return;
            try { method!.Invoke(registration, [source]); }
            catch (Exception error) { LwMod.Log($"custody status: {method!.Name} unavailable ({error.GetBaseException().Message})"); }
        }
    }

    public static object? Publish(World world) => LwMod.Settings.PrisonerCases ? PrisonerCases.For(world)?.CustodyStatus(world) : null;

    static string? Value(CharacterSnapshot actor, IReadOnlyList<object> extras)
    {
        if (!actor.Imprisoned || !LwMod.Settings.PrisonerCases) return null;
        for (int i = 0; i < extras.Count; i++)
        {
            var view = extras[i] switch
            {
                PrisonerCases.CustodyBoard local => local,
                NetPanels network => network.Custody,
                _ => null,
            };
            if (view is not null && view.Rows.TryGetValue(actor.Id, out var row)) return LineLanguage.Shown(row.Text);
        }
        return null;
    }
}
