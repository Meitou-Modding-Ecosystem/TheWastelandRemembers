// What TWR tells PZA's Composer about a party that sets out after the squad, and how long it lets itself be kept waiting (ComposerLink.cs asks).
namespace LivingWasteland.MeitouMod;

/// <summary>What a party that sets out after the squad is to the story.</summary>
public sealed record Beat(string Kind, string Arc, double Intensity, double Hours, int Ties = 1, string Place = "");

/// <summary>The numbers and choices, engine-free.</summary>
public static class BeatRules
{
    /// <summary>The longest the Composer keeps anybody waiting, in game hours: its quiet spell is three days, five and a half on calm.</summary>
    public const double LongestWait = 36;
    /// <summary>A go holds this long for a party that couldn't be made at once.</summary>
    public const double GoHolds = 6;

    /// <summary>A hired crew and the like is part of the build-up (it passes at 30 to 64 on normal); a rival who has beaten the squad, keeps count or has
    /// come back three times is the climax (64 and up).</summary>
    public const double Crew = 35, Reprisal = 40, Showdown = 80;
    public static double Rival(int returns, int wins, bool counting) => counting || wins > 0 || returns >= 3 ? Showdown : 40 + 5 * Math.Clamp(returns, 0, 2);

    /// <summary>The Composer's name for a party: a claim without the hour it was sent, so asking again is the same question.</summary>
    public static string Ask(string claim) =>
        (claim.StartsWith("crew:", StringComparison.Ordinal) || claim.StartsWith("reprisal:", StringComparison.Ordinal)) && claim.LastIndexOf(':') is var at && at > claim.IndexOf(':')
            ? claim[..at] : claim;

    public static bool Overdue(double now, double since) => now - since >= LongestWait;

    /// <summary>A wait nobody has asked about for this long is over: the reason to send them had gone, and a new one starts its own wait.</summary>
    public static bool Stale(double now, double since) => now < since || now - since > LongestWait + 12;
}
