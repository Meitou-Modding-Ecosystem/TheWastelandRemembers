using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// What squadmates call each other when it's quiet (roadmap 2.100): one name at a time, from what the squad's record already knows, and gone
/// again when it stops being true. Said over heads only: no title, no panel, no History. The words are checked against the base game's own
/// talk: "sticky fingered", "You can be my new hive?", a skeleton on the "short lived", fish and garrus as everyday things. Nobody is mocked
/// for their race alone: a Shek's "Bug" ends at the hiver's first fight.
/// </summary>
public static class NicknameRules
{
    public enum Voice { Human, Shek, Hive, Skeleton }

    /// <summary>One of the squad as the rules see them. The times are game seconds.</summary>
    public sealed record Mate(string Key, Voice Race, bool Drone, bool Leader, int Downed, double Carrying, double Cell, double Abed, int Caught,
        int RobotArms, int RobotLegs, int LegStumps, int Fights);

    public const string Carrying = "carrying the hurt", Cell = "in a cell", Abed = "laid up", Caught = "caught thieving";
    public const double GameHour = 3600 / 33.0;                       // game seconds in a game hour, about
    public const double ServedHours = 10 * 24, QuietDays = 3;
    public const float Reach = 150;                                   // 15 m

    /// <summary>What <paramref name="speaker"/> calls <paramref name="mate"/>, or null for their own name.</summary>
    public static string? For(Mate mate, Mate speaker, IReadOnlyCollection<Mate> squad)
    {
        bool flesh = mate.Race != Voice.Skeleton;
        if (flesh && mate.RobotArms + mate.RobotLegs >= 4) return "Spare Parts";
        if (mate.LegStumps == 1) return "Hopper";
        if (Most(mate, squad, m => m.Downed, 6)) return mate.Race == Voice.Shek && speaker.Race == Voice.Shek ? "Kneeler" : "Kipper";
        if (Most(mate, squad, m => m.Carrying, 3 * GameHour)) return "Garru";
        if (Most(mate, squad, m => m.Cell, 24 * GameHour)) return "Jailbird";
        if (Most(mate, squad, m => m.Caught, 3)) return "Sticky Fingers";
        if (flesh && Most(mate, squad, m => m.Abed, 48 * GameHour)) return "Bedsore";
        if (flesh && mate.RobotArms > 0) return "Tinhand";
        if (flesh && mate.RobotLegs > 0) return "Clank";
        return (speaker.Race, mate.Race) switch
        {
            (Voice.Skeleton, Voice.Human) => "Mayfly",
            (Voice.Hive, not Voice.Hive) when speaker.Drone && mate.Leader => "New Queen",
            (Voice.Shek, Voice.Hive) when mate.Fights == 0 => "Bug",
            _ => null,
        };
    }

    static bool Most(Mate mate, IReadOnlyCollection<Mate> squad, Func<Mate, double> count, double least) =>
        count(mate) >= least && squad.All(m => m.Key == mate.Key || count(m) < count(mate));

    /// <summary>The first time a name is used on someone, the line says where it comes from.</summary>
    public static string First(string nickname, Voice speaker) => Firsts[nickname] is var lines && lines.Length == 1 ? lines[0] : lines[(int)speaker];

    /// <summary>After that it's only what they're called. Skeletons aren't offered food or drink.</summary>
    public static string Later(string nickname, Voice speaker, Voice mate, ulong roll, IReadOnlyCollection<string>? lately = null)
    {
        string[] all = mate == Voice.Skeleton ? Laters[(int)speaker] : [.. Laters[(int)speaker], .. Meals[(int)speaker]];
        string[] lines = [.. all.Select(l => string.Format(System.Globalization.CultureInfo.InvariantCulture, l, nickname))];
        string[] fresh = lately is null ? lines : [.. lines.Where(l => !lately.Contains(l))];
        if (fresh.Length == 0) fresh = lines;
        return fresh[roll % (ulong)fresh.Length];
    }

    public static string Answer(Voice speaker, ulong roll) => Answers[(int)speaker][roll % (ulong)Answers[(int)speaker].Length];

    // in Voice's order: human, Shek, hiver, skeleton; a name only one people uses has that people's line alone
    internal static readonly Dictionary<string, string[]> Firsts = new(StringComparer.Ordinal)
    {
        ["Spare Parts"] =
        [
            "Two arms, two legs, and you weren't born with any of them. Morning, Spare Parts.",
            "They took every limb and still you stand. I'll call you Spare Parts, and mean it well.",
            "So little of you left, and you still walk with us. Spare Parts. It suits you.",
            "Four limbs replaced. You are improving, Spare Parts.",
        ],
        ["Hopper"] =
        [
            "One leg short and still keeping up. Lean on me if you need to, Hopper.",
            "A leg gone and you never asked to be carried. Good, Hopper.",
            "We can walk slower, Hopper. We don't mind.",
            "You are missing a leg. Hopper is accurate.",
        ],
        ["Kipper"] =
        [
            "Every scrap we're in, there you are, flat out like a fish on a slab. That's you named, Kipper.",
            "You spend more of the fight lying down than standing up, Kipper.",
            "We always find you lying down, Kipper. We always pick you up.",
            "You have been unconscious more often than anyone here. The others say Kipper.",
        ],
        ["Kneeler"] =
        [
            "I've seen you on your knees more than any Shek should be. Kneeler, until you prove me wrong.",
        ],
        ["Garru"] =
        [
            "Who drags us all home when it goes wrong? You do. Good old Garru.",
            "You carry the fallen off the field. That's a warrior's work, Garru.",
            "You carried so many of us. Strong as a garru. May we call you Garru?",
            "You have carried more wounded than anyone here. A garru does the same work. Garru.",
        ],
        ["Jailbird"] =
        [
            "All those nights in the cells. Don't tell me you miss it, Jailbird.",
            "A cage is no place for a warrior, and you've seen the inside of too many. Stay out of them, Jailbird.",
            "You were in the cage so long. Stay near us now, Jailbird.",
            "You have spent more time in cells than anyone here. Jailbird is the usual word.",
        ],
        ["Sticky Fingers"] =
        [
            "Next time you lift something, try not to get seen. Eh, Sticky Fingers?",
            "Caught thieving, and more than once. Take it with a blade or leave it be, Sticky Fingers.",
            "The guards remember your hands. We do too, Sticky Fingers.",
            "You steal often. You are caught often. Sticky Fingers.",
        ],
        ["Bedsore"] =
        [
            "Look who's out of bed. Didn't know you when you were upright, Bedsore.",
            "The bed has had more of you than the enemy, Bedsore.",
            "We kept your bed warm, Bedsore. We thought you'd be back in it.",
            "You have occupied a bed longer than anyone here. Bedsore.",
        ],
        ["Tinhand"] =
        [
            "Easy with that grip. Some of us still bruise, Tinhand.",
            "Iron where your arm was. It hits harder. I like it, Tinhand.",
            "Your new arm is cold, Tinhand. We don't mind.",
            "Your arm is better than the last one, Tinhand.",
        ],
        ["Clank"] =
        [
            "Heard you coming a mile off, Clank. So has everything else out here.",
            "An iron leg never tires. The noise, though. Clank, clank.",
            "We always know where you are, Clank. It's good to know.",
            "Your leg needs oil, Clank.",
        ],
        ["Mayfly"] =
        [
            "I have known a great many of you, and none for long. Mind how you go, Mayfly.",
        ],
        ["New Queen"] =
        [
            "We had a queen once. Now we have you. Where to, New Queen?",
        ],
        ["Bug"] =
        [
            "Thin arms. Can you even swing a blade, Bug? Show me, and I'll use your name.",
        ],
    };

    static readonly string[][] Laters =
    [
        ["Still with us, {0}?", "What are you grinning at, {0}?", "Your turn on watch, {0}.", "Mind your step, {0}.", "Quiet, isn't it, {0}?", "Don't wander off, {0}."],
        ["Walk taller, {0}.", "Keep your blade sharp, {0}.", "Stand by me next time, {0}.", "You're restless, {0}. So am I.", "Good ground for a fight, this. Eh, {0}?"],
        ["Stay close, {0}.", "You're quiet today, {0}.", "It's better with you here, {0}.", "We were wondering where you'd got to, {0}.", "Walk in the middle, {0}. It's safer."],
        ["Your pace has dropped, {0}.", "You are still functioning, {0}. Good.", "I have been counting your steps, {0}.", "I have seen this road before, {0}. It was better kept."],
    ];

    static readonly string[][] Meals =
    [
        ["Get some food down you, {0}.", "You still owe me a drink, {0}."],
        ["Eat, {0}. You'll need your strength."],
        ["We saved you some food, {0}."],
        ["You should eat, {0}. Your kind stops working without it.", "You talk in your sleep, {0}."],
    ];

    static readonly string[][] Answers =
    [
        ["Very funny.", "Say that again and you're carrying the packs.", "I've been called worse.", "Give it a rest."],
        ["Hmph.", "Say that with a sword in your hand.", "I'll earn a better one.", "Laugh while you can."],
        ["It's a name. We like having one.", "You named us. That's kind.", "Yes. That's us.", "We've been called worse."],
        ["That is not my name.", "Noted.", "I will answer to it.", "Your humour has not improved."],
    ];
}
