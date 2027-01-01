// The squad's record (what each member has done) and the titles earned from it. Pure logic, no engine types: RecordSystem (Notoriety.cs)
// feeds it from the combat-hit observer and a once-a-second look at the player characters, and the unit tests drive it directly. Shared by the
// Living Wasteland helper and the stand-alone Squad Record mod.
namespace LivingWasteland.MeitouMod;

/// <summary>One player character's record. Keyed by the character's name (a renamed character starts a new record).</summary>
public sealed class MemberRecord
{
    public int Kills, Knockouts, LeadersKilled, NamedKills, LimbsCut, TimesDowned, LimbsLost, Bites, Crafted, Fights, FightsWon, LastStands;

    /// <summary>Kills of someone already down (an execution, or finishing a downed enemy).</summary>
    public int Executions;

    public int SparWins;
    /// <summary>Squadmates who learned all this one could teach them in a skill, and lessons taken from a master (Apprenticeship,
    /// TeachingLink.cs). Saved beside <see cref="SparWins"/> in the format-12 counters.</summary>
    public int Apprentices, MasterLessons;
    /// <summary>Rivals they had come to fear and beat down all the same (Flesh and Fear, FearLink.cs). Saved the same way.</summary>
    public int FearsBeaten;

    /// <summary>Killers of fallen squadmates this member has killed.</summary>
    public int Avenged;

    /// <summary>Wounds remembered: where this member lost a limb or was knocked down, in towns only (newest last, at most 12).</summary>
    public List<Scar> Scars { get; } = [];
    public double DamageDealt, DamageTaken, Distance, Food;
    public double AidCharges;
    public int AidKitsFinished;
    /// <summary>World units ridden on an animal and sailed (Meitou Transport, TransportLink.cs); not in Distance.</summary>
    public double Ridden, Sailed;

    /// <summary>Items made at benches, by kind (weapons, armour, crossbows, robotics, items).</summary>
    public SortedDictionary<string, int> CraftedBy { get; } = new(StringComparer.Ordinal);

    /// <summary>Kills by the victim's faction name.</summary>
    public SortedDictionary<string, int> KillsBy { get; } = new(StringComparer.Ordinal);

    /// <summary>Seconds spent per activity (fighting, first aid, working, building, hauling, looting, sleeping, travelling, sneaking).</summary>
    public SortedDictionary<string, double> Seconds { get; } = new(StringComparer.Ordinal);

    /// <summary>Titles this member holds, in the order earned.</summary>
    public List<string> Titles { get; } = [];

    /// <summary>Named characters this member killed (their record names).</summary>
    public List<string> Named { get; } = [];

    internal List<string> NamedCaptures { get; } = [];

    public int KillsOf(string faction) => KillsBy.GetValueOrDefault(faction);

    /// <summary>Kills of a title's faction, counting the names other mods give the same people: Kenshi Ultimate Overhaul (through Kaizo)
    /// renames the Cannibals "Painted Tribe" and splits off three more tribes, so "Eater-Killer" still counts them.</summary>
    public int KillsOfPeople(string faction)
    {
        var people = FactionAliases.Of(faction);
        return KillsBy.Where(killed => people.Contains(EnglishNames.Faction(killed.Key))).Sum(killed => killed.Value);
    }

    public double SecondsOf(string activity) => Seconds.GetValueOrDefault(activity);
}

/// <summary>
/// A title rule from lw_codes.json: who holds it and what earns it. Stats: kills (of <see cref="Faction"/> when set), knockouts, leaders, named,
/// limbs, downed, limbs_lost, damage, distance (world units, 10 a metre: Meitou docs "world units (0.1 m)"), food (hunger points), crafted (of the kind in <see cref="Faction"/> when set:
/// weapons, armour, crossbows, robotics, items), hours:&lt;activity&gt;; "named" with <see cref="Targets"/> needs ALL of
/// them dead (one target: that one). A target may list alternatives separated by '|'.
/// </summary>
public sealed record TitleRule(string Id, string Name, string Scope, string Stat, string? Faction, IReadOnlyList<string>? Targets, int At,
    bool Legendary = false)
{
    public static bool Matches(string target, string name) =>
        target.Split('|').Any(t => string.Equals(t.Trim(), name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.Trim(), EnglishNames.Person(name), StringComparison.OrdinalIgnoreCase));

    /// <summary>How the title is earned, for the catalog.</summary>
    public string Requirement() => Stat switch
    {
        "named" when Targets is { Count: 1 } t => $"kill {Pretty(t[0])}",
        "named" when Targets is { Count: > 1 } t => $"kill all of: {string.Join(", ", t.Select(Pretty))}",
        "named" => $"{At} named characters killed",
        "named_bounty" => $"{At} different named targets killed or brought in alive",
        "named_capture" when Targets is { Count: 1 } t => $"bring in {Pretty(t[0])} alive and collect the bounty",
        "named_capture" when Targets is { Count: > 1 } t => $"collect live bounties for all of: {string.Join(", ", t.Select(Pretty))}",
        "named_subset" when Targets is { Count: > 0 } t => $"kill {At} different targets from: {string.Join(", ", t.Select(Pretty))}",
        "kills" when Faction is not null => $"{At} {Faction} killed",
        "kills" => $"{At} kills",
        "knockouts" => $"{At} knockouts",
        "executions" => $"{At} of the fallen finished off",
        "leaders" => $"{At} squad leaders killed",
        "limbs" => $"{At} limbs cut off",
        "downed" => $"downed {At} times and got up",
        "limbs_lost" => $"{At} limbs lost",
        "damage" => $"{At} damage dealt",
        "distance" => $"{At / 10000} km walked",
        "ridden" => $"{At / 10000} km ridden",
        "sailed" => $"{At / 10000} km sailed",
        "food" => $"{At} food eaten",
        "fights" => $"{At} fights",
        "fights_won" => $"{At} fights won",
        "avenged" => At == 1 ? "kill the one who killed a squadmate" : $"avenge {At} fallen squadmates",
        "last_stands" => At == 1 ? "the last one standing in a won fight" : $"the last one standing in {At} won fights",
        "crafted" => Faction is null ? $"{At} items crafted" : $"{At} {Faction} crafted",
        "guild_rank" => $"reach guild rank {"FEDCBAS"[Math.Clamp(At, 0, 6)]} (with Guild & Quests)",
        "guild_jobs" => $"{At} guild jobs done (with Guild & Quests)",
        "guild_seals" => $"{At} guild seals on the charter (with Guild & Quests)",
        "raids_repelled" => $"{At} raids on your base beaten off (with Raid Commander)",
        "alms" => $"{At} cats given as alms or offerings",
        "rivals_settled" => $"{At} known rivals killed by the squad",
        "spar_wins" => $"win {At} training spars against squadmates",
        "fears_beaten" => "beat down a rival you had come to fear (with Flesh and Fear)",
        "apprentices" => At == 1 ? "teach a squadmate all you know of a trade (with Apprenticeship)" : $"teach {At} squadmates all you know of a trade (with Apprenticeship)",
        "master_lessons" => At == 1 ? "take a lesson from a master (with Apprenticeship)" : $"take {At} lessons from masters (with Apprenticeship)",
        _ when Stat.StartsWith("hours:", StringComparison.Ordinal) => $"{At} hours {Stat[6..]}",
        _ => Stat,
    } + (Scope == "squad" ? " (whole squad)" : "");

    static string Pretty(string target) => target.Split('|')[0].Trim();
}

/// <summary>
/// The squad's record: a <see cref="MemberRecord"/> per player character, the crew's named kills, and the titles. Squad titles (scope "squad")
/// belong to the whole crew, so a recruit who joins later carries them too; member titles (scope "member") belong to the one who earned them.
/// </summary>
public sealed class SquadRecord(IReadOnlyList<TitleRule> rules)
{
    /// <summary>History entries kept. Past it the oldest routine line goes first (<see cref="Routine"/>), then the oldest of any kind.</summary>
    public const int MaxHistory = 300;

    readonly SortedDictionary<string, MemberRecord> members = new(StringComparer.Ordinal);
    readonly List<(double Hours, string Place, string Text)> history = [];
    readonly FightState fight = new();

    internal int HistoryVersion { get; private set; }
    internal int FallenVersion { get; private set; }
    internal int CatalogVersion { get; private set; }
    internal void BumpCatalogVersion() => CatalogVersion++;

    /// <summary>Called with a caption and a weight (Recap's 0-100 scale) for moments worth a recap: titles and last stands.</summary>
    public Action<string, int>? OnMoment;

    /// <summary>The game hour and place the engine side sets before it reports a deed, for the history entries.</summary>
    public double Hours;
    public string Place = "the wilds";

    /// <summary>The squad's story, oldest first: titles, named kills, first kills, lost limbs, big fights (and, from the helper, heat).</summary>
    public IReadOnlyList<(double Hours, string Place, string Text)> History => history;

    public void Note(string text) => Note(text, Hours, Place);

    public void Note(string text, double hours, string place) => Note(text, hours, place, null);

    /// <summary>
    /// A History entry about the members keyed <paramref name="about"/>; null works them out from the text (<see cref="KeysIn"/>). The keys
    /// let History's member filter tell two squadmates of one name apart (roadmap 2.90, Bric3d's two Takaos).
    /// </summary>
    public void Note(string text, double hours, string place, IEnumerable<string>? about)
    {
        // A death is dated by the blow, and the dying can take an hour: it goes in where it happened, not after what came later (Meitou #3465,
        // 2026-12-23: a first kill of 09:51 under a fight of 10:43). A day at most, so an import into an earlier year still adds at the end.
        int at = history.Count;
        while (at > 0 && history[at - 1].Hours > hours && history[at - 1].Hours - hours <= 24) at--;
        history.Insert(at, (hours, place, text));
        historyKeys.Insert(at, about is null ? KeysIn(text) : [.. about.Distinct(StringComparer.Ordinal)]);
        HistoryVersion++;
        if (history.Count <= MaxHistory) return;
        // Meitou #3428 (2026-12-22): 80 of 131 lines in 37 days were fights won, fights drawn and strangers patched up. The first rival and
        // the first title would have been dropped to keep them
        int drop = Math.Max(0, history.FindIndex(h => Routine(h.Text)));
        history.RemoveAt(drop);
        historyKeys.RemoveAt(drop);
    }

    /// <summary>A line of the everyday kind: a fight come through, a draw (older saves), someone kept from bleeding out, and a first kill
    /// (Meitou #4182: 82 of a big squad's 159 lines). The member's own page still counts the kill.</summary>
    internal static bool Routine(string text) => text.StartsWith("A fight with ", StringComparison.Ordinal) ||
        text.StartsWith("The squad traded blows", StringComparison.Ordinal) || text.EndsWith(" from bleeding out.", StringComparison.Ordinal) ||
        text.EndsWith("'s first kill.", StringComparison.Ordinal);

    /// <summary>Whether History already says the same within <paramref name="within"/> game hours.</summary>
    internal bool SaidLately(string text, double hours, double within)
    {
        for (int i = history.Count - 1; i >= 0 && i >= history.Count - 40; i--)
            if (history[i].Text == text && Math.Abs(hours - history[i].Hours) <= within) return true;
        return false;
    }

    /// <summary>Whether an entry of the last <paramref name="within"/> game hours is one <paramref name="which"/> picks.</summary>
    /// <summary>Whether History already tells of this rescue: the same words within a day, or anyone in the squad keeping someone of that name
    /// from bleeding out within the hour (Meitou #4182: five medics on one patient, five lines in a minute). The first helper's line stands.</summary>
    internal bool RescueTold(string helper, string saved, double hours) =>
        SaidLately($"{helper} kept {saved} from bleeding out.", hours, 24) ||
        Says(t => t.EndsWith($" kept {saved} from bleeding out.", StringComparison.Ordinal), hours, 1);

    /// <summary>What History holds of one person since they came into it, oldest first, the latest <paramref name="most"/> (roadmap 2.152: a rival's
    /// Atlas page said how it began and nothing of what came after).</summary>
    internal List<string> StoryOf(string name, double since, int most)
    {
        if (name.Length == 0) return [];
        var word = new System.Text.RegularExpressions.Regex($@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(name)}(?!\w)");
        return history.Where(h => h.Hours >= since - 1 && word.IsMatch(h.Text)).TakeLast(most)
            .Select(h => $"Day {GameDay.FromHours(h.Hours)}, {h.Place}: {h.Text}").ToList();
    }

    internal bool Says(Func<string, bool> which, double hours, double within) =>
        history.Any(h => Math.Abs(hours - h.Hours) <= within && which(h.Text));

    /// <summary>Takes back the entries of the last <paramref name="within"/> game hours that <paramref name="which"/> picks: a later one replaces
    /// them. Whether there were any.</summary>
    internal bool TakeBack(Func<string, bool> which, double hours, double within)
    {
        bool any = false;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (Math.Abs(hours - history[i].Hours) > within || !which(history[i].Text)) continue;
            history.RemoveAt(i);
            historyKeys.RemoveAt(i);
            any = true;
        }
        if (any) HistoryVersion++;
        return any;
    }

    // Who of the squad is in someone's hands, and whose (Takings.cs), kept as an entry of the events set, which earlier builds carry along.
    const string TakenPrefix = "\u0001taken:";

    internal bool AnyTaken => taken.Count > 0;

    internal string? TakenBy(string member) => taken.GetValueOrDefault(member);

    internal void SetTaken(string member, string? takers)
    {
        if (taken.Remove(member, out var was)) events.Remove(TakenPrefix + member + CaptureSeparator + was);
        if (takers is null) return;
        taken[member] = takers;
        events.Add(TakenPrefix + member + CaptureSeparator + takers);
    }

    // Who of the squad broke out of jail and hasn't been told of yet (Jailbreaks.cs), kept the same way.
    const string BrokeOutPrefix = "\u0001broke-out:";
    readonly SortedDictionary<string, BrokeOut> brokeOut = new(StringComparer.Ordinal);

    internal bool AnyBrokeOut => brokeOut.Count > 0;

    internal BrokeOut? BrokeOutOf(string member) => brokeOut.GetValueOrDefault(member);

    internal void SetBrokeOut(string member, BrokeOut? broke)
    {
        if (brokeOut.Remove(member, out var was)) events.Remove(BrokeOutEntry(member, was));
        if (broke is null) return;
        brokeOut[member] = broke;
        events.Add(BrokeOutEntry(member, broke));
    }

    // Last stands and bails the squad hasn't talked about yet (SquadTales.cs), kept the same way, oldest first.
    const string TalePrefix = "\u0001tale:";
    const int TalesKept = 6;
    readonly List<SquadTale> tales = [];

    internal IReadOnlyList<SquadTale> Tales => tales;

    internal void AddTale(SquadTale tale)
    {
        if (!events.Add(TalePrefix + tale.Write(CaptureSeparator))) return;
        tales.Add(tale);
        while (tales.Count > TalesKept) DropTale(tales[0]);
    }

    internal void DropTale(SquadTale tale)
    {
        if (tales.Remove(tale)) events.Remove(TalePrefix + tale.Write(CaptureSeparator));
    }

    static string BrokeOutEntry(string member, BrokeOut b) => BrokeOutPrefix + string.Join(CaptureSeparator,
        member, b.By ?? "", b.Hours.ToString("R", System.Globalization.CultureInfo.InvariantCulture), b.Site, b.Place);

    void ReadTaken()
    {
        taken.Clear();
        brokeOut.Clear();
        tales.Clear();
        tales.AddRange(events.Where(e => e.StartsWith(TalePrefix, StringComparison.Ordinal)).Select(e => SquadTale.Read(e[TalePrefix.Length..], CaptureSeparator))
            .OfType<SquadTale>().OrderBy(t => t.Hours).ThenBy(t => t.Who, StringComparer.Ordinal));
        foreach (string e in events.Where(e => e.StartsWith(BrokeOutPrefix, StringComparison.Ordinal)))
            if (e[BrokeOutPrefix.Length..].Split(CaptureSeparator) is [{ Length: > 0 } who, var by, var hours, var site, var place] &&
                double.TryParse(hours, System.Globalization.CultureInfo.InvariantCulture, out double at))
                brokeOut[who] = new(by.Length > 0 ? by : null, at, site, place);
        foreach (string e in events.Where(e => e.StartsWith(TakenPrefix, StringComparison.Ordinal)))
            if (e[TakenPrefix.Length..].Split(CaptureSeparator) is [{ Length: > 0 } member, { Length: > 0 } takers]) taken[member] = takers;
    }

    readonly SortedDictionary<string, string> taken = new(StringComparer.Ordinal);

    void NoteAbout(IEnumerable<string> about, string text) => Note(text, Hours, Place, about);

    readonly List<string[]> historyKeys = [];

    /// <summary>The member keys each <see cref="History"/> entry is about, in the same order; empty: not known (an entry from before keys,
    /// or one naming a name two members share), so the filter goes by the name in the text.</summary>
    public IReadOnlyList<string[]> HistoryKeys => historyKeys;

    /// <summary>
    /// The keys of the members a line names, when each name it mentions belongs to one member only; none when it mentions a name two
    /// members share (it can't say which), so such a line is filtered by name.
    /// </summary>
    internal string[] KeysIn(string text)
    {
        var keys = new List<string>();
        foreach (var group in members.Keys.Concat(shown.Keys).Distinct(StringComparer.Ordinal).GroupBy(Display, StringComparer.Ordinal))
        {
            if (!Mentions(text, group.Key)) continue;
            if (group.Count() > 1) return [];
            keys.Add(group.First());
        }
        return [.. keys];
    }

    /// <summary>Whether <paramref name="text"/> has <paramref name="name"/> as a whole word or words ("Al" is not in "Also").</summary>
    public static bool Mentions(string text, string name)
    {
        if (name.Length == 0) return false;
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            bool before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            int end = at + name.Length;
            bool after = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after) return true;
        }
        return false;
    }

    // The History keys are saved as entries of the events set ("hk:<hours>|<text hash>|<n>|<keys>"), which every earlier build reads and
    // writes back unchanged: a save opened in the last Steam build and saved again keeps them (SteamRollbackWorldTests). Made at save time
    // from the History, so entries an earlier build pruned leave no stale rows; read back by matching each entry's hours, place and text.
    const string HistoryKeysPrefix = "hk:";
    const char KeySeparator = '\u001f';

    IEnumerable<string> HistoryKeyEvents()
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < history.Count; i++)
        {
            string id = HistoryEntryId(history[i], seen);
            if (historyKeys[i].Length > 0) yield return $"{HistoryKeysPrefix}{id}|{string.Join(KeySeparator, historyKeys[i])}";
        }
    }

    // hours, a hash of place and text, and which of identical entries it is (two Takaos' first kills in the same hour)
    static string HistoryEntryId((double Hours, string Place, string Text) entry, Dictionary<string, int> seen)
    {
        uint hash = 2166136261;
        foreach (char c in entry.Place + "\n" + entry.Text) hash = (hash ^ c) * 16777619;
        string id = $"{entry.Hours.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}|{hash:x8}";
        int n = seen.GetValueOrDefault(id);
        seen[id] = n + 1;
        return $"{id}|{n}";
    }

    void ReadHistoryKeys()
    {
        var saved = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (string e in events.Where(e => e.StartsWith(HistoryKeysPrefix, StringComparison.Ordinal)).ToArray())
        {
            events.Remove(e);
            int bar = e.IndexOf('|', e.IndexOf('|', e.IndexOf('|') + 1) + 1);
            if (bar < 0) continue;
            saved[e[HistoryKeysPrefix.Length..bar]] = e[(bar + 1)..].Split(KeySeparator, StringSplitOptions.RemoveEmptyEntries);
        }
        if (saved.Count == 0) return;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < history.Count; i++)
            if (saved.TryGetValue(HistoryEntryId(history[i], seen), out var keys)) historyKeys[i] = keys;
    }

    /// <summary>The History keys newest first, as <see cref="HistoryLines"/> lists the entries; empty when there are none.</summary>
    public List<string[]> HistoryKeysNewestFirst() => history.Count == 0 ? [] : [.. historyKeys.AsEnumerable().Reverse()];
    readonly List<string> crewTitles = [];

    /// <summary>Numbers that belong to the squad as a whole, fed by other mods (CompanionLink.cs: Guild &amp; Quests' rank, jobs and seals, raids
    /// Raid Commander saw beaten off), and the keys of events already noted, so a reload never notes one twice. Saved (record format 12).</summary>
    readonly SortedDictionary<string, double> crewStats = new(StringComparer.Ordinal);
    // Older helpers preserve unfamiliar named counters in the existing format-12 table.
    const string SparWinsPrefix = "spar-wins:", ApprenticesPrefix = "apprentices:", MasterLessonsPrefix = "master-lessons:", FearsBeatenPrefix = "fears-beaten:";
    readonly SortedSet<string> events = new(StringComparer.Ordinal);
    readonly SortedDictionary<string, (string Name, string Member)> captures = new(StringComparer.Ordinal);
    readonly SortedDictionary<string, string> captureKnockouts = new(StringComparer.Ordinal);
    const string CapturePrefix = "\u0001bounty-capture:";
    const string KnockoutPrefix = "\u0001bounty-knockout:";
    const char CaptureSeparator = '\u001f';

    public double CrewStat(string key) => crewStats.GetValueOrDefault(key);

    /// <summary>Whether anyone of the squad, or the squad itself, holds a title (tavern tales).</summary>
    public bool AnyHolds(string title) => crewTitles.Contains(title) || members.Values.Any(m => m.Titles.Contains(title));
    public bool HasCrewStat(string key) => crewStats.ContainsKey(key);

    /// <summary>Sets a squad number; returns the squad titles it newly earns (said once).</summary>
    public List<string> SetCrewStat(string key, double value)
    {
        if (crewStats.TryGetValue(key, out double was) && was == value) return [];
        crewStats[key] = value;
        return AwardCrew();
    }

    /// <summary>They beat down a rival they had come to fear.</summary>
    internal List<string> BeatAFear(string name)
    {
        Member(name).FearsBeaten++;
        return Award(name);
    }

    internal List<string> WonSpar(string name)
    {
        Member(name).SparWins++;
        return Award(name);
    }

    /// <summary>One of the squad learned all <paramref name="teacher"/> could teach them in a skill (Apprenticeship).</summary>
    internal List<string> Graduated(string teacher)
    {
        Member(teacher).Apprentices++;
        return Award(teacher);
    }

    /// <summary><paramref name="student"/> took a lesson from a master (Apprenticeship).</summary>
    internal List<string> TookMasterLesson(string student)
    {
        Member(student).MasterLessons++;
        return Award(student);
    }

    /// <summary>True the first time an event key is seen (then remembered).</summary>
    public bool NewEvent(string key) => events.Add(key);
    internal bool HasEvent(string key) => events.Contains(key);

    internal IReadOnlyDictionary<string, string> CaptureKnockouts => captureKnockouts;

    internal void CaptureKnockout(string record, string? member)
    {
        if (captureKnockouts.Remove(record, out var old))
            events.Remove(KnockoutPrefix + record + CaptureSeparator + old);
        if (member is null) return;
        captureKnockouts[record] = member;
        events.Add(KnockoutPrefix + record + CaptureSeparator + member);
    }

    internal List<string> PaidCapture(string record, string name, string member)
    {
        if (!captures.TryAdd(record, (name, member))) return [];
        events.Add(CapturePrefix + record + CaptureSeparator + name + CaptureSeparator + member);
        Member(member).NamedCaptures.Add(name);
        NoteAbout([member], $"The squad brought in {name} alive for a bounty. {D(member)} earned the credit.");
        return Award(member);
    }

    void ReadCaptureEvent(string entry)
    {
        if (entry.StartsWith(CapturePrefix, StringComparison.Ordinal))
        {
            var parts = entry[CapturePrefix.Length..].Split(CaptureSeparator, 3);
            if (parts.Length == 3 && captures.TryAdd(parts[0], (parts[1], parts[2])))
                Member(parts[2]).NamedCaptures.Add(parts[1]);
        }
        else if (entry.StartsWith(KnockoutPrefix, StringComparison.Ordinal))
        {
            var parts = entry[KnockoutPrefix.Length..].Split(CaptureSeparator, 2);
            if (parts.Length == 2) captureKnockouts[parts[0]] = parts[1];
        }
    }

    internal void ResetImportedWorld()
    {
        // The new world may give an old Meitou ID to another character. The saved portrait keys still identify returning members.
        foreach (string identity in keyOf.Keys.Where(k => k.StartsWith(LastingKeyPrefix, StringComparison.Ordinal)).ToArray())
            keyOf.Remove(identity);
        namedDead.Clear();
        namedHours.Clear();
        feuds.Clear();
        events.RemoveWhere(key => !key.StartsWith(CapturePrefix, StringComparison.Ordinal));
        captureKnockouts.Clear();
        taken.Clear();
        brokeOut.Clear();
        tales.Clear();
        foreach (string key in crewStats.Keys.Where(k => k.StartsWith('@')).ToArray())
            crewStats.Remove(key);
        HistoryVersion++;
        FallenVersion++;
        CatalogVersion++;
    }

    readonly List<string> namedDead = [];
    readonly Dictionary<string, double> namedHours = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, MemberRecord> Members => members;

    public IReadOnlyList<string> CrewTitles => crewTitles;

    public IReadOnlyList<string> NamedDead => namedDead;

    // ---- who is who: members are keyed by the character's identity, not its name ----

    internal const string LastingKeyPrefix = "lasting:";

    readonly Dictionary<string, string> keyOf = new(StringComparer.Ordinal);       // identity -> member key
    readonly Dictionary<string, string> shown = new(StringComparer.Ordinal);       // member key -> current name
    readonly Dictionary<string, double> keyMet = new(StringComparer.Ordinal);   // member key -> game hours first seen this session

    /// <summary>A rename within this many game hours of first seeing a character is adopted without a History line.</summary>
    public const double QuietRenameHours = 1;

    /// <summary>
    /// The member key for a character: its identity (Meitou: portrait serial plus record id, saved with the character) maps to the key it
    /// got when first seen, so a renamed character keeps its record and two characters with one name get two ("Beep (2)"). A record from
    /// before identities (keyed by name) is adopted by the first character of that name.
    /// </summary>
    public string KeyFor(string identity, string name)
    {
        if (keyOf.TryGetValue(identity, out var key))
        {
            if (shown.GetValueOrDefault(key) != name)
            {
                // a name given within the first game hour of meeting them (character creation, where Meitou's world already runs, or a
                // fresh recruit renamed at once) is their name, not news (a play test of cb: "Day 1, The Hub: Maggie goes by Al now")
                bool fresh = keyMet.TryGetValue(key, out double met) && Hours - met < QuietRenameHours && Hours >= met;
                if (shown.ContainsKey(key) && !fresh) NoteAbout([key], $"{shown[key]} goes by {name} now.");
                shown[key] = name;
                FallenVersion++;
                CatalogVersion++;
            }
            return key;
        }
        key = name;
        var taken = new HashSet<string>(keyOf.Values, StringComparer.Ordinal);
        for (int n = 2; taken.Contains(key); n++) key = $"{name} ({n})";
        keyOf[identity] = key;
        shown[key] = name;
        keyMet[key] = Hours;
        FallenVersion++;
        CatalogVersion++;
        return key;
    }

    /// <summary>Not named yet (a baby): the name it gets within an hour of this is its name, not news.</summary>
    internal void Unnamed(string key) => keyMet[key] = Hours;

    internal bool HasIdentity(string identity) => keyOf.ContainsKey(identity);

    internal void RememberIdentity(string identity, string key) => keyOf.TryAdd(identity, key);

    /// <summary>The key for an identity without changing anything (for dialogue conditions, which must only read): its key when known,
    /// else the name, as <see cref="KeyFor"/> would first give it.</summary>
    public string PeekKey(string identity, string name) => keyOf.TryGetValue(identity, out var key) ? key : name;

    /// <summary>A member's current name (its key when it has no identity yet).</summary>
    public string Display(string key) => shown.TryGetValue(key, out var n) ? n : key;

    string D(string key) => Display(key);

    // ---- memorials: the squad's fallen, and the feuds they leave ----

    readonly List<Fallen> fallen = [];
    readonly SortedDictionary<string, double> feuds = new(StringComparer.Ordinal);      // faction -> game hour of the last loss to it
    readonly Dictionary<string, double> firstSeen = new(StringComparer.Ordinal);       // member -> game hour first seen in the squad

    /// <summary>The squad's dead, oldest first.</summary>
    public IReadOnlyList<Fallen> FallenMembers => fallen;

    /// <summary>Factions that killed one of the squad (with when, for "lately").</summary>
    public IReadOnlyDictionary<string, double> Feuds => feuds;

    /// <summary>Notes when a member was first seen (for "served N days"); the engine side calls it on every look.</summary>
    public void Seen(string name, double hours) => firstSeen.TryAdd(name, hours);

    internal string? ServiceKey(string identity, string name)
    {
        if (keyOf.TryGetValue(identity, out var key))
            return firstSeen.ContainsKey(key) ? key : null;
        // Older saves may have a service entry from before identity keys were saved.
        return firstSeen.ContainsKey(name) && !keyOf.ContainsValue(name) ? name : null;
    }

    /// <summary>Days since a member was first seen in the squad; 0 when not known.</summary>
    internal double DaysServed(string identity, string name, double now) =>
        ServiceKey(identity, name) is { } key ? Math.Max(0, (now - firstSeen[key]) / 24) : 0;

    internal bool ServedBefore(string memberKey, double hour) =>
        firstSeen.TryGetValue(memberKey, out double since) && since < hour;

    internal double? FirstService => firstSeen.Count == 0 ? null : firstSeen.Values.Min();

    /// <summary>A member died: kept with their deeds; the faction of whoever killed them becomes a feud. Once per name.</summary>
    public void Died(string name, double hours, string place, string? killer, string? killerFaction, string? killerRecord, bool atHome = false,
        string? killerMark = null)
    {
        if (fallen.Any(f => f.Name == name)) return;
        string? cause = null;
        if (noted.Remove(name, out var n))                   // the engine told of this death first (Meitou 0.22.2+): its cause, and its killer if no blow was seen
        {
            cause = n.Cause;
            if (killer is null && n.Killer is not null) (killer, killerFaction, killerRecord, killerMark) = (n.Killer, n.KillerFaction, n.KillerRecord, n.KillerMark);
        }
        MarkFightDown(name);                               // the dead are not "still standing" when the fight is judged
        var m = Member(name);
        double served = firstSeen.TryGetValue(name, out var since) ? Math.Max(0, (hours - since) / 24) : 0;
        var titles = m.Titles.Select(TitleName).Concat(crewTitles.Select(TitleName)).Distinct().ToList();
        fallen.Add(new Fallen(name, hours, place, killer, killerFaction, killerRecord, m.Kills, served, titles, null, cause, atHome, killer is null ? null : killerMark ?? ""));
        FallenVersion++;
        string by = killer is null ? "" : !PlaceWords.NamesPeople(killerFaction) ? $", killed by {killer}" : $", killed by {killer} of {killerFaction}";
        string death = atHome ? $"died at home in {place}" : $"fell {PlaceWords.At(place)}";
        NoteAbout([name], $"{D(name)} {death}{by}.");
        // no Recap moment: Recap shows a squadmate's death itself, with a picture (seen in play: both "Knife died in the wild" and ours)
        if (!string.IsNullOrEmpty(killerFaction)) feuds[killerFaction] = hours;
    }

    /// <summary>Whether a dead enemy was the one who killed a member (same record for a unique, else the same lasting mark, else
    /// the same name and faction when the name is their own: every Dust Bandit is called Dust Bandit, so killing any one of them avenged
    /// everyone a Dust Bandit ever killed, SWEEP.md F24). A death an earlier build recorded says nothing of which Dust Bandit it was: those
    /// keep the name and faction, but one kill avenges one of them, the longest dead first. Marks the fallen avenged, returns their names.</summary>
    public List<string> Avenge(string avenger, string victimName, string? victimFaction, string? victimRecord, string? victimMark = null,
        bool ownName = true)
    {
        var done = new List<string>();
        bool oldOne = false;
        for (int i = 0; i < fallen.Count; i++)
        {
            var f = fallen[i];
            if (f.AvengedBy is not null || f.Killer is null) continue;
            bool called = f.Killer == victimName && (f.KillerFaction ?? "") == (victimFaction ?? "");
            bool old = called && !ownName && f.KillerMark is null && f.KillerRecord is null && !oldOne;
            bool same = f.KillerRecord is not null && victimRecord is not null ? f.KillerRecord == victimRecord
                : f.KillerMark is { Length: > 0 } && victimMark is not null ? f.KillerMark == victimMark
                : called && (ownName || old);
            if (!same) continue;
            oldOne |= old;
            fallen[i] = f with { AvengedBy = avenger };
            FallenVersion++;
            Member(avenger).Avenged++;
            NoteAbout([avenger, f.Name], $"{D(avenger)} avenged {D(f.Name)}.");
            OnMoment?.Invoke($"{D(avenger)} avenged {D(f.Name)}.", 85);
            done.Add(f.Name);
        }
        return done;
    }

    /// <summary>Game days since the squad last lost someone (a very large number when it never has).</summary>
    public double DaysSinceLoss(double hoursNow) => fallen.Count == 0 ? 1e6 : Math.Max(0, (hoursNow - fallen[^1].Hours) / 24);

    /// <summary>Where the most recent loss happened ("the wilds" outside towns); null when nobody has fallen.</summary>
    public string? LastLossPlace => fallen.Count == 0 ? null : fallen[^1].Place;

    readonly Dictionary<string, (string? Cause, string? Killer, string? KillerFaction, string? KillerRecord, string? KillerMark)> noted = new(StringComparer.Ordinal);

    /// <summary>
    /// The engine's own word on a member's death (Meitou 0.22.2+, its death notice): how they died (<see cref="CausePhrase"/>), and the killer
    /// when a blow killed them that the squad record did not see (a bolt, an execution). Fills in a fallen member already recorded; before
    /// that, it waits for <see cref="Died"/>. Never replaces a killer the record already has.
    /// </summary>
    public void DeathNoted(string name, string? cause, string? killer, string? killerFaction, string? killerRecord,
        string? killerMark = null)
    {
        int i = fallen.FindIndex(f => f.Name == name);
        if (i < 0) { noted[name] = (cause, killer, killerFaction, killerRecord, killerMark); return; }
        var f = fallen[i];
        if (f.Killer is null && killer is not null)
        {
            f = f with { Killer = killer, KillerFaction = killerFaction, KillerRecord = killerRecord, KillerMark = killerMark ?? "" };
            if (!string.IsNullOrEmpty(killerFaction)) feuds[killerFaction] = f.Hours;
        }
        fallen[i] = f with { Cause = f.Cause ?? cause };
        FallenVersion++;
    }

    /// <summary>
    /// How a member died, from the engine's death notice (the names of its DeathCause and DeathSite): "Bled out", "Executed"... Null for a
    /// plain blow or a cause it doesn't name (a killer, when known, says enough).
    /// </summary>
    public static string? CausePhrase(string cause, string site) => site switch
    {
        "Execution" => "Executed",
        "Bolt" => "Shot dead",
        "Rack" => "Died on the rack",
        "Eaten" => "Eaten alive",
        "Butchered" => "Butchered where they lay",
        "OffScreenFight" => "Killed in a fight far from the squad",
        _ => cause switch
        {
            "BloodLoss" => "Bled out",
            "Starvation" => "Starved",
            "Butchered" => "Butchered where they lay",
            "Eaten" => "Eaten alive",
            "VitalPart" when site != "Melee" => "Died of their wounds",
            _ => null,
        },
    };

    /// <summary>
    /// What someone died of whose needs were at their last stage (<see cref="NeedsLink"/>). Thirst goes with the heat or the cold it came with:
    /// from outside nobody can tell which of the two was first.
    /// </summary>
    public static string? NeedPhrase(bool thirst, bool heat, bool cold, bool rot) =>
        thirst ? heat ? "Died of thirst and heat" : cold ? "Died of thirst and cold" : "Died of thirst"
        : heat ? "Died of the heat" : cold ? "Froze to death" : rot ? "Died of blood poisoning" : null;

    static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>The Fallen page: one paragraph per member, newest first.</summary>
    public List<string> FallenLines()
    {
        if (fallen.Count == 0) return ["No one has died."];
        var lines = new List<string>();
        foreach (var f in fallen.AsEnumerable().Reverse())
        {
            string by = f.Killer is null ? "" : $", killed by {f.Killer}{(string.IsNullOrEmpty(f.KillerFaction) ? "" : " of " + f.KillerFaction)}";
            lines.Add(f.AtHome
                ? $"{D(f.Name)}: died at home in {f.Place} on day {GameDay.FromHours(f.Hours)}{by}."
                : f.Killer is null && f.Cause is { } how
                ? $"{D(f.Name)}: {LowerFirst(how)} on day {GameDay.FromHours(f.Hours)} {PlaceWords.At(f.Place)}."
                : $"{D(f.Name)}: fell on day {GameDay.FromHours(f.Hours)} {PlaceWords.At(f.Place)}{by}.");
            lines.Add($"   served {(f.DaysServed < 1 ? "less than a day" : $"{f.DaysServed:0} days")}, {f.Kills} kills{(f.Titles.Count > 0 ? ", known as " + string.Join(", ", f.Titles) : "")}{(f.AvengedBy is null ? "" : $". Avenged by {D(f.AvengedBy)}")}.");
            // the epitaph only when it adds something (seen in bv: "served 0 days" then "Joined the squad only days before.")
            if (Epitaph(f, D) is var epitaph && epitaph != JoinedLately) lines.Add($"   \"{epitaph}\"");
        }
        return lines;
    }

    const string JoinedLately = "Joined the squad only days before.";

    /// <summary>A line for a fallen squadmate's grave, from how they lived and died (the same every time for the same record).</summary>
    public static string Epitaph(Fallen f, Func<string, string>? display = null)
    {
        if (f.AvengedBy is not null) return $"Avenged by {display?.Invoke(f.AvengedBy) ?? f.AvengedBy}.";
        if (f.Titles.Count > 0) return $"Known as {f.Titles[^1]}.";
        if (f.Kills >= 10) return $"{f.Kills} kills in {Math.Max(1, (int)f.DaysServed)} days with the squad.";
        if (f.DaysServed < 3) return JoinedLately;
        if (f.Killer is null) return f.Cause is { } how ? how + "." : "Cause of death unknown.";
        return $"With the squad for {Math.Max(1, (int)f.DaysServed)} days.";
    }

    /// <summary>Whether the squad killed a named character (by record name; '|' alternatives as in titles), bleed-outs after its blow included.</summary>
    public bool KilledNamed(string name) => namedDead.Any(d => TitleRule.Matches(name, d));

    /// <summary>Whether the squad brought a named character in alive and was paid for them.</summary>
    public bool SoldAlive(string name) => captures.Values.Any(c => TitleRule.Matches(name, c.Name));

    /// <summary>Game days since the squad killed that named character; -1 when it has not.</summary>
    public double DaysSinceNamed(string name, double hoursNow)
    {
        foreach (var d in namedDead)
            if (TitleRule.Matches(name, d) && namedHours.TryGetValue(d, out double h)) return Math.Max(0, (hoursNow - h) / 24);
        return -1;
    }

    public IReadOnlyList<TitleRule> Rules => rules;

    public MemberRecord Member(string name)
    {
        if (!members.TryGetValue(name, out var m)) members[name] = m = new MemberRecord();
        return m;
    }

    /// <summary>A kill by <paramref name="killer"/>: the victim's faction, whether it led its squad, and its name if it was a named character.</summary>
    public List<string> Kill(string killer, string faction, bool leader, string? named)
    {
        var m = Member(killer);
        m.Kills++;
        if (m.Kills == 1) NoteAbout([killer], $"{D(killer)}'s first kill.");
        if (named is not null) NoteAbout([killer], $"{D(killer)} killed {named}.");
        OpponentDown();
        m.KillsBy[faction] = m.KillsOf(faction) + 1;
        if (leader) m.LeadersKilled++;
        if (named is not null)
        {
            m.NamedKills++;
            if (!m.Named.Contains(named)) m.Named.Add(named);
            if (!namedDead.Contains(named)) namedDead.Add(named);
            namedHours.TryAdd(named, Hours);
        }
        return Award(killer);
    }

    /// <summary>
    /// A kill by mercenaries the player hired: it belongs to the squad as a whole (crew named kills, squad titles, rumours, history), never to
    /// one member, so no member title (such as a named-kill title) is earned from a hired blade's blow.
    /// </summary>
    public List<string> CrewKill(string faction, bool leader, string? named, string by = "Your hired blades")
    {
        OpponentDown();
        if (named is not null)
        {
            Note($"{by} killed {named}.");
            if (!namedDead.Contains(named)) namedDead.Add(named);
            namedHours.TryAdd(named, Hours);
        }
        else if (leader) Note($"{by} killed a {(faction.Length > 0 ? faction + " " : "")}squad leader.");
        return AwardCrew();
    }

    /// <summary>Checks the squad-scope rules only (nothing a single member earns).</summary>
    public List<string> AwardCrew()
    {
        var said = new List<string>();
        foreach (var r in rules)
        {
            if (r.Scope != "squad" || crewTitles.Contains(r.Id) || CrewValue(r) < r.At) continue;
            crewTitles.Add(r.Id);
            CatalogVersion++;
            said.Add($"Your squad is now known as {r.Name}.");
            Note($"The squad became known as {r.Name}.");
            OnMoment?.Invoke($"Your squad is now known as {r.Name}.", r.Legendary ? 95 : 85);
        }
        return said;
    }

    const string FirstFinish = " finished off one of the fallen for the first time.";

    /// <summary>The kill just recorded was of someone already down (an execution, or finishing a downed enemy).</summary>
    public List<string> Executed(string killer)
    {
        var m = Member(killer);
        m.Executions++;
        // the first of the day speaks for the squad: six had a line each in one afternoon (Meitou #4578)
        if (m.Executions == 1 && !Says(t => t.EndsWith(FirstFinish, StringComparison.Ordinal), Hours, 24)) NoteAbout([killer], D(killer) + FirstFinish);
        return Award(killer);
    }

    public List<string> Knockout(string striker)
    {
        Member(striker).Knockouts++;
        OpponentDown();
        return Award(striker);
    }

    public List<string> LimbCut(string striker)
    {
        Member(striker).LimbsCut++;
        return Award(striker);
    }

    public void Damage(string? striker, string? victim, double amount)
    {
        if (striker is not null) Member(striker).DamageDealt += amount;
        if (victim is not null) Member(victim).DamageTaken += amount;
    }

    public void Downed(string name)
    {
        Member(name).TimesDowned++;
        MarkFightDown(name);
    }

    public void UsedAid(string name, float charges, bool finished)
    {
        if (!float.IsFinite(charges) || charges <= 0) return;
        var member = Member(name);
        member.AidCharges += charges;
        if (finished) member.AidKitsFinished++;
    }

    /// <summary>A bite of food worth <paramref name="amount"/> hunger points.</summary>
    public List<string> Ate(string name, double amount)
    {
        var m = Member(name);
        m.Bites++;
        m.Food += amount;
        return Award(name);
    }

    /// <summary><paramref name="count"/> items of <paramref name="kind"/> finished at a bench this member worked last.</summary>
    public List<string> Made(string name, string kind, int count)
    {
        var m = Member(name);
        m.Crafted += count;
        m.CraftedBy[kind] = m.CraftedBy.GetValueOrDefault(kind) + count;
        return Award(name);
    }

    public void LimbLost(string name) => LimbLost(name, "limb", null);

    /// <summary>A member lost an arm or a leg (<paramref name="kind"/> "arm", "leg" or "limb"); in a town it is a scar they remember there.</summary>
    public void LimbLost(string name, string kind, string? town) => LimbLost(name, kind, town, Hours, Place);

    internal void LimbLost(string name, string kind, string? town, double hours, string place, string? detail = null)
    {
        var m = Member(name);
        m.LimbsLost++;
        string tail = $"{(detail is null ? "" : $" {detail}")}{(town is null ? "" : $" at {town}")}";
        // whole sentences per limb, so each is one catalogue text (LineLanguage.Shown)
        string text = kind == "arm" ? $"{D(name)} lost an arm{tail}." : kind == "leg" ? $"{D(name)} lost a leg{tail}." : $"{D(name)} lost a {kind}{tail}.";
        Note(text, hours, place, [name]);
        if (town is not null && kind is "arm" or "leg") AddScar(m, new Scar(kind, town, hours));
    }

    /// <summary>A member had an arm or a leg taken off on an operating table (SurgeryLink): lost all the same, but no town took it.</summary>
    public void LimbAmputated(string name, string kind, string? town) => LimbAmputated(name, kind, town, Hours, Place);

    internal void LimbAmputated(string name, string kind, string? town, double hours, string place)
    {
        var m = Member(name);
        m.LimbsLost++;
        string at = town is null ? "" : $" at {town}";
        string text = kind == "arm" ? $"{D(name)} had an arm amputated{at}." : kind == "leg" ? $"{D(name)} had a leg amputated{at}." : $"{D(name)} had a {kind} amputated{at}.";
        Note(text, hours, place, [name]);
    }

    // The last few times: enough to tell a place that keeps doing it (Bric3d, 2026-12-30: miners beaten up on the way to the mine and back).
    const int BeatingsKept = 5, BeatenOften = 3;
    const double OneBeating = 3, OftenWithin = 14 * 24, QuietAfter = 7 * 24, QuietUntil = 21 * 24;

    /// <summary>A member was knocked down in a town: remembered there, the last few times (one beating may put them down more than once).</summary>
    public void DownedIn(string name, string town)
    {
        var m = Member(name);
        var before = m.Scars.Where(x => x.Kind == "down" && x.Town == town).ToList();
        if (before.Any(x => Hours - x.Hours is >= 0 and < OneBeating)) return;
        if (before.Count >= BeatingsKept) m.Scars.Remove(before[0]);
        AddScar(m, new Scar("down", town, Hours));
    }

    static void AddScar(MemberRecord m, Scar scar)
    {
        m.Scars.Add(scar);
        if (m.Scars.Count > 24) m.Scars.RemoveAt(m.Scars.FindIndex(x => x.Kind == "down") is >= 0 and var i ? i : 0);
    }

    /// <summary>What this town did to this member: 1 took an arm, 2 took a leg, 3 knocked them down, 0 nothing (the worst one counts). Before all of
    /// those: 4 it keeps knocking them down (three times in two weeks), 5 it did, but not for a week.</summary>
    public int ScarHere(string name, string? town)
    {
        if (town is null || !members.TryGetValue(name, out var m)) return 0;
        var here = m.Scars.Where(x => string.Equals(x.Town, town, StringComparison.OrdinalIgnoreCase)).ToList();
        var downs = here.Where(x => x.Kind == "down").Select(x => x.Hours).Order().ToList();
        if (downs.Count >= BeatenOften && downs[^1] - downs[^BeatenOften] <= OftenWithin)
        {
            double since = Hours - downs[^1];
            if (since is >= 0 and < QuietAfter) return 4;
            if (since is >= QuietAfter and < QuietUntil) return 5;
        }
        return here.Any(x => x.Kind == "arm") ? 1 : here.Any(x => x.Kind == "leg") ? 2 : here.Count > 0 ? 3 : 0;
    }

    /// <summary>
    /// The once-a-second fight look: <paramref name="fighting"/> are the members in combat now. A fight runs while anyone is in combat and ends
    /// after <see cref="FightState.QuietLooks"/> quiet looks. At its end every member who fought counts a fight; it is won when one of the
    /// squad's foes went down (by the squad's hand or anyone's: <see cref="FoeFell"/>) and not everyone who fought is down; a won fight of three or more where only one fighter stayed up is that
    /// member's last stand. Big fights (four or more down) and lost ones go into the history.
    /// <paramref name="foesUp"/>: of those the squad fought in this fight, how many stand within 50 m or are coming round from a brief knockout.
    /// The fight stays open while any do (learnt in play: the fight "ended" while the beaten lay down; they got up and fought on, and each end counted
    /// again). Only the squad's own foes count, so other hostiles about (a busy road, a high population) never hold a fight open; a stand-off
    /// with foes up but nobody fighting ends after <see cref="FightState.StandOffLooks"/> looks.
    /// </summary>
    public List<string> FightLook(IReadOnlyCollection<string> fighting, IReadOnlyCollection<string> downNow, int foesUp = 0, int foesLeft = 0)
    {
        var said = new List<string>();
        if (!fight.Look(fighting, downNow, foesUp)) return said;
        // A squadmate who fell elsewhere must not turn a win into a loss.
        var standing = fight.Standing().ToList();
        bool won = fight.Won(foesLeft);
        foreach (var n in fight.Fought)
        {
            var m = Member(n);
            m.Fights++;
            if (won) m.FightsWon++;
        }
        bool lastStand = won && fight.Fought.Count >= 3 && standing.Count == 1;
        if (lastStand)
        {
            Member(standing[0]).LastStands++;
            AddTale(new(true, standing[0], Hours, 0, [.. fight.Fought.Where(fight.Down.Contains).Order(StringComparer.Ordinal)]));
            // one line for the fight: "was the last one standing" and "A fight with 13 down" came as two for the same moment (Meitou #3871)
            NoteAbout([standing[0]], fight.EnemiesDown >= BigFight ? $"A fight with {fight.EnemiesDown} down. {D(standing[0])} was the last one standing."
                : $"{D(standing[0])} was the last one standing.");
            OnMoment?.Invoke($"{D(standing[0])} was the last one standing.", 80);
        }
        if (!won)
        {
            var downKeys = fight.Fought.Where(fight.Down.Contains).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var fallenInFight = downKeys.Select(D).ToList();
            // a draw with nobody down is no story: it went into History 17 times in 37 days (Meitou #3428)
            // nor are the same people down again the same day: "Rane The Giant went down" four times in one (Meitou #4578)
            string badly = $"A fight went badly: {Names(fallenInFight)} went down.";
            if (fallenInFight.Count > 0 && !SaidLately(badly, Hours, 24)) NoteAbout(downKeys, badly);
        }
        else if (!lastStand && fight.EnemiesDown >= BigFight) NoteAbout(standing, $"A fight with {fight.EnemiesDown} down. {NamesInShort(standing.Select(D).ToList())} came through it.");
        foreach (var n in fight.Fought) said.AddRange(Award(n));
        LastFightEnd = (won, standing, fight.Down.Count);
        if (won && fight.EnemiesDown >= BigFight) LastBigFight = (Hours, Place, fight.EnemiesDown);
        return said;
    }

    // a squad of 14 was named in full after every fight (Meitou #3643): the fallen are all named, those who stood only so far
    const int NamedInShort = 5;
    const int BigFight = 4;

    internal static string NamesInShort(List<string> names) =>
        names.Count <= NamedInShort + 1 ? Names(names) : $"{string.Join(", ", names.Take(NamedInShort))} and {names.Count - NamedInShort} others";

    internal static string Names(List<string> names) => names.Count switch
    {
        0 => "Nobody",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    public bool InFight => fight.Active;

    /// <summary>Who has fought in the current fight (empty between fights).</summary>
    public IReadOnlyCollection<string> Fighters => fight.Fought;

    /// <summary>Set when a fight ends: whether it was won and who was still standing (for the squad's victory lines).</summary>
    public (bool Won, List<string> Standing, int Down)? LastFightEnd { get; private set; }

    /// <summary>The last big fight the squad won, for the people near it to talk about (Ask for news). Not saved.</summary>
    internal (double Hours, string Place, int Down)? LastBigFight { get; private set; }

    /// <summary>The engine side takes the last fight's end once (null afterwards).</summary>
    public (bool Won, List<string> Standing, int Down)? TakeFightEnd()
    {
        var end = LastFightEnd;
        LastFightEnd = null;
        return end;
    }

    // Restored record credit can settle independently of the fights the rivalry system sees in this load.
    FightState? sinceLoad;
    internal bool HasResumedFight => sinceLoad is not null;
    internal bool? FightLookSinceLoad(IReadOnlyCollection<string> fighting, IReadOnlyCollection<string> down, int foesUp, int foesLeft = 0) =>
        sinceLoad?.Look(fighting, down, foesUp) == true ? sinceLoad.Won(foesLeft) : null;
    internal bool SquadDownSinceLoad => sinceLoad is { Down.Count: > 0 };
    internal void FinishResumedFight() => sinceLoad = null;

    /// <summary>
    /// One of the squad's foes in this fight is down or dead, whoever's blow did it (Discord 2026-12-08: two samurai knocked out the rival the
    /// squad was fighting, and the fight went down as lost and the rival as the winner). Counts towards a win, not towards anyone's
    /// knockouts or kills. Not saved: a fight resumed after a load counts only what falls after it.
    /// </summary>
    internal void FoeFell()
    {
        if (fight.Active) fight.FoesFell = true;
        if (sinceLoad is { Active: true } local) local.FoesFell = true;
    }

    void OpponentDown()
    {
        fight.EnemiesDown++;
        if (sinceLoad is { Active: true } local) local.EnemiesDown++;
    }

    void MarkFightDown(string name)
    {
        if (fight.Active) fight.Down.Add(name);
        if (sinceLoad is { Active: true } local) local.Down.Add(name);
    }

    internal void WriteFight(BinaryWriter writer)
    {
        writer.Write(fight.Quiet); writer.Write(fight.EnemiesDown);
        WriteList(writer, fight.Fought.Order(StringComparer.Ordinal).ToList());
        WriteList(writer, fight.Down.Order(StringComparer.Ordinal).ToList());
    }

    internal void ReadFight(BinaryReader reader)
    {
        int quiet = reader.ReadInt32(), downs = reader.ReadInt32();
        if (quiet is < 0 or >= FightState.StandOffLooks || downs < 0) throw new InvalidDataException("Invalid fight progress.");
        var fighters = ReadKeys(reader);
        var down = ReadKeys(reader);
        if (fighters.Count == 0) throw new InvalidDataException("The saved fight has no fighters.");
        fight.Start();
        fight.Quiet = quiet;
        fight.EnemiesDown = downs;
        fight.Fought.UnionWith(fighters);
        fight.Down.UnionWith(down);
        sinceLoad = new FightState();
    }

    static List<string> ReadKeys(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        if (count is < 0 or > 4096) throw new InvalidDataException("Invalid fight participant count.");
        var keys = new List<string>(count);
        for (int i = 0; i < count; i++) keys.Add(reader.ReadString());
        return keys;
    }

    internal void ResetFight()
    {
        fight.Start();
        fight.Active = false;
        sinceLoad = null;
        LastFightEnd = null;
    }

    sealed class FightState
    {
        public const int QuietLooks = 5;
        public const int StandOffLooks = 60;
        public bool Active;
        public int Quiet, EnemiesDown;
        public bool FoesFell;
        public readonly HashSet<string> Fought = new(StringComparer.Ordinal), Down = new(StringComparer.Ordinal);

        /// <summary>A foe went down and someone who fought didn't. With foes still on their feet somewhere (<paramref name="foesLeft"/>) the
        /// fight only went quiet, because one side ran: it's won when at least half of theirs are down, and more than the squad's own.
        /// Running from a lost fight used to count as winning it (SWEEP.md F23).</summary>
        public bool Won(int foesLeft)
        {
            int theirs = Math.Max(EnemiesDown, FoesFell ? 1 : 0);
            return theirs > 0 && Standing().Any() && (foesLeft <= 0 || theirs >= foesLeft && theirs > Down.Count);
        }

        public IEnumerable<string> Standing() => Fought.Where(n => !Down.Contains(n));

        public bool Look(IReadOnlyCollection<string> fighting, IReadOnlyCollection<string> downNow, int foesUp)
        {
            if (fighting.Count > 0)
            {
                if (!Active) Start();
                Quiet = 0;
                Fought.UnionWith(fighting);
                return false;
            }
            if (!Active) return false;
            ++Quiet;
            if (Quiet < QuietLooks || foesUp > 0 && Quiet < StandOffLooks) return false;
            foreach (var n in downNow)
                if (Fought.Contains(n)) Down.Add(n);
            Active = false;
            return true;
        }

        public void Start()
        {
            Active = true;
            Quiet = 0;
            EnemiesDown = 0;
            FoesFell = false;
            Fought.Clear();
            Down.Clear();
        }
    }

    /// <summary>Distance carried by an animal (mode 1) or a boat (mode 2), from Meitou Transport.</summary>
    public List<string> Travelled(string name, int mode, double distance)
    {
        var m = Member(name);
        if (mode == 1) m.Ridden += distance; else m.Sailed += distance;
        return Award(name);
    }

    public List<string> Spend(string name, string activity, double seconds, double distance)
    {
        var m = Member(name);
        m.Seconds[activity] = m.SecondsOf(activity) + seconds;
        m.Distance += distance;
        return Award(name);
    }

    /// <summary>Checks every rule against the member and the crew; returns announcements for titles newly earned.</summary>
    public List<string> Award(string name)
    {
        var said = new List<string>();
        var m = Member(name);
        foreach (var r in rules)
        {
            if (r.Scope == "squad")
            {
                if (crewTitles.Contains(r.Id) || !Earned(r, m)) continue;
                crewTitles.Add(r.Id);
                CatalogVersion++;
                said.Add($"Your squad is now known as {r.Name}.");
                Note($"The squad became known as {r.Name}.");
                OnMoment?.Invoke($"Your squad is now known as {r.Name}.", r.Legendary ? 95 : 85);
            }
            else
            {
                if (m.Titles.Contains(r.Id) || !Earned(r, m)) continue;
                m.Titles.Add(r.Id);
                CatalogVersion++;
                said.Add($"{D(name)} is now known as {r.Name}.");
                NoteAbout([name], $"{D(name)} became known as {r.Name}.");
                OnMoment?.Invoke($"{D(name)} is now known as {r.Name}.", r.Legendary ? 95 : 70);
            }
        }
        return said;
    }

    bool Earned(TitleRule r, MemberRecord m) => r.Scope == "squad" ? CrewValue(r) >= r.At : Value(r, m) >= r.At;

    /// <summary>A squad rule counts the whole crew: a named target among the crew's dead, or the stat summed over every member.</summary>
    double CrewValue(TitleRule r) => r switch
    {
        { Stat: "named", Targets: { Count: > 0 } t } => AllNamed(t, namedDead) ? r.At : 0,
        { Stat: "named_subset", Targets: { Count: > 0 } t } => NamedTargetCount(t, namedDead),
        { Stat: "named_bounty" } => namedDead.Union(captures.Values.Select(c => c.Name), StringComparer.OrdinalIgnoreCase).Count(),
        _ => crewStats.TryGetValue(r.Stat, out double crew) ? crew : members.Values.Sum(m => Value(r, m)),
    };

    static bool AllNamed(IReadOnlyList<string> targets, List<string> known) => targets.All(t => known.Any(n => TitleRule.Matches(t, n)));
    static int NamedTargetCount(IReadOnlyList<string> targets, List<string> dead) => targets.Count(t => dead.Any(d => TitleRule.Matches(t, d)));

    internal List<(string Title, string Body)> ChronicleChapters(IReadOnlySet<string> present)
    {
        var chapters = new List<(string, string)>();
        var next = NextTitles(null, 3);
        if (next.Length > 0) chapters.Add(("Titles within reach", next));

        var dead = fallen.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, member) in members)
        {
            if (dead.Contains(key)) continue;
            string body = present.Contains(key) ? "With the squad." : "In the squad's record.";
            body += $"\n{member.Kills} confirmed kills, {member.FightsWon} fights won.";
            if (member.Titles.Count > 0) body += "\nKnown as " + string.Join(", ", member.Titles.Select(TitleName)) + ".";
            if (present.Contains(key) && NextTitles(member, 1) is { Length: > 0 } close)
                body += "\nWithin reach: " + close + ".";
            chapters.Add((D(key), body));
        }
        foreach (var f in fallen)
        {
            string cause = f.Killer is null ? f.Cause ?? "Fell" : "Fell";
            int day = GameDay.FromHours(f.Hours);
            string when = f.Place == "the wilds" ? $"{cause} in the wilds on day {day}" : $"{cause} at {f.Place} on day {day}";
            if (f.Killer is { Length: > 0 } killer)
                when += $", killed by {killer}{(PlaceWords.NamesPeople(f.KillerFaction) ? $" of {f.KillerFaction}" : "")}";
            string served = f.DaysServed < 1 ? "less than a day" : $"{f.DaysServed:0} days";
            string body = $"{when}.\nServed {served}, with {f.Kills} confirmed kills.";
            if (f.Titles.Count > 0) body += "\nKnown as " + string.Join(", ", f.Titles) + ".";
            if (f.AvengedBy is { } avenger) body += $"\nAvenged by {D(avenger)}.";
            chapters.Add((D(f.Name), body));
        }
        return chapters;
    }

    string NextTitles(MemberRecord? member, int count)
    {
        var held = member?.Titles ?? crewTitles;
        var progress = new List<(TitleRule Rule, double Current, int Required)>();
        foreach (var rule in rules)
        {
            if (rule.Scope != (member is null ? "squad" : "member") || held.Contains(rule.Id)) continue;
            var (current, required) = rule is { Stat: "named" or "named_capture", Targets: { Count: > 0 } targets }
                ? ((double)NamedTargetCount(targets, rule.Stat == "named_capture" && member is not null
                    ? member.NamedCaptures : member?.Named ?? namedDead), targets.Count)
                : (member is null ? CrewValue(rule) : Value(rule, member), rule.At);
            if (current > 0 && current < required) progress.Add((rule, current, required));
        }
        return string.Join("\n", progress.OrderByDescending(p => p.Current / p.Required).ThenBy(p => p.Rule.Id, StringComparer.Ordinal)
            .Take(count).Select(p => $"{p.Rule.Name} ({p.Current:0.##} of {p.Required})"));
    }

    public static double Value(TitleRule r, MemberRecord m) => r.Stat switch
    {
        "kills" => r.Faction is null ? m.Kills : m.KillsOfPeople(r.Faction),
        "knockouts" => m.Knockouts,
        "executions" => m.Executions,
        "spar_wins" => m.SparWins,
        "apprentices" => m.Apprentices,
        "master_lessons" => m.MasterLessons,
        "fears_beaten" => m.FearsBeaten,
        "leaders" => m.LeadersKilled,
        "named" when r.Targets is { Count: > 0 } t => AllNamed(t, m.Named) ? r.At : 0,
        "named" => m.NamedKills,
        "named_capture" when r.Targets is { Count: > 0 } t => AllNamed(t, m.NamedCaptures) ? r.At : 0,
        "named_subset" when r.Targets is { Count: > 0 } t => NamedTargetCount(t, m.Named),
        "limbs" => m.LimbsCut,
        "downed" => m.TimesDowned,
        "limbs_lost" => m.LimbsLost,
        "damage" => m.DamageDealt,
        "distance" => m.Distance,
        "ridden" => m.Ridden,
        "sailed" => m.Sailed,
        "food" => m.Food,
        "fights" => m.Fights,
        "fights_won" => m.FightsWon,
        "last_stands" => m.LastStands,
        "avenged" => m.Avenged,
        "crafted" => r.Faction is null ? m.Crafted : m.CraftedBy.GetValueOrDefault(r.Faction),
        _ when r.Stat.StartsWith("hours:", StringComparison.Ordinal) => m.SecondsOf(r.Stat[6..]) / 3600,
        _ => 0,
    };

    /// <summary>Whether a character (by name) holds a title, its own or the crew's.</summary>
    public bool Holds(string name, string titleId) =>
        crewTitles.Contains(titleId) || members.TryGetValue(name, out var m) && m.Titles.Contains(titleId);

    /// <summary>Title id -> the higher rungs of its ladder (the titles of the same scope, stat, faction and targets earned at more). A rung
    /// is "outgrown" by its holder once they hold a higher one: the world then reacts to the highest only (TopHolds, AnyHoldsTop).</summary>
    Dictionary<string, string[]>? higher;
    string[] Higher(string id)
    {
        higher ??= rules.ToDictionary(r => r.Id, r => rules
            .Where(o => o.At > r.At && o.Scope == r.Scope && o.Stat == r.Stat && o.Faction == r.Faction
                && string.Join("|", o.Targets ?? []) == string.Join("|", r.Targets ?? []))
            .Select(o => o.Id).ToArray());
        return higher.TryGetValue(id, out var h) ? h : [];
    }

    bool CrewTop(string id) => crewTitles.Contains(id) && !Higher(id).Any(crewTitles.Contains);
    static bool MemberTop(MemberRecord m, string id, string[] up) => m.Titles.Contains(id) && !up.Any(m.Titles.Contains);

    /// <summary>Holds a title and no higher rung of it: what factions, gossip and tales react to.</summary>
    public bool HoldsTop(string name, string titleId) =>
        CrewTop(titleId) || members.TryGetValue(name, out var m) && MemberTop(m, titleId, Higher(titleId));

    /// <summary>Anyone of the squad, or the squad itself, holds a title and no higher rung of it (tavern tales).</summary>
    public bool AnyHoldsTop(string title)
    {
        var up = Higher(title);
        return CrewTop(title) || members.Values.Any(m => MemberTop(m, title, up));
    }

    /// <summary>
    /// The titles a character goes by, the best first: 1 legendary, 2 a named leader killed or caged, 3 the highest rung held of a ladder (four of
    /// them are for kills), 4 the rest, 5 rungs outgrown. Within 3 the higher rung first, then the newest. The squad's titles come after their own.
    /// </summary>
    public IReadOnlyList<(string Id, int Rank, bool Squad)> BestFirst(string name)
    {
        if (!members.TryGetValue(name, out var m)) return [];
        IEnumerable<(string, int, bool)> Sorted(IReadOnlyList<string> held, bool squad) => held
            .Select((id, i) =>
            {
                var rule = rules.FirstOrDefault(r => r.Id == id);
                var up = Higher(id);
                int rung = rules.Count(r => Higher(r.Id).Contains(id));
                int rank = up.Any(held.Contains) ? 5 : rule is null ? 4 : rule.Legendary ? 1
                    : rule.Stat.StartsWith("named", StringComparison.Ordinal) ? 2 : rung + up.Length > 0 ? 3 : 4;
                return (Id: id, Rank: rank, Rung: rung, Order: i);
            })
            .OrderBy(t => t.Rank).ThenByDescending(t => t.Rank == 3 ? t.Rung : 0).ThenByDescending(t => t.Order).Select(t => (t.Id, t.Rank, squad));
        return [.. Sorted(m.Titles, false), .. Sorted([.. crewTitles.Where(id => !m.Titles.Contains(id))], true)];
    }

    /// <summary>A title as it goes after a name: "Moo the Hard Hand", "Moo, Bonepicker".</summary>
    public static string AfterName(string title) => (title.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? " " : ", ") + title;

    /// <summary>Whether that holder has outgrown the title (holds a higher rung of it).</summary>
    public bool Outgrown(string name, string titleId) => Higher(titleId) is var up && (name == "the squad"
        ? up.Any(crewTitles.Contains) : members.TryGetValue(name, out var m) && up.Any(m.Titles.Contains));

    internal const string CompanionTitleId = "companion-battle-tested", CompanionTitleName = "Battle-tested Companion";

    public string TitleName(string id) => id == CompanionTitleId ? CompanionTitleName : rules.FirstOrDefault(r => r.Id == id)?.Name ?? id;

    /// <summary>Who holds a title: "the squad", member names, or nobody.</summary>
    public List<string> Holders(TitleRule r) => r.Scope == "squad"
        ? (crewTitles.Contains(r.Id) ? ["the squad"] : [])
        : members.Where(p => p.Value.Titles.Contains(r.Id)).Select(p => D(p.Key)).ToList();

    /// <summary>The catalog: every title, how it is earned, and who holds it; legendary ones last.</summary>
    public List<string> Catalog()
    {
        var lines = new List<string>();
        int held = rules.Count(r => Holders(r).Count > 0);
        lines.Add($"Titles: {held} of {rules.Count} earned");
        foreach (var group in rules.GroupBy(r => r.Legendary ? "Legendary" : r.Scope == "squad" ? "Squad" : "Members").OrderBy(g => Order(g.Key)))
        {
            lines.Add("");
            lines.Add($"-- {group.Key} --");
            foreach (var r in group)
            {
                var who = r.Scope == "squad"
                    ? (crewTitles.Contains(r.Id) ? [Outgrown("the squad", r.Id) ? "the squad (outgrown)" : "the squad"] : new List<string>())
                    : members.Where(p => p.Value.Titles.Contains(r.Id)).Select(p => D(p.Key) + (Outgrown(p.Key, r.Id) ? " (outgrown)" : "")).ToList();
                lines.Add($"{(who.Count > 0 ? "*" : " ")} {r.Name}: {r.Requirement()}{(who.Count > 0 ? "  [" + string.Join(", ", who) + "]" : "")}");
            }
        }
        return lines;
    }

    static int Order(string g) => g switch { "Members" => 0, "Squad" => 1, _ => 2 };

    /// <summary>The History page: newest first, "Day 4, Squin: ...".</summary>
    public List<string> HistoryLines()
    {
        if (history.Count == 0) return ["Nothing yet."];
        return history.AsEnumerable().Reverse().Select(h => $"Day {GameDay.FromHours(h.Hours)}, {h.Place}: {h.Text}").ToList();
    }

    // ---- save ----

    public void Write(BinaryWriter w)
    {
        w.Write(14);
        WriteList(w, crewTitles);
        WriteList(w, namedDead);
        w.Write(members.Count);
        foreach (var (name, m) in members)
        {
            w.Write(name);
            foreach (int v in new[] { m.Kills, m.Knockouts, m.LeadersKilled, m.NamedKills, m.LimbsCut, m.TimesDowned, m.LimbsLost, m.Bites, m.Crafted })
                w.Write(v);
            w.Write(m.Fights);
            w.Write(m.FightsWon);
            w.Write(m.LastStands);
            w.Write(m.DamageDealt);
            w.Write(m.DamageTaken);
            w.Write(m.Distance);
            w.Write(m.Food);
            w.Write(m.CraftedBy.Count);
            foreach (var (k, v) in m.CraftedBy) { w.Write(k); w.Write(v); }
            w.Write(m.KillsBy.Count);
            foreach (var (k, v) in m.KillsBy) { w.Write(k); w.Write(v); }
            w.Write(m.Seconds.Count);
            foreach (var (k, v) in m.Seconds) { w.Write(k); w.Write(v); }
            WriteList(w, m.Titles);
            WriteList(w, m.Named);
            w.Write(m.Executions);
            w.Write(m.Avenged);
            w.Write(m.Scars.Count);
            foreach (var x in m.Scars) { w.Write(x.Kind); w.Write(x.Town); w.Write(x.Hours); }
            w.Write(m.Ridden);
            w.Write(m.Sailed);
            w.Write(m.AidCharges);
            w.Write(m.AidKitsFinished);
        }
        w.Write(history.Count);
        foreach (var (hours, place, text) in history) { w.Write(hours); w.Write(place); w.Write(text); }
        w.Write(fallen.Count);
        foreach (var f in fallen)
        {
            w.Write(f.Name); w.Write(f.Hours); w.Write(f.Place); w.Write(f.Killer ?? ""); w.Write(f.KillerFaction ?? ""); w.Write(f.KillerRecord ?? "");
            w.Write(f.Kills); w.Write(f.DaysServed); WriteList(w, f.Titles.ToList()); w.Write(f.AvengedBy ?? "");
        }
        w.Write(feuds.Count);
        foreach (var (k, v) in feuds) { w.Write(k); w.Write(v); }
        w.Write(firstSeen.Count);
        foreach (var (k, v) in firstSeen) { w.Write(k); w.Write(v); }
        w.Write(keyOf.Count);
        foreach (var (k, v) in keyOf.OrderBy(p => p.Key, StringComparer.Ordinal)) { w.Write(k); w.Write(v); w.Write(shown.GetValueOrDefault(v, v)); }
        w.Write(namedHours.Count);
        foreach (var (name, hours) in namedHours) { w.Write(name); w.Write(hours); }
        w.Write(crewStats.Count + members.Values.Sum(m => (m.SparWins > 0 ? 1 : 0) + (m.Apprentices > 0 ? 1 : 0) + (m.MasterLessons > 0 ? 1 : 0) + (m.FearsBeaten > 0 ? 1 : 0)));
        foreach (var (k, v) in crewStats) { w.Write(k); w.Write(v); }
        foreach (var (name, member) in members)
        {
            if (member.SparWins > 0) { w.Write(SparWinsPrefix + name); w.Write((double)member.SparWins); }
            if (member.Apprentices > 0) { w.Write(ApprenticesPrefix + name); w.Write((double)member.Apprentices); }
            if (member.MasterLessons > 0) { w.Write(MasterLessonsPrefix + name); w.Write((double)member.MasterLessons); }
            if (member.FearsBeaten > 0) { w.Write(FearsBeatenPrefix + name); w.Write((double)member.FearsBeaten); }
        }
        var saving = new SortedSet<string>(events, StringComparer.Ordinal);
        saving.UnionWith(HistoryKeyEvents());
        foreach (var f in fallen)                          // an entry older builds keep without reading; empty: which one it was isn't known
            if (f.KillerMark is { } mark && f.AvengedBy is null) saving.Add($"{KillerMarkPrefix}{mark}|{f.Name}");
        w.Write(saving.Count);
        foreach (var e in saving) w.Write(e);
        var causes = fallen.Where(f => f.AtHome || f.Cause is not null).ToList();
        w.Write(causes.Count);
        foreach (var f in causes)
        {
            w.Write(f.Name);
            // Format 14 stores readable text, including when an earlier build opens this save.
            w.Write(f.AtHome ? f.Cause is { } cause ? $"{HomeDeath}. {cause}" : HomeDeath : f.Cause!);
        }
    }

    const string KillerMarkPrefix = "@killer mark:";
    const string HomeDeath = "Died at home";

    /// <summary>Reads a saved record; false (nothing read past the version) for a format this build does not know.</summary>
    public bool Read(BinaryReader r)
    {
        ResetFight();
        int version = r.ReadInt32();
        if (version is not (4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14)) return false;
        members.Clear();
        ReadList(r, crewTitles);
        ReadList(r, namedDead);
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var m = Member(r.ReadString());
            m.Kills = r.ReadInt32(); m.Knockouts = r.ReadInt32(); m.LeadersKilled = r.ReadInt32(); m.NamedKills = r.ReadInt32();
            m.LimbsCut = r.ReadInt32(); m.TimesDowned = r.ReadInt32(); m.LimbsLost = r.ReadInt32(); m.Bites = r.ReadInt32(); m.Crafted = r.ReadInt32();
            if (version >= 5) { m.Fights = r.ReadInt32(); m.FightsWon = r.ReadInt32(); m.LastStands = r.ReadInt32(); }
            m.DamageDealt = r.ReadDouble();
            m.DamageTaken = r.ReadDouble();
            m.Distance = r.ReadDouble();
            m.Food = r.ReadDouble();
            for (int k = r.ReadInt32(); k > 0; k--) m.CraftedBy[r.ReadString()] = r.ReadInt32();
            for (int k = r.ReadInt32(); k > 0; k--) m.KillsBy[r.ReadString()] = r.ReadInt32();
            for (int k = r.ReadInt32(); k > 0; k--) m.Seconds[r.ReadString()] = r.ReadDouble();
            ReadList(r, m.Titles);
            ReadList(r, m.Named);
            if (version >= 7) m.Executions = r.ReadInt32();
            if (version >= 8) m.Avenged = r.ReadInt32();
            if (version >= 10) for (int k = r.ReadInt32(); k > 0; k--) m.Scars.Add(new Scar(r.ReadString(), r.ReadString(), r.ReadDouble()));
            if (version >= 11) { m.Ridden = r.ReadDouble(); m.Sailed = r.ReadDouble(); }
            if (version >= 13) { m.AidCharges = r.ReadDouble(); m.AidKitsFinished = r.ReadInt32(); }
        }
        history.Clear(); historyKeys.Clear();
        if (version >= 5)
            for (int n = r.ReadInt32(); n > 0; n--) { history.Add((r.ReadDouble(), r.ReadString(), r.ReadString())); historyKeys.Add([]); }
        fallen.Clear(); feuds.Clear(); firstSeen.Clear();
        if (version >= 8)
        {
            static string? N(string v) => v.Length == 0 ? null : v;
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string name = r.ReadString(); double hours = r.ReadDouble(); string place = r.ReadString();
                string? killer = N(r.ReadString()), kf = N(r.ReadString()), kr = N(r.ReadString());
                int kills = r.ReadInt32(); double served = r.ReadDouble(); var titles = new List<string>(); ReadList(r, titles);
                fallen.Add(new Fallen(name, hours, place, killer, kf, kr, kills, served, titles, N(r.ReadString())));
            }
            for (int n = r.ReadInt32(); n > 0; n--) feuds[r.ReadString()] = r.ReadDouble();
            for (int n = r.ReadInt32(); n > 0; n--) firstSeen[r.ReadString()] = r.ReadDouble();
        }
        keyOf.Clear(); keyMet.Clear(); shown.Clear();
        if (version >= 9)
            for (int n = r.ReadInt32(); n > 0; n--) { string id = r.ReadString(), key = r.ReadString(); keyOf[id] = key; shown[key] = r.ReadString(); }
        namedHours.Clear();
        if (version >= 6)
            for (int n = r.ReadInt32(); n > 0; n--) namedHours[r.ReadString()] = r.ReadDouble();
        crewStats.Clear(); events.Clear(); captures.Clear(); captureKnockouts.Clear(); taken.Clear();
        if (version >= 12)
        {
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string key = r.ReadString();
                double value = r.ReadDouble();
                if (key.StartsWith(SparWinsPrefix, StringComparison.Ordinal))
                {
                    if (members.TryGetValue(key[SparWinsPrefix.Length..], out var member) && value is > 0 and <= int.MaxValue)
                        member.SparWins = (int)value;
                }
                else if (key.StartsWith(ApprenticesPrefix, StringComparison.Ordinal))
                {
                    if (members.TryGetValue(key[ApprenticesPrefix.Length..], out var member) && value is > 0 and <= int.MaxValue)
                        member.Apprentices = (int)value;
                }
                else if (key.StartsWith(FearsBeatenPrefix, StringComparison.Ordinal))
                {
                    if (members.TryGetValue(key[FearsBeatenPrefix.Length..], out var member) && value is > 0 and <= int.MaxValue)
                        member.FearsBeaten = (int)value;
                }
                else if (key.StartsWith(MasterLessonsPrefix, StringComparison.Ordinal))
                {
                    if (members.TryGetValue(key[MasterLessonsPrefix.Length..], out var member) && value is > 0 and <= int.MaxValue)
                        member.MasterLessons = (int)value;
                }
                else crewStats[key] = value;
            }
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string entry = r.ReadString();
                events.Add(entry);
                ReadCaptureEvent(entry);
            }
            ReadHistoryKeys();
            foreach (string e in events.Where(e => e.StartsWith(KillerMarkPrefix, StringComparison.Ordinal)).ToArray())
            {
                events.Remove(e);
                int bar = e.IndexOf('|', KillerMarkPrefix.Length);
                int i = bar < 0 ? -1 : fallen.FindIndex(f => f.Name == e[(bar + 1)..]);
                if (i >= 0) fallen[i] = fallen[i] with { KillerMark = e[KillerMarkPrefix.Length..bar] };
            }
            ReadTaken();
        }
        noted.Clear();
        if (version >= 14)
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string name = r.ReadString(), how = r.ReadString();
                int i = fallen.FindIndex(f => f.Name == name);
                if (i < 0) continue;
                bool atHome = how == HomeDeath || how.StartsWith(HomeDeath + ". ", StringComparison.Ordinal);
                string? cause = !atHome ? how : how.Length == HomeDeath.Length ? null : how[(HomeDeath.Length + 2)..];
                fallen[i] = fallen[i] with { Cause = cause, AtHome = atHome };
            }
        HistoryVersion++;
        FallenVersion++;
        CatalogVersion++;
        return true;
    }

    /// <summary>Numbers for the state hash (whole numbers only, so rounding never splits two runs).</summary>
    public IEnumerable<long> HashParts()
    {
        yield return crewTitles.Count;
        yield return namedDead.Count;
        yield return history.Count;
        foreach (var (record, capture) in captures)
        {
            yield return StableHash(record);
            yield return StableHash(capture.Name);
            yield return StableHash(capture.Member);
        }
        foreach (var (record, member) in captureKnockouts)
        {
            yield return StableHash(record);
            yield return StableHash(member);
        }
        foreach (var (name, m) in members)
        {
            yield return StableHash(name);
            yield return m.Kills;
            yield return m.Knockouts;
            yield return m.LimbsCut;
            yield return m.Titles.Count;
            yield return m.Bites;
            yield return m.Crafted;
            yield return (long)m.DamageDealt;
            yield return m.AidKitsFinished;
            yield return BitConverter.DoubleToInt64Bits(m.AidCharges);
            if (m.SparWins > 0) yield return m.SparWins;
            if (m.Apprentices > 0) yield return 1_000_000 + m.Apprentices;
            if (m.MasterLessons > 0) yield return 2_000_000 + m.MasterLessons;
            if (m.FearsBeaten > 0) yield return 3_000_000 + m.FearsBeaten;
        }
    }

    static void WriteList(BinaryWriter w, List<string> list)
    {
        w.Write(list.Count);
        foreach (var s in list) w.Write(s);
    }

    static void ReadList(BinaryReader r, List<string> list)
    {
        list.Clear();
        for (int n = r.ReadInt32(); n > 0; n--) list.Add(r.ReadString());
    }

    internal static long StableHash(string s) => StableHash(s.AsSpan());

    internal static long StableHash(ReadOnlySpan<char> s)
    {
        unchecked
        {
            long h = 1469598103934665603;
            for (int i = 0; i < s.Length; i++) h = (h ^ s[i]) * 1099511628211;
            return h;
        }
    }
}

/// <summary>A wound a member remembers: "arm", "leg" or "down", the town, the game hour.</summary>
public sealed record Scar(string Kind, string Town, double Hours);

/// <summary>A squadmate who died: when, where, who killed them, what they had done, and who avenged them.</summary>
public sealed record Fallen(string Name, double Hours, string Place, string? Killer, string? KillerFaction, string? KillerRecord, int Kills,
    double DaysServed, IReadOnlyList<string> Titles, string? AvengedBy, string? Cause = null, bool AtHome = false,
    string? KillerMark = null);

/// <summary>What the engine side reports through: the log and whether to log every change (each mod sets these in Initialize).</summary>
public static class RecordHost
{
    public static Action<string> Log = _ => { };
    public static Func<bool> LogChanges = () => true;

    /// <summary>Whether a newly earned title is posted in game (it is always logged).</summary>
    public static Func<bool> Announce = () => true;

    /// <summary>The window's text, rebuilt in the tick every few seconds and read by the interface thread.</summary>
    public static volatile string Panel = "No world yet.";

    // Contains local dialogue when enabled. Multiplayer record snapshots use Panel.
    internal static volatile string? LocalPanel;

    /// <summary>The title catalog's text, rebuilt with <see cref="Panel"/>.</summary>
    public static volatile string CatalogText = "No world yet.";

    /// <summary>The History page's text (newest first), rebuilt with <see cref="Panel"/>.</summary>
    public static volatile string HistoryText = "No world yet.";
    /// <summary>The member keys of each History line, newest first as <see cref="HistoryText"/> (SquadRecord.HistoryKeys).</summary>
    public static volatile IReadOnlyList<string[]> HistoryKeys = [];
    /// <summary>The Atlas tab (Living Wasteland only, Atlas.cs): the list ("@@key|label" lines are buttons) and each entry's page by key.</summary>
    public static volatile string AtlasList = "Nothing here yet.";
    public static volatile IReadOnlyDictionary<string, string> AtlasPages = new Dictionary<string, string>();
    /// <summary>Atlas page key -> the CHARACTER record whose portrait the page shows (people the squad knows of, not a blur).</summary>
    public static volatile IReadOnlyDictionary<string, string> AtlasPortraits = new Dictionary<string, string>();

    /// <summary>The Fallen page's text (newest first), rebuilt with <see cref="Panel"/>.</summary>
    public static volatile string FallenText = "No world yet.";
    internal static volatile IReadOnlyList<(string Title, string Body)> Chronicle = [];

    /// <summary>The members on the Record tab, for its table (RecordView.Sort), rebuilt with <see cref="Panel"/>.</summary>
    public static volatile IReadOnlyList<RecordView.MemberRow> Members = [];

    /// <summary>Counts the worlds the record has been built for: the window forgets what it remembered of the last one (where it was in
    /// the pages, what the player had seen).</summary>
    public static volatile int World;

    static readonly IReadOnlySet<string> NoKeys = new HashSet<string>();

    /// <summary>The Atlas rows near the squad now (places within a few kilometres, the people found there), rebuilt with the list.</summary>
    public static volatile IReadOnlySet<string> AtlasNear = NoKeys;

    /// <summary>The Atlas rows the player pinned, kept in the save (Atlas.cs).</summary>
    public static volatile IReadOnlySet<string> AtlasPins = NoKeys;

    /// <summary>Each Atlas row as the player last saw it (RecordView.Fingerprint), kept in the save; null until the save has a baseline.</summary>
    public static volatile IReadOnlyDictionary<string, int>? AtlasSeen;

    /// <summary>What the window asks of the Atlas in the tick: ("pin", key, 0) toggles a pin, ("seen", key, fingerprint) marks a row
    /// read, ("seen-all", "", 0) marks every row read.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<(string Ask, string Key, int Value)> AtlasAsks = new();
}

/// <summary>
/// Which activity a character's current task counts as. Matched by Meitou's CharacterTask NAME (the engine side passes the enum's name,
/// so a renumbered enum cannot shift the activities); <see cref="Of"/> takes the 0.17 numbering for the unit tests.
/// </summary>
public static class Activities
{
    static readonly string[] Names017 = ["Idle", "Wander", "GoTo", "Follow", "Attack", "Treat", "Rest", "PickUp", "PutDown", "Loot", "StealthKo",
        "Build", "Dismantle", "DeliverMaterials", "Operate", "Haul", "Prospect", "FetchMaterials", "Sleep"];

    public static string? Of(byte task, bool moving) => task < Names017.Length ? OfName(Names017[task], moving) : null;

    public static string? OfName(string task, bool moving) => task switch
    {
        "Attack" => "fighting",
        "Treat" => "first aid",
        "Rest" or "Sleep" => "resting",
        "PickUp" or "PutDown" or "Haul" or "DeliverMaterials" or "FetchMaterials" => "hauling",
        "Loot" => "looting",
        "StealthKo" => "sneak attacks",
        "Build" or "Dismantle" => "building",
        "Operate" or "Prospect" => "working",
        "Wander" or "GoTo" or "Follow" => moving ? "travelling" : null,
        _ => null,
    };
}

/// <summary>Faction names and record ids that other mods give a vanilla people. Each name belongs to one people only.</summary>
public static class FactionAliases
{
    static readonly Dictionary<string, string[]> aliases = new(StringComparer.Ordinal)
    {
        ["Cannibals"] = ["Cannibals", "Painted Tribe", "Blood Butcher Tribe", "Charred Skull Tribe", "Gnawed Bone Tribe"],
    };

    // Vanilla FACTION records for the named peoples TWR's raids and war news speak of. A mod that renames one keeps its record id, so
    // matching by id still knows the people after an overhaul renames it (e.g. Kaizo's Painted Tribe).
    static readonly Dictionary<string, string[]> records = new(StringComparer.Ordinal)
    {
        ["Anti-Slavers"] = ["58229-Dialogue.mod"],
        ["Black Dragon Ninjas"] = ["18007-rebirth.mod"],
        ["Cannibal Hunters"] = ["16855-gamedata.base"],
        ["Cannibals"] = ["518-gamedata.base"],
        ["Dust Bandits"] = ["200-gamedata.base"],
        ["Flotsam Ninjas"] = ["49377-rebirth.mod"],
        ["Fogmen"] = ["18893-rebirth.mod"],
        ["Rebel Farmers"] = ["54297-rebirth.mod"],
        ["Red Sabres"] = ["51652-rebirth.mod"],
        ["Reavers"] = ["62805-rebirth.mod"],
        ["Shek Kingdom"] = ["11624-Dialogue (10).mod"],
        ["Slave Traders"] = ["1084-gamedata.base"],
        ["Starving Bandits"] = ["1305-gamedata.base"],
        ["Swamp Ninjas"] = ["51638-rebirth.mod"],
        ["The Holy Nation"] = ["1083-gamedata.base"],
        ["United Cities"] = ["defaultEmpireFactionSID"],
        ["Western Hive"] = ["18000-gamedata.base"],
    };

    /// <summary>Every name the people of <paramref name="faction"/> go by (the name itself first).</summary>
    public static IReadOnlyList<string> Of(string faction) => aliases.TryGetValue(faction, out var all) ? all : [faction];

    /// <summary>Whether a faction called <paramref name="name"/> (English) is the people <paramref name="faction"/> or one of their aliases.</summary>
    public static bool Matches(string faction, string? name)
    {
        if (name is null) return false;
        if (string.Equals(name, faction, StringComparison.OrdinalIgnoreCase)) return true;
        if (!aliases.TryGetValue(faction, out var all)) return false;
        foreach (string alias in all)
            if (string.Equals(alias, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Whether a faction called <paramref name="name"/> with record id <paramref name="record"/> is the people <paramref name="faction"/>.</summary>
    public static bool Matches(string faction, string? name, string? record)
    {
        if (Matches(faction, name)) return true;
        if (record is null || !records.TryGetValue(faction, out var ids)) return false;
        foreach (string id in ids)
            if (string.Equals(id, record, StringComparison.Ordinal)) return true;
        return false;
    }
}

/// <summary>A place in a sentence about where something happened: "at Squin", but "in the wilds" (a player's log: "fell at the wilds").</summary>
public static class PlaceWords
{
    public const string Wilds = "the wilds";

    public static string At(string? place) =>
        string.IsNullOrEmpty(place) || place == Wilds ? "in " + Wilds : "at " + place;

    /// <summary>A finished line that names a place which may be "the wilds" or "the roads" (the news board's word for outside every town).
    /// Works on the English words only: a translated line has neither.</summary>
    public static string Tidy(string line) => line.Replace(" at the wilds", " in the wilds").Replace(" near the wilds", " in the wilds")
        .Replace(" of the wilds", " in the wilds").Replace(" near the roads", " on the road");

    /// <summary>Whose people a killer was: nothing for an animal ("killed by Beak Thing of the Wildlife").</summary>
    public static bool NamesPeople(string? faction) => EnglishNames.Faction(faction) is not (null or "" or "Wildlife");
}
