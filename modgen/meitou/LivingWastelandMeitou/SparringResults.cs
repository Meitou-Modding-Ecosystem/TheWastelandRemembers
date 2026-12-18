using System.Linq.Expressions;
using System.Reflection;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class SparringResults
{
    static EventInfo? observed;
    static Delegate? handler;
    static ModContext? owner;
    internal static bool Available => handler is not null;

    internal static bool Observe(ModContext context)
    {
        if (ReferenceEquals(owner, context) && Available) return true;
        try
        {
            var api = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == SparringLink.AssemblyName)
                ?.GetType(SparringLink.TypeName);
            var ended = api?.GetEvent("SparEnded", BindingFlags.Public | BindingFlags.Static);
            // SparEnded does not supply a world. Resolve the host's current world at delivery, never by cached character IDs.
            var worldField = typeof(ModContext).GetField("_world", BindingFlags.Instance | BindingFlags.NonPublic);
            if (ended is null || worldField?.GetValue(context) is not Func<World?> current || Bind(ended, current) is not { } listener)
                return false;
            if (handler is not null) observed!.RemoveEventHandler(null, handler);
            observed = null;
            handler = null;
            ended.AddEventHandler(null, listener);
            observed = ended;
            handler = listener;
            owner = context;
            RecordHost.Log("Sparring: recording wins in training spars for the Drillmaster");
            return true;
        }
        catch (Exception error)
        {
            RecordHost.Log($"Sparring: could not subscribe to results ({error.GetBaseException().Message})");
            return false;
        }
    }

    internal static Delegate? Bind(EventInfo ended, Func<World?> current)
    {
        var type = ended.EventHandlerType;
        if (type?.GetMethod("Invoke") is not { ReturnType: var returns } invoke || returns != typeof(void) ||
            invoke.GetParameters() is not [{ ParameterType: var result }]) return null;
        if (result.GetProperty("A")?.PropertyType != typeof(CharacterId) ||
            result.GetProperty("B")?.PropertyType != typeof(CharacterId) ||
            result.GetProperty("Winner")?.PropertyType != typeof(CharacterId) ||
            result.GetProperty("Reason") is not { PropertyType.IsEnum: true } reason ||
            !Enum.TryParse(reason.PropertyType, "KnockedOut", out var knockout)) return null;

        var input = Expression.Parameter(result, "result");
        var call = Expression.Call(typeof(SparringResults).GetMethod(nameof(Record), BindingFlags.Static | BindingFlags.NonPublic)!,
            Expression.Constant(current), Expression.Property(input, "A"), Expression.Property(input, "B"),
            Expression.Property(input, "Winner"));
        return Expression.Lambda(type,
            Expression.IfThen(Expression.Equal(Expression.Property(input, reason), Expression.Constant(knockout, reason.PropertyType)), call),
            input).Compile();
    }

    static void Record(Func<World?> current, CharacterId a, CharacterId b, CharacterId winner)
    {
        try
        {
            if (a == b || winner.IsNone || (winner != a && winner != b) || current() is not { } world ||
                LwDeeds.For(world)?.Tracker is not { } tracker) return;
            tracker.RecordSparWin(world, winner, winner == a ? b : a);
        }
        catch (Exception error)
        {
            RecordHost.Log($"Sparring: could not record a result ({error.GetBaseException().Message})");
        }
    }
}
