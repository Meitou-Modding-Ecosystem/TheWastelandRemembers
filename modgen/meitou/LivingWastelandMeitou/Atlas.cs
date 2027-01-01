// The Atlas (Meitou only; data: content/x_atlas.json from gen_atlas.py): places the squad knows of and the people talked about.
//
// Places come from the game's own knowledge (world.Player.Towns over PopulationData.Sites: discovered = on the map, explored = visited).
// What the squad has heard comes from listening: once a second the speech bubbles on show (DialogueSystem.PublishSpeech) said by someone
// within earshot of a squad member are matched against our gossip lines; a match is noted under the person it is about and under every
// known place it names. People the squad has stood near are "met". Hidden people (the Bugmaster and the like) show as a blur after one
// rumour, with their place after two, and in full once met. The pages are built here in the tick; the window only shows them.
using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <param name="Factions">A line of what the squad would know of a faction, by its name: shown on a faction page that would otherwise say only
/// how the faction stands with the squad (roadmap 2.74; each line checked against the wiki).</param>
public sealed record AtlasTable(Dictionary<string, AtlasPlace>? Places = null, Dictionary<string, AtlasPerson>? People = null, List<List<string>>? Lines = null,
    Dictionary<string, string>? Factions = null);

public sealed class AtlasSystem(AtlasTable table, Meitou.Simulation.Dialogue.DialogueSystem? talk, PopulationData? data) : ITickSystem, IModSaveData, IStateHashed
{
    const float Earshot = 500;     // world units (50 m): a squad member this close hears what is said
    const float Sight = 900;       // 90 m: close enough to say the squad has seen someone

    readonly Dictionary<string, AtlasPlace> places = table.Places ?? [];
    readonly Dictionary<string, AtlasPerson> people = table.People ?? [];
    readonly Dictionary<string, string> factionLore = table.Factions ?? [];
    readonly ILookup<string, KeyValuePair<string, AtlasPerson>> peopleByPlace =
        (table.People ?? []).Where(person => person.Value.Place is not null)
            .ToLookup(person => person.Value.Place!, StringComparer.Ordinal);
    readonly AtlasBook book = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, AtlasSystem> byWorld = new();
    internal static AtlasSystem? For(World world) => byWorld.TryGetValue(world, out var atlas) ? atlas : null;
    bool registered;
    internal AtlasBook Locations => book;

    /// <summary>A person another mod tells us of (MastersLink.cs: Apprenticeship's masters); someone already known keeps their entry.</summary>
    internal IEnumerable<string> PersonRecords => people.Values.Select(p => p.Id).OfType<string>();

    internal void AddPerson(string name, AtlasPerson person) => people.TryAdd(name, person);
    internal static bool TrackPlaces => LwMod.Settings.Atlas && LwMod.Settings.LastKnownPlaces;

    internal void Locate(World world, string key, string identity, float x, float z, string? reportedTown = null)
    {
        var at = new Vector3(x, 0, z);
        string town = reportedTown ?? TownAt(at) ?? "";
        if (town.Length == 0 && data is not null)
        {
            float nearest = 20_000 * 20_000; // Beyond two kilometres, call it the wilds.
            foreach (var site in data.Sites)
            {
                float dx = site.Position.X - x, dz = site.Position.Z - z;
                float distance = dx * dx + dz * dz;
                if (distance >= nearest) continue;
                nearest = distance;
                town = site.Town.Name;
            }
        }
        book.Locate(key, new LastKnownPlace(identity, x, z, town, world.GameHours, reportedTown is not null));
    }
    readonly Dictionary<string, (PersonPageInputs Inputs, string Text)> personPages = new(StringComparer.Ordinal);
    KindnessBook? kindnessBook;
    int kindnessRevision;
    readonly List<(string Key, string Row, string Page)> kindnessRows = [];
    CultureInfo? pageCulture;
    readonly Dictionary<(CharacterId, string), double> lastSeen = [];
    static readonly IReadOnlyDictionary<string, string> EmptyPages = new Dictionary<string, string>();
    static readonly IReadOnlySet<string> EmptyNear = new HashSet<string>(StringComparer.Ordinal);
    IReadOnlyDictionary<string, string> lastPages = EmptyPages;
    IReadOnlyDictionary<string, string> lastPortraits = EmptyPages;
    IReadOnlySet<string> lastNear = EmptyNear;
    readonly List<string> lastList = [];
    string? lastListText;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AtlasTable, MatcherCache> matchers = new();
    AtlasMatcher Matcher => matchers.GetValue(table, static _ => new MatcherCache()).Get(table);
    internal static void Prepare(AtlasTable table) => _ = matchers.GetValue(table, static _ => new MatcherCache()).Get(table);
    static AtlasMatcher CreateMatcher(AtlasTable table) => new((table.Lines ?? []).Where(l => l.Count == 2)
        .SelectMany(l => LineLanguage.BothForms(l[1]).Select((text, i) => (l[0], text, i > 0 ? l[1] : null))));
    bool failed;

    // Cached immutable PopulationData lookups and reusable Publish scratch collections.
    string[]? siteVisitedKeys;
    string[]? siteTownNames;
    string[]? siteRawTownNames;
    string[]? factionNames;
    readonly Dictionary<string, int> ownerSiteCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> knownScratch = new(StringComparer.Ordinal);
    readonly Dictionary<string, string?> ownersScratch = new(StringComparer.Ordinal);
    readonly List<(string Name, string Owner)> leadersScratch = [];
    readonly Dictionary<string, string> pagesScratch = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> portraitsScratch = new(StringComparer.Ordinal);
    readonly HashSet<string> nearScratch = new(StringComparer.Ordinal);
    readonly List<string> listScratch = [];
    readonly List<string> goneScratch = [];
    readonly List<KeyValuePair<string, AtlasPlace>> placeRowsScratch = [];
    readonly List<(string Key, AtlasPerson Value, int Level)> personRowsScratch = [];
    readonly List<(string Id, string Row, List<string> Page)> newsRowsScratch = [];

    void EnsurePopulationCache()
    {
        if (data is null) return;
        int siteCount = data.Sites.Count;

        // First use or site count change (a level-editor addition can change data.Sites length mid-world): rebuild all three arrays.
        if (siteVisitedKeys is null || siteTownNames is null || siteRawTownNames is null
            || siteVisitedKeys.Length != siteCount || siteTownNames.Length != siteCount || siteRawTownNames.Length != siteCount)
        {
            var visited = new string[siteCount];
            var names = new string[siteCount];
            var raw = new string[siteCount];
            for (int i = 0; i < siteCount; i++)
            {
                string town = data.Sites[i].Town.Name;
                raw[i] = town;
                visited[i] = "@visited " + town;
                names[i] = EnglishNames.Town(town);
            }
            siteVisitedKeys = visited;
            siteTownNames = names;
            siteRawTownNames = raw;
            ownerSiteCache.Clear();

            var factions = new string[data.Factions.Count];
            for (int i = 0; i < data.Factions.Count; i++) factions[i] = data.Factions[i].Name;
            factionNames = factions;
            return;
        }

        // Same count: update only entries whose raw Town.Name changed (e.g. a takeover replacement with town name override).
        bool anyChanged = false;
        for (int i = 0; i < siteCount; i++)
        {
            string town = data.Sites[i].Town.Name;
            if (string.Equals(siteRawTownNames[i], town, StringComparison.Ordinal)) continue;
            siteRawTownNames[i] = town;
            siteVisitedKeys[i] = "@visited " + town;
            siteTownNames[i] = EnglishNames.Town(town);
            anyChanged = true;
        }
        if (anyChanged) ownerSiteCache.Clear();
    }

    public void SlowWorld(World world)
    {
        if (!registered) { byWorld.AddOrUpdate(world, this); registered = true; }
        if (failed || world.Tick % 30 != 7) return;
        if (!LwMod.Settings.Atlas)
        {
            RecordHost.AtlasList = "The Atlas is off (this window's Settings tab).";
            lastPages = RecordHost.AtlasPages = EmptyPages;
            lastPortraits = RecordHost.AtlasPortraits = EmptyPages;
            lastNear = RecordHost.AtlasNear = EmptyNear;
            lastList.Clear();
            lastListText = null;
            AtlasLiveFaces.Publish(null);
            return;
        }
        try
        {
            EnsurePopulationCache();
            var players = Pursuit.Players(world);
            if (players.Count > 0)
            {
                Listen(world, players);
                if (world.Tick % 150 == 7) Look(world, players);
            }
            bool asked = Asks(world);
            // Outlaw logic reads the index. Its timing stays fixed when detail pages refresh less often.
            if (world.Tick % 60 == 7)
                Publish(world, !LwMod.Settings.LighterChecks || world.Tick % 120 == 7);
            if (asked) PublishMarks();
        }
        catch (Exception e)
        {
            failed = true;
            LwMod.Log($"atlas: stopped after an error: {Trouble.Of(e)}");
        }
    }

    // ---- listening ----

    /// <summary>News the squad has just heard goes on the pages of the people it names.</summary>
    internal void HeardNews(string text, string place, double hours)
    {
        bool any = false;
        foreach (var name in EnglishNames.PeopleIn(text, people.Keys)) any |= book.Note(name, new Heard(text, place, hours));
        if (any) Notices.AtlasUpdated();
    }

    /// <summary>An answer the squad was given goes on the pages of everyone and everywhere it names. Only the game's own dialogue lines are known by
    /// their words (Listen), and answers are put together as they're said: the owner was told about Pyke Ludlow and found no page (2026-12-31).</summary>
    internal void HeardAnswer(string text, Vector3 at, double hours)
    {
        var heard = new Heard(text.Trim(), HeardAt(data, at) ?? "on the road", hours);
        bool any = false;
        foreach (var name in EnglishNames.PeopleIn(text, people.Keys)) any |= book.Told(name, heard, people[name].Hidden);
        foreach (var place in EnglishNames.TownsIn(text, places.Keys)) any |= book.Note("@" + place, heard);
        if (data is not null)
            foreach (var faction in AtlasBook.NamesIn(text, data.Factions.Select(x => x.Name).Where(n => n.Length >= 5))) any |= book.Note("#" + faction, heard);
        if (any) Notices.AtlasUpdated();
    }

    void Listen(World world, List<(float X, float Z)> players)
    {
        if (talk is null) return;
        var chars = world.Characters;
        foreach (var b in talk.PublishSpeech())
        {
            if (!chars.TryResolveNext(b.Speaker, out int s) || chars.Cold(s) is not { IsPlayer: false } cold) continue;
            var at = chars.Next[s].Position;
            var near = Pursuit.Nearest(players, at.X, at.Z);
            if ((near.X - at.X) * (near.X - at.X) + (near.Z - at.Z) * (near.Z - at.Z) > Earshot * Earshot) continue;
            if (lastSeen.TryGetValue((b.Speaker, b.Text), out double when) && world.GameHours - when < 1) continue;
            lastSeen[(b.Speaker, b.Text)] = world.GameHours;
            if (Matcher.Match(b.Text, out string named) is not { } subject) continue;

            string? town = HeardAt(data, at);
            string where = town ?? "on the road";
            var heard = new Heard(b.Text.Trim(), where, world.GameHours);
            if (!GossipLink.Preview) GossipLink.Remember(world, b.Speaker, cold, town, heard.Text);
            bool any = false;
            if (subject.Length > 0) any |= book.Note(subject, heard);
            else foreach (var name in AtlasBook.NamesIn(named, people.Keys)) any |= book.Note(name, heard);
            foreach (var place in AtlasBook.NamesIn(named, places.Keys)) any |= book.Note("@" + place, heard);
            if (data is not null)
            {
                bool translated = !ReferenceEquals(named, b.Text) && named != b.Text.Trim();
                foreach (var fname in AtlasBook.NamesIn(b.Text, data.Factions.Select(x => x.Name).Where(n => n.Length >= 5)))
                    any |= book.Note("#" + fname, heard);
                if (translated)
                    foreach (var fname in AtlasBook.NamesIn(named, data.Factions.Select(x => x.BaseName).Where(n => n.Length >= 5)))
                        if (data.Factions.FirstOrDefault(x => x.BaseName == fname) is { } them) any |= book.Note("#" + them.Name, heard);
            }
            if (any) Notices.AtlasUpdated();
            if (any && LwMod.Settings.LogChanges) LwMod.Log($"atlas: heard at {where}: {heard.Text}");
        }
        if (lastSeen.Count > 400)
            foreach (var k in lastSeen.Where(p => world.GameHours - p.Value > 1).Select(p => p.Key).ToList()) lastSeen.Remove(k);
    }

    void Look(World world, List<(float X, float Z)> players)
    {
        // a town a squad member stands in counts as visited (Meitou's own "explored" flag is not set just by walking in), kept in LwCore
        var core = LwState.For(world).Core;
        foreach (var (px, pz) in players)
            if (TownAt(new Vector3(px, 0, pz)) is { } here && core.Get("@visited " + here) == 0) core.Set("@visited " + here, 1);
        var chars = world.Characters;
        foreach (var (name, p) in people)
        {
            if (p.Id is null || world.Uniques.Find(p.Id) is not { } u || u.Handle.IsNone || !chars.TryResolveNext(u.Handle, out int s)) continue;
            var at = chars.Next[s].Position;
            var near = Pursuit.Nearest(players, at.X, at.Z);
            if ((near.X - at.X) * (near.X - at.X) + (near.Z - at.Z) * (near.Z - at.Z) > Sight * Sight) continue;
            book.Saw(name, TownAt(at) ?? (p.Region is { Length: > 0 } r ? $"out in {r}" : "out in the wilds"), world.GameHours);
            if (book.Meet(name)) LwMod.Log($"atlas: the squad has seen {name}");
        }
    }

    string? TownAt(Vector3 at) => data is not null && data.TownAt(at) is >= 0 and var t && t < data.Sites.Count ? data.Sites[t].Town.Name : null;

    // The game counts someone who walked into a town as in it until they're half its radius past the edge (AiSystem.StayReach), and mods put
    // halls out there: what was said in Guild & Quests' hall at Admag was kept as heard "on the road" (#4042's log).
    const float StayReach = 1.5f;

    internal static string? HeardAt(PopulationData? data, Vector3 at)
    {
        if (data is null) return null;
        if (data.TownAt(at) is >= 0 and var t && t < data.Sites.Count) return data.Sites[t].Town.Name;
        string? found = null;
        float best = float.MaxValue;
        foreach (var site in data.Sites)
        {
            float r = site.Town.Radius * StayReach, dx = site.Position.X - at.X, dz = site.Position.Z - at.Z, d = dx * dx + dz * dz;
            if (d <= r * r && d < best) (found, best) = (site.Town.Name, d);
        }
        return found;
    }

    // ---- the window's marks: pins and what the player has read, kept in the save (LwCore) ----

    const string PinKey = "@atlas pin ", SeenKey = "@atlas seen ", Baseline = "@atlas baseline";
    const float Near = 30_000;        // 3 km: "near you" on the Atlas
    LwCore? marksCore;
    readonly HashSet<string> pins = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> seen = new(StringComparer.Ordinal);

    void LoadMarks(World world)
    {
        // the registered state's store (saved with the game); before the main system registers one, a store of our own for now
        var core = LwState.RegisteredIn(world)?.Core ?? marksCore ?? new LwCore();
        if (ReferenceEquals(core, marksCore)) return;
        marksCore = core;
        pins.Clear();
        seen.Clear();
        foreach (var (name, value) in core.Ordered())
        {
            if (name.StartsWith(PinKey, StringComparison.Ordinal) && value != 0) pins.Add(name[PinKey.Length..]);
            else if (name.StartsWith(SeenKey, StringComparison.Ordinal)) seen[name[SeenKey.Length..]] = value;
        }
        PublishMarks();
    }

    /// <summary>Takes the window's asks (RecordHost.AtlasAsks); whether there were any.</summary>
    bool Asks(World world)
    {
        LoadMarks(world);
        bool any = false;
        while (RecordHost.AtlasAsks.TryDequeue(out var ask))
        {
            any = true;
            switch (ask.Ask)
            {
                case "pin":
                    bool on = pins.Add(ask.Key) || !pins.Remove(ask.Key);
                    marksCore!.Set(PinKey + ask.Key, on ? 1 : 0);
                    break;
                case "seen":
                    MarkRead(ask.Key, ask.Value);
                    break;
                case "seen-all":
                    var pages = RecordHost.AtlasPages;
                    foreach (var (key, label) in RecordView.Links(RecordHost.AtlasList)) MarkRead(key, RecordView.Fingerprint(label, pages.GetValueOrDefault(key)));
                    break;
            }
        }
        return any;
    }

    void MarkRead(string key, int fingerprint)
    {
        if (seen.TryGetValue(key, out int was) && was == fingerprint) return;
        seen[key] = fingerprint;
        marksCore!.Set(SeenKey + key, fingerprint);
    }

    void PublishMarks()
    {
        RecordHost.AtlasPins = new HashSet<string>(pins, StringComparer.Ordinal);
        RecordHost.AtlasSeen = marksCore?.Get(Baseline) == 1 ? new Dictionary<string, int>(seen, StringComparer.Ordinal) : null;
    }

    /// <summary>A save's first Atlas: what is in it now counts as read, so the first look is not a page of "new".</summary>
    void FirstLook(List<string> list, Dictionary<string, string> pages)
    {
        if (marksCore is null || marksCore.Get(Baseline) == 1) return;
        foreach (var (key, label) in RecordView.Links(string.Join("\n", list))) MarkRead(key, RecordView.Fingerprint(label, pages.GetValueOrDefault(key)));
        marksCore.Set(Baseline, 1);
        PublishMarks();
    }

    /// <summary>The towns within <see cref="Near"/> of a squad member.</summary>
    HashSet<string> NearTowns(List<(float X, float Z)> players)
    {
        var towns = new HashSet<string>(StringComparer.Ordinal);
        if (data is null) return towns;
        foreach (var site in data.Sites)
            foreach (var (px, pz) in players)
            {
                float dx = site.Position.X - px, dz = site.Position.Z - pz;
                if (dx * dx + dz * dz > Near * Near) continue;
                towns.Add(EnglishNames.Town(site.Town.Name));
                break;
            }
        return towns;
    }

    static bool Close(List<(float X, float Z)> players, float x, float z) =>
        players.Any(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) <= Near * Near);

    // ---- what the squad knows of places ----

    /// <summary>Town name -> 1 on the map, 2 visited (the best of its sites).</summary>
    Dictionary<string, int> Known(World world)
    {
        knownScratch.Clear();
        if (data is null) return knownScratch;
        EnsurePopulationCache();
        var towns = world.Player.Towns;
        var names = siteTownNames!;
        int limit = Math.Min(towns.Length, data.Sites.Count);
        for (int i = 0; i < limit; i++)
        {
            int k = (towns[i] & TownKnowledge.Explored) != 0 ? 2 : (towns[i] & TownKnowledge.Discovered) != 0 ? 1 : 0;
            if (k == 0) continue;
            string n = names[i];
            if (!knownScratch.TryGetValue(n, out int was) || k > was) knownScratch[n] = k;
        }
        var core = LwState.For(world).Core;
        var visitedKeys = siteVisitedKeys!;
        for (int i = 0; i < data.Sites.Count; i++)
        {
            string n = names[i];
            if (knownScratch.TryGetValue(n, out int was) && was < 2 && core.Get(visitedKeys[i]) == 1)
                knownScratch[n] = 2;
        }
        return knownScratch;
    }

    static bool SameDictionary(Dictionary<string, string> next, IReadOnlyDictionary<string, string> prev)
    {
        if (next.Count != prev.Count) return false;
        foreach (var (key, value) in next)
            if (!prev.TryGetValue(key, out var old) || !string.Equals(old, value, StringComparison.Ordinal)) return false;
        return true;
    }

    static bool SameSet(HashSet<string> next, IReadOnlySet<string> prev) => next.Count == prev.Count && prev.IsSupersetOf(next);

    static bool SameLines(List<string> next, List<string> prev)
    {
        if (next.Count != prev.Count) return false;
        for (int i = 0; i < next.Count; i++)
            if (!string.Equals(next[i], prev[i], StringComparison.Ordinal)) return false;
        return true;
    }

    // ---- the pages ----

    void Publish(World world, bool refreshDetails)
    {
        if (!Equals(pageCulture, CultureInfo.CurrentCulture))
        {
            personPages.Clear();
            pageCulture = CultureInfo.CurrentCulture;
        }

        // Ownership can change at any time. Share the lookup within this publication.
        ownersScratch.Clear();
        EnsurePopulationCache();
        string? PublishedOwner(string town)
        {
            if (!ownersScratch.TryGetValue(town, out var owner)) ownersScratch[town] = owner = OwnerFromCache(town);
            return owner;
        }

        bool leadersBuilt = false;
        List<(string Name, string Owner)> Leaders()
        {
            if (leadersBuilt) return leadersScratch;
            leadersBuilt = true;
            leadersScratch.Clear();
            foreach (var (name, person) in people)
                if (person.Place is { } place && places.ContainsKey(place) && PublishedOwner(place) is { } owner)
                    leadersScratch.Add((name, owner));
            return leadersScratch;
        }

        var known = Known(world);
        pagesScratch.Clear();
        portraitsScratch.Clear();
        Dictionary<string, CharacterId>? liveFaces = AtlasLiveFaces.Enabled ? new(StringComparer.Ordinal) : null;
        listScratch.Clear();

        ownersNamed.Clear();
        bool goneBuilt = false;                          // worked out once a publication, not once a page

        bool ReusePage(string key)
        {
            if (refreshDetails || !lastPages.TryGetValue(key, out var text)) return false;
            pagesScratch[key] = text;
            return true;
        }

        placeRowsScratch.Clear();
        foreach (var entry in places)
            if (known.ContainsKey(entry.Key) || book.CountOf("@" + entry.Key) > 0)
                placeRowsScratch.Add(entry);
        placeRowsScratch.Sort((a, b) =>
        {
            int byRegion = string.Compare(a.Value.Region, b.Value.Region, StringComparison.Ordinal);
            return byRegion != 0 ? byRegion : string.Compare(a.Key, b.Key, StringComparison.Ordinal);
        });
        listScratch.Add("-- Places --");
        if (placeRowsScratch.Count == 0) listScratch.Add("No places yet.");
        foreach (var (name, p) in placeRowsScratch)
        {
            int k = known.GetValueOrDefault(name);
            listScratch.Add($"@@p:{name}|{name}  ({(k == 2 ? "visited" : k == 1 ? "on your map" : "only heard of")}, {p.Region})");
            string pageKey = "p:" + name;
            if (!ReusePage(pageKey))
            {
                if (!goneBuilt) { FillGone(world, goneScratch); goneBuilt = true; }
                pagesScratch[pageKey] = string.Join("\n", PlacePage(world, name, p, k, goneScratch, (!LwMod.Settings.TownHandovers || !TownSwitchWatch.Available) ? PublishedOwner(name) : null));
            }
        }

        if (OutpostMemories.For(world) is { HasRecordedOutposts: true } outposts)
        {
            listScratch.Add("");
            listScratch.Add("-- Outposts --");
            foreach (var (key, name, page) in outposts.AtlasRows(LwDeeds.For(world)?.Record))
            {
                listScratch.Add($"@@o:{key}|{name}");
                string pageKey = "o:" + key;
                // the heading and accent line the place pages have: the page's own first line is the name, the second blank
                if (!ReusePage(pageKey)) pagesScratch[pageKey] = string.Join("\n", [$"-- {name} --", "!!" + outposts.AtlasEpithet(key), .. page.Skip(2)]);
            }
        }

        if (PrisonerCases.For(world)?.AtlasRows().ToList() is { Count: > 0 } custody)
        {
            listScratch.Add("");
            listScratch.Add("-- Prisoners --");
            foreach (var (key, name, page) in custody)
            {
                listScratch.Add($"@@c:{key}|{name}");
                string pageKey = "c:" + key;
                if (!ReusePage(pageKey)) pagesScratch[pageKey] = page;
            }
        }

        if (NewsSystem.For(world)?.TownHistory().OrderBy(t => t.Name, StringComparer.Ordinal).ToList() is { Count: > 0 } handovers)
        {
            listScratch.Add("");
            listScratch.Add("-- Town handovers --");
            foreach (var (node, name, history) in handovers)
            {
                listScratch.Add($"@@h:{node}|{name}");
                string pageKey = "h:" + node;
                if (!ReusePage(pageKey)) pagesScratch[pageKey] = string.Join("\n", history.Prepend(name));
            }
        }

        bool trackPlaces = TrackPlaces;
        // Fetch news rows once per publication for both People visibility and the News section.
        newsRowsScratch.Clear();
        if (NewsSystem.For(world)?.AtlasRows() is { } newsSource)
            newsRowsScratch.AddRange(newsSource);
        personRowsScratch.Clear();
        foreach (var (name, value) in people)
        {
            bool namedInNews = false;
            for (int i = 0; i < newsRowsScratch.Count; i++)
                if (AtlasBook.NamedIn(newsRowsScratch[i].Row, name)) { namedInNews = true; break; }
            int level = book.Level(name, value,
                namedInNews ||
                value.Place is { } pl && known.ContainsKey(pl) ||
                trackPlaces && value.Outlaw && book.Position("camp:" + name, name) is not null);
            if (level > 0) personRowsScratch.Add((name, value, level));
        }
        personRowsScratch.Sort((a, b) =>
        {
            int byOutlaw = a.Value.Outlaw.CompareTo(b.Value.Outlaw);
            return byOutlaw != 0 ? byOutlaw : string.Compare(a.Key, b.Key, StringComparison.Ordinal);
        });
        // rivals (Rivals.cs): the people who have a grudge against the squad, first
        if (RivalsSystem.For(world) is { } rivals && rivals.AtlasRows(trackPlaces ? book : null, world.GameHours, LwDeeds.For(world)?.Record).ToList() is { Count: > 0 } rivalRows)
        {
            listScratch.Add("");
            listScratch.Add("-- Rivals --");
            foreach (var (rn, row, page) in rivalRows)
            {
                listScratch.Add($"@@r:{rn}|{row}");
                string pageKey = "r:" + rn;
                pagesScratch[pageKey] = string.Join("\n", page);
                if (liveFaces is not null && rivals.AtlasPortrait(world, rn) is { } rivalActor)
                    liveFaces[pageKey] = rivalActor;
            }
        }
        if (KindnessWatch.Enabled && LwDeeds.For(world)?.Kindness is { People.Count: > 0 } kindness)
        {
            listScratch.Add("");
            listScratch.Add("-- People who owe you --");
            foreach (var (key, row, page) in KindnessPages(kindness))
            {
                listScratch.Add(row);
                pagesScratch[key] = page;
            }
        }
        // news from other mods (News.cs): what the squad has heard happen in the world
        if (newsRowsScratch.Count > 0)
        {
            listScratch.Add("");
            listScratch.Add("-- News --");
            for (int i = 0; i < newsRowsScratch.Count; i++)
            {
                var (id, row, page) = newsRowsScratch[i];
                listScratch.Add($"@@n:{id}|{row}");
                string pageKey = "n:" + id;
                if (!ReusePage(pageKey)) pagesScratch[pageKey] = string.Join("\n", page);
            }
        }
        listScratch.Add("");
        listScratch.Add("-- People --");
        if (personRowsScratch.Count == 0) listScratch.Add("Nobody of note yet.");
        foreach (var (name, p, level) in personRowsScratch)
        {
            string label = level == 1 ? "someone talked about" : p.Epithet;
            string fate = Fate(world, name, p, level);
            listScratch.Add($"@@w:{name}|{(level == 1 ? "? " : "")}{name}, {label}{fate}");
            string pageKey = "w:" + name;
            var camp = trackPlaces && p.Outlaw ? book.Position("camp:" + name, name) : null;
            if (camp is not null || !ReusePage(pageKey)) pagesScratch[pageKey] = PersonText(world, name, p, level, known, fate, camp?.Line(world.GameHours));
            if (level >= 2 && p.Id is { Length: > 0 } rid)
            {
                portraitsScratch[pageKey] = rid;
                if (liveFaces is not null && world.Uniques.Find(rid) is { Handle: var actor } &&
                    AtlasLiveFaces.Living(world, actor, rid) is { } living)
                    liveFaces[pageKey] = living;
            }
        }
        // factions the player has met: how they stand with the squad, their wars, what they think of its titles, the towns that remember it
        if (data is not null && world.Player.Faction >= 0)
        {
            var met = world.Player.KnownFactions.Where(f => f >= 0 && f < data.Factions.Count && f != world.Player.Faction)
                .Select(f => (Index: f, Name: data.Factions[f].Name)).Where(f => f.Name.Length > 0).OrderBy(f => f.Name, StringComparer.Ordinal)
                .DistinctBy(f => f.Name, StringComparer.Ordinal).ToList(); // one row per name: several factions are called "Drifters"
            if (met.Count > 0)
            {
                listScratch.Add("");
                listScratch.Add("-- Factions --");
                foreach (var (f, fname) in met)
                {
                    float rel = data.Relations.Get(world.Player.Faction, f);
                    listScratch.Add($"@@f:{fname}|{fname}  ({Standing(rel)})");
                    string pageKey = "f:" + fname;
                    if (!ReusePage(pageKey)) pagesScratch[pageKey] = string.Join("\n", FactionPage(world, f, fname, rel, met, Leaders()));
                }
            }
        }
        // near the squad: places within 3 km of the member the camera is on (every member where Meitou does not report the camera),
        // and the people found there or camped there
        var squadAt = CameraWatch.Focus(Pursuit.Players(world), CameraWatch.Target);
        var nearTowns = NearTowns(squadAt);
        nearScratch.Clear();
        foreach (var name in nearTowns) nearScratch.Add("p:" + name);
        foreach (var (name, p, _) in personRowsScratch)
            if (p.Place is { } at && nearTowns.Contains(at) ||
                book.Position("camp:" + name, name) is { } camp && Close(squadAt, camp.X, camp.Z)) nearScratch.Add("w:" + name);
        if (!ReferenceEquals(RecordHost.AtlasNear, lastNear) || !SameSet(nearScratch, lastNear))
            lastNear = RecordHost.AtlasNear = new HashSet<string>(nearScratch, StringComparer.Ordinal);
        FirstLook(listScratch, pagesScratch);
        if (!ReferenceEquals(RecordHost.AtlasList, lastListText) || !SameLines(listScratch, lastList))
        {
            lastList.Clear();
            lastList.AddRange(listScratch);
            lastListText = RecordHost.AtlasList = string.Join("\n", listScratch);
        }
        if (!ReferenceEquals(RecordHost.AtlasPages, lastPages) || !SameDictionary(pagesScratch, lastPages))
            lastPages = RecordHost.AtlasPages = new Dictionary<string, string>(pagesScratch, StringComparer.Ordinal);
        if (!ReferenceEquals(RecordHost.AtlasPortraits, lastPortraits) || !SameDictionary(portraitsScratch, lastPortraits))
            lastPortraits = RecordHost.AtlasPortraits = new Dictionary<string, string>(portraitsScratch, StringComparer.Ordinal);
        AtlasLiveFaces.Publish(liveFaces);
    }

    List<(string Key, string Row, string Page)> KindnessPages(KindnessBook book)
    {
        if (ReferenceEquals(kindnessBook, book) && kindnessRevision == book.PresentationRevision) return kindnessRows;
        kindnessBook = book;
        kindnessRevision = book.PresentationRevision;
        kindnessRows.Clear();
        for (int i = 0; i < book.People.Count; i++)
        {
            var memory = book.People[i];
            var home = book.Home(memory.Actor);
            string key = FormattableString.Invariant($"kindness:{memory.Actor}");
            string row = $"@@{key}|{memory.Name}{(home is null ? "" : $" ({home.Place})")}";
            string status = home is null ? "You don't know where they settled."
                : book.HasReunited(memory.Actor) ? $"You met again in {home.Place}."
                : $"Last known around {home.Place}.";
            kindnessRows.Add((key, row, $"-- {memory.Name} --\n{memory.Name}, {KindnessWatch.What(memory)}.\n{status}"));
        }
        return kindnessRows;
    }

    static string Cap(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;

    /// <summary>The people who are dead or in chains.</summary>
    void FillGone(World world, List<string> target)
    {
        target.Clear();
        foreach (var (name, person) in people)
            if (Fate(world, name, person, 2).Length > 0) target.Add(name);
    }

    /// <summary>The factions each "Held by ..." sentence names, kept for one publication (it is asked for every person on every faction's page).</summary>
    readonly Dictionary<string, List<string>> ownersNamed = new(StringComparer.Ordinal);

    List<string> FactionsIn(string owner)
    {
        if (ownersNamed.TryGetValue(owner, out var named)) return named;
        EnsurePopulationCache();
        return ownersNamed[owner] = AtlasBook.NamesIn(owner, factionNames!);
    }

    IEnumerable<string> PlacePage(World world, string name, AtlasPlace p, int k, List<string> gone, string? owner)
    {
        yield return $"-- {name} --";
        yield return $"{Cap(p.Region)}. {(k == 2 ? "You have been there." : k == 1 ? "On your map; you have not been there yet." : "You have only heard of it.")}";
        if (AtlasText.WithoutTheGone(p.Known, gone) is { Length: > 0 } known) yield return known;
        if (owner is not null) yield return owner;
        if (k == 2)
            foreach (var line in p.Explored ?? [])
                if (AtlasText.WithoutTheGone(line, gone) is { Length: > 0 } still) yield return still;
        if (k == 2 && LandmarkLink.Line(data, name) is { } places) yield return places;   // with Landmark Banners installed
        var here = peopleByPlace[name];
        if (k == 2 && here.Any())
        {
            yield return "";
            yield return "-- Who is there --";
            foreach (var (pn, pp) in here)
                if (book.MayName(pn, pp)) yield return $"{pn}, {pp.Epithet}{Fate(world, pn, pp, 2)}";
        }
        if (LwDeeds.For(world) is { } deeds)
        {
            var mine = new List<string>();
            double heat = deeds.Heat.Here(name);
            if (heat >= 1) mine.Add(heat >= 24 ? "They want your squad dead here." : heat >= 12 ? "Your squad is wanted here." : "They remember your squad's trouble here.");
            foreach (var f in deeds.Record.FallenMembers.Where(f => f.Place == name))
                mine.Add($"{deeds.Record.Display(f.Name)} fell here, day {GameDay.FromHours(f.Hours)}.");
            foreach (var (m, rec) in deeds.Record.Members)
                foreach (var sc in rec.Scars.Where(x => x.Town == name).DistinctBy(x => x.Kind == "down" ? "down" : $"{x.Kind} {x.Hours}"))
                    mine.Add($"{deeds.Record.Display(m)} {(sc.Kind == "arm" ? "lost an arm" : sc.Kind == "leg" ? "lost a leg" : rec.Scars.Count(x => x.Kind == "down" && x.Town == name) >= 3 ? "was knocked down more than once" : "was knocked down")} here.");
            if (mine.Count > 0)
            {
                yield return "";
                yield return "-- Your squad here --";
                foreach (var l in mine.Distinct()) yield return l;
            }
        }
        foreach (var l in HeardLines("@" + name)) yield return l;
    }

    /// <summary>
    /// Who holds the town now (live: a takeover, a ruin or a revival swaps the town's record, KUO's or the game's own), what it was before,
    /// and its state when the swap says (an override's editor label: destroyed, half destroyed, malnourished, prosperous, takeover).
    /// </summary>
    string? Owner(string town)
    {
        EnsurePopulationCache();
        return OwnerFromCache(town);
    }

    string? OwnerFromCache(string town)
    {
        if (data is null) return null;
        if (!ownerSiteCache.TryGetValue(town, out int site))
        {
            site = -1;
            for (int s = 0; s < data.Sites.Count; s++) if (TownHeatSite.Named(data.Sites[s], town)) { site = s; break; }
            ownerSiteCache[town] = site;
        }
        if (site < 0) return null;
        string Name(int f) => f >= 0 && f < data.Factions.Count ? data.Factions[f].Name : "";
        string now = site < data.SiteFactions.Count ? Name(data.SiteFactions[site]) : "";
        string was = data.Sites[site].Record.Faction is { } fid ? Name(data.FactionIndex(fid)) : "";
        string label = (data.Sites[site].Replacement?.Name ?? "").ToLowerInvariant();
        string state = label.Contains("half destroyed") ? " It is half in ruins."
            : label.Contains("destroyed") ? " It lies in ruins."
            : label.Contains("malnourished") ? " Its people are going hungry."
            : label.Contains("prosperous") ? " It is doing well."
            : "";
        if (now.Length == 0) return state.Length > 0 ? state.Trim() : null;
        return (was.Length > 0 && was != now ? $"Held by {now} now; it was {was}'s." : $"Held by {now}.") + state;
    }

    static string Standing(float rel) => rel >= 50 ? "allies" : rel >= 20 ? "friendly" : rel > -20 ? "neutral" : rel > WorldKinds.HostileRelation ? "unfriendly" : "at war with you";

    /// <summary>
    /// The faction's own title for the squad, from its record's rank strings (the game's display data, which nothing in the game reads): while
    /// hostile (-30 or worse), its negative ranks by how hostile ("Heathen" ... "The Devil" for the Holy Nation); otherwise the rank the player
    /// has earned there (contracts raise it), rank 1 and up ("Approved Trader" ... "Hero of Light"). Null when the faction has no titles or
    /// the player has no rank there yet.
    /// </summary>
    string? RankTitle(int f, float rel)
    {
        if (data is null || f < 0 || f >= data.Factions.Count || data.Db.Find(data.Factions[f].Id) is not { } rec) return null;
        string Count(string prefix, out int n)
        {
            n = 0;
            while (n < 20 && rec.GetString($"{prefix}{n}").Length > 0) n++;
            return prefix;
        }
        if (rel <= -30)
        {
            string pre = Count("negative rank", out int neg);
            if (neg == 0) return null;
            int tier = Math.Clamp((int)((-rel - 30) / 70f * neg), 0, neg - 1);
            return rec.GetString($"{pre}{tier}");
        }
        int rank = data.Relations.Rank(f);
        string p = Count("rank", out int pos);
        return rank <= 0 || pos == 0 ? null : rec.GetString($"{p}{Math.Min(rank, pos - 1)}");
    }

    IEnumerable<string> FactionPage(World world, int f, string name, float rel, List<(int Index, string Name)> met,
        List<(string Name, string Owner)> peopleWithOwner)
    {
        var rest = FactionDetails(world, f, name, rel, met, peopleWithOwner).ToList();
        return FactionPageLines(name, rel, rest, factionLore.GetValueOrDefault(EnglishNames.Faction(name)));
    }

    /// <summary>The page: heading, standing, then what else is known; a page with nothing else gets the faction's line of lore.</summary>
    internal static IEnumerable<string> FactionPageLines(string name, float rel, List<string> rest, string? lore)
    {
        yield return $"-- {name} --";
        yield return $"With your squad: {Standing(rel)} ({rel:0}).";
        if (rest.Count == 0 && !string.IsNullOrWhiteSpace(lore)) yield return lore;
        foreach (var line in rest) yield return line;
    }

    IEnumerable<string> FactionDetails(World world, int f, string name, float rel, List<(int Index, string Name)> met,
        List<(string Name, string Owner)> peopleWithOwner)
    {
        if (RankTitle(f, rel) is { } title) yield return rel <= -30 ? $"To them you are: {title}." : $"Your rank with them: {title}.";
        var wars = met.Where(o => o.Index != f && data!.Relations.Get(f, o.Index) <= -50).Select(o => o.Name).ToList();
        if (wars.Count > 0) yield return "At war with: " + string.Join(", ", wars) + ".";
        if (LwMod.TitleViews.TryGetValue(EnglishNames.Faction(name), out var views))
        {
            if (views.GetValueOrDefault("admires") is { Count: > 0 } a) yield return "They admire: " + string.Join(", ", a) + ".";
            if (views.GetValueOrDefault("fears") is { Count: > 0 } fe) yield return "They fear: " + string.Join(", ", fe) + ".";
            if (views.GetValueOrDefault("despises") is { Count: > 0 } d) yield return "They despise: " + string.Join(", ", d) + ".";
        }
        if (LwDeeds.For(world) is { } deeds)
        {
            var hot = deeds.Heat.All().Where(h => h.Faction == name && deeds.Heat.Here(h.Town) >= 1).Select(h => h.Town).Distinct().ToList();
            if (hot.Count > 0) yield return "Towns of theirs that remember your squad's crimes: " + string.Join(", ", hot) + ".";
            if (LwMod.Settings.FallenLeaderStories)
                foreach (var line in LeaderStories.FactionLines(data, deeds.Record, name)) yield return line;
        }
        // The owner is a sentence ("Held by X now; it was Y's."): whole names, or the Holy Nation gets the Holy Nation Outlaws' people.
        var leaders = peopleWithOwner.Where(person => FactionsIn(person.Owner).Contains(name) && book.MayName(person.Name, people[person.Name]))
            .Select(person => Fate(world, person.Name, people[person.Name], 2) is { Length: > 2 } fate ? $"{person.Name} ({fate[2..]})" : person.Name)
            .Take(6).ToList();
        if (leaders.Count > 0) yield return "Their people of note you may know of: " + string.Join(", ", leaders) + ".";
        foreach (var l in HeardLines("#" + name)) yield return l;
    }

    readonly record struct PersonPageInputs(int Level, bool KnowsPlace, string Fate, string? Bounty,
        string? SeenPlace, double SeenDay, int HeardCount, string? Camp);

    string PersonText(World world, string name, AtlasPerson person, int level, Dictionary<string, int> known, string fate, string? camp)
    {
        var sighting = level == 3 ? book.LastSeen(name) : null;
        var inputs = new PersonPageInputs(level, person.Place is { } place && known.ContainsKey(place), fate,
            level > 1 ? Bounty(world, person) : null, sighting?.Place, GameDay.FromHours(sighting?.Hours ?? 0), book.CountOf(name), camp);
        if (personPages.TryGetValue(name, out var cached) && cached.Inputs == inputs) return cached.Text;
        string text = string.Join("\n", PersonPage(name, person, inputs, sighting));
        personPages[name] = (inputs, text);
        return text;
    }

    IEnumerable<string> PersonPage(string name, AtlasPerson p, PersonPageInputs inputs, Heard? sighting)
    {
        int level = inputs.Level;
        if (level == 1)
        {
            yield return "-- Someone talked about --";
            yield return $"{name}.";
            yield return p.Vague ?? "Nobody says where.";
            foreach (var l in HeardLines(name)) yield return l;
            yield break;
        }
        yield return $"-- {name}, {p.Epithet} --";
        yield return p.About;
        string where = p.Place is { } pl ? (inputs.KnowsPlace ? $"Found at {pl}" + (p.Region is { Length: > 0 } r ? $", {r}." : ".") : $"Somewhere in {places.GetValueOrDefault(pl)?.Region ?? "the wastes"}.")
            : $"Seen in {p.Region ?? "the wastes"}.";
        if (p.Outlaw) where = p.Cave ? $"Lives in a cave somewhere in {p.Region}." : $"Roams {p.Region}.";
        yield return where;
        if (inputs.Camp is not null) yield return inputs.Camp;
        if (inputs.Fate.Length > 0) yield return "Now:" + inputs.Fate.TrimStart(',') + ".";
        if (inputs.Bounty is { } b) yield return b;
        if (p.WantedFor is { Length: > 0 } w) yield return w;
        if (level == 3)
            yield return sighting is { } ls ? $"Last seen by your squad: {AtlasBook.When(ls)}." : "Your squad has met them.";
        foreach (var l in HeardLines(name)) yield return l;
    }

    IEnumerable<string> HeardLines(string key)
    {
        var heard = book.Of(key);
        if (heard.Count == 0) yield break;
        yield return "";
        yield return "-- What you have heard --";
        for (int i = heard.Count - 1; i >= 0; i--) yield return $"\"{heard[i].Text}\" ({AtlasBook.When(heard[i])})";
    }

    /// <summary>", dead" / ", killed by your squad" / ", in chains" / ", taken by your squad, in chains" when the game says so (and the squad would know).</summary>
    string Fate(World world, string name, AtlasPerson p, int level)
    {
        if (p.Id is null || level < 2) return "";
        var state = world.Uniques.StateOf(p.Id);
        if (state == UniqueState.Dead)
            return LwDeeds.For(world)?.Record.NamedDead.Any(dead => dead == name || EnglishNames.Person(dead) == name) == true ? ", killed by your squad" : ", dead";
        if (!HeldTruth.Held(world, p.Id))
            return p.Outlaw && OutlawCampsSystem.For(world)?.InChains(p.Id) == true ? ", in chains" : "";
        // the game marks a capture by the player's side (a hand-in at a police desk, or the squad's own cage): say who did it
        return world.Uniques.Find(p.Id)?.Player == true ? ", taken by your squad, in chains" : ", in chains";
    }

    /// <summary>The price on their head: the live bounty when they are near, else the posters' amount.</summary>
    string? Bounty(World world, AtlasPerson p)
    {
        if (p.Id is null || !HeldTruth.AtLarge(world, p.Id) ||
            p.Outlaw && OutlawCampsSystem.For(world)?.InChains(p.Id) == true) return null;
        var chars = world.Characters;
        if (world.Uniques.Find(p.Id) is { } u && !u.Handle.IsNone && chars.TryResolveNext(u.Handle, out int s) && chars.Cold(s) is { Bounties: { } ledger })
        {
            var open = ledger.Entries.Where(e => !e.Claimed && e.Amount > 0).ToList();
            if (open.Count > 0) return $"Bounty: {open.Max(e => e.Amount)} cats ({string.Join(", ", open.Select(e => e.FactionName).Distinct())}).";
        }
        int amount = data?.Db.Find(p.Id)?.GetInt("bounty amount") ?? 0;
        return amount > 0 ? $"Bounty on the posters: {amount} cats." : null;
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        book.Write(w);
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        book.Read(r);
        personPages.Clear();
        lastPages = EmptyPages;
        lastPortraits = EmptyPages;
        lastNear = EmptyNear;
        lastList.Clear();
        lastListText = null;
    }

    public void Hash(ref StateHasher h) => h.Add(book.HashCount);

    sealed class MatcherCache
    {
        readonly object _gate = new();
        volatile AtlasMatcher? _matcher;
        volatile int _revision = -1;

        public AtlasMatcher Get(AtlasTable table)
        {
            int revision = LineLanguage.Revision;
            if (_matcher is { } ready && _revision == revision) return ready;
            lock (_gate)
            {
                if (_matcher is null || _revision != revision)
                {
                    _matcher = CreateMatcher(table);
                    _revision = revision;
                }
                return _matcher;
            }
        }
    }
}

/// <summary>The loaded game's gossip memory, keyed by lasting identity when available.</summary>
public static class GossipLink
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Meitou.Simulation.World, GossipMemory> memories = new();

    internal static bool DeliveryAvailable { get; set; }
    internal static bool Preview => DeliveryAvailable && LwMod.Settings.RumoursFitSpeaker;

    internal static void Queue(DialogueAct act)
    {
        OwnVoiceSystem.Spoke(act.World, act.Speaker, 0);        // a rumour counts as having their say (2.198)
        if (!Preview || act.Effect.Value is not ((int)RumourTopic.Road or (int)RumourTopic.Civic)) return;
        act.World.Defer(new HearRumour(act.Speaker, (RumourTopic)act.Effect.Value) { Tick = act.World.Tick + 1 });
    }

    public static GossipMemory For(Meitou.Simulation.World world) => memories.GetOrCreateValue(world);

    public static string Key(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) && world.Characters.Cold(s) is { } cold
            ? Key(who, cold.Name, LastingActors.Of(cold)) : who.ToString();

    internal static bool TryFormatKey(CharacterId who, CharacterCold cold, Span<char> buffer, out int written)
    {
        ulong lasting = LastingActors.Of(cold);
        if (lasting != 0)
        {
            const string prefix = "actor:";
            if (buffer.Length < prefix.Length) { written = 0; return false; }
            prefix.CopyTo(buffer);
            if (!lasting.TryFormat(buffer[prefix.Length..], out int numLen, provider: CultureInfo.InvariantCulture))
            {
                written = 0;
                return false;
            }
            written = prefix.Length + numLen;
            return true;
        }
        int pos = 0;
        if (who.IsNone)
        {
            const string none = "none";
            if (buffer.Length < none.Length) { written = 0; return false; }
            none.CopyTo(buffer);
            pos = none.Length;
        }
        else
        {
            if (!who.Slot.TryFormat(buffer, out int slotLen, provider: CultureInfo.InvariantCulture)) { written = 0; return false; }
            pos = slotLen;
            if (pos >= buffer.Length) { written = 0; return false; }
            buffer[pos++] = '.';
            if (!who.Generation.TryFormat(buffer[pos..], out int genLen, provider: CultureInfo.InvariantCulture)) { written = 0; return false; }
            pos += genLen;
        }
        if (pos + 1 + cold.Name.Length > buffer.Length) { written = 0; return false; }
        buffer[pos++] = '|';
        cold.Name.CopyTo(buffer[pos..]);
        written = pos + cold.Name.Length;
        return true;
    }

    internal static bool MayTell(World world, CharacterId who, double hours)
    {
        if (!memories.TryGetValue(world, out var memory) || !memory.HasSpeakers) return true;
        if (world.Characters.TryResolveNext(who, out int s) && world.Characters.Cold(s) is { } cold)
        {
            Span<char> buffer = stackalloc char[128];
            if (TryFormatKey(who, cold, buffer, out int written))
                return memory.MayTell(buffer[..written], hours);
            return memory.MayTell(Key(who, cold.Name, LastingActors.Of(cold)), hours);
        }
        Span<char> idBuf = stackalloc char[32];
        if (FormatCharacterId(who, idBuf, out int idLen))
            return memory.MayTell(idBuf[..idLen], hours);
        return memory.MayTell(who.ToString(), hours);
    }

    internal static bool FormatCharacterId(CharacterId who, Span<char> buffer, out int written)
    {
        if (who.IsNone)
        {
            const string none = "none";
            if (buffer.Length < none.Length) { written = 0; return false; }
            none.CopyTo(buffer);
            written = none.Length;
            return true;
        }
        if (!who.Slot.TryFormat(buffer, out int slotLen, provider: CultureInfo.InvariantCulture)) { written = 0; return false; }
        if (slotLen >= buffer.Length) { written = 0; return false; }
        buffer[slotLen] = '.';
        if (!who.Generation.TryFormat(buffer[(slotLen + 1)..], out int genLen, provider: CultureInfo.InvariantCulture)) { written = 0; return false; }
        written = slotLen + 1 + genLen;
        return true;
    }

    internal static void Remember(World world, CharacterId who, CharacterCold cold, string? town, string text, RumourTopic topic = RumourTopic.Any)
    {
        ulong lasting = LastingActors.Of(cold);
        // Give a lasting ID only to a speaker the squad actually heard. Dialogue checks only read it.
        if (lasting == 0) lasting = LastingActors.Grant(world, who);
        For(world).Told(Key(who, cold.Name, lasting), town, text, world.GameHours, topic);
    }

    internal static void Delivered(World world, Meitou.Simulation.Dialogue.DialogueSystem? dialogue, PopulationData? data,
        CharacterId speaker, RumourTopic topic)
    {
        if (dialogue is null) return;
        var characters = world.Characters;
        if (!characters.TryResolveNext(speaker, out int slot) || characters.Cold(slot) is not { IsPlayer: false, Animal: null } cold)
            return;
        var at = characters.Next[slot].Position;
        if (!InEarshot(world, at)) return;
        // 0.17 applies the effect before showing the bubble. Read it on the next tick.
        foreach (var bubble in dialogue.PublishSpeech())
        {
            if (bubble.Speaker != speaker || string.IsNullOrWhiteSpace(bubble.Text)) continue;
            string? town = AtlasSystem.HeardAt(data, at);
            Remember(world, speaker, cold, town, bubble.Text.Trim(), topic);
            return;
        }
    }

    internal static bool InEarshot(World world, Vector3 at)
    {
        var characters = world.Characters;
        var hot = characters.Next;
        for (int i = 0; i < hot.Length; i++)
        {
            if (!hot[i].Alive || characters.Cold(i) is not { IsPlayer: true, Animal: null, Medical: not { Dead: true } } member) continue;
            const float range = 500;  // the same 50 m as the Atlas's earshot
            float dx = hot[i].Position.X - at.X, dz = hot[i].Position.Z - at.Z;
            if (dx * dx + dz * dz <= range * range && !OtherModsPeople.Runs(world, member)) return true;
        }
        return false;
    }

    static string Key(CharacterId who, string name, ulong lasting) => lasting == 0
        ? $"{who}|{name}"
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"actor:{lasting}");
}
