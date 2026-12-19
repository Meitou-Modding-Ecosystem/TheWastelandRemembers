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

    public static bool CanShareNews(string faction, string? record = null) => !(faction is "Thrall Masters" or "Skeleton Legion"
        or "Second Empire Exile" or "Fishmen" or "Skimmers" or "Okranites" or "Medics Guild" or "Fogmen"
        || FactionAliases.Of("Cannibals").Contains(faction)
        || record is not null && SilentRecords.Contains(record));

    /// <summary>The vanilla records of the factions above, so a mod that renames one keeps it silent.</summary>
    static readonly HashSet<string> SilentRecords = ["97613-rebirth.mod", "57737-rebirth.mod", "1533874-rebirth.mod", "96359-rebirth.mod",
        "56098-rebirth.mod", "46241-Dialogue.mod", "1234-gamedata.base", "518-gamedata.base", FogmenRecord];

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
    public static bool AnotherModsCrew(string faction, string? record = null) => faction is "Debt Collectors" || record is DebtCollectors;

    /// <summary>Rent & Ruin's collectors' faction record, which a rename (by any mod) doesn't change.</summary>
    public const string DebtCollectors = "101-RentAndRuin.mod";

    /// <summary>A grudge needs someone who can come back for it. These identifiers also cover renamed vanilla factions and thralls. A hive's
    /// drones serve their prince and hold no grudge of their own (princes can); a hiver who has left the hive is a person and still can.</summary>
    public static bool HoldsGrudges(string faction, string? factionRecord, string? race, string characterRecord) =>
        !(faction is "Fogmen" or "Fishmen" or "Thrall Masters" ||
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

    public static bool KeepsLaw(string? faction) => !(faction is "Fishmen" or "Fogmen" or "Skin Bandits" or "Berserkers"
        or "Southern Hive" or "Thrall Masters" || faction is not null && FactionAliases.Of("Cannibals").Contains(faction));

    /// <summary>Lookout distance in world units. Fogmen need to be close enough to see through the fog.</summary>
    public static float LookoutRange(string faction, string? record = null) =>
        faction == "Fogmen" || record == FogmenRecord ? 300 : 1500;

    /// <summary>Roadmap 2.51: the few enemies called a second time when they close to <see cref="CloseCallRange"/> (30 m) before a fight
    /// starts, because being dragged off is the danger: cannibals (and their renamed overhauls) and Skin Bandits. Kept rare on purpose.</summary>
    public static bool CallsAgainClose(string faction) => faction == "Skin Bandits" || FactionAliases.Of("Cannibals").Contains(faction);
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
