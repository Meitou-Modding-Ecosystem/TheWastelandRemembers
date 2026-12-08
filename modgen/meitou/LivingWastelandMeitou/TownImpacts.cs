// What the squad does to towns, kept as a short list for economy mods to read (roadmap 2.71; agreed with PZA's Supply Lines 2026-12-08).
// Engine-free: the callers (Thefts, Notoriety) pass plain values. Read through WastelandApi.TownImpacts.
using System.Collections.Generic;
using System.Linq;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// The latest things the player's squad did to towns: goods taken from a town's shops or stores, and townsfolk knocked out or killed. Each
/// entry has a sequence number that only grows while the game runs; a reader keeps the last one it saw and asks for the newer ones. Not
/// saved: loading another game clears the list (the numbers keep growing). Holds the newest <see cref="Capacity"/> entries.
/// </summary>
public sealed class TownImpactLog
{
    public const int Capacity = 512;

    /// <summary>Goods the squad took from a town's shop or store (any value, seen or not).</summary>
    public const string GoodsTaken = "goods_taken";
    /// <summary>A townsperson the squad knocked out.</summary>
    public const string TownsfolkDowned = "townsfolk_downed";
    /// <summary>A townsperson the squad (or its hired blades) killed.</summary>
    public const string TownsfolkKilled = "townsfolk_killed";

    /// <summary>One entry. <paramref name="Item"/> is the item's record id ("" for townsfolk); <paramref name="Units"/> the goods' count, or
    /// 1 per townsperson; <paramref name="Value"/> the goods' base value in cats (0 for townsfolk); <paramref name="Seen"/> whether the take
    /// was witnessed.</summary>
    public sealed record Impact(long Seq, double Hours, string Kind, string Node, string Town, string Faction, string Item, int Units,
        double Value, bool Seen);

    readonly Queue<Impact> recent = new();
    object? owner;

    /// <summary>The sequence number of the newest entry ever added (0 before the first).</summary>
    public long Latest { get; private set; }

    /// <summary>The one list the game uses.</summary>
    public static TownImpactLog Shared { get; } = new();

    /// <summary>Adds an entry for <paramref name="world"/> (another world clears the list first). Nothing is added without a town node.</summary>
    public Impact? Add(object world, double hours, string kind, string node, string town, string faction, string item = "", int units = 1,
        double value = 0, bool seen = false)
    {
        if (string.IsNullOrEmpty(node)) return null;
        if (!ReferenceEquals(owner, world))
        {
            recent.Clear();
            owner = world;
        }
        var impact = new Impact(++Latest, hours, kind, node, town ?? "", faction ?? "", item ?? "", units < 1 ? 1 : units, value, seen);
        recent.Enqueue(impact);
        while (recent.Count > Capacity) recent.Dequeue();
        return impact;
    }

    /// <summary>The entries newer than <paramref name="seq"/>, oldest first.</summary>
    public IReadOnlyList<Impact> Since(long seq) => recent.Where(i => i.Seq > seq).ToList();

    /// <summary>As <see cref="Since(long)"/>, but empty unless the entries belong to <paramref name="world"/> (none yet in a newly loaded game).</summary>
    public IReadOnlyList<Impact> Since(long seq, object? world) => world is not null && ReferenceEquals(owner, world) ? Since(seq) : [];
}
