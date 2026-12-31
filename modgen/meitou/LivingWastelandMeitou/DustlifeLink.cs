// PZA's Dustlife (0.9.1, DustlifeApi version 2): which places its war has under siege right now, read by reflection so this mod loads the same
// with it or without it. Dustlife reports a siege's start to us (WastelandApi.ReportAtNode) but not every end: a small place's siege just stops,
// and "siege-broken" comes for each band that gives up while others may stay. So its own list says whether a siege it reported is still on
// (NewsBoard.Sieges), whether one is really broken (NewsSystem.ReportAtNode) and where rivals and crews wait clear of one (Pursuit.WaitRadius),
// with or without Supply Lines. Its calls never throw and come back empty before its war runs. Read in its source 2026-12-23.
using System.Reflection;

namespace LivingWasteland.MeitouMod;

public static class DustlifeLink
{
    public const string AssemblyName = "Dustlife", TypeName = "Dustlife.DustlifeApi", NewsSource = "dustlife";

    /// <summary>How long one read is used (real milliseconds): waiting parties ask every tick.</summary>
    const long KeptFor = 10_000;

    sealed record Seen(long Generation, long At, HashSet<string>? Nodes);

    static readonly object gate = new();
    static int assembliesSeen = -1;
    static bool off;
    static Func<HashSet<string>?>? besieged;
    static Func<long>? generation;
    static volatile Seen? last;

    /// <summary>For tests: binds a stand-in (or nothing) instead of looking Dustlife up.</summary>
    internal static void Bind(Func<HashSet<string>?>? stand)
    {
        lock (gate) { besieged = stand; generation = null; last = null; off = false; assembliesSeen = int.MaxValue; }
    }

    /// <summary>For tests: forgets the binding, so the next call looks Dustlife up again.</summary>
    internal static void Reset()
    {
        lock (gate) { besieged = null; generation = null; last = null; off = false; assembliesSeen = -1; }
    }

    /// <summary>Whether Dustlife's war has the place at <paramref name="node"/> under siege; null without it or while its war isn't running.
    /// <paramref name="now"/>: read it afresh, not the answer of the last few seconds.</summary>
    public static bool? Besieged(string node, bool now = false)
    {
        if (string.IsNullOrEmpty(node) || !Find() || besieged is not { } read) return null;
        try
        {
            long world = generation?.Invoke() ?? 0, at = Environment.TickCount64;
            var seen = last;
            if (now || seen is null || seen.Generation != world || at - seen.At >= KeptFor) last = seen = new(world, at, read());
            return seen.Nodes?.Contains(node);
        }
        catch (Exception e)
        {
            lock (gate) { if (off) return null; off = true; }
            RecordHost.Log($"Dustlife: DustlifeApi threw ({e.GetBaseException().Message}); the link is off");
            return null;
        }
    }

    /// <summary>Reads Dustlife's list again (the news pass, about once a second of play), so what is on doesn't hang on the real clock.</summary>
    internal static void Refresh() => Besieged("town:", now: true);

    static bool Find()
    {
        if (off) return false;
        if (besieged is not null) return true;
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length == Volatile.Read(ref assembliesSeen)) return false;
        lock (gate)
        {
            if (besieged is not null || off) return !off;
            assembliesSeen = all.Length;
            var api = all.FirstOrDefault(a => a.GetName().Name == AssemblyName)?.GetType(TypeName, false);
            if (api is null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            int version = api.GetField("Version", flags)?.GetValue(null) is int v ? v : 0;
            var active = api.GetProperty("Active", flags)?.GetMethod;
            var world = api.GetProperty("Generation", flags)?.GetMethod;
            var places = api.GetMethod("Places", flags, null, Type.EmptyTypes, null);
            if (version < 2 || active?.ReturnType != typeof(bool) || world?.ReturnType != typeof(long) ||
                places?.ReturnType != typeof(IReadOnlyList<IReadOnlyDictionary<string, object>>))
            {
                off = true;
                RecordHost.Log($"Dustlife: its DustlifeApi (version {version}) can't say which places are under siege; its reports are taken as they come");
                return false;
            }
            var isActive = active.CreateDelegate<Func<bool>>();
            var rows = places.CreateDelegate<Func<IReadOnlyList<IReadOnlyDictionary<string, object>>>>();
            generation = world.CreateDelegate<Func<long>>();
            besieged = () => isActive() ? SupplyLinesLink.BesiegedOf(rows()) : null;
            RecordHost.Log($"Dustlife: DustlifeApi version {version}; its sieges are followed as they stand");
            return true;
        }
    }
}
