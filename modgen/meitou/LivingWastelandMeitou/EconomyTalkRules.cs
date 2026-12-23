namespace LivingWasteland.MeitouMod;

/// <summary>
/// How a town is doing, as an economy mod reports it (PZA's Supply Lines, read by <see cref="SupplyLinesLink"/>): whether it is under siege,
/// how much of its food its people ate over the last day (1 = all they needed), how short it is of food (0 = normal stock, 1 = none), what
/// food costs against normal (1 = normal), and the good other than food it is shortest of, past <see cref="EconomyTalkRules.Scarce"/>.
/// </summary>
public readonly record struct TownHardship(bool Besieged, double Fed, double FoodShort, double FoodPrice, string? ScarceGood);

/// <summary>
/// What a local says about their own town's hardship when the squad asks for news (roadmap 2.135 item 2): a siege, hunger, dear food or a
/// good the shops can't get. Engine-free, so the choices are unit tested. <c>roll</c> is any stable number.
/// </summary>
public static class EconomyTalkRules
{
    /// <summary>Fed below this share counts as hungry.</summary>
    public const double Hungry = 0.7;
    /// <summary>Food at or above this many times its normal price counts as dear.</summary>
    public const double Dear = 1.6;
    /// <summary>Food this short (0 to 1) counts as dear even before the price shows it.</summary>
    public const double FoodShort = 0.6;
    /// <summary>A good other than food this short (0 to 1) is one the shops can't get.</summary>
    public const double Scarce = 0.75;

    /// <summary>The worst thing about the town, or null when it is doing fine: "siege", "hungry", "dear food" or "short of" a good.</summary>
    public static string? Topic(TownHardship h) =>
        h.Besieged ? "siege"
        : h.Fed < Hungry ? "hungry"
        : h.FoodPrice >= Dear || h.FoodShort >= FoodShort ? "dear food"
        : Words(h.ScarceGood) is not null ? "short of " + h.ScarceGood
        : null;

    /// <summary>Whether the topic matters more to a local than news from the roads (it comes first when asked).</summary>
    public static bool Serious(string topic) => topic is "siege" or "hungry";

    /// <summary>How a local names a good the economy mod tracks ("materials", "iron", "arms"); null for one we don't talk about.</summary>
    public static string? Words(string? good) => good switch
    {
        "materials" => "building materials",   // Supply Lines files stone and building materials here (quarry output)
        "iron" => "iron",                      // iron ore and what is made from it (mine output)
        "arms" => "weapons and armour",        // weapons, armour, crossbows and bolts
        _ => null,
    };

    static readonly string[] Siege =
    [
        "Nobody gets in or out with that army camped outside.",
        "We're under siege, in case you hadn't noticed. Stock up while you can.",
        "The siege has the gates half shut. Food's going fast.",
    ];
    static readonly string[] HungryLines =
    [
        "Folk here are going hungry. The stores are nearly bare.",
        "Half the town went to bed hungry this week.",
        "If you've food to sell, sell it here. People are hungry.",
    ];
    static readonly string[] DearLines =
    [
        "Have you seen what they're asking for food here? Daylight robbery.",
        "Food's dear in {0} just now. The caravans aren't keeping up.",
        "Every bite costs double here these days.",
    ];
    static readonly string[] ShortLines =
    [
        "We're short of {1} here. The shops can't get it in.",
        "You won't find much {1} in {0}. It's all gone.",
    ];

    /// <summary>
    /// The line for a topic from <see cref="Topic"/>, with "{0}" for the town and "{1}" for the good left for the caller to fill (so the
    /// line can be translated); null for an unknown topic.
    /// </summary>
    public static string? Line(string topic, ulong roll)
    {
        string[]? pool = topic switch
        {
            "siege" => Siege,
            "hungry" => HungryLines,
            "dear food" => DearLines,
            _ when topic.StartsWith("short of ", StringComparison.Ordinal) => ShortLines,
            _ => null,
        };
        return pool?[(int)(roll % (ulong)pool.Length)];
    }
}
