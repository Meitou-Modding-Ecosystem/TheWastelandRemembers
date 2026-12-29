// What is said of a squadmate who broke out of a town's cells, or was broken out by the squad (Jailbreaks.cs reads the world).
namespace LivingWasteland.MeitouMod;

/// <summary>When it counts, and the words. Engine-free. <c>roll</c> is any stable number.</summary>
public static class JailbreakRules
{
    /// <summary>How long they are out before it's told (one caught again at the gate never got away), how long the same escape isn't told again
    /// (a locksmith in training breaks out of one jail every night), when the towns stop waiting to say it, and how long a hand on the lock
    /// counts as the one that opened it.</summary>
    public const double AwayHours = 1, AgainHours = 72, RemarkFrom = 6, RemarkUntil = 240, WorkedHours = 6;

    /// <summary>For the History. <paramref name="by"/>: the squadmate who opened the cage, null when it was their own doing.</summary>
    public static string Line(string who, string? by, string? place) => (by, place) switch
    {
        (null, null) => $"{who} broke out of the cells.",
        (null, _) => $"{who} broke out of the cells at {place}.",
        (_, null) => $"{by} broke {who} out of the cells.",
        _ => $"{by} broke {who} out of the cells at {place}.",
    };

    /// <summary>The same as the towns nearby tell it.</summary>
    public static string Rumour(string who, string? by, string place) =>
        by is null ? $"They say {who} broke out of the cells at {place}." : $"They say {by} got {who} out of the cells at {place}. Walked them right out.";

    static readonly string[] Alone = ["Worst bed I've ever slept in.", "Don't look back. Just keep walking.", "They'll want a better lock on that."];
    static readonly string[] Helped = ["I thought you'd left me in there.", "Thanks for getting me out. I owe you one.", "What kept you?"];

    /// <summary>What the squadmate says once they are clear.</summary>
    public static string Clear(bool helped, ulong roll) => (helped ? Helped : Alone)[(int)(roll % 3)];

    static readonly string[] Locals =
    [
        "You're the one who got out of the cells. They changed every lock after that.",
        "The guards still get laughed at over you.",
        "Nobody gets out of our cells. Well. Nobody did.",
    ];

    /// <summary>A local in that town, when the one who broke out is seen there again. True whether or not the bounty has been paid since.</summary>
    public static string Remark(string faction, ulong roll)
    {
        string? own = EnglishNames.Faction(faction) switch
        {
            "The Holy Nation" => "You slipped the cells once. Okran saw you do it.",
            "United Cities" => "You're the one who walked out of the cells. Somebody paid dearly for that, and it wasn't you.",
            "Shek Kingdom" => "You ran from your cell. A warrior would have sat it out.",
            _ => null,
        };
        return own is not null && roll % 2 == 0 ? own : Locals[(int)(roll / 2 % (ulong)Locals.Length)];
    }
}

/// <summary>An escape waiting to be told: the squadmate who opened the cage (record key), when, the town's instance id and its name.</summary>
internal sealed record BrokeOut(string? By, double Hours, string Site, string Place);
