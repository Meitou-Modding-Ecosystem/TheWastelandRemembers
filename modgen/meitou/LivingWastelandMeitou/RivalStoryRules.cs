// What passes between a rival and the squad from one meeting to the next (roadmap 2.199; Rivals.Story.cs reads the world).
using System.Globalization;

namespace LivingWasteland.MeitouMod;

/// <summary>Where a rival's severed limb is: still on the ground, taken away by them and not yet in their pack, in it, looted by the squad
/// (they have something to say about that), and said.</summary>
/// <summary>How the squad left a rival it had beaten: not down, down and alive, or bandaged.</summary>
internal enum LetBe : byte { None, Left, Bandaged }

/// <summary>What they make of it, settled when they next set out (Rivals.Mercy.cs).</summary>
internal enum Mind : byte { Open, Bitter, Torn, Grateful }

/// <summary>Whether they've had enough of losing (Rivals.Ending.cs): not yet, going to say so, gone, or gone once and struck for it: never again.</summary>
internal enum Quit : byte { No, Due, Gone, Never }

internal enum LimbStory : byte { None, Lying, Kept, Carried, Looted, Said }

/// <summary>What the mark on a rival's limb says. Engine-free: the item's window reads it from the mark alone, with no world at hand.</summary>
internal sealed record LimbMark(string Owner, int Slot, string By, string Place, int Day, bool Kept = false)
{
    const string Prefix = "lw:limb:v1|";

    internal string Write() => Prefix + string.Join('|', new[] { Owner, Slot.ToString(CultureInfo.InvariantCulture), By, Place, Day.ToString(CultureInfo.InvariantCulture), Kept ? "kept" : "" }
        .Select(s => s.Replace('|', ' ')));

    internal static LimbMark? Read(string? mark) =>
        mark is not null && mark.StartsWith(Prefix, StringComparison.Ordinal) && mark[Prefix.Length..].Split('|') is [{ Length: > 0 } owner, var slot, var by, var place, var day, var kept] &&
        int.TryParse(slot, CultureInfo.InvariantCulture, out int s) && s is >= 0 and < 4 && int.TryParse(day, CultureInfo.InvariantCulture, out int d) ? new(owner, s, by, place, d, kept.Length > 0) : null;

    /// <summary>The game's limb slots: left arm, right arm, left leg, right leg.</summary>
    internal string Name => Slot switch { 0 => $"{Owner}'s left arm", 1 => $"{Owner}'s right arm", 2 => $"{Owner}'s left leg", _ => $"{Owner}'s right leg" };

    internal string Lost => (By.Length > 0, Place.Length > 0) switch
    {
        (true, true) => $"{Owner} lost it to {By} near {Place} on day {Day}.",
        (true, false) => $"{Owner} lost it to {By} on day {Day}.",
        (false, true) => $"{Owner} lost it near {Place} on day {Day}.",
        _ => $"{Owner} lost it on day {Day}.",
    };

    internal const string KeptIt = "They kept it.";
}

/// <summary>The words. <c>roll</c> is any stable number.</summary>
internal static class RivalStoryRules
{
    static string Pick(string[] lines, ulong roll) => lines[(int)(roll % (ulong)lines.Length)];

    /// <summary>Out of a hundred rivals who lost a limb, how many take it with them (the user, 2026-12-28: about a third).</summary>
    internal const int Keepers = 33;

    /// <summary>What being let live makes of them. <paramref name="harmed"/>: the squad cost them a limb or their crew. <paramref name="robbed"/>: it
    /// took their own limb off them. <paramref name="done"/>: they've had their one change of heart. <paramref name="roll"/> is under 100.</summary>
    internal static Mind Choose(bool bandaged, bool harmed, bool robbed, bool done, int roll)
    {
        if (done) return Mind.Bitter;
        var (grateful, torn) = (bandaged, harmed || robbed) switch { (true, _) => (60, 30), (false, false) => (20, 25), _ => (0, 20) };
        if (robbed) (grateful, torn) = (0, grateful + torn);
        return roll < grateful ? Mind.Grateful : roll < grateful + torn ? Mind.Torn : Mind.Bitter;
    }

    /// <summary>Beaten this often in a row, a rival may give up (the user, 2026-12-28: "if you smoke them in the fight 4-5 times in a row").</summary>
    internal const int Enough = 4;
    /// <summary>Out of a hundred rivals, how many never give up, however often they're beaten.</summary>
    internal const int Stubborn = 20;

    /// <summary>Whether a rival the squad has just put down for the <paramref name="beaten"/>th time running has had enough: a third after four,
    /// two thirds after five, everybody after six but the stubborn. <paramref name="nature"/> (always the same for one rival) and
    /// <paramref name="roll"/> are under 100.</summary>
    internal static bool GivesUp(int beaten, int nature, int roll) =>
        nature >= Stubborn && beaten >= Enough && roll < (beaten - Enough) switch { 0 => 33, 1 => 67, _ => 100 };

    /// <summary>A rival who has had enough, on their feet again with the squad standing by.</summary>
    internal static string Done(ulong roll) => Pick(["I can count, you know. That's enough times. I'm finished.", "I keep getting up, and you keep being there. No more. I'm off.",
        "You win. There, I've said it. Go and find somebody else to knock about.", "I used to lie awake planning this. I'd sooner sleep. We're finished, you and me."], roll);

    /// <summary>One of the squad who has fought them answers.</summary>
    internal static string Farewell(ulong roll) => Pick(["Is that it, then? Really?", "Took you long enough. Mind how you go.", "I'll almost miss you. Almost.", "Good. Get that head looked at."], roll);

    /// <summary>One who can't fight any more, on seeing the squad again: they've had enough.</summary>
    internal static string Finished(string? faction, ulong roll) => Pick(ProstheticRules.Refuses(faction)
        ? ["Look at me. I can't lift a hand to you. Okran can have you.", "They offered me iron. I'd sooner be half a man than half a machine. Okran judge you."]
        : ["Look what's left of me. You've won. I hope it chokes you.", "I can't fight you like this. I can still hate you. Remember that."], roll);

    /// <summary>With neither arm, from behind friends who still have theirs.</summary>
    internal static string Curse(string? faction, ulong roll) => Pick(ProstheticRules.Refuses(faction)
        ? ["That's them! They cut me down! Okran's light on your blades, brothers!", "Okran sees you! He sees what you did to me!", "You took my arms. You'll not take my faith. Get them!"]
        : ["That's them! That's who did this to me! Get them!", "No, I can't hit you. That's what this lot's for!", "I'll watch. I came all this way to watch."], roll);

    /// <summary>One of the Holy Nation, on a friend's shoulder, while the others fight. In turn, so no line comes twice in a fight.</summary>
    static readonly string[] shoulder =
    [
        "Closer! Closer! Not that close!", "Hold me up! I want Okran to see this!", "I'd sooner be carried than walk on a machine's legs!",
        "Smite them! I'd do it myself, but you see how it is!", "If I had my legs you'd be running by now!", "Left! No, my left! I can't see from down here!",
        "Don't you dare drop me, brother. Narko would love that.",
    ];

    internal const int ShoulderLines = 4;                                    // in one hunt

    internal static string Shoulder(ulong start, int said) => shoulder[(int)((start + (ulong)said) % (ulong)shoulder.Length)];

    /// <summary>The same one, when the friends are beaten and the last of them makes off with him.</summary>
    internal static string CarriedOff(ulong roll) => Pick(["Turn round! Turn round! Run, you fool!", "This isn't running! I haven't any legs to run with!",
        "Okran forgives a retreat! Faster!", "I'll be back! We'll both be back! Mind my head!"], roll);

    /// <summary>The same one, dropped.</summary>
    internal static string Dropped(ulong roll) => Pick(["You dropped me! You dropped me, you oaf!", "Pick me up! Somebody pick me up!"], roll);

    /// <summary>The squad struck one who had given up.</summary>
    internal static string Undone(ulong roll) => Pick(["I'd given up. I had actually given up.", "I was leaving. You watched me leave. Right, then."], roll);

    /// <summary>A grateful rival calls the hunt off.</summary>
    internal static string Square(bool bandaged, ulong roll) => Pick(bandaged
        ? ["You patched me up. Nobody's ever patched me up. We're square.", "I came all this way to kill you, in your own bandages. I can't do it. We're square.",
            "You could've let me bleed. So that's that. Go on with you."]
        : ["You could've finished me. I've not worked out why you didn't. We're square.", "You had me on the ground and you let me be. I'm letting you be. That's all I came to say."], roll);

    /// <summary>The squad struck one who had called it square.</summary>
    internal static string Broken(ulong roll) => Pick(["Square, I said. My mistake.", "So that's what my word's worth to you."], roll);

    /// <summary>A torn rival, over the squad they've just put down.</summary>
    internal static string Spared(bool bandaged, ulong roll) => Pick(bandaged
        ? ["You bandaged me once. This is me paying for the bandages.", "I owed you one breath. You've had it."]
        : ["I owed you one breath. You've had it.", "You let me lie there once. Now it's your turn. Next time I finish it."], roll);

    /// <summary>A beaten rival wakes, the squad is still there, and the limb they carried isn't in their pack any more.</summary>
    internal static string Waking(bool arm, ulong roll) => Pick(arm
        ? ["Where's my arm? No. You didn't. You took it again?", "I had one thing left of that arm, and it was the arm.", "You've been through my pack. You've got my arm. What is wrong with you?"]
        : ["Where's my leg? No. You didn't. You took it again?", "I had one thing left of that leg, and it was the leg.", "You've been through my pack. You've got my leg. What is wrong with you?"], roll);

    /// <summary>The next meeting, with the limb still in one of the squad's packs.</summary>
    internal static string Meeting(bool arm, ulong roll) => Pick(arm
        ? ["Is that my arm? Are you carrying my arm about?", "You kept it. What do you even do with it?", "I'll have my arm back. Both of them, while I'm here."]
        : ["Is that my leg? Are you carrying my leg about?", "You kept it. What do you even do with it?", "I'll have my leg back. Then we'll see who's walking home."], roll);

    /// <summary>One of the squad who fought this rival before sees them coming. <paramref name="name"/> is the rival's.</summary>
    internal static string SeenComing(string name, bool letLive, bool beatUs, int returns, bool lostArm, ulong roll, bool bandaged = false)
    {
        List<string> lines = [];
        if (beatUs) lines.AddRange([$"That's {name}. Not like last time. Everyone stay close.", $"{name}. I've still got the bruises."]);
        else
        {
            if (bandaged) lines.AddRange(["Isn't that the one we patched up?", $"That's {name}. I hope they've come to say thank you."]);
            else if (letLive) lines.AddRange(["Isn't that the one we left alive?", "Told you we should've finished it.", $"That's {name}. We had them on the ground, and we walked away."]);
            if (returns >= 2) lines.AddRange([$"{name}. Again. Some people can't take a hint.", $"Here's {name} back. I was starting to worry."]);
            if (lostArm) lines.Add($"That's {name}. Mind the arm they've still got.");
        }
        if (lines.Count == 0) lines.AddRange([$"That's {name}. I know that face.", $"Heads up. {name} found us."]);
        return Pick([.. lines], roll);
    }
}
