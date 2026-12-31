// The rival who keeps count (roadmap 2.223; the user, 2026-12-30): one at a time, who brings up every fight, limb and friend the squad cost them.
// Engine-free: the words, and who it is. Rivals.Tally.cs counts.
namespace LivingWasteland.MeitouMod;

/// <summary>What a rival's fights with the squad came to: fights lost and won, limbs the squad took, their own people it killed.</summary>
internal readonly record struct Tally(int Lost, int Won, int Arms, int Legs, int Friends)
{
    internal int Limbs => Arms + Legs;
}

internal static class TallyRules
{
    static readonly string[] words = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen",
        "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty"];

    internal static string Number(int n) => n >= 0 && n < words.Length ? words[n] : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    static string Upper(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    static string Pick(string[] lines, ulong roll) => lines[(int)(roll % (ulong)lines.Length)];

    /// <summary>Whether they've enough to hold against the squad to start a list: beaten twice, and something else gone, or beaten often.</summary>
    internal static bool Starts(in Tally t) => t.Lost >= 2 && t.Lost + t.Limbs + t.Friends >= 4;

    /// <summary>"three beatings, an arm and six friends".</summary>
    internal static string Items(in Tally t)
    {
        List<string> all = [];
        if (t.Lost > 0) all.Add(t.Lost == 1 ? "one beating" : $"{Number(t.Lost)} beatings");
        if (t.Arms > 0) all.Add(t.Arms == 1 ? "an arm" : $"{Number(t.Arms)} arms");
        if (t.Legs > 0) all.Add(t.Legs == 1 ? "a leg" : $"{Number(t.Legs)} legs");
        if (t.Friends > 0) all.Add(t.Friends == 1 ? "a friend" : $"{Number(t.Friends)} friends");
        return all.Count switch { 0 => "nothing yet", 1 => all[0], _ => $"{string.Join(", ", all.Take(all.Count - 1))} and {all[^1]}" };
    }

    /// <summary>As they come at the squad.</summary>
    internal static string Greeting(in Tally t, ulong roll)
    {
        string items = Upper(Items(t));
        List<string> lines = [$"{items}. I've kept count.", $"You'll have forgotten. I haven't. {items}.", $"{items}. I'd like some of it back.", $"I say it to myself at night. {items}."];
        if (t.Friends >= 2) lines.Add($"{Upper(Number(t.Friends))} of mine you've killed. I can tell you their names, if you've got time.");
        if (t.Won > 0) lines.Add($"{Score(t)} I'm catching up.");
        return Pick([.. lines], roll);
    }

    /// <summary>In the fight, over one of theirs the squad has just killed. <paramref name="said"/>: how many of these there have been in it.</summary>
    internal static string Fallen(in Tally t, int said) => said switch
    {
        0 => t.Friends == 1 ? "That's one! I'm counting!" : $"That's {Number(t.Friends)}! {Upper(Number(t.Friends))}!",
        1 => $"{Upper(Number(t.Friends))}! You think I'm not counting?",
        _ => $"{Upper(Number(t.Friends))}. Oh, you're going to pay for {Number(t.Friends)}.",
    };
    internal const int FallenLines = 3;                                       // in one fight

    /// <summary>On their feet after losing, with the squad still by. <paramref name="limb"/>: it cost them one this time.</summary>
    internal static string Beaten(in Tally t, bool limb, ulong roll) => limb
        ? Pick([$"{Upper(Number(t.Limbs))} {(t.Limbs == 1 ? "limb" : "limbs")}. That goes on the list.", "Look at that. I'll need a longer list."], roll)
        : Pick([$"That's {Number(t.Lost)} times. I'm putting it with the rest.", $"{Upper(Number(t.Lost))}. That makes {Number(t.Lost)}.", $"Go on, laugh. {Upper(Number(t.Lost))} times now. I can count."], roll);

    /// <summary>Over the squad they've beaten.</summary>
    internal static string Won(in Tally t, ulong roll) => Pick([Score(t), t.Won == 1 ? "That's one for me. First one on my side of the list." : $"That's {Number(t.Won)} for me."], roll);

    static string Score(in Tally t) => $"{Upper(Number(t.Lost))} to you, {Number(t.Won)} to me.";

    /// <summary>One of the squad who knows them answers.</summary>
    internal static string Answer(ulong roll) => Pick(["Is it really that many?", "They're keeping a list. An actual list.", "I make it more than that.", "Who counts that sort of thing?"], roll);

    /// <summary>A grateful one crosses it all off.</summary>
    internal static string Square(bool bandaged, ulong roll) => Pick(bandaged
        ? ["I went to add you up again, and there were the bandages. We're square.", "I had a list. You were the whole list. I've crossed it out. We're square."]
        : ["I had a list. You were the whole list. I've crossed it out. We're square."], roll);

    internal static string SeenComing(string name, ulong roll) => Pick([$"That's {name}. The one with the list.", $"{name}. Here we go. Mind the numbers."], roll);
}
