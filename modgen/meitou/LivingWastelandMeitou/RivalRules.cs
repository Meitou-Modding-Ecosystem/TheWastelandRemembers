namespace LivingWasteland.MeitouMod;

/// <summary>
/// What a fight's end does to a rival (no engine types, so it is unit tested). Learnt in play: a rival who is knocked down gets back up and
/// fights on, and each time the squad knocks them down again the fight "ends" again; counting every end as a return made the rival "get away
/// again" over and over, pushed their return back each time and made them stronger each time. So:
/// * only a rival who came hunting the squad (Hunting) can lose and get away; a fight while they are still licking their wounds changes nothing;
/// * a rival who beats the squad counts a win, and goes back to recovering if they were hunting (their return is not pushed back otherwise);
/// * one fight counts once: ends within <see cref="SameFight"/> game hours of the last counted one are the same fight;
/// * a fight the squad didn't win is the rival's win only if someone of the squad went down and the rival is still on their feet at the end
///   (Bric3d's log, Meitou #2380: gate guards knocked Wick the Unbowed out while he was still closing in, the squad never went down, and the
///   news said he "beat your squad and walked away laughing").
/// </summary>
public static class RivalRules
{
    public static bool AnotherModsCrew(string faction, string? record = null) => WorldKinds.AnotherModsCrew(faction, record);
    public const string DebtCollectors = WorldKinds.DebtCollectors;

    /// <summary>
    /// Out of a hundred rivals, how many keep the name people gave them ("Wick the Unbowed"). Jame (Discord, 2026-12-20): every rival having
    /// one "sounded like a Skyrim character was gunning for me". The owner (2026-12-22): keep it for a few, the rest go by their name and
    /// the news says who they are ("Fitch, who lost a leg to your squad").
    /// </summary>
    public const int BigNames = 10;

    /// <summary>A name with one of the epithets, as every rival had before 2026-12-22 (saves keep those).</summary>
    public static bool HasEpithet(string name) =>
        new[] { arm, leg, leader, downed, scarred, grudge, liar }.SelectMany(e => e).Any(e => name.EndsWith(" " + e, StringComparison.Ordinal));

    /// <summary>How road news names a rival: with what lies between them and the squad, unless their name says it already.</summary>
    public static string InTheNews(string name, string grudge) => HasEpithet(name) || grudge.Length == 0 ? name : $"{name}, who {grudge},";

    public static bool Mindless(string faction, string? factionRecord, string? race, string characterRecord) =>
        !WorldKinds.HoldsGrudges(faction, factionRecord, race, characterRecord);

    static readonly string[] arm = ["One-Arm", "Short-Sleeve"], leg = ["Crutch", "Peg-Leg"], leader = ["the Unbowed", "the Unbroken"],
        downed = ["Twice-Born", "the Left-for-Dead"], scarred = ["the Scarred", "the Stitched"], grudge = ["the Grudge-Keeper", "Long-Memory"],
        liar = ["Wrong-Turn", "the Liar"];

    /// <summary>What a guide who led the squad into a trap may be called.</summary>
    public static string LiarName(int made) => liar[Math.Abs(made % liar.Length)];

    /// <summary>What a rival is called after what the squad did to them. Two names for each, so one squad doesn't make two of the same (Meitou
    /// #3465, 2026-12-23: Flint the Unbowed on day 30, Edda the Unbowed on day 38): the one no rival bears, or by turns.</summary>
    public static string Epithet(bool lostArm, bool lostLeg, bool wasLeader, bool wasDowned, bool badlyHurt, IEnumerable<string> rivals, int made)
    {
        string[] names = lostArm ? arm : lostLeg ? leg : wasLeader ? leader : wasDowned ? downed : badlyHurt ? scarred : grudge;
        var taken = rivals.ToList();
        var free = names.Where(name => !taken.Any(rival => rival.EndsWith(" " + name, StringComparison.Ordinal))).ToList();
        return free.Count == 1 ? free[0] : names[Math.Abs(made % names.Length)];
    }

    public static float BloodFloor(float racialMinimum) => Math.Max(0, racialMinimum) * 0.4f;

    /// <summary>The least a downed, shielded rival's body part may be left at (NopeGuy072, 2026-12-14: rivals who "got away" were finished
    /// off where they lay). A part is destroyed below Stun - MaxHp (a vital one kills), and wildlife bites a part while it is above
    /// 1.1 x Stun - MaxHp: kept at Stun - MaxHp / 4, one blow must do three quarters of the part's health to kill, and a feeding beast
    /// always finds flesh to bite, so its passes never add up to a death.</summary>
    public static float ShieldFloor(float stun, float maxHp) => stun - 0.25f * Math.Max(0, maxHp);

    /// <summary>How far (world units) a rival who got away is moved from the squad when nowhere of their own is near enough.</summary>
    public const float EscapeDistance = 3000;

    /// <summary>The farthest of their own faction's towns or camps a rival who got away is moved to.</summary>
    public const float HomeReach = 40000;

    public const double SameFight = 12;

    public enum Outcome { None, GotAway, BeatSquad }

    public static Outcome OnFightEnd(bool hunting, bool won, double now, double lastCounted, bool squadDown = true, bool rivalUp = true)
    {
        if (now - lastCounted < SameFight) return Outcome.None;
        if (won) return hunting ? Outcome.GotAway : Outcome.None;
        return squadDown && rivalUp ? Outcome.BeatSquad : Outcome.None;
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
