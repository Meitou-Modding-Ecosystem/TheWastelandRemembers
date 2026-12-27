// What people say around a Cage Beast from Cage Beast - Roaming Fortress (Friorianf's mod, Meitou 0.26.2): its caravans are squads made
// from the mod's own templates, so the template id says who they are. Pure: no engine types, unit tested. CageBeastTalk.cs does the looking.
namespace LivingWasteland.MeitouMod;

public static class CageBeastRules
{
    public enum Kind { None, Slavers, SlaveCage, Guild, GuildCage, Hunt, Herd, OwnBeast }

    /// <summary>The mod's squad templates (records.json in its source): slavers, the Guild's prisoner train, a noble's hunt, a wild herd.</summary>
    public const string SlaverCaravan = "4-CageBeastMobile.mod", GuildCaravan = "35-CageBeastMobile.mod",
        NobleHunt = "36-CageBeastMobile.mod", WildHerd = "37-CageBeastMobile.mod";

    /// <summary>The beast itself (its character record) and the prefix of its cages' fixture ids (the mod's id).</summary>
    public const string Beast = "42067-small_changes_otto.mod", CagePrefix = "project.cagebeast.mobile:";

    /// <summary>One remark per caravan, and per town for the squad's own beast, in this many game hours.</summary>
    public const double Quiet = 24;

    /// <summary>How close a squadmate has to be before anyone remarks, and how far from its crew a cage is still theirs: 40 m and 30 m in
    /// the game's units (tenths of a metre; SWEEP.md: written as metres, it took someone standing 4 m away).</summary>
    public const float Near = 400, CageNear = 300;

    public static Kind Of(string? template) => template switch
    {
        SlaverCaravan => Kind.Slavers,
        GuildCaravan => Kind.Guild,
        NobleHunt => Kind.Hunt,
        WildHerd => Kind.Herd,
        _ => Kind.None,
    };

    /// <summary>A caged prisoner speaks for their cage instead of the crew, when one is awake.</summary>
    public static Kind Caged(Kind crew) => crew switch { Kind.Slavers => Kind.SlaveCage, Kind.Guild => Kind.GuildCage, _ => Kind.None };

    /// <summary>Whether a fixture id is one of the mod's cages.</summary>
    public static bool IsCage(string? fixture) => fixture is not null && fixture.StartsWith(CagePrefix, StringComparison.Ordinal);

    public static bool Due(double last, double now) => last < 0 || now - last >= Quiet;

    static readonly Dictionary<Kind, string[]> lines = new()
    {
        [Kind.Slavers] =
        [
            "Eyes front. This lot's already sold.",
            "Keep away from the cages.",
            "They're paid for. Walk on.",
            "Want one? Take it up with the market, not me.",
        ],
        [Kind.SlaveCage] =
        [
            "You there! Get me out of this cage!",
            "Please. They're taking us to the farms.",
            "Don't just stand there. The lock's not even that good.",
            "Tell my people where I went. Anyone. Please.",
        ],
        [Kind.Guild] =
        [
            "Guild prisoners. Nothing here for you.",
            "This lot owes the Guild. Move along.",
            "Mind your business and you'll stay out of the cages.",
        ],
        [Kind.GuildCage] =
        [
            "I've done nothing! Tell them!",
            "Get me off this beast and I'll make it worth your while.",
            "Three days in this cage. Three days.",
        ],
        [Kind.Hunt] =
        [
            "Stand aside. His lordship is hunting.",
            "Make way. The hunt doesn't stop for peasants.",
            "Lower your eyes when the hunt goes by.",
        ],
        [Kind.Herd] =
        [
            "Cage beasts. A whole herd of them. Give them room.",
            "Look at the size of those.",
            "Wild cage beasts. Best not startle them.",
        ],
        [Kind.OwnBeast] =
        [
            "Is that a cage beast? With a saddle on?",
            "Keep that beast out of the market. It'll flatten a stall.",
            "Saw slavers with one of those. You're not slavers, are you?",
            "Where did you get a beast that size?",
        ],
    };

    /// <summary>A line for the kind, picked by the roll; empty for <see cref="Kind.None"/>.</summary>
    public static string Line(Kind kind, int roll) =>
        lines.TryGetValue(kind, out var some) ? some[(int)((uint)roll % (uint)some.Length)] : "";

    public static IReadOnlyCollection<string> All(Kind kind) => lines.TryGetValue(kind, out var some) ? some : [];
}
