using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LivingWasteland.MeitouMod;

/// <summary>One piece of news another mod reported (WastelandApi.Report).</summary>
public sealed class NewsItem
{
    public int Id;
    public string Node = "";
    public string Kind = "", Place = "", Faction = "", Text = "", Source = "";
    public double Hours;
    public float X, Z;
    public int Weight;
    public bool Heard;
    public double HeardHours;
}

/// <summary>
/// News other mods report (issue #23 in the Meitou Worldbuilding repo): a town fell, a siege began, a caravan was lost. Kept for
/// <see cref="KeepDays"/> game days; the same kind at the same place within <see cref="SameNewsHours"/> is one piece of news (so a town that
/// falls is announced once, whoever reports it). Towns talk about the <see cref="Slots"/> weightiest live pieces near where they happened.
/// No engine types: unit tested.
/// </summary>
public sealed class NewsBoard
{
    internal const string LeaderSource = "TWR fallen leaders";
    internal const double LeaderLiveHours = 21 * 24;
    public const int Slots = 3, MaxItems = 40, Format = 2;
    public const double KeepDays = 10, LiveDays = 7, SameNewsHours = 12;

    /// <summary>The kinds with a line of their own when the sender gives no text ({place}, {faction}). Others need a text.</summary>
    public static readonly IReadOnlyDictionary<string, string> Templates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["town-fell"] = "{place} has fallen to {faction}.",
        ["siege-began"] = "{faction} have laid siege to {place}.",
        ["siege-broken"] = "The siege of {place} is broken.",
        ["raid-sent"] = "{faction} have sent raiders out from {place}.",
        ["garrison-grew"] = "They're putting more soldiers into {place}.",
        ["town-short"] = "{place} is going hungry.",
        ["caravan-lost"] = "A caravan of {faction} went missing near {place}.",
        ["warlord-fell"] = "A warlord of {faction} is dead, near {place}.",
        ["warlord-rose"] = "A new warlord has risen among {faction}, near {place}.",
    };

    public const string TownSource = "TWR town handovers";
    const int RetainedHandovers = 5;
    readonly List<NewsItem> items = [];
    readonly List<NewsItem> handovers = [];
    int nextId = 1;

    public IReadOnlyList<NewsItem> Items => items;
    internal IReadOnlyList<NewsItem> Handovers => handovers;
    internal int NextId => nextId;

    internal void RememberHandover(NewsItem item)
    {
        if (item.Source != TownSource || item.Node.Length == 0 || handovers.Any(n => n.Id == item.Id)) return;
        var oldest = handovers.Where(n => n.Node == item.Node).OrderBy(n => n.Hours).ThenBy(n => n.Id).ToList();
        handovers.Add(item);
        if (oldest.Count == RetainedHandovers) handovers.Remove(oldest[0]);
    }

    /// <summary>The line towns say: the sender's own text, else the kind's template. Null when there is nothing to say.</summary>
    public static string? Line(string kind, string place, string faction, string text)
    {
        string s = text.Trim();
        if (s.Length == 0)
        {
            if (!Templates.TryGetValue(kind, out var t)) return null;
            if (t.Contains("{faction}") && faction.Trim().Length == 0)
                t = kind == "town-fell" ? "{place} has fallen." : kind == "siege-began" ? "{place} is under siege."
                    : kind == "caravan-lost" ? "A caravan went missing near {place}." : kind == "warlord-fell" ? "A warlord is dead, near {place}."
                    : kind == "warlord-rose" ? "A new warlord has risen near {place}." : t.Replace("{faction} ", "").Replace(" {faction}", "");
            s = t.Replace("{place}", place.Trim()).Replace("{faction}", faction.Trim().Length == 0 ? "" : KeepsakeText.Faction(faction.Trim()));
        }
        if (s.Length == 0) return null;
        // a goods id is said by its last word: "A supply caravan carrying food.cactus near Till was raided" (Supply Lines, Meitou #3665)
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=\bcarrying )[a-z]+\.([a-z_]{3,})\b", m => m.Groups[1].Value.Replace('_', ' '));
        // nor does anybody say a count in brackets: "seized a smuggler's contraband shipment (1 confiscated)." (Supply Lines, the real-world bench, 2026-12-27)
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\(\d+ [a-z ]+\)(?=[.!?]?$)", "");
        if (s.Length == 0) return null;
        if (char.IsLower(s[0])) s = char.ToUpperInvariant(s[0]) + s[1..];
        if (!".!?".Contains(s[^1])) s += ".";
        return s;
    }

    /// <summary>Takes a report. Returns the new item, or null with the reason (no place, nothing to say, already reported).</summary>
    public NewsItem? Accept(string kind, string place, string faction, string text, string source, int weight, double hours, float x, float z,
        out string reason, string node = "")
    {
        kind = (kind ?? "").Trim().ToLowerInvariant();
        place = (place ?? "").Trim();
        faction = (faction ?? "").Trim();
        if (place.Length == 0) { reason = "no place"; return null; }
        if (Line(kind, place, faction, text ?? "") is not { } line) { reason = "no text for this kind"; return null; }
        // Supply Lines notices Dustlife's sieges and reports them too: one siege is one piece of news, and the one naming the besieger is kept
        var twin = OtherWord.TryGetValue(kind, out var other) ? items.FindLast(i => i.Kind == other && Math.Abs(hours - i.Hours) < SameNewsHours && SameSpot(i, place, node)) : null;
        bool second = twin is not null && kind.StartsWith("supply-", StringComparison.Ordinal);
        if (second || items.Any(i => IsDuplicate(i, kind, place, node, faction, source, hours, line)))
        {
            reason = "already reported";
            return null;
        }
        var item = new NewsItem
        {
            Id = nextId++, Kind = kind, Place = place, Faction = faction, Text = line, Source = (source ?? "").Trim(),
            Weight = Math.Clamp(Math.Max(weight, twin?.Weight ?? 0), 0, 100), Hours = hours, X = x, Z = z, Node = node,
        };
        if (twin is not null)
        {
            (item.Heard, item.HeardHours) = (twin.Heard, twin.HeardHours);
            items.Remove(twin);
        }
        items.Add(item);
        if (items.Count > MaxItems) items.RemoveAt(0);
        reason = "";
        return item;
    }

    /// <summary>The same event under two mods' names.</summary>
    static readonly Dictionary<string, string> OtherWord = new(StringComparer.Ordinal)
    {
        ["siege-began"] = "supply-siege-began", ["supply-siege-began"] = "siege-began",
        ["siege-broken"] = "supply-siege-lifted", ["supply-siege-lifted"] = "siege-broken",
    };

    static bool SameSpot(NewsItem item, string place, string node) => item.Node.Length > 0 && node.Length > 0 ? item.Node == node
        : string.Equals(item.Place, place, StringComparison.OrdinalIgnoreCase);

    static bool IsDuplicate(NewsItem item, string kind, string place, string node, string faction, string source, double hours, string line)
    {
        if (item.Kind != kind || !SameSpot(item, place, node)) return false;
        if (source == TownSource || item.Source == TownSource)
            return source == item.Source && item.Hours == hours && item.Faction == faction && item.Text == line;
        // PZA limits big moments at the source, and all its games share this one kind.
        if (kind == "bar-game" && source == "pza.catcrawlers" && item.Source == source && item.Text != line)
            return false;
        return Math.Abs(hours - item.Hours) < SameNewsHours;
    }

    /// <summary>Forgets news older than <see cref="KeepDays"/> (and all of it if the clock went back: an earlier save).</summary>
    internal static bool IsLive(NewsItem item, double hours) =>
        hours - item.Hours <= (item.Source == LeaderSource ? LeaderLiveHours : LiveDays * 24) &&
        item.Hours <= hours + 1;

    public void Prune(double hours) => items.RemoveAll(i => hours - i.Hours >
        (i.Source == LeaderSource ? LeaderLiveHours + 48 : KeepDays * 24) || i.Hours > hours + 1);

    public const double SiegeHours = 72;

    /// <summary>Who has laid siege to where, going by the reports: named besiegers only, until it is broken, the town falls, or three days pass.
    /// Where <paramref name="stillOn"/> knows (the mod that reported it says so itself), its answer counts instead, for the newest siege there:
    /// Dustlife's last up to a week and mostly end with no word (measured 2026-12-23).</summary>
    internal List<(string Faction, string Place)> Sieges(double hours, Func<NewsItem, bool>? enabled = null, Func<NewsItem, bool?>? stillOn = null) =>
        items.Where(i => i.Kind == "siege-began" && i.Faction.Length > 0 && i.Hours <= hours + 1 && enabled?.Invoke(i) != false
                && (stillOn?.Invoke(i) is { } on
                    ? on && !items.Any(o => o.Id > i.Id && o.Kind == i.Kind && SamePlace(o, i))
                    : hours - i.Hours <= SiegeHours && !items.Any(o => o.Id > i.Id && o.Kind is ("siege-broken" or "town-fell") && SamePlace(o, i))))
            .Select(i => (i.Faction, i.Place)).ToList();

    static bool SamePlace(NewsItem a, NewsItem b) => SameSpot(a, b.Place, b.Node);

    public List<NewsItem> Talked(double hours) => Talked(hours, null);

    /// <summary>What the towns talk about now: up to <see cref="Slots"/> pieces younger than <see cref="LiveDays"/>, weightiest first, then
    /// newest. Slot k is the k-th. One other mod gets at most <see cref="SlotsPerMod"/> of them while there is anything else to say.</summary>
    internal List<NewsItem> Talked(double hours, Func<NewsItem, bool>? enabled)
    {
        var live = items.Where(i => (enabled is null || enabled(i)) && IsLive(i, hours) && !Overtaken(i, hours))
            .OrderByDescending(i => i.Weight).ThenByDescending(i => i.Hours).ThenBy(i => i.Id).ToList();
        var picked = new HashSet<NewsItem>();
        live.RemoveAll(i => !IsOwn(i) && live.Any(o => o != i && live.IndexOf(o) < live.IndexOf(i) && SameWords(o, i)));
        foreach (var i in live)
            if (picked.Count < Slots && (IsOwn(i) || picked.Count(p => p.Source == i.Source) < SlotsPerMod)) picked.Add(i);
        foreach (var i in live)
            if (picked.Count < Slots) picked.Add(i);
        return live.Where(picked.Contains).ToList();
    }

    /// <summary>A mod that reports a whole war (Dustlife: about one piece a day, half of them weighty) held all three slots up to three quarters
    /// of the time, and nobody told of the squad's own doings (measured 2026-12-23).</summary>
    internal const int SlotsPerMod = 2;

    /// <summary>Another mod's sentence told of one place and then of the next: Supply Lines reported four contraband seizures in three days, word for word
    /// but for the town (the real-world bench, 2026-12-27). Towns talk about the first in line only.
    /// The big kinds (a war marching on one town and on another) are news each time.</summary>
    static bool SameWords(NewsItem a, NewsItem b) => a.Source == b.Source && a.Kind == b.Kind &&
        !Templates.ContainsKey(a.Kind) && !a.Kind.StartsWith("war-", StringComparison.Ordinal) && Bare(a) == Bare(b);

    /// <summary>Whether a march or a siege was over before the squad heard of it: word of how it ended has come too, and the squad hears that. A player's
    /// History had "laid siege to Holy Mines" and "the siege of Holy Mines is broken" in one minute, four times (Meitou #4406, 2026-12-30).</summary>
    internal bool Overtaken(NewsItem n, double hours) =>
        (n.Kind is "war-march" or "siege-began" or "supply-siege-began") && items.Any(o => o.Id > n.Id && o.Hours <= hours + 1 && SamePlace(o, n)
            && o.Kind is ("town-fell" or "siege-broken" or "supply-siege-lifted"));

    public const double SameWordsDays = 7;

    /// <summary>Whether History already has this sentence of the last week, but for the town. "Gate guards at ... seized a smuggler's contraband shipment"
    /// and "A supply caravan ... was raided" were 27 of a player's 204 lines (Meitou #4406). The big kinds are news each time.</summary>
    internal static bool ToldLately(NewsItem n, IEnumerable<(double Hours, string Place, string Text)> history, double hours) =>
        !IsOwn(n) && !Templates.ContainsKey(n.Kind) && !n.Kind.StartsWith("war-", StringComparison.Ordinal) && n.Place.Length > 0 &&
        history.Any(h => Math.Abs(hours - h.Hours) < SameWordsDays * 24 && h.Place.Length > 0 && h.Text != n.Text
            && (h.Text.Replace(h.Place, "", StringComparison.OrdinalIgnoreCase) == Bare(n) || CaravanRaid(h.Text) && CaravanRaid(n.Text)));

    /// <summary>Supply Lines' line for a raided caravan. Each names other goods, so no two were ever word for word the same: six of a player's 25 lines
    /// (Meitou #4579).</summary>
    static bool CaravanRaid(string text) => text.StartsWith("A supply caravan carrying ", StringComparison.Ordinal) && text.EndsWith(" was raided.", StringComparison.Ordinal);

    static string Bare(NewsItem i) => i.Place.Length == 0 ? i.Text : i.Text.Replace(i.Place, "", StringComparison.OrdinalIgnoreCase);

    static bool IsOwn(NewsItem item) => item.Source.StartsWith("TWR ", StringComparison.Ordinal);

    public void Write(BinaryWriter w)
    {
        w.Write(Format);
        w.Write(nextId);
        w.Write(items.Count);
        foreach (var i in items) WriteItem(w, i);
        w.Write(handovers.Count);
        foreach (var i in handovers) WriteItem(w, i);
    }

    public void Read(BinaryReader r)
    {
        items.Clear();
        handovers.Clear();
        nextId = 1;
        if (r.BaseStream.Position >= r.BaseStream.Length) return;
        int format = r.ReadInt32();
        if (format is not (1 or Format)) return;
        nextId = r.ReadInt32();
        for (int n = r.ReadInt32(); n > 0; n--) items.Add(ReadItem(r, format));
        if (format >= 2)
            for (int n = r.ReadInt32(); n > 0; n--) handovers.Add(ReadItem(r, format));
    }

    static void WriteItem(BinaryWriter w, NewsItem i)
    {
        w.Write(i.Id); w.Write(i.Kind); w.Write(i.Place); w.Write(i.Faction); w.Write(i.Text); w.Write(i.Source);
        w.Write(i.Hours); w.Write(i.X); w.Write(i.Z); w.Write(i.Weight); w.Write(i.Heard); w.Write(i.HeardHours);
        w.Write(i.Node);
    }

    static NewsItem ReadItem(BinaryReader r, int format) => new()
    {
        Id = r.ReadInt32(), Kind = r.ReadString(), Place = r.ReadString(), Faction = r.ReadString(), Text = r.ReadString(), Source = r.ReadString(),
        Hours = r.ReadDouble(), X = r.ReadSingle(), Z = r.ReadSingle(), Weight = r.ReadInt32(),
        Heard = r.ReadBoolean(), HeardHours = r.ReadDouble(),
        Node = format >= 2 ? r.ReadString() : "",
    };
}
