namespace LivingWasteland.MeitouMod;

/// <summary>
/// What a fight's end does to a rival (no engine types, so it is unit tested). Learnt in play: a rival who is knocked down gets back up and
/// fights on, and each time the squad knocks them down again the fight "ends" again; counting every end as a return made the rival "get away
/// again" over and over, pushed their return back each time and made them stronger each time. So:
/// * only a rival who came hunting the squad (Hunting) can lose and get away; a fight while they are still licking their wounds changes nothing;
/// * a rival who beats the squad counts a win, and goes back to recovering if they were hunting (their return is not pushed back otherwise);
/// * one fight counts once: ends within <see cref="SameFight"/> game hours of the last counted one are the same fight.
/// </summary>
public static class RivalRules
{
    /// <summary>Factions another mod sends after the squad for its own story, with its own follow-up: never TWR rivals. Rent & Ruin's debt
    /// collectors come back each week with a bigger crew when beaten; a TWR rival made of one would take that mod's crew for TWR's hunts.</summary>
    public static bool AnotherModsCrew(string faction, string? record = null) => faction is "Debt Collectors" || record is DebtCollectors;

    /// <summary>Rent & Ruin's collectors' faction record, which a rename (by any mod) doesn't change.</summary>
    public const string DebtCollectors = "101-RentAndRuin.mod";

    /// <summary>A grudge needs someone who can come back for it. These identifiers also cover renamed vanilla factions and thralls. A hive's
    /// drones serve their prince and hold no grudge of their own (princes can); a hiver who has left the hive is a person and still can.</summary>
    public static bool Mindless(string faction, string? factionRecord, string? race, string characterRecord) =>
        faction is "Fogmen" or "Fishmen" or "Thrall Masters" ||
        faction is "Southern Hive" or "Western Hive" && race?.Contains("Drone") == true ||
        factionRecord is "18893-rebirth.mod" or "96359-rebirth.mod" or "97613-rebirth.mod" ||
        race is "Deadhive Worker" or "Deadhive Soldier" or "Deadhive Prince" or "Fishman" or "Alpha Fishman" or "Skeleton No-Head MkII" ||
        characterRecord is "95998-rebirth.mod" or "96399-rebirth.mod" or "96411-rebirth.mod";

    public static float BloodFloor(float racialMinimum) => Math.Max(0, racialMinimum) * 0.4f;

    public const double SameFight = 12;

    public enum Outcome { None, GotAway, BeatSquad }

    public static Outcome OnFightEnd(bool hunting, bool won, double now, double lastCounted)
    {
        if (now - lastCounted < SameFight) return Outcome.None;
        if (won) return hunting ? Outcome.GotAway : Outcome.None;
        return Outcome.BeatSquad;
    }
}

/// <summary>
/// Characters other mods have named and asked TWR to leave alone (MeitouMods #25): never made a rival, never renamed. Matched by name and
/// faction (generated names repeat across mods), case-insensitively; an empty faction covers that name in any faction. Saved with the rivals.
/// </summary>
public sealed class LeftAlone
{
    readonly List<(string Name, string Faction)> entries = [];

    public IReadOnlyList<(string Name, string Faction)> All => entries;

    /// <summary>Adds a character; false for an empty name or one already covered.</summary>
    public bool Add(string name, string faction)
    {
        name = (name ?? "").Trim();
        faction = (faction ?? "").Trim();
        if (name.Length == 0 || entries.Any(e => Same(e.Name, name) && Same(e.Faction, faction))) return false;
        entries.Add((name, faction));
        return true;
    }

    /// <summary>The name an id-based entry is kept under (so builds before API version 6 read it as a name no character has).</summary>
    public static string IdEntry(ulong lastingId) => "#lasting:" + lastingId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Adds a character by its Meitou lasting id (0.23+); false for 0 or one already covered.</summary>
    public bool AddId(ulong lastingId) => lastingId != 0 && Add(IdEntry(lastingId), "");

    /// <summary>Whether the character with this lasting id is to be left alone (0: nobody).</summary>
    public bool CoversId(ulong lastingId) => lastingId != 0 && entries.Any(e => e.Name == IdEntry(lastingId));

    /// <summary>Whether a character of this name and faction is to be left alone.</summary>
    public bool Covers(string name, string faction) =>
        entries.Any(e => Same(e.Name, (name ?? "").Trim()) && (e.Faction.Length == 0 || Same(e.Faction, (faction ?? "").Trim())));

    public void Clear() => entries.Clear();

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
