// Towns miss stolen goods, the pure part (no engine types; unit-tested). The engine part is Thefts.cs, fed by Meitou 0.21's goods-taken
// observer. A theft somebody saw already gives crime heat through the "I saw that" lines; this adds what the goods were worth. A theft
// nobody saw is missed some hours later, and the town's heat rises then.
namespace LivingWasteland.MeitouMod;

/// <summary>Goods taken unseen from a town, waiting to be missed: the town, its owner faction, what was taken (summed), when first taken.</summary>
public sealed record PendingTheft(string Town, string Faction, string Items, double Value, double TakenHours)
{
    internal string Node { get; init; } = "";
}

/// <summary>What a take is to the town it happened in.</summary>
public enum TakeKind { None, Theft, Scavenging }

public static class TheftRules
{
    /// <summary>Game hours before an unseen theft is missed.</summary>
    public const double MissedAfter = 12;

    /// <summary>Game hours within which takes from one town and owner count as one theft (missed together, on the first take's clock).</summary>
    public const double SameTheft = 1;

    /// <summary>Goods worth less than this (cats) are not missed or counted.</summary>
    public const double MinValue = 100;

    /// <summary>Most heat one theft (or one town's missed goods) adds.</summary>
    public const double MaxHeat = 8;

    /// <summary>A missed theft worth this much (cats) goes into History.</summary>
    public const double Notable = 2000;

    /// <summary>Whether a take counts: goods of a faction that is not the player's (the player's own and ownerless goods are not theft).</summary>
    public static bool Counts(int ownerFaction, int playerFaction) => ownerFaction >= 0 && ownerFaction != playerFaction;

    /// <summary>
    /// What a take inside a town's radius is to that town (a player's report, 2026-11-30: looting Reavers and animals near a Tech Hunter town
    /// had it hire bounty hunters). Goods of the town's own faction are theft, alive, down or dead. A body of anyone else (dead or down: a
    /// bandit, a Reaver, an animal) picked over in or just outside the town is scavenging, a nuisance, never theft. Anything else (another
    /// faction's shop or a living person in town) stays theft, as before. <paramref name="townFaction"/> -1: unknown, judged as before.
    /// </summary>
    /// <remarks><paramref name="wantedHere"/>: the person is wanted by the town's own faction (a bounty the town posted, paid or not). Their
    /// gear is the hunter's due, neither scavenging nor theft, down, dead or awake in a cage (players' logs: #2172, stripping Manhunters at
    /// Sho-Battai took its heat to just below wanted while the Cities paid for the same bodies; #2188, Veldt Harrow's gear taken in the
    /// squad's cage at Bark before he was turned in counted as theft).</remarks>
    /// <remarks><paramref name="townsOwnKill"/>: the body was last hit by one of the town's own people (#2207: a Sand Ninja Jounin attacked a
    /// samurai in Sho-Battai, the town's headhunters cut him down, and picking him over took the town's heat from 0 to 5.3). A town doesn't
    /// mind the squad stripping someone it put down itself.</remarks>
    public static TakeKind Kind(int ownerFaction, int playerFaction, int townFaction, bool fromBody, bool wantedHere = false, bool townsOwnKill = false)
    {
        if (!Counts(ownerFaction, playerFaction)) return TakeKind.None;
        if (wantedHere && ownerFaction != townFaction) return TakeKind.None;
        if (fromBody && townsOwnKill && townFaction >= 0 && ownerFaction != townFaction) return TakeKind.None;
        if (townFaction >= 0 && ownerFaction == townFaction) return TakeKind.Theft;
        return fromBody ? TakeKind.Scavenging : TakeKind.Theft;
    }

    /// <summary>The share of theft heat scavenging adds.</summary>
    public const double ScavengeShare = 0.5;

    /// <summary>Scavenging never takes a town's heat to this or past it: below "wanted" (14), so it gets the squad talked about, never
    /// hunted. Other crimes can still take the town higher.</summary>
    public const double ScavengeCeiling = 13.5;

    /// <summary>Heat for scavenging goods worth <paramref name="value"/> in a town already at <paramref name="townHeat"/>.</summary>
    public static double ScavengeHeat(double value, double townHeat) =>
        Math.Max(0, Math.Min(Heat(value, seen: false) * ScavengeShare, ScavengeCeiling - townHeat));

    /// <summary>The History line the first time a town minds the squad scavenging.</summary>
    public static string ScavengeLine(string town) => $"{town} took against the squad for picking over the dead at its gates.";

    /// <summary>
    /// Heat for goods worth <paramref name="value"/> cats: 1 at 100 cats, about 3.5 at 1000, 5.7 at 5000, at most <see cref="MaxHeat"/>.
    /// Seen, half of it: the crime itself already heats the town through the guards' and townsfolk's lines.
    /// </summary>
    public static double Heat(double value, bool seen)
    {
        if (value < MinValue) return 0;
        double h = Math.Min(MaxHeat, Math.Log2(value / MinValue + 1));
        return seen ? h / 2 : h;
    }

    /// <summary>Adds an unseen take to the town's pending theft (one per town: goods taken together are missed together).</summary>
    public static PendingTheft Add(PendingTheft? pending, string town, string faction, string item, int units, double value, double hours)
    {
        string what = units > 1 ? $"{units} {item}" : item;
        if (pending is null) return new PendingTheft(town, faction, what, value, hours);
        string items = pending.Items.Contains(what, StringComparison.Ordinal) || pending.Items.Length > 120 ? pending.Items : pending.Items + ", " + what;
        return pending with { Items = items, Value = pending.Value + value };
    }

    /// <summary>Whether a pending theft is missed now; false and dropped (<paramref name="drop"/>) when the clock went back (an earlier save).</summary>
    public static bool Missed(PendingTheft p, double now, out bool drop)
    {
        drop = now < p.TakenHours - 1;
        return !drop && now - p.TakenHours >= MissedAfter;
    }

    /// <summary>
    /// Whether a town that finds goods gone blames the squad: only one it already knows for trouble (noticed or worse). Bric3d (Discord,
    /// 2026-12-08): crimes nobody saw were counted all the same. The town reasons about who it suspects when it finds the loss.
    /// </summary>
    public static bool Blamed(double townHeat) => HeatMap.Tier(townHeat) != "quiet";

    /// <summary>How near a local has to be to see the squad pick over a body (game units; 10 to a metre).</summary>
    public const float ScavengeSight = 300;

    /// <summary>The History line for a notable missed theft, or null.</summary>
    public static string? Line(PendingTheft p) => p.Value >= Notable ? LineFor(p.Town, p.Items) : null;

    const string LineEnd = " and wants to know who took it.";
    const int ItemsShown = 8;

    static string LineFor(string town, string items) => $"{town} is missing {items} and wants to know who took it.";

    /// <summary>Whether <paramref name="line"/> is such a line of <paramref name="town"/>'s.</summary>
    public static bool IsLine(string line, string town) =>
        line.StartsWith(town + " is missing ", StringComparison.Ordinal) && line.EndsWith(LineEnd, StringComparison.Ordinal);

    /// <summary>
    /// The line with the goods of the town's earlier lines of the same day before its own, so a day of stealing is one entry: a thief's game
    /// had 61 of them, five for one town in a day (Meitou #3772). Eight kinds of goods at most, the latest kept.
    /// </summary>
    public static string Joined(string line, string town, IEnumerable<string> earlier)
    {
        IEnumerable<string> Goods(string l) => l[(town.Length + " is missing ".Length)..^LineEnd.Length].Split(", ");
        var all = earlier.Where(l => IsLine(l, town)).SelectMany(Goods).Concat(Goods(line)).Distinct(StringComparer.Ordinal).ToList();
        return LineFor(town, string.Join(", ", all.Skip(Math.Max(0, all.Count - ItemsShown))));
    }
}
