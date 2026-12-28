using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingWasteland.MeitouMod;

/// <summary>What a kind of person or place can do. Callers supply the facts the engine knows about the current character or town.</summary>
public static class WorldKinds
{
    const string FogmenRecord = "18893-rebirth.mod";

    /// <summary>Whether someone can be asked for news from the right-click menu at all: not an animal, nor knocked out, dead or playing dead,
    /// nor carried, nor lying in a bed (asleep, or on an operating table). Caged captives can: they answer in their own sullen way
    /// (CaptiveTalk).</summary>
    public static bool CanSpeak(bool hasBody, bool unconscious, bool dead, bool playingDead, bool carried, bool inBed) =>
        hasBody && !unconscious && !dead && !playingDead && !carried && !inBed;

    public static bool FreeToMove(bool imprisoned, bool carried) => !imprisoned && !carried;

    public static bool CanCryNews(bool fighting, bool imprisoned, bool enslaved, bool carried, bool incapacitated) =>
        !fighting && !enslaved && !incapacitated && FreeToMove(imprisoned, carried);

    /// <summary>Runaway slaves live among the squatters of The Hub and other towns, and hide there: they talk, but don't call out to the
    /// street (seen on the bench: "Bar's open. Water's extra." from an escaped servant). An Ex-Servant is a free resident and may. Nor do the starving squatters of Mourn, The Hub and others, the game's
    /// "Hungry bandit" in the town's colours ("Going into the ruins? Take splints" for the Tech Hunters).</summary>
    static readonly HashSet<string> RunawayRecords = ["42020-rebirth.mod", "8907-Dialogue.mod", "54418-Dialogue.mod", "54295-rebirth.mod",
        "9328-Dialogue.mod", "1304-gamedata.base"];

    public static bool Runaway(string? record) => record is not null && RunawayRecords.Contains(record);

    public static bool CanShareNews(string faction, string? record = null) => !(EnglishNames.Faction(faction) is "Thrall Masters" or "Skeleton Legion"
        or "Second Empire Exile" or "Fishmen" or "Skimmers" or "Okranites" or "Medics Guild" or "Fogmen" or "Shrieking Bandits" or "Old Machines"
        || OfPeople(faction, "Cannibals")
        || record is not null && SilentRecords.Contains(record));

    /// <summary>The vanilla records of the factions above, so a mod that renames one keeps it silent.</summary>
    static readonly HashSet<string> SilentRecords = ["97613-rebirth.mod", "57737-rebirth.mod", "1533874-rebirth.mod", "96359-rebirth.mod",
        "56098-rebirth.mod", "46241-Dialogue.mod", "1234-gamedata.base", "518-gamedata.base", FogmenRecord, "42235-rebirth.mod", "42085-rebirth.mod"];

    /// <summary>People who only make noises in the base game, by character record: Fogmen, Fog Heavies and Princes, the Fishmen, Shrieking
    /// Bandits, Ray and Garret's slave, Agnu, ErrorCode, and the headless thralls. No line with words is ever put over their heads, theirs or
    /// a recruit's (content.py WORDLESS_PACKAGES is the same rule for dialogue).</summary>
    static readonly HashSet<string> WordlessRecords = ["41587-rebirth.mod", "42035-rebirth.mod", "42028-rebirth.mod", "55636-Newwworld.mod",
        "97659-rebirth.mod", "96407-Dialogue.mod", "42237-rebirth.mod", "51800-Dialogue.mod", "55056-Dialogue.mod", "97095-rebirth.mod",
        "95514-rebirth.mod", "95998-rebirth.mod", "96399-rebirth.mod", "96411-rebirth.mod", "1533504-rebirth.mod", "1533515-rebirth.mod",
        "1534015-rebirth.mod"];

    /// <summary>People without a single line in the base game, by character record (lw_codes.json "silent", worked out from the game data by
    /// speakers.py). We put no words over their heads. One who joins the player speaks from the player's own dialogue, so may.</summary>
    public static IReadOnlySet<string> SilentInTheBaseGame { get; set; } = new HashSet<string>();

    public static bool NeverSpeaks(string? characterRecord, bool playersOwn) =>
        Wordless(characterRecord) || !playersOwn && characterRecord is not null && SilentInTheBaseGame.Contains(characterRecord);

    public static bool Wordless(string? characterRecord) => characterRecord is not null && WordlessRecords.Contains(characterRecord);

    /// <summary>Mods that show their own popup for every skill level (assembly name -> what to call it in the log): with one loaded, TWR's
    /// skill notices stand down. dxseba's Level Up Notify port, and sbdg's Skill Level Up Info port (Workshop 3857956556, read 2026-12-19).</summary>
    static readonly Dictionary<string, string> skillPopupMods = new(StringComparer.Ordinal)
    {
        ["LevelUpNotify"] = "Level Up Notify",
        ["MeitouSkillLevelUpInfo"] = "Skill Level Up Info",
    };

    public static string? SkillPopupMod(IEnumerable<string?> assemblies) =>
        assemblies.Select(name => name is null ? null : skillPopupMods.GetValueOrDefault(name)).FirstOrDefault(found => found is not null);

    /// <summary>Factions another mod sends after the squad for its own story, with its own follow-up: never TWR rivals. Rent & Ruin's debt
    /// collectors come back each week with a bigger crew when beaten; a TWR rival made of one would take that mod's crew for TWR's hunts.</summary>
    public static bool AnotherModsCrew(string faction, string? record = null) => EnglishNames.Faction(faction) is "Debt Collectors" || record is DebtCollectors;

    /// <summary>Rent & Ruin's collectors' faction record, which a rename (by any mod) doesn't change.</summary>
    public const string DebtCollectors = "101-RentAndRuin.mod";

    // Mods that add children give them races of their own ("Greenlander Child", "Hive Worker Juvenile", "Hatchling": Children of Kenshi).
    static readonly System.Text.RegularExpressions.Regex Child = new(@"\b(child|children|kid|juvenile|hatchling|toddler|baby|infant|teen|teenager)s?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A child, by race: Children of Kenshi puts them in ordinary gangs too (up to four "Dust Runts" with a Dust Bandit squad). No child is
    /// made a rival who comes back for the squad, and none offers it work.</summary>
    public static bool IsChild(string? race) => race is not null && Child.IsMatch(EnglishNames.Race(race) ?? race);

    /// <summary>A grudge needs someone who can come back for it. These identifiers also cover renamed vanilla factions and thralls. A hive's
    /// drones serve their prince and hold no grudge of their own (princes can); a hiver who has left the hive is a person and still can.</summary>
    public static bool HoldsGrudges(string faction, string? factionRecord, string? race, string characterRecord) =>
        Grudges(EnglishNames.Faction(faction), factionRecord, EnglishNames.Race(race), characterRecord);

    static bool Grudges(string faction, string? factionRecord, string? race, string characterRecord) =>
        !(faction is "Fogmen" or "Fishmen" or "Thrall Masters" || IsChild(race) ||
        (faction is "Southern Hive" or "Western Hive" || factionRecord is "56777-Dialogue.mod" or "18000-gamedata.base")
            && race?.Contains("Drone") == true ||
        factionRecord is FogmenRecord or "96359-rebirth.mod" or "97613-rebirth.mod" ||
        race is "Deadhive Worker" or "Deadhive Soldier" or "Deadhive Prince" or "Fishman" or "Alpha Fishman" or "Skeleton No-Head MkII" ||
        characterRecord is "95998-rebirth.mod" or "96399-rebirth.mod" or "96411-rebirth.mod");

    // Whole words (the census of patch 102: "Slave" inside "Slaver Guard" left the Slave Traders with no givers), and "slave" only as the
    // person's own lot: "Slave Guard", "Slave Master Haga" and "Slave Trader" are slavers, who may well offer work.
    static readonly System.Text.RegularExpressions.Regex Destitute = new(
        @"\b(vagrant|drifter|beggar|homeless|refugee|escapee|starving|hungry)s?\b|\bslaves?\b(?!\s+(guard|hunter|master|mistress|trader|trade|market|patron))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Whether a character of this record (its name, e.g. "Starving Vagrant") may offer the squad paid work. An unknown record
    /// may (the game's own giver rules still apply).</summary>
    public static bool CanOfferWork(string? recordName) => recordName is null || !Destitute.IsMatch(recordName);

    public static bool KeepsLaw(string? faction) => !(EnglishNames.Faction(faction) is "Fishmen" or "Fogmen" or "Skin Bandits" or "Berserkers"
        or "Southern Hive" or "Thrall Masters" || OfPeople(faction, "Cannibals"));

    static bool OfPeople(string? faction, string people) =>
        faction is not null && FactionAliases.Of(people).Contains(EnglishNames.Faction(faction));

    /// <summary>The Fogmen: every town's guards cut them down on sight, and no town minds who picks over what's left.</summary>
    public static bool Fogman(string? faction, string? record) => EnglishNames.Faction(faction) == "Fogmen" || record == FogmenRecord;

    /// <summary>The Shek who still have a Kingdom to serve, or serve Kral's memory in its place: neither talks as someone cast out of it.</summary>
    public static bool OfTheKingdom(string? faction, string? record) =>
        EnglishNames.Faction(faction) is "Shek Kingdom" or "Kral's Chosen" || record is "11624-Dialogue (10).mod" or "51357-rebirth.mod";

    /// <summary>Lookout distance in world units. Fogmen need to be close enough to see through the fog.</summary>
    public static float LookoutRange(string faction, string? record = null) =>
        Fogman(faction, record) ? 300 : 1500;

    /// <summary>Meitou's line for a faction that attacks on sight.</summary>
    public const float HostileRelation = -30, AllyRelation = 50;

    // They start at 0 or -10 with a new squad and attack through their own talk, not through relations (SWEEP.md F11): each has a line in the
    // vanilla data that picks a fight with a neutral squad on sight. Manhunters and slavers aren't here: theirs is for escaped slaves only.
    static readonly HashSet<string> attackAnyone = new(StringComparer.Ordinal)
    {
        "Dust Bandits", "Starving Bandits", "Skin Bandits", "Reavers", "Kral's Chosen", "Black Dragon Ninjas", "Red Sabres", "Swamp Ninjas",
        "Band of Bones", "Crab Raiders", "Sand ninjas", "Shrieking Bandits",
    };

    /// <summary>Whether people of this faction will come for the squad: hostile by the game's own line, or the kind who attack anyone who isn't
    /// an ally.</summary>
    public static bool ComesForYou(string faction, float relation) =>
        relation <= HostileRelation || relation < AllyRelation && attackAnyone.Contains(EnglishNames.Faction(faction));

    /// <summary>Roadmap 2.51: the few enemies called a second time when they close to <see cref="CloseCallRange"/> (30 m) before a fight
    /// starts, because being dragged off is the danger: cannibals (and their renamed overhauls) and Skin Bandits. Kept rare on purpose.</summary>
    public static bool CallsAgainClose(string faction) =>
        EnglishNames.Faction(faction) == "Skin Bandits" || OfPeople(faction, "Cannibals");
    public const float CloseCallRange = 300;

    /// <summary>Roadmap 2.53: night by the game clock. The game's sunrise and sunset constants are 5 and 23, and a game day is 24 game
    /// hours (a new game starts at 34 hours, 10:00 on day 1), so night runs from 23:00 to 05:00.</summary>
    public static bool IsNight(double gameHours)
    {
        double hour = gameHours % 24;
        if (hour < 0) hour += 24;
        return hour >= Sunset || hour < Sunrise;
    }
    public const double Sunrise = 5, Sunset = 23;

    public static readonly string[] HiveQueens = ["96351-Dialogue.mod", "57334-Newwworld.mod"];

    public static bool CanBargainInWords(string? record) => record is null || !HiveQueens.Contains(record);
}
