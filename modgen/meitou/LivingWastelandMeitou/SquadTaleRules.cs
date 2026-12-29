// What the squad says to each other about a last stand or a bail, a day or more later (roadmap 2.200 and 2.201; SquadTales.cs reads the world).
using System.Globalization;

namespace LivingWasteland.MeitouMod;

/// <summary>Something waiting to be talked about. A stand: <c>Who</c> was the last one up, <c>Others</c> were down. A bail: <c>Who</c> was bailed out
/// for <c>Cats</c>. A rival who gave up: <c>Who</c> fought them, <c>Others</c> is their name. Kept as one line of the record's events, which earlier builds carry along.</summary>
internal sealed record SquadTale(bool Stand, string Who, double Hours, int Cats, IReadOnlyList<string> Others)
{
    /// <summary>About a rival who had enough of losing to the squad.</summary>
    internal bool Rival { get; init; }

    internal string Write(char separator) => string.Join(separator, [Rival ? "rival" : Stand ? "stand" : "bail", Who, Hours.ToString("R", CultureInfo.InvariantCulture),
        Cats.ToString(CultureInfo.InvariantCulture), .. Others]);

    internal static SquadTale? Read(string text, char separator) =>
        text.Split(separator) is [("stand" or "bail" or "rival") and var kind, { Length: > 0 } who, var hours, var cats, .. var others] &&
        double.TryParse(hours, CultureInfo.InvariantCulture, out double at) && int.TryParse(cats, CultureInfo.InvariantCulture, out int paid)
            ? new(kind == "stand", who, at, paid, others) { Rival = kind == "rival" } : null;
}

/// <summary>When it's worth it, and the words. Engine-free. <c>roll</c> is any stable number.</summary>
internal static class SquadTaleRules
{
    /// <summary>Told from a day after to twenty days after, one at most every half day; a bail under <see cref="WorthTelling"/> cats is no story.</summary>
    internal const double From = 24, Until = 480, Between = 12;
    internal const int WorthTelling = 1000;

    /// <summary>What a squadmate's bail costs: Meitou asks twice the bounty.</summary>
    internal static int BailPrice(int bounty) => (int)Math.Min(2L * Math.Max(bounty, 0), int.MaxValue);

    // First: whether the one it is about speaks first, else the other one does
    static readonly (bool First, string Say, string Reply)[] Stands =
    [
        (true, "You were all lying down. I assumed it was a tactic.", "It was. You were the tactic."),
        (true, "I still count heads after a fight. Just to see who's up.", "Count mine twice."),
        (false, "I haven't said thanks. For still being on your feet, back there.", "Someone had to be. Your turn next time."),
        (false, "What was it like, being the last one up?", "Quiet. I didn't care for it."),
    ];

    static readonly (bool First, string Say, string Reply)[] Bails =
    [
        (true, "{0} cats. That's what I'm worth, then.", "I'd have haggled."),
        (true, "{0} cats to get me out. You could've had a decent sword for that.", "The sword would've moaned less."),
        (false, "{0} cats, your bail was. Try not to get caught again.", "I wasn't trying the first time."),
    ];

    static readonly (bool First, string Say, string Reply)[] Quitters =
    [
        (true, "It's odd, {0} not being out there hating us.", "Give it a week."),
        (true, "So {0} really did just walk away.", "Good. I was running out of places to hit them."),
        (false, "Do you ever wonder what {0} is doing now?", "Sleeping, I hope. I know I am."),
    ];

    internal static (bool First, string Say, string Reply) Lines(SquadTale tale, ulong roll)
    {
        var from = tale.Rival ? Quitters : tale.Stand ? Stands : Bails;
        var (first, say, reply) = from[(int)(roll % (ulong)from.Length)];
        return (first, say.Replace("{0}", tale.Rival ? tale.Others.FirstOrDefault() ?? "" : tale.Cats.ToString("N0", CultureInfo.InvariantCulture)), reply);
    }
}
