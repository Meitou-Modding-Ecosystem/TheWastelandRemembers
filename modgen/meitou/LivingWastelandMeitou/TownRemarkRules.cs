namespace LivingWasteland.MeitouMod;

/// <summary>
/// The lines for the Meitou 0.26.3 crime, bounty and raid notices: what townsfolk say to a squadmate just let out of the cells or just
/// paid a bounty, what the squadmate says on walking free, what raiders shout as their raid ends, and how word of a raid ends.
/// Engine-free, so the choices are unit tested. <c>roll</c> is any stable number.
/// </summary>
public static class TownRemarkRules
{
    /// <summary>
    /// Whether a remark still fits the town's mood: praise (a bounty paid, an outlaw brought in) is not said by a town that has the squad
    /// marked wanted or hunted (a player's log, #2188: Bark's gate guards congratulated a squad Bark was hunting for burglary).
    /// </summary>
    public static bool Fits(string topic, string heatTier) =>
        topic is not ("bounty paid" or "brought in") || heatTier is not ("wanted" or "hunted");

    /// <summary>A bounty at or above this many cats counts as a serious crime.</summary>
    public const int Serious = 3000;
    /// <summary>A payout at or above this many cats is remarked on as a fortune.</summary>
    public const int Fortune = 10000;

    static string Pick(string[] pool, ulong roll) => pool[(int)(roll % (ulong)pool.Length)];

    // a faction's own line half the time, so its towns don't all sound alike
    static string Mix(string? own, string[] pool, ulong roll) => own is not null && roll % 2 == 0 ? own : Pick(pool, roll / 2);

    static readonly string[] SeriousServed =
    [
        "They let you out? After what you did?",
        "Out already. I'd have thrown away the key.",
        "Back on the streets. Lock your doors, everyone.",
    ];
    static readonly string[] SeriousBailed =
    [
        "Someone paid to get you out? More fool them.",
        "Bought your way out. Must be nice.",
    ];
    static readonly string[] Minor =
    [
        "Out, then. Mind how you go.",
        "Learned your lesson, I hope.",
        "Off you go, then. Behave yourself this time.",
    ];
    static readonly string[] Repeat =
    [
        "You again? We should put your name on the cell door.",
        "Out again. I won't bother learning your name. You'll be back.",
        "How many times is that now?",
    ];

    /// <summary>A local to a squadmate let out of the cells; <paramref name="times"/> counts their releases in this town, this one included.</summary>
    public static string Released(string faction, bool bailed, int bounty, int times, ulong roll)
    {
        faction = EnglishNames.Faction(faction);
        if (times >= 2)
            return Mix(faction == "The Holy Nation" ? "Again? Okran's patience is long. Ours isn't." : null, Repeat, roll);
        bool serious = bounty >= Serious;
        string? own = (faction, serious, bailed) switch
        {
            ("The Holy Nation", true, false) => "Okran may forgive you. I won't.",
            ("The Holy Nation", true, true) => "Bailed out. Okran isn't so easily paid.",
            ("The Holy Nation", false, _) => "Out, then. Walk in Okran's light from now on.",
            ("United Cities", true, false) => "Out already. Who did you pay?",
            ("United Cities", true, true) => "Bail. Money buys anything in the Cities.",
            ("Shek Kingdom", true, _) => "You've paid for it. Don't make them put you back.",
            _ => null,
        };
        return Mix(own, serious ? bailed ? SeriousBailed : SeriousServed : Minor, roll);
    }

    static readonly string[] SelfServed = ["Out at last.", "Never again. Probably.", "That's my debt paid. Let's go."];
    static readonly string[] SelfBailed = ["Thanks for the bail. I owe you one.", "Get me out of this town."];

    /// <summary>What the squadmate says on first being seen free.</summary>
    public static string WalkedFree(bool bailed, ulong roll) => Pick(bailed ? SelfBailed : SelfServed, roll);

    static readonly string[] Alive =
    [
        "Into the cells with them. Good work.", "One less on the roads.", "Let's see them talk their way out of that.",
        "Ropes and all. Tidy work.", "Sit them down by the cells. The guards will take it from there.",
        "Bring them in breathing and everyone gets paid.",
    ];
    static readonly string[] Dead =
    [
        "That one won't be robbing anyone again.", "Bringing in bodies now? Charming.", "Dead pays half. Still pays.",
        "Leave it by the gate. Someone will see to it.", "No trial needed for that one, then.",
    ];
    static readonly string[] Cities =
        ["Another one for the Cities' cages.", "The nobles do like a full cell block.", "The Cities pay for these. Keep them coming."];

    /// <summary>A local as a squadmate is paid a bounty; <paramref name="name"/> is the target's name when they were someone known.</summary>
    public static string BountyPaid(string faction, string? name, bool dead, int amount, ulong roll)
    {
        faction = EnglishNames.Faction(faction);
        if (amount >= Fortune) return Pick(["That's a fortune you've just been paid.", "Drinks are on you, then. All of them."], roll);
        if (name is not null)
            return Mix(faction == "The Holy Nation" ? $"{name}, brought to Okran's justice. Well done." : null,
                [$"You brought in {name}? I'll be telling everyone.", $"{name}, caught at last."], roll);
        // the Cities' own lines one time in three (a player's log, #2172: with one Cities line and three others, it was three of seven)
        return faction == "United Cities" && roll % 3 == 0 ? Pick(Cities, roll / 3) : Pick(dead ? Dead : Alive, roll / 3);
    }

    /// <summary>A local in the same town, hours later, to the squadmate who brought in someone known.</summary>
    public static string BroughtInLater(string name, ulong roll) =>
        Pick([$"You're the one who brought in {name}, aren't you?", $"Heard you caught {name}. Good riddance.",
              $"So you're who did for {name}. Folk are talking."], roll);

    /// <summary>What a raider shouts as their raid on an outpost ends (Meitou's RaidOutcome name); null for an ending with nothing to say.</summary>
    public static string? RaiderShout(string outcome, ulong roll) => outcome switch
    {
        "Retreated" => Pick(["Fall back! It's not worth it.", "Pull out! Leave them!"], roll),
        "Defeated" => Pick(["That's it, we're done. Run!", "Leave the wounded! Go!"], roll),
        "Won" or "WonWithOpenDefences" => Pick(["Grab what you can and go!", "Strip the place. Quickly!"], roll),
        "AssaultTimedOut" or "ReturnedHome" => Pick(["We've wasted enough time here. Home.", "Forget this lot. We're going."], roll),
        _ => null,
    };

    /// <summary>How word on the roads of a raid on an outpost ends, by outcome; empty when the ending isn't known.</summary>
    public static string RumourEnding(string? outcome) => outcome switch
    {
        "Defeated" => " They were beaten.",
        "Retreated" or "AssaultTimedOut" or "ReturnedHome" => " They turned back.",
        "Won" or "WonWithOpenDefences" => " They got in.",
        _ => "",
    };
}
