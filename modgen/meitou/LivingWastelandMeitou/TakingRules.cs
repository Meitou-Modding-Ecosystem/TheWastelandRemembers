// What the History says of a squadmate carried off (Takings.cs reads the world).
namespace LivingWasteland.MeitouMod;

/// <summary>When it counts, and the words.</summary>
public static class TakingRules
{
    /// <summary>How far they are carried (world units, 0.1 m) before it counts, how long before it's written down as it stands, and how long
    /// they are out of the takers' hands before it's over (Fogmen drop a body to fight and pick it up again).</summary>
    public const float FarEnough = 200;
    public const double GoneHours = 1, OverHours = 0.5;

    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public static string Taken(string who, string takers) => $"{Cap(KeepsakeText.Faction(takers))} carried {who} off.";

    /// <summary>How it ended. <paramref name="by"/>: the squadmate who got them back, null when it wasn't the squad's doing (or nobody saw).</summary>
    public static string Ended(string who, string takers, string? by, bool toldTaken) =>
        by == who ? $"{who} got away from {KeepsakeText.Faction(takers)}."
        : by is not null ? $"{by} got {who} back from {KeepsakeText.Faction(takers)}."
        : toldTaken ? $"{who} is out of the hands of {KeepsakeText.Faction(takers)}."
        : $"{Cap(KeepsakeText.Faction(takers))} carried {who} off, but didn't get far.";
}
