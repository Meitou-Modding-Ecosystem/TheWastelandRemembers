using System.Collections;
using System.Linq.Expressions;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class GuestBedPanel
{
    internal readonly record struct Row(object Session, bool Offered);

    static readonly System.Reflection.MethodInfo? add = typeof(UiRegistration).GetMethod("AddBuildingActions");
    static IReadOnlyDictionary<string, Row> rows = new Dictionary<string, Row>(StringComparer.Ordinal);

    internal static bool Available => add is not null;
    internal static void Publish(IReadOnlyDictionary<string, Row> value) => Volatile.Write(ref rows, value);
    internal static void Clear() => Publish(new Dictionary<string, Row>(StringComparer.Ordinal));

    internal static void Register(UiRegistration registration)
    {
        if (!GuestBeds.Available || add is null) return;
        try
        {
            var callback = add.GetParameters().Single().ParameterType;
            var types = callback.GetGenericArguments();
            var context = types[0];
            var action = types[1].GetGenericArguments().Single();
            var ctor = action.GetConstructor([typeof(string), typeof(string), typeof(Action)])!;
            var building = context.GetProperty("Building")!;
            var site = building.PropertyType.GetProperty("SiteId")!;
            var instance = building.PropertyType.GetProperty("Instance")!;
            var owned = building.PropertyType.GetProperty("Owned")!;
            var tick = context.GetProperty("Tick")!;
            var enqueue = context.GetMethod("Enqueue", [typeof(SimCommand)])!;

            IEnumerable Make(object panel)
            {
                if (!LwMod.Settings.GuestBeds || building.GetValue(panel) is not { } selected ||
                    owned.GetValue(selected) is not true) return Array.Empty<object>();
                var available = Volatile.Read(ref rows);
                var key = instance.GetValue(selected) as string;
                if (key is null || !available.TryGetValue(key, out var row))
                {
                    key = site.GetValue(selected) as string;
                    if (key is null || !available.TryGetValue(key, out row)) return Array.Empty<object>();
                }

                string caption = row.Offered ? "Stop offering guest bed" : "Offer guest bed (100 cats)";
                Action press = () => enqueue.Invoke(panel,
                    [new GuestBedChoice(row.Session, key, !row.Offered) { Tick = (long)tick.GetValue(panel)! }]);
                return new[] { ctor.Invoke([caption, "Only visiting traders can book this bed. They pay when they lie down.", press]) };
            }

            var parameter = Expression.Parameter(context, "panel");
            var source = Expression.Invoke(Expression.Constant((Func<object, IEnumerable>)Make), Expression.Convert(parameter, typeof(object)));
            var cast = Expression.Call(typeof(Enumerable).GetMethod(nameof(Enumerable.Cast))!.MakeGenericMethod(action), source);
            add.Invoke(registration, [Expression.Lambda(callback, cast, parameter).Compile()]);
        }
        catch (Exception e) { LwMod.Log($"guest beds: building action unavailable ({e.GetBaseException().Message})"); }
    }
}
