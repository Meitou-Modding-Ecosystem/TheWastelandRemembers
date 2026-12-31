// PZA's Supply Lines (0.10.2 and later, EconomyApi version 3): how a town is doing, read by reflection so this mod loads the same with it or
// without it. Hardship(node) gives a town's siege, fed share, food shortage and price and its scarcest other good, for what locals say when
// asked for news (EconomyTalkRules); Besieged(node) moves rivals and crews waiting outside a town clear of its siege (Pursuit.WaitRadius). Supply Lines' calls never throw and answer "doing fine" when it is off. Looked up on first use, not at
// load (mods load in any order); looked for again only when another assembly has loaded since. Read in its source 2026-12-20 (0.11.0).
using System.Reflection;

namespace LivingWasteland.MeitouMod;

public static class SupplyLinesLink
{
    public const string AssemblyName = "SupplyLines.Meitou", TypeName = "PZA.SupplyLines.Meitou.EconomyApi";

    /// <summary>The goods other than food a local talks about being short of (Supply Lines' keys).</summary>
    static readonly string[] OtherGoods = ["materials", "iron", "arms"];

    static readonly object gate = new();
    static int assembliesSeen = -1;
    static bool off, told;
    static Func<string, TownHardship?>? hardship;
    static Func<HashSet<string>>? besiegedNodes;
    static Func<string, string?>? raidedRoadEnd;
    static Func<string?, string>? caravanWord;
    static HashSet<string> besiegedSeen = [];
    static long besiegedAt = long.MinValue;

    /// <summary>How long one read of which towns are besieged is used (real milliseconds): waiting parties ask every tick.</summary>
    const long BesiegedFor = 10_000;

    /// <summary>For tests: binds a stand-in (or nothing) instead of looking Supply Lines up.</summary>
    internal static void Bind(Func<string, TownHardship?>? stand, Func<string, string?>? roadEnd = null, Func<string?, string>? word = null)
    {
        lock (gate) { hardship = stand; besiegedNodes = null; raidedRoadEnd = roadEnd; caravanWord = word; off = false; assembliesSeen = int.MaxValue; }
    }

    /// <summary>For tests: forgets the binding, so the next call looks Supply Lines up again.</summary>
    internal static void Reset()
    {
        lock (gate) { hardship = null; besiegedNodes = null; raidedRoadEnd = null; caravanWord = null; besiegedSeen = []; besiegedAt = long.MinValue; off = false; told = false; assembliesSeen = -1; }
    }

    /// <summary>How the town at <paramref name="node"/> ("town:" and its instance id) is doing; null without Supply Lines or for a place it doesn't know.</summary>
    public static TownHardship? Hardship(string node)
    {
        if (string.IsNullOrEmpty(node) || !Find() || hardship is not { } f) return null;
        try { return f(node); }
        catch (Exception e) { Off(e); return null; }
    }

    /// <summary>Whether Supply Lines has the town at <paramref name="node"/> under siege (it takes sieges from Dustlife); false without it.</summary>
    public static bool Besieged(string node)
    {
        if (string.IsNullOrEmpty(node) || !Find()) return false;
        if (besiegedNodes is not { } read) return Hardship(node)?.Besieged == true;
        try
        {
            long now = Environment.TickCount64;
            if (now - Volatile.Read(ref besiegedAt) >= BesiegedFor)
            {
                besiegedSeen = read();
                Volatile.Write(ref besiegedAt, now);
            }
            return besiegedSeen.Contains(node);
        }
        catch (Exception e)
        {
            Off(e);
            return false;
        }
    }

    /// <summary>The town at the other end of the road its latest raided caravan was on, for one raided out of <paramref name="node"/>; null when it doesn't say.</summary>
    public static string? RaidedRoadEnd(string node)
    {
        if (string.IsNullOrEmpty(node) || !Find() || raidedRoadEnd is not { } read) return null;
        try { return read(node); }
        catch (Exception e) { Off(e); return null; }
    }

    /// <summary>What a local tells of a Supply Lines caravan bound for a place the squad hasn't found (its EconomyApi version 9, <c>CaravanWord</c>);
    /// null when there is no such word. Supply Lines marks the caravan on the World Map as it answers and gives a town one word a day, so ask
    /// only when the line is about to be said.</summary>
    public static string? CaravanWord(string node)
    {
        if (string.IsNullOrEmpty(node) || !Find() || caravanWord is not { } read) return null;
        try { return read(node) is { Length: > 0 } line ? line : null; }
        catch (Exception e) { Off(e); return null; }
    }

    static bool Find()
    {
        if (hardship is not null) return !off;
        if (off) return false;
        var all = AppDomain.CurrentDomain.GetAssemblies();
        if (all.Length == Volatile.Read(ref assembliesSeen)) return false;
        lock (gate)
        {
            if (hardship is not null || off) return !off && hardship is not null;
            assembliesSeen = all.Length;
            var api = all.FirstOrDefault(a => a.GetName().Name == AssemblyName)?.GetType(TypeName, false);
            if (api is null) return false;
            try { return BindApi(api); }
            catch (Exception e)
            {
                off = true;
                RecordHost.Log($"Supply Lines: its EconomyApi could not be read ({e.GetBaseException().Message}); townsfolk don't talk about its prices");
                return false;
            }
        }
    }

    // binds the reader to EconomyApi's static calls (under the gate)
    static bool BindApi(Type api)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        int version = api.GetField("Version", flags)?.GetValue(null) is int v ? v : 0;
        var active = api.GetProperty("Active", flags)?.GetMethod;
        var nodes = api.GetMethod("Nodes", flags, null, Type.EmptyTypes, null);
        var fed = api.GetMethod("Fed", flags, null, [typeof(string)], null);
        var shortage = api.GetMethod("Shortage", flags, null, [typeof(string), typeof(string)], null);
        var price = api.GetMethod("PriceMultiplier", flags, null, [typeof(string), typeof(string)], null);
        if (version < 3 || active?.ReturnType != typeof(bool) || nodes is null || fed?.ReturnType != typeof(double) ||
            shortage?.ReturnType != typeof(double) || price?.ReturnType != typeof(double))
        {
            off = true;
            RecordHost.Log($"Supply Lines: its EconomyApi (version {version}) lacks Fed, Shortage or PriceMultiplier; townsfolk don't talk about its prices");
            return false;
        }
        var isActive = active.CreateDelegate<Func<bool>>();
        var rows = nodes.CreateDelegate<Func<IReadOnlyList<IReadOnlyDictionary<string, object>>>>();
        var fedOf = fed.CreateDelegate<Func<string?, double>>();
        var shortOf = shortage.CreateDelegate<Func<string?, string?, double>>();
        var priceOf = price.CreateDelegate<Func<string?, string?, double>>();
        hardship = node => isActive() ? Read(node, rows(), fedOf, shortOf, priceOf) : null;
        besiegedNodes = () => isActive() ? BesiegedOf(rows()) : [];
        if (api.GetMethod("News", flags, null, [typeof(long)], null) is { } news && news.ReturnType == typeof(IReadOnlyList<IReadOnlyDictionary<string, object>>))
        {
            var newsSince = news.CreateDelegate<Func<long, IReadOnlyList<IReadOnlyDictionary<string, object>>>>();
            raidedRoadEnd = node => isActive() ? RoadEnd(node, newsSince(0)) : null;
        }
        if (version >= 9 && api.GetMethod("CaravanWord", flags, null, [typeof(string)], null) is { } word && word.ReturnType == typeof(string))
            caravanWord = word.CreateDelegate<Func<string?, string>>();
        if (!told) { told = true; RecordHost.Log($"Supply Lines: EconomyApi version {version}; locals talk about sieges, hunger and prices in their town"); }
        return true;
    }

    // one town's hardship from Supply Lines' answers; null for a place it doesn't track
    static TownHardship? Read(string node, IReadOnlyList<IReadOnlyDictionary<string, object>> rows, Func<string?, double> fed,
        Func<string?, string?, double> shortage, Func<string?, string?, double> price)
    {
        var row = rows.FirstOrDefault(r => r.TryGetValue("Node", out var id) && id as string == node);
        if (row is null) return null;
        bool besieged = row.TryGetValue("Besieged", out var b) && b is true;
        string? scarce = null;
        double worst = EconomyTalkRules.Scarce;
        foreach (var good in OtherGoods)
            if (shortage(node, good) is var s && s >= worst) { worst = s; scarce = good; }
        return new TownHardship(besieged, fed(node), shortage(node, "food"), price(node, "food"), scarce);
    }

    // the nodes of the rows Supply Lines marks besieged
    internal static HashSet<string> BesiegedOf(IReadOnlyList<IReadOnlyDictionary<string, object>> rows)
    {
        var nodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (row.TryGetValue("Besieged", out var b) && b is true && row.TryGetValue("Node", out var id) && id is string node) nodes.Add(node);
        return nodes;
    }

    // where the latest caravan raided out of a town was heading
    static string? RoadEnd(string node, IReadOnlyList<IReadOnlyDictionary<string, object>> news) =>
        news.LastOrDefault(e => e.TryGetValue("Key", out var key) && key is "caravan_raided" && e.TryGetValue("Node", out var at) && at as string == node)
            is { } raid && raid.TryGetValue("OtherNode", out var end) ? end as string : null;

    static void Off(Exception e)
    {
        lock (gate) { if (off) return; off = true; }
        RecordHost.Log($"Supply Lines: EconomyApi threw ({e.GetBaseException().Message}); the link is off");
    }
}
