// Excavation (LittleSauce, 2.0.6 and later): its list of caves and the claim on an empty one, read by reflection so this mod loads the same with it or
// without it (Excavation.ExcavationApi, version 1: Caves, Take, Release). A claim keeps its residents and visitors out, is kept in the save and runs out
// after three game days unless it is made again. Called from the serial step only: a claim changes that mod's state.
using System.Reflection;

namespace LivingWasteland.MeitouMod;

public static class ExcavationLink
{
    public const string AssemblyName = "Excavation", TypeName = "Excavation.ExcavationApi", ModId = "LivingWastelandMeitou";

    internal sealed record Calls(Func<IReadOnlyList<CaveRow>> Caves, Func<string, bool> Take, Func<string, bool> Release);

    static readonly object gate = new();
    static int assembliesSeen = -1;
    static bool off;
    static Calls? api;

    /// <summary>For tests: a stand-in, or null for a game without Excavation.</summary>
    internal static void Bind(Calls? stand)
    {
        lock (gate) { api = stand; off = false; assembliesSeen = int.MaxValue; }
    }

    /// <summary>For tests: forgets the binding, so the next call looks Excavation up again.</summary>
    internal static void Reset()
    {
        lock (gate) { api = null; off = false; assembliesSeen = -1; }
    }

    /// <summary>Whether an Excavation that lists its caves is loaded.</summary>
    public static bool Loaded => Find() is not null;

    /// <summary>The caves it knows; empty without it, before its world runs, or while nobody has been near one.</summary>
    public static IReadOnlyList<CaveRow> Caves() => Try(a => a.Caves(), []);

    public static bool Take(string cave) => Try(a => a.Take(cave), false);

    public static bool Release(string cave) => Try(a => a.Release(cave), false);

    static T Try<T>(Func<Calls, T> ask, T otherwise)
    {
        if (Find() is not { } a) return otherwise;
        try { return ask(a); }
        catch (Exception e)
        {
            lock (gate) { if (off) return otherwise; off = true; }
            RecordHost.Log($"Excavation: ExcavationApi threw ({e.GetBaseException().Message}); the link is off");
            return otherwise;
        }
    }

    static Calls? Find()
    {
        if (off) return null;
        if (api is not null) return api;
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length <= Volatile.Read(ref assembliesSeen)) return null;
        lock (gate)
        {
            if (api is not null || off) return off ? null : api;
            assembliesSeen = all.Length;
            var type = all.LastOrDefault(a => a.GetName().Name == AssemblyName)?.GetType(TypeName, false);
            if (type is null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            int version = type.GetField("Version", flags)?.GetValue(null) is int v ? v : 0;
            var caves = type.GetMethod("Caves", flags, null, Type.EmptyTypes, null);
            var take = type.GetMethod("Take", flags, null, [typeof(string), typeof(string)], null);
            var release = type.GetMethod("Release", flags, null, [typeof(string), typeof(string)], null);
            if (version < 1 || caves?.ReturnType != typeof(IReadOnlyList<IReadOnlyDictionary<string, object>>) || take?.ReturnType != typeof(bool) ||
                release?.ReturnType != typeof(bool))
            {
                off = true;
                RecordHost.Log($"Excavation: its ExcavationApi (version {version}) isn't one this build knows; no outlaw lives in a cave");
                return null;
            }
            var rows = caves.CreateDelegate<Func<IReadOnlyList<IReadOnlyDictionary<string, object>>>>();
            var claim = take.CreateDelegate<Func<string, string, bool>>();
            var give = release.CreateDelegate<Func<string, string, bool>>();
            api = new(() => [.. rows().Select(Row).OfType<CaveRow>()], id => claim(id, ModId), id => give(id, ModId));
            RecordHost.Log($"Excavation: ExcavationApi version {version}; cave outlaws can settle");
            return api;
        }
    }

    internal static CaveRow? Row(IReadOnlyDictionary<string, object> row)
    {
        float F(string key) => row.GetValueOrDefault(key) is IConvertible n ? Convert.ToSingle(n, System.Globalization.CultureInfo.InvariantCulture) : float.NaN;
        var cave = new CaveRow(row.GetValueOrDefault("Id") as string ?? "", row.GetValueOrDefault("Kind") as string ?? "", F("X"), F("Z"), F("InsideX"), F("InsideZ"),
            row.GetValueOrDefault("Occupied") is true, row.GetValueOrDefault("Taken") is true);
        return cave.Id.Length > 0 && float.IsFinite(cave.X + cave.Z + cave.InsideX + cave.InsideZ) ? cave : null;
    }
}
