using System;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// What pursuers say over their heads when they close in on the squad (World.Bark, in every Meitou since 0.17): a bounty crew, an outlaw's
/// reprisal party, a rival come back. Picked by a key, so the same squad says the same thing. No engine types: unit tested.
/// </summary>
public static class BarkLines
{
    static readonly string[] CrewLines =
    [
        "{town} sends its regards.",
        "There's a price on your heads in {town}. We've come to collect.",
        "{town} wants a word with you. Hold still.",
        "You're worth more to {town} than you'd think.",
    ];

    static readonly string[] ReprisalLines =
    [
        "{outlaw} hasn't forgotten you.",
        "{outlaw} sent us. You know why.",
        "This one's for {outlaw}'s lads.",
    ];

    // the opening words of a party whose town or outlaw has sent one before (PursuitWins keeps the score)
    static readonly string[] CrewWonBefore =
    [
        "Us again. {town} was very pleased with the last job.",
        "You went down easy last time. {town} thought it worth paying for twice.",
        "Still on your feet? {town} wants its money's worth.",
    ];

    static readonly string[] CrewLostBefore =
    [
        "You did for the last crew {town} hired. That put the price up.",
        "The last lot {town} sent didn't come home. We're better.",
    ];

    static readonly string[] ReprisalWonBefore =
    [
        "{outlaw} heard you got back up. Can't have that.",
        "Didn't take the hint last time? {outlaw} has another one for you.",
    ];

    static readonly string[] ReprisalLostBefore =
    [
        "You buried the last ones {outlaw} sent. Now we've got a reason of our own.",
        "{outlaw} sent more of us this time. Wonder why.",
    ];

    public static string Crew(string town, int key, int won = 0, int lost = 0) =>
        Pick(won > 0 ? CrewWonBefore : lost > 0 ? CrewLostBefore : CrewLines, key).Replace("{town}", town);

    public static string Reprisal(string outlaw, int key, int won = 0, int lost = 0) =>
        Pick(won > 0 ? ReprisalWonBefore : lost > 0 ? ReprisalLostBefore : ReprisalLines, key).Replace("{outlaw}", outlaw);

    // said over the squad once it is down
    static readonly string[] CrewWon =
    [
        "That's the lot of them. {town} can pay up now.",
        "Down and staying down. Go through their pockets.",
        "{town} said you were trouble. I've had worse in a bar.",
    ];

    static readonly string[] CrewWonNoRobbing = [CrewWon[0], CrewWon[2]];     // nobody's pockets are gone through

    static readonly string[] CrewWonAgain =
    [
        "Same faces, same dirt. You don't learn, do you?",
        "That's twice we've been paid for you. Keep it up.",
        "Last time wasn't enough, then? {town} will be glad to hear it.",
    ];

    static readonly string[] CrewWonBack =
    [
        "That's for the last crew {town} sent after you.",
        "The last lot you left in the dirt were friends of ours. Now you know how it looks from there.",
    ];

    static readonly string[] ReprisalWon =
    [
        "{outlaw} sends regards. Remember the name.",
        "That's what it costs to cross {outlaw}. Empty their purses.",
        "Leave them breathing. {outlaw} wants it remembered.",
    ];

    static readonly string[] ReprisalWonAgain =
    [
        "Down again. {outlaw} will laugh at this one.",
        "We told you last time. {outlaw} doesn't forget.",
    ];

    static readonly string[] ReprisalWonBack =
    [
        "That's for the ones of ours you put in the ground.",
        "The last lot {outlaw} sent can rest now. You can lie there and think about it.",
    ];

    /// <summary>What one of them says when the squad is down: about the last time their side won, or lost, if there was one.</summary>
    public static string Won(bool crew, string sender, int key, int won, int lost, bool rob = true) =>
        Pick(crew ? won > 0 ? CrewWonAgain : lost > 0 ? CrewWonBack : rob ? CrewWon : CrewWonNoRobbing
            : won > 0 ? ReprisalWonAgain : lost > 0 ? ReprisalWonBack : ReprisalWon, key).Replace("{town}", sender).Replace("{outlaw}", sender);

    static readonly string[] LeavingRich = ["Purse is ours. Come on, leave them.", "Not bad for a day's work. We're off.", "Got the cats. Don't get up on our account."];
    static readonly string[] LeavingPoor = ["Not a cat between them. Waste of a walk.", "Empty pockets. Come on, there's nothing here."];

    // a crew that put the whole squad down bandages one of them before it goes (CrewMercy)
    static readonly string[] BandagingLines =
    [
        "Hold still. I'm only doing the one of you.",
        "This one's the least cut up. You'll do.",
        "Stop bleeding on my boots. There.",
        "You get a bandage. Your friends get you.",
    ];

    static readonly string[] BandagedLines =
    [
        "That's you done. See to the others when you wake.",
        "One bandaged. The rest are your problem.",
        "You'll live. Patch your friends up and stay out of our way.",
        "Right, that'll hold. We're not paid to bury you.",
    ];

    public static string Bandaging(int key) => Pick(BandagingLines, key);
    public static string Bandaged(int key) => Pick(BandagedLines, key);

    /// <summary>The last word as they go.</summary>
    public static string Leaving(int key, long taken) => Pick(taken > 0 ? LeavingRich : LeavingPoor, key);

    /// <summary>What a party that beat the squad takes: half its cats, 5,000 at most.</summary>
    public static long Share(long cats) => Math.Clamp(cats / 2, 0, 5000);

    /// <summary>A rival's opening words: from how the squad wronged them (their grudge), or a boast if they have beaten the squad before.</summary>
    /// <summary>
    /// What a wealthy rival says about the limb their people paid for, in their own faction's voice (ProstheticRules: only the wealthy get a
    /// skeleton limb). Factions without lines of their own say nothing about it.
    /// </summary>
    static readonly Dictionary<string, string[]> wealthyLimb = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tech Hunters"] = ["World's End fitted me with ancient work. It hits harder than the {limb} you took.",
            "Skeleton make, dug out of a ruin. Better than the one you cost me."],
        ["Traders Guild"] = ["The Guild paid for this {limb}. You'll be paying it back.", "Finest {limb} money buys. It's going on your account."],
        ["Trade Ninjas"] = ["The Guild looks after its own. New {limb}, same debt.", "Paid in full for this. Now it's your turn to pay."],
        ["Nobles"] = ["A noble keeps up appearances. This {limb} cost more than your whole life.", "My family bought me a new {limb}. They'll buy your head next."],
        ["Mercenary Guild"] = ["Best {limb} the Guild's purse could buy. The bill's in your name.", "Skeleton-made now. I can fight all day."],
        ["Manhunters"] = ["New {limb}, paid for out of the last bounty. You're the next one.", "Bought this {limb} with bounty money. You're on the books."],
        ["Slave Traders"] = ["Sold three of your sort to pay for this. Make it four.", "Best {limb} in the market. You'll fetch less."],
    };

    /// <summary>
    /// A returning rival's line as they close in. <paramref name="faction"/>, <paramref name="tier"/> and <paramref name="armFitted"/> say
    /// what they came back with (Rivals.Mend): a wealthy rival with a new limb talks about it in their faction's voice (naming the arm or leg they were fitted; the one they lost to the squad if both); one whose arm was
    /// replaced no longer says they have one arm.
    /// </summary>
    public static string Rival(string grudge, int returns, int wins, int key, string? faction = null,
        ProstheticRules.Tier tier = ProstheticRules.Tier.Poor, bool armFitted = false, bool legFitted = false, bool letLive = false)
    {
        if (wins > 0) return Pick(["Back for another hiding, are we?", "Last time went my way. So will this."], key);
        if (tier == ProstheticRules.Tier.Wealthy && (armFitted || legFitted) && faction is not null && wealthyLimb.TryGetValue(EnglishNames.Faction(faction), out var paid))
            return Pick(paid, key).Replace("{limb}", armFitted && (!legFitted || grudge.Contains("arm", StringComparison.Ordinal)) ? "arm" : "leg");
        string[] lines =
            // first: a town's name can hold "arm" or "leg"
            grudge.StartsWith("was exiled from ", StringComparison.Ordinal) ? ["You threw me out. I've come to return the favour.", "Remember me? You showed me the gate."] :
            grudge.Contains("arm", StringComparison.Ordinal) && armFitted ? ["Remember me? You took my arm. I've a new one.", "New arm. Same grudge."] :
            grudge.Contains("arm", StringComparison.Ordinal) ? ["Remember me? You took my arm.", "One arm's enough for you lot."] :
            grudge.Contains("leg", StringComparison.Ordinal) ? ["Walked a long way on this iron leg to find you.", "Remember me? I'll remind you."] :
            grudge.Contains("crew", StringComparison.Ordinal) ? ["You broke my crew. I've come for the rest of it.", "My lads are dead. Your turn."] :
            grudge.Contains("left for dead", StringComparison.Ordinal) ? ["You should have finished the job.", "You left me in the dirt. Big mistake."] :
            ["I said I'd come back for you.", "Thought you'd seen the last of me?"];
        if (letLive) lines = [.. lines, "You had me on the ground and you walked off. That was your mistake.", "You should've done it when you had the chance."];
        if (returns > 0) lines = [.. lines, "Again. As many times as it takes."];
        return Pick(lines, key);
    }

    static string Pick(string[] lines, int key) => lines[(int)((uint)key % (uint)lines.Length)];
}
