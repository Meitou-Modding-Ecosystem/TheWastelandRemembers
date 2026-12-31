// The Wasteland Remembers' public surface for other Meitou mods. Read it by reflection, so your mod never depends on ours:
//
//   var api = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "LivingWastelandMeitou")
//       ?.GetType("LivingWasteland.MeitouMod.WastelandApi");
//   double heat = (double)(api?.GetMethod("Heat")?.Invoke(null, ["Squin"]) ?? 0.0);
//
// Everything takes and returns plain types (strings, numbers, bools, lists of string-keyed dictionaries). Positions are world units on the
// map (x, z). Call from the game thread (a system tick, a dialogue condition or effect). Nothing here throws: before a game is loaded the
// reads return empty and the writes return false. Version goes up when something is added; nothing is removed or changes meaning.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingWasteland.MeitouMod;

public static class WastelandApi
{
    /// <summary>1: heat (read, add, forgive), rivals, hunts, squad titles, history notes and Recap moments. 2: Report (news).
    /// 3: SendHunters (a crew now), LeaveAlone (another mod's named characters). 4: Outlaws, OutlawAt, HideoutStruck, TownNode, and a Node
    /// column in HeatTowns. 5: Titles (one squad member's titles, with their names). 6: LeaveAloneId (by Meitou's lasting id),
    /// StrikableAfter and StrikeAnswer (when another mod may strike an outlaw). 7: TownImpacts and TownImpactsLatest (what the squad did
    /// to towns, for economy mods). 8: Teaching, Graduated and MasterLesson (Apprenticeship's teaching, kept in the squad record).
    /// 9: HostGuests (which squads are your mod's guests) and News (the live news, to read). 10: TitlesOf (titles by lasting id, best first).
    /// 11: PostJob and CloseJob (your mod's jobs in the Jobs tab).</summary>
    // Read by other mods by reflection (keep names and shapes): Living Voices 0.6.4 reads Ready, HeatTier, Hunts (Kind, Name) and Rivals
    // (Name, Phase); PZA's Minigames calls Note and Report; Proving Grounds calls Report and LeaveAlone. COMPATIBILITY.md has each.
    public const int Version = 11;

    /// <summary>The mod's build id, e.g. "20261115ai".</summary>
    public static string Build => LwMod.HelperBuild;

    /// <summary>A game is loaded and the mod is running.</summary>
    public static bool Ready => LwDeeds.Latest is not null;

    // ---- town heat: how much a town has it in for the player (0 to 40) ----

    /// <summary>The heat a town feels for the player's squad (0 when unknown or the Town heat setting is off).</summary>
    public static double Heat(string town) => LwMod.Settings.Heat && LwDeeds.Latest is { } d ? d.Heat.Here(town) : 0;

    /// <summary>"quiet", "noticed" (6+), "wanted" (14+) or "hunted" (24+: a town with bounty hunters on may hire a crew).</summary>
    public static string HeatTier(string town) => HeatMap.Tier(Heat(town));

    /// <summary>Every town with heat: Town, Faction, Heat, Tier.</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> HeatTowns() =>
        LwMod.Settings.Heat && LwDeeds.Latest is { } d
            ? d.Heat.All().Select(t => Row(("Town", t.Town), ("Faction", t.Faction), ("Heat", Math.Min(HeatMap.Max, t.Crime + t.Blood)),
                ("Tier", HeatMap.Tier(t.Crime + t.Blood)), ("Node", TownNode(t.Town)))).ToList()
            : [];

    /// <summary>
    /// Adds heat in a town (by its name, as the game shows it) for the player's squad, e.g. an unpaid loan or a broken contract. It fades like
    /// crime heat (half in three game days). <paramref name="amount"/> is clamped to 0-40; 24 makes the town "hunted". The reason is written
    /// to the log. False when the amount is NaN, the town is unknown, nothing is loaded, or the Town heat setting is off.
    /// </summary>
    public static bool AddHeat(string town, double amount, string reason)
    {
        if (double.IsNaN(amount) || !LwMod.Settings.Heat || LwDeeds.Latest is not { Data: { } data } d || string.IsNullOrWhiteSpace(town))
            return false;
        int site = -1;
        bool ambiguous = false;
        for (int i = 0; i < data.Sites.Count; i++)
        {
            if (!string.Equals(data.Sites[i].Town.Name, town, StringComparison.OrdinalIgnoreCase)) continue;
            if (site >= 0) { ambiguous = true; break; }
            site = i;
        }
        if (site < 0) return false;
        int f = site < data.SiteFactions.Count ? data.SiteFactions[site] : -1;
        d.Heat.AddCrime(data.Sites[site].Town.Name, d.FactionName(f), Math.Clamp(amount, 0, HeatMap.Max), ambiguous ? "" : d.PriceNode(site));
        LwMod.Log($"api: heat +{amount:0.#} in {data.Sites[site].Town.Name} ({reason})");
        return true;
    }

    /// <summary>Takes heat off every town of a faction (a pardon, a paid debt). False when the amount is NaN or nothing is loaded.</summary>
    public static bool Forgive(string faction, double amount, string reason)
    {
        if (double.IsNaN(amount) || LwDeeds.Latest is not { } d) return false;
        d.Heat.Forgive(faction, Math.Max(0, amount));
        LwMod.Log($"api: {faction} forgives {amount:0.#} ({reason})");
        return true;
    }

    /// <summary>
    /// <b>Version 3.</b> A town sends a bounty crew after the squad now, for your mod's reason (an unpaid loan, a broken contract; MeitouMods
    /// #26), whatever its heat. The crew sets out at the next pass (a few game seconds), tracks the squad wherever it is and is beaten once
    /// nobody in it is left standing. With Rivalry Core installed it waits its turn for the one hostile-party slot, a game day at most. The
    /// town's own crews then rest three days as usual. The reason is written to the log. False when the Bounty hunters setting is off, the
    /// town is unknown, nothing is loaded, or that town already has a crew out or asked for.
    /// </summary>
    public static bool SendHunters(string town, string reason)
    {
        if (!LwMod.Settings.BountyHunters || LwDeeds.Latest is not { Data: { } data } || HuntersSystem.Latest is not { } hunters
            || string.IsNullOrWhiteSpace(town)) return false;
        var site = data.Sites.FirstOrDefault(s => string.Equals(s.Town.Name, town.Trim(), StringComparison.OrdinalIgnoreCase));
        if (site is null) return false;
        return hunters.Request(site.Town.Name, string.IsNullOrWhiteSpace(reason) ? "another mod" : reason.Trim());
    }

    /// <summary>
    /// <b>Version 3.</b> Marks a character your mod has named (a war leader, a raid captain) so TWR leaves it alone: never made a rival,
    /// never renamed (MeitouMods #25). By name and faction (as the game shows them), so two mods' identical generated names stay apart; an
    /// empty faction covers the name in any faction. Saved with the game; call it when you name the character. The game's own named
    /// characters are always left alone. False when the name is empty, already marked, or nothing is loaded.
    /// </summary>
    public static bool LeaveAlone(string name, string faction, string source)
    {
        if (RivalsSystem.Latest is not { } rivals || !rivals.LeftAlone.Add(name, faction)) return false;
        rivals.AskedAlone(source, $"{name}{(string.IsNullOrWhiteSpace(faction) ? "" : $" ({faction})")}");
        return true;
    }

    /// <summary>
    /// <b>Version 6.</b> As <see cref="LeaveAlone"/>, by the character's Meitou lasting id (0.23+: <c>world.LastingIds.GetOrGive(character)</c>,
    /// its <c>Value</c>), which survives renames, saves and unloads. False for 0, one already marked, or before a game loads.
    /// </summary>
    public static bool LeaveAloneId(ulong lastingId, string source)
    {
        if (RivalsSystem.Latest is not { } rivals || !rivals.LeftAlone.AddId(lastingId)) return false;
        rivals.AskedAlone(source, $"character {lastingId}");
        return true;
    }

    // ---- who is after the player ----

    /// <summary>The rivals the player has been told about: Name, Faction, Phase ("recovering", "hunting", "dead", "jailed", "lost"),
    /// X, Z (last known), Returns (times they came back and got away), Wins (times they beat the squad).
    /// PursuitPaused is true while custody or a party mismatch suspends an active rivalry.</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> Rivals() =>
        RivalsSystem.Latest?.Told().Select(r => Row(("Name", r.Name), ("Faction", r.Faction), ("Phase", r.Phase), ("X", r.X), ("Z", r.Z),
            ("Returns", r.Returns), ("Wins", r.Wins), ("PursuitPaused", r.PursuitPaused))).ToList() ?? [];

    /// <summary>Everyone out hunting the squad now: Kind ("bounty crew", "reprisal", "rival"), Name (the town, outlaw or rival), X, Z.</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> Hunts()
    {
        var rows = new List<IReadOnlyDictionary<string, object>>();
        if (LwMod.Settings.BountyHunters)
            rows.AddRange(HuntersSystem.Latest?.Crews.Select(c => Row(("Kind", "bounty crew"), ("Name", c.Town), ("X", c.X), ("Z", c.Z))) ?? []);
        if (LwMod.Settings.OutlawReprisals)
            rows.AddRange(OutlawCampsSystem.Latest?.ReprisalParties().Select(p => Row(("Kind", "reprisal"), ("Name", p.Outlaw), ("X", p.X), ("Z", p.Z))) ?? []);
        if (LwMod.Settings.Rivals)
            rows.AddRange(RivalsSystem.Latest?.Told().Where(r => r.Phase == "hunting").Select(r => Row(("Kind", "rival"), ("Name", r.Name), ("X", r.X), ("Z", r.Z))) ?? []);
        return rows;
    }

    /// <summary>Someone sent by this mod is hunting the squad right now.</summary>
    public static bool HuntUnderway() => Hunts().Count > 0;

    /// <summary>This mod may send hunters after the player (bounty crews, reprisals or rivals are on). A mod with hunters of its own can
    /// hold back while this is true, so the player is not hunted twice over.</summary>
    public static bool SendsHunters => LwMod.Settings.BountyHunters || LwMod.Settings.OutlawReprisals || LwMod.Settings.Rivals;

    // ---- the squad's story ----

    /// <summary>The titles held by the squad as a whole and by any member (ids as in the record, e.g. "narko").</summary>
    public static IReadOnlyList<string> SquadTitles() =>
        LwDeeds.Latest is { Record: var r } ? r.CrewTitles.Concat(r.Members.Values.SelectMany(m => m.Titles)).Distinct().ToList() : [];

    /// <summary>
    /// <b>Version 5.</b> The titles one squad member holds, by their name as the game shows it, one row each: <c>Id</c> (as in
    /// <see cref="SquadTitles"/>), <c>Name</c> (as the squad record shows it, e.g. "the Hard Hand") and <c>Squad</c> (true for a title the
    /// whole squad holds, which every member shares). Earned order, the member's own first. Empty for someone TWR doesn't know.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> Titles(string character)
    {
        if (LwDeeds.Latest is not { Record: var r } || string.IsNullOrEmpty(character)) return [];
        string? key = r.Members.ContainsKey(character) ? character : r.Members.Keys.FirstOrDefault(k => r.Display(k) == character);
        if (key is null || !r.Members.TryGetValue(key, out var m)) return [];
        IReadOnlyDictionary<string, object> Row(string id, bool squad) =>
            new Dictionary<string, object> { ["Id"] = id, ["Name"] = r.TitleName(id), ["Squad"] = squad };
        return m.Titles.Select(id => Row(id, false)).Concat(r.CrewTitles.Where(id => !m.Titles.Contains(id)).Select(id => Row(id, true))).ToList();
    }

    /// <summary>
    /// <b>Version 10.</b> As <see cref="Titles"/>, by the character's Meitou lasting id (two people can share a name), the best first: the
    /// first row is the one to show where there is room for one (Unintrusive Character Titles). Adds <c>Rank</c> (1 legendary, 2 a named leader
    /// killed or caged, 3 the highest they hold of a kind, 4 the rest, 5 one they have outgrown: they hold a higher one of its kind) and
    /// <c>Suffix</c> (the title ready to put after the name: " the Hard Hand", ", Bonepicker"). The squad's titles (<c>Squad</c> true) come
    /// last: everybody shares them. Empty for 0 or someone TWR doesn't know.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> TitlesOf(ulong lastingId)
    {
        string identity = $"{SquadRecord.LastingKeyPrefix}{lastingId}";
        if (lastingId == 0 || LwDeeds.Latest is not { Record: var r } || !r.HasIdentity(identity)) return [];
        return [.. r.BestFirst(r.PeekKey(identity, "")).Select(t => (IReadOnlyDictionary<string, object>)new Dictionary<string, object>
        {
            ["Id"] = t.Id, ["Name"] = r.TitleName(t.Id), ["Squad"] = t.Squad, ["Rank"] = t.Rank, ["Suffix"] = SquadRecord.AfterName(r.TitleName(t.Id)),
        })];
    }

    // ---- teaching (version 8; Apprenticeship) ----
    // Characters by Meitou lasting id (0.23+). Each call only queues: the squad record writes it down at its next look (within a game
    // second). False when nothing is loaded or the id is 0; reports about someone not in the player's squad are dropped then.

    /// <summary><b>Version 8.</b> <paramref name="teacher"/> spent <paramref name="seconds"/> game seconds teaching <paramref name="learner"/>
    /// <paramref name="skill"/> (a skill-screen name). Counts as hours teaching and learning in the squad record (and its titles). Report
    /// as it happens, a few seconds at a time (at most an hour per call).</summary>
    public static bool Teaching(ulong teacher, ulong learner, string skill, double seconds, string source) =>
        learner != 0 && TeachingFeed.Add(new(TeachingFeed.Kind.Taught, teacher, learner, skill ?? "", seconds, "", ""));

    /// <summary><b>Version 8.</b> <paramref name="learner"/> has learned all <paramref name="teacher"/> can teach in <paramref name="skill"/>:
    /// a History line, and one more apprentice for the teacher (titles).</summary>
    public static bool Graduated(ulong teacher, ulong learner, string skill, string source) =>
        learner != 0 && TeachingFeed.Add(new(TeachingFeed.Kind.Graduated, teacher, learner, skill ?? "", 0, "", ""));

    /// <summary><b>Version 8.</b> <paramref name="student"/> took a lesson in <paramref name="skill"/> from the master
    /// <paramref name="master"/> (their name) at <paramref name="place"/> (a town's name, or empty): a History line (so don't also call
    /// <see cref="Note"/> for it) and a lesson counted for the student (titles).</summary>
    public static bool MasterLesson(ulong student, string master, string skill, string place, string source) =>
        !string.IsNullOrWhiteSpace(master) &&
        TeachingFeed.Add(new(TeachingFeed.Kind.MasterLesson, student, 0, skill ?? "", 0, master.Trim(), (place ?? "").Trim()));

    /// <summary>Writes a line to the squad's History (U > History), e.g. "Stack's bank called in the loan." False when nothing is loaded.</summary>
    public static bool Note(string text)
    {
        if (LwDeeds.Latest is not { } d || string.IsNullOrWhiteSpace(text)) return false;
        d.Record.Note(text.Trim());
        return true;
    }

    /// <summary>Sends a moment to BeatTheCount's Recap through this mod's link (weight 0-100, as Recap uses it; place: a town name or
    /// "the wastes"). False when Recap is not installed.</summary>
    public static bool Moment(string caption, string place, int weight) =>
        !string.IsNullOrWhiteSpace(caption) && RecapLink.Moment(caption.Trim(), string.IsNullOrWhiteSpace(place) ? "the wastes" : place, Math.Clamp(weight, 0, 100));

    // ---- news from other mods (version 2) ----

    /// <summary>
    /// Reports something that happened in the world, so the towns talk about it (Meitou Worldbuilding issue #23). <paramref name="kind"/>:
    /// town-fell, siege-began, siege-broken, raid-sent, garrison-grew, town-short, caravan-lost, warlord-fell, warlord-rose (each has a line
    /// of its own when <paramref name="text"/> is empty), or any other kind with a text. <paramref name="place"/>: a town's name as the game
    /// shows it (the talk stays near it). <paramref name="faction"/>: a faction's name, or empty. <paramref name="weight"/>: 0 to 100 (the
    /// weightiest live news is talked about; 60 and up is also posted when the squad hears it). <paramref name="source"/>: your mod's id, for
    /// the log. The same kind at the same place within 12 game hours is taken once, whoever reports it. False when it is not taken (unknown
    /// town, nothing to say, already reported, the setting is off, or no game is loaded); the reason is in the log.
    /// </summary>
    public static bool Report(string kind, string place, string faction, string text, int weight, string source) =>
        NewsSystem.Latest?.Report(kind ?? "", place ?? "", faction ?? "", text ?? "", weight, source ?? "") ?? false;

    /// <summary>Reports news at a specific placed town. The node is the exact town:&lt;InstanceId&gt; returned by TownNode.</summary>
    public static bool ReportAtNode(string node, string kind, string faction, string text, int weight, string source) =>
        NewsSystem.Latest?.ReportAtNode(node ?? "", kind ?? "", faction ?? "", text ?? "", weight, source ?? "") ?? false;

    /// <summary>
    /// <b>Version 9.</b> The live news, oldest first: what other mods reported (<see cref="Report"/>) and TWR's own (towns changing hands,
    /// outlaws caught, memorials...). One row each: <c>Id</c> (long), <c>Hours</c> (game hours), <c>Kind</c>, <c>Place</c>, <c>Node</c>
    /// (<c>town:&lt;InstanceId&gt;</c>, or ""), <c>Faction</c>, <c>Text</c> (as the towns say it), <c>Weight</c> (int, 0 to 100),
    /// <c>Source</c> (who reported it: skip your own) and <c>Heard</c> (bool, the squad knows). Rows with an <c>Id</c> above
    /// <paramref name="sinceId"/>; 0 for all. News that is too old, or of a kind switched off in the settings, is left out. Ids are saved
    /// with the game, so an earlier save gives later ids out again, to other news: keep your last id in the same save, or start from 0
    /// after each load. Not the rumours written into dialogue. Empty before a game loads.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> News(long sinceId) =>
        NewsSystem.Latest?.Live(sinceId).Select(n => Row(("Id", (long)n.Id), ("Hours", n.Hours), ("Kind", n.Kind), ("Place", n.Place),
            ("Node", n.Node), ("Faction", n.Faction), ("Text", n.Text), ("Weight", n.Weight), ("Source", n.Source), ("Heard", n.Heard))).ToList() ?? [];

    // ---- jobs of other mods (version 11) ----

    /// <summary>
    /// <b>Version 11.</b> Shows a job of your mod in the squad record's Jobs tab, or updates the one you posted under this id. Display only:
    /// TWR never pays, times, fails or saves it, and it doesn't count toward TWR's job limit. Only <paramref name="id"/>,
    /// <paramref name="title"/> and <paramref name="source"/> are needed. <paramref name="source"/> is your mod's file or name: it owns the job,
    /// and the tab shows it (without ".mod"). At most 5 jobs a source; long text is shortened. Posting the same thing again is harmless.
    /// The list is emptied when a game loads or a new one starts, so post again once this returns true in the new game. False when it is not
    /// taken: no game is running yet (try again next tick), or a reason that is in the log.
    /// </summary>
    public static bool PostJob(string id, string title, string giver, string place, string objective, string reward, string source)
    {
        bool taken = PostedJobs.Post(id, title, giver, place, objective, reward, source, out bool changed, out var said);
        if (said is not null) LwMod.Log(said);
        if (changed) JobsPage.Show(LwState.Latest?.JobRows ?? []);
        return taken;
    }

    /// <summary><b>Version 11.</b> Takes your job off the Jobs tab. False when <paramref name="source"/> has no job of this id there.</summary>
    public static bool CloseJob(string id, string source)
    {
        if (!PostedJobs.Remove(id, source, out var said)) return false;
        LwMod.Log(said!);
        JobsPage.Show(LwState.Latest?.JobRows ?? []);
        return true;
    }

    // ---- guests (version 9) ----

    /// <summary>
    /// <b>Version 9.</b> Squads whose shared tag (<c>Platoon.ModTag</c>) starts with <paramref name="tagPrefix"/> are your mod's guests, for
    /// as long as they carry it: TWR leaves their orders and tags alone, and keeps them out of Ask for news, lookout calls, guest beds and
    /// its barks. With <paramref name="barTalk"/> they may still say its bar talk. Works before a game is loaded and holds until the game is
    /// closed; nothing is saved, so call it on every start. Calling it again is harmless (the last <paramref name="barTalk"/> counts).
    /// False when the prefix is empty, under 8 characters or TWR's own ("lw:"), or on Meitou before 0.21, which has no shared tag.
    /// </summary>
    public static bool HostGuests(string tagPrefix, bool barTalk, string source)
    {
        source = string.IsNullOrWhiteSpace(source) ? "another mod" : source.Trim();
        string? refused = Pursuit.HasSharedTag ? GuestHosts.Refusal(tagPrefix) : "this Meitou has no shared tag (0.21 or newer)";
        if (refused is null && GuestHosts.Add(tagPrefix, barTalk, source))
            LwMod.Log($"api: {source} hosts the parties marked \"{tagPrefix}\" ({(barTalk ? "they may join bar talk" : "no bar talk")})");
        else if (refused is not null && GuestHosts.FirstRefusal(source, refused)) LwMod.Log($"api: guests not taken from {source}: {refused}");
        return refused is null;
    }

    // ---- outlaws and places (version 4) ----

    /// <summary>
    /// <b>Version 4.</b> TWR's named outlaws, one row each: <c>Name</c>; <c>Faction</c>; <c>Status</c> ("alive", "succeeded" (dead or jailed,
    /// and one of the gang has taken over), "dead", "jailed", "enslaved", "joined" (the player's now)); <c>Successor</c> (the name now running the gang, or
    /// ""); <c>Mood</c> ("raiding", "lying-low", "gathering", "wounded", or "" when nobody runs the gang); <c>Bounty</c> (cats, grown);
    /// <c>Regions</c> (their home regions' BIOME_GROUP ids, comma-separated); <c>HasCamp</c>, <c>CampX</c>, <c>CampZ</c> (a live camp, with
    /// the "Moving outlaw camps" setting on); <c>Known</c> (the squad has heard of them). Empty before a game loads.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> Outlaws() =>
        OutlawCampsSystem.Latest is { } c && c.LastWorld is { } w ? c.ApiRows(w) : [];

    /// <summary><b>Version 4.</b> The outlaw (or successor) whose ground a map point is on or nearest, within <paramref name="within"/>
    /// world units (default 2000, about 200 m); "" when none.</summary>
    public static string OutlawAt(float x, float z, float within = 2000) =>
        OutlawCampsSystem.Latest is { } c && c.LastWorld is { } w ? c.OutlawAt(w, x, z, within) : "";

    /// <summary>
    /// <b>Version 4.</b> Another mod's band struck an outlaw's camp (a garrison, a war band): the outlaw lies low, or licks its wounds when
    /// <paramref name="bloodied"/>, as after the squad's blows, and no reprisal comes after the squad (it wasn't them). <paramref name="by"/>
    /// (who did it) and <paramref name="source"/> (your mod's id) go to the log. False for an unknown or dead outlaw, for a strike by their own
    /// faction, or before a game loads.
    /// </summary>
    public static bool HideoutStruck(string name, string by, bool bloodied, string source)
    {
        if (OutlawCampsSystem.Latest is not { } c || c.LastWorld is not { } w || !c.StruckByOthers(w, name ?? "", bloodied, by ?? "")) return false;
        LwMod.Log($"api: {source} reports {name}'s camp struck by {by}{(bloodied ? ", bloodied" : "")}");
        return true;
    }

    /// <summary>
    /// <b>Version 6.</b> From when another mod may strike a named outlaw's camp (<see cref="HideoutStruck"/>), in game hours (the world's
    /// <c>GameHours</c>): 7 game days after they rose (a successor's takeover, else the game's start) and 30 game days after the last strike
    /// by another mod, whichever is later. -1 when never (dead, jailed, the player's) or the name is unknown. By the outlaw's or successor's
    /// name. Time only: ask <see cref="StrikeAnswer"/> for everything else.
    /// </summary>
    public static double StrikableAfter(string outlaw) =>
        OutlawCampsSystem.Latest is { } c && c.LastWorld is { } w ? c.StrikeRules(w, outlaw ?? "").After : -1;

    /// <summary>
    /// <b>Version 6.</b> Whether another mod may strike a named outlaw now: "yes", or the reason not to: "dead", "jailed", "players" or
    /// "unknown" (never); "not-known" (the squad hasn't heard of them yet), "too-soon", "cooldown" (see <see cref="StrikableAfter"/>),
    /// "wounded" (already licking their wounds), "story" (their men are out after the squad). On anything but "yes", don't ask about that
    /// outlaw again for a game day. "" before a game loads.
    /// </summary>
    public static string StrikeAnswer(string outlaw) =>
        OutlawCampsSystem.Latest is { } c && c.LastWorld is { } w ? c.StrikeRules(w, outlaw ?? "").Answer : "";

    /// <summary><b>Version 4.</b> A town's stable id, <c>town:&lt;InstanceId&gt;</c> (the key shared frameworks use: it doesn't change when a
    /// town is taken over and renamed), from its name as the game shows it; "" when unknown.</summary>
    public static string TownNode(string town)
    {
        if (LwDeeds.Latest is not { Data: { } data } || string.IsNullOrWhiteSpace(town)) return "";
        foreach (var s in data.Sites)
            if (string.Equals(s.Town.Name, town.Trim(), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(s.InstanceId)) return "town:" + s.InstanceId;
        return "";
    }

    /// <summary>
    /// <b>Version 7.</b> What the squad did to towns since <paramref name="sinceSeq"/>, oldest first, for economy mods: keep the newest
    /// <c>Seq</c> you have read and pass it next time (0 the first time). One row each: <c>Seq</c> (long, only grows while the game runs);
    /// <c>Hours</c> (game hours); <c>Kind</c>: "goods_taken" (goods the squad took from a town's shop or store, whatever their value, seen
    /// or not), "townsfolk_downed" or "townsfolk_killed" (one of the town's own people, by the squad or its hired blades; arena bouts
    /// don't count); <c>Node</c> (the town's <c>town:&lt;InstanceId&gt;</c>, as <see cref="TownNode"/>); <c>Town</c> (its name as shown);
    /// <c>Faction</c> (the goods' owner, or the town's faction); <c>Item</c> (the item's record id, "" for townsfolk); <c>Units</c> (int,
    /// 1 per townsperson); <c>Value</c> (double, the goods' base value in cats, 0 for townsfolk); <c>Seen</c> (bool, whether a take was
    /// witnessed). Goods taken off bodies and anything outside a town are left out. Not saved: a loaded game starts an empty list, and the
    /// newest 512 are kept. Empty before a game loads, and with the Squad Record alone.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object>> TownImpacts(long sinceSeq) =>
        TownImpactLog.Shared.Since(sinceSeq, LwDeeds.Latest).Select(i => Row(("Seq", i.Seq), ("Hours", i.Hours), ("Kind", i.Kind),
            ("Node", i.Node), ("Town", i.Town), ("Faction", i.Faction), ("Item", i.Item), ("Units", i.Units), ("Value", i.Value),
            ("Seen", i.Seen))).ToList();

    /// <summary><b>Version 7.</b> The newest <c>Seq</c> <see cref="TownImpacts"/> has given out (0 before the first). A reader that starts
    /// mid-game passes this to skip what came before.</summary>
    public static long TownImpactsLatest => TownImpactLog.Shared.Latest;

    static IReadOnlyDictionary<string, object> Row(params (string Key, object Value)[] cells) => cells.ToDictionary(c => c.Key, c => c.Value);
}
