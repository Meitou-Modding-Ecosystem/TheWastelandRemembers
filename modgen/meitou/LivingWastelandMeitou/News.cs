// News from other mods (Meitou Worldbuilding issue #23; WastelandApi.Report). Another mod reports what happened (a town fell, a siege began,
// a caravan was lost); the world then talks about it the way it talks about the squad's own deeds:
// * townsfolk and bar patrons near the place say it (three news slots: word swaps /LWNEWS_k/ carry the text, a condition per slot lets
//   only speakers within the "Outlaw news range" of the place say it; content/news.json, gossip slider and town criers included);
// * when the squad first comes within that range, it has heard: a line in History, a Recap moment, the Atlas's News section, and for
//   weighty news a message;
// * the same news reported twice (by two mods, or one mod twice) is one piece of news (NewsBoard).
using System.Numerics;
using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed record NewsTable(List<int> Codes, List<string> Tokens);

public sealed class NewsSystem(PopulationData? data) : ITickSystem, IModSaveData, IStateHashed
{
    public const int PostAtWeight = 60;          // news this weighty is also posted as a message when the squad hears it
    const int PassEvery = 60;
    public static List<string> Tokens = [];

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, NewsSystem> byWorld = new();
    public static NewsSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;
    internal static NewsSystem? Latest;

    readonly NewsBoard board = new();

    /// <summary>Test reports from the F10 menu (play-test builds): taken on the next pass, inside the tick.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<(string Kind, string Place)> TestReports = new();
    List<NewsItem> talked = [];
    readonly string?[] shown = new string?[NewsBoard.Slots];
    World? seen;
    NightlyHooks.AskSession? asks;
    readonly List<(CharacterId Who, CharacterId? Asker, long Due)> asking = [];           // questions put, their answers still to come
    readonly Dictionary<string, (int Times, double Hours)> asked = [];  // who was asked, how often in the last day (a load starts afresh)
    readonly AskMemory said = new();
    readonly Dictionary<(string Where, string Topic), double> topicTold = [];
    readonly BathhouseGuests bathhouse = new();
    readonly HashSet<int> hostileScratch = [];
    readonly HashSet<CharacterId> silentScratch = [];

    internal void BathhouseParty(World world, Meitou.Simulation.Factions.Platoon party, string change)
    {
        if (ReferenceEquals(seen, world) && asks is { Towns.Length: > 0 })
            bathhouse.Observe(party, change);
    }

    /// <summary>A report from another mod (WastelandApi.Report). False, with the reason logged, when it is not taken.</summary>
    public bool Report(string kind, string place, string faction, string text, int weight, string source)
    {
        if (!LwMod.Settings.OtherModsNews || seen is null || data is null) return false;
        if (SiteNamed(place) is not { } site)
        {
            LwMod.Log($"news: not taken from {source}: no town called \"{place}\"");
            return false;
        }
        return AcceptReport(site, place, kind, faction, text, weight, source);
    }

    public bool ReportAtNode(string node, string kind, string faction, string text, int weight, string source)
    {
        if (SiteOf(node) is not { } site) return false;
        // one band gave up and went home while the others stay: not broken yet
        if (kind.Trim().Equals("siege-broken", StringComparison.OrdinalIgnoreCase) && IsDustlife(source) && DustlifeLink.Besieged(node, now: true) == true)
        {
            LwMod.Log($"news: not taken from {source} ({kind}, {site.Town.Name}): others still besiege it");
            return false;
        }
        var culprit = CaravanCulprit(site, node, kind, faction, text, source);
        if (!AcceptReport(site, site.Town.Name, kind, faction, culprit is null ? text : CaravanRaidRules.Blame(text, culprit.Name), weight, source)) return false;
        if (culprit is not null) OutlawCampsSystem.BlameCaravan(seen!, culprit, site.Town.Name);
        return true;
    }

    /// <summary>F10 test: the news Supply Lines would send, for the nearest town on a raiding outlaw's ground that's out of the squad's sight.</summary>
    internal string TestCaravanRaid(World world)
    {
        if (!LwMod.Settings.CaravanCulprits || !LwMod.Settings.OtherModsNews) return "Turn on News of the world first.";
        if (data is null || !ReferenceEquals(seen, world) || OutlawCampsSystem.For(world) is not { } camps) return "The world isn't ready yet. Unpause and try again.";
        var players = Pursuit.Players(world);
        foreach (var site in data.Sites.Where(s => NodeOf(s).Length > 0 && TownHeatSite.Inhabited(s))
            .OrderBy(s => players.Count == 0 ? 0 : players.Min(p => Vector2.Distance(new(p.X, p.Z), new(s.Position.X, s.Position.Z)))))
        {
            var at = (site.Position.X, site.Position.Z);
            if (camps.CaravanCulprit(world, at, at, "") is not { } who) continue;
            string place = TownNames.Clean(site.Town.Name);
            return ReportAtNode(NodeOf(site), CaravanRaidRules.Kind, "", $"A supply caravan carrying food near {place} was raided (12 lost)", 55, CaravanRaidRules.Source)
                ? $"A caravan was raided near {place}, and {who.Name} gets the blame. Go there to hear it." : $"The news from {place} was not taken (see log.txt).";
        }
        return "No named outlaw is raiding near a town right now. Try again in a game day.";
    }

    // whose lot raided a Supply Lines caravan on the road from this town, when a named outlaw is raiding along it (CaravanRaids.cs)
    OutlawCampsSystem.Culprit? CaravanCulprit(TownSite site, string node, string kind, string faction, string text, string source)
    {
        if (!LwMod.Settings.CaravanCulprits || seen is not { } world || string.IsNullOrWhiteSpace(text) ||
            kind != CaravanRaidRules.Kind || source != CaravanRaidRules.Source || OutlawCampsSystem.For(world) is not { } camps) return null;
        var from = (site.Position.X, site.Position.Z);
        var to = SupplyLinesLink.RaidedRoadEnd(node) is { } end && SiteOf(end) is { } other ? (other.Position.X, other.Position.Z) : from;
        return camps.CaravanCulprit(world, from, to, faction);
    }

    bool AcceptReport(TownSite site, string place, string kind, string faction, string text, int weight, string source)
    {
        if (!LwMod.Settings.OtherModsNews || seen is not { } world || source.Trim() is NewsBoard.TownSource or PrisonerSource or OutlawCustodySource or NewsBoard.LeaderSource or MemorialSource or JailbreakSource) return false;
        var item = board.Accept(kind, place, faction, text, source, weight, world.GameHours, site.Position.X, site.Position.Z, out var why, NodeOf(site));
        if (item is null)
        {
            LwMod.Log($"news: not taken from {source} ({kind}, {place}): {why}");
            return false;
        }
        LwMod.Log($"news: {source} reports {item.Kind} at {item.Place}: \"{item.Text}\" (weight {item.Weight})");
        Refresh(world);
        return true;
    }

    /// <summary>The news the towns can talk about now, newer than <paramref name="sinceId"/>, oldest first (WastelandApi.News).</summary>
    internal IReadOnlyList<NewsItem> Live(long sinceId) =>
        seen is { } world ? board.Items.Where(n => n.Id > sinceId && Enabled(n) && NewsBoard.IsLive(n, world.GameHours)).OrderBy(n => n.Id).ToList() : [];

    const string OutpostSource = "TWR outpost history";
    const string PrisonerSource = "TWR prisoner cases";
    const string MemorialSource = "TWR memorial";
    const string JailbreakSource = "TWR jailbreak";
    const string OutlawCustodySource = "TWR outlaw custody";

    static bool Enabled(NewsItem item) => item.Source switch
    {
        NewsBoard.TownSource => LwMod.Settings.TownHandovers,
        OutpostSource => LwMod.Settings.RememberOutposts,
        PrisonerSource => LwMod.Settings.PrisonerCases,
        NewsBoard.LeaderSource => LwMod.Settings.FallenLeaderStories,
        OutlawCustodySource => true,
        MemorialSource => LwMod.Settings.MemorialTownTalk,
        JailbreakSource => LwMod.Settings.WitnessesRememberFaces,
        _ => LwMod.Settings.OtherModsNews,
    };

    /// <summary>A town's name, and the nearest other town's where several share it: the Fogmen taking two Hive Villages read as the same news twice
    /// (the test bench, 2026-12-23).</summary>
    internal static string Which(PopulationData data, TownSite town)
    {
        string name = town.Town.Name;
        var towns = data.Sites.Where(s => NodeOf(s).Length > 0).ToList();
        var shared = towns.CountBy(s => s.Town.Name).Where(n => n.Value > 1).Select(n => n.Key).ToHashSet();
        return shared.Contains(name) && towns.Where(s => !shared.Contains(s.Town.Name)).MinBy(s => Vector3.DistanceSquared(s.Position, town.Position)) is { } near
            ? $"{name} near {near.Town.Name}" : name;
    }

    internal void TownChanged(World world, int index, string? from)
    {
        if (!LwMod.Settings.TownHandovers || data is null || index < 0 || index >= data.Sites.Count || index >= data.SiteFactions.Count)
            return;
        var site = data.Sites[index];
        var oldOwner = from is null ? site.Record.Faction : data.Db.Find(from)?.GetReferences("faction").FirstOrDefault().TargetStringId;
        int current = data.SiteFactions[index];
        if (string.IsNullOrEmpty(oldOwner) || current < 0 || current >= data.Factions.Count || data.FactionIndex(oldOwner) == current)
            return;
        string node = NodeOf(site);
        if (node.Length == 0) return;
        string place = site.Town.Name, faction = data.Factions[current].Name;
        string line = $"{Which(data, site)} is held by {KeepsakeText.Faction(faction)} now.";
        if (board.Accept("town-fell", place, faction, line, NewsBoard.TownSource, 65, world.GameHours,
            site.Position.X, site.Position.Z, out _, node) is not null)
        {
            if (PlaytestLog.Enabled) PlaytestLog.Event(world, "town handover", node, "observed", $"{oldOwner} -> {data.Factions[current].Id}");
            LwMod.Log($"news: recorded a town handover at {node}");
        }
    }

    internal bool ReportOutpost(string key, string place, Vector3 at, string text)
    {
        if (!LwMod.Settings.RememberOutposts || seen is not { } world) return false;
        var report = board.Accept("first-defence:" + key, place, "", text, OutpostSource, 50,
            world.GameHours, at.X, at.Z, out _);
        if (report is null) return false;
        Refresh(world);
        return true;
    }

    internal void ReportPrisoner(string node, string place, int episode, string outcome, string text, int weight)
    {
        if (!LwMod.Settings.PrisonerCases || seen is not { } world || SiteOf(node) is not { } site) return;
        // from the outpost holding the captive when it is the squad's own (its name and spot), carried along the roads from the node
        var own = world.Buildings.Towns.FirstOrDefault(t => t.Owner == world.Player.Faction && t.Name == place);
        var at = own?.Position ?? site.Position;
        var report = board.Accept($"custody:{episode}:{outcome}", own?.Name ?? site.Town.Name, "", text, PrisonerSource, weight,
            world.GameHours, at.X, at.Z, out _, node);
        if (report is not null) Refresh(world);
    }

    internal void ReportOutlawCustody(World world, string record, Vector3 at, OutlawHold hold, string text)
    {
        int index = data?.TownAt(at) ?? -1;
        var site = data is not null && index >= 0 && index < data.Sites.Count && TownHeatSite.Inhabited(data.Sites[index])
            ? data.Sites[index] : null;
        string place = site?.Town.Name ?? "the roads";
        string where = site is null ? "on the road" : $"near {place}";
        // The held-state observer can report this before the news system's next pass refreshes its dialogue slots.
        board.Accept($"outlaw-custody:{record}:{hold}", place, "", $"{text} {where}", OutlawCustodySource, 65,
            world.GameHours, at.X, at.Z, out _, site is null ? "" : NodeOf(site));
    }

    internal bool ReportMemorial(World world, string key, string fallen, Vector3 at)
    {
        if (!LwMod.Settings.MemorialTownTalk || data is null || !ReferenceEquals(seen, world)) return false;
        TownSite? nearest = null;
        float best = float.PositiveInfinity;
        var from = new Vector2(at.X, at.Z);
        for (int i = 0; i < data.Sites.Count && i < data.SiteFactions.Count; i++)
        {
            var site = data.Sites[i];
            int owner = data.SiteFactions[i];
            if (site.Town.Type is not (TownType.Town or TownType.Village) || NodeOf(site).Length == 0 ||
                owner < 0 || owner == world.Player.Faction || owner >= data.Factions.Count ||
                !WorldKinds.CanShareNews(data.Factions[owner].Name, data.Factions[owner].Id))
                continue;
            float distance = Vector2.Distance(from, new Vector2(site.Position.X, site.Position.Z));
            if (distance >= best) continue;
            best = distance;
            nearest = site;
        }
        if (nearest is not { } town || !CampRules.InReach(best, Math.Max(1, LwMod.Settings.NewsReach))) return false;
        string place = town.Town.Name;
        string line = $"They've raised a stone for {fallen} near {TownNames.Clean(place)}.";
        var item = board.Accept("memorial:" + key, place, "", line, MemorialSource, 45,
            world.GameHours, town.Position.X, town.Position.Z, out _, NodeOf(town));
        if (item is null) return false;
        Refresh(world);
        LwMod.Log($"news: recorded a Memorial at {NodeOf(town)} for {fallen}");
        return true;
    }

    /// <summary>A squadmate broke out of the cells of a town (Jailbreaks.cs): the towns round about talk of it. History has it in its own words.</summary>
    internal void ReportJailbreak(World world, int index, string who, string text)
    {
        if (data is null || index < 0 || index >= data.Sites.Count) return;
        var site = data.Sites[index];
        if (board.Accept("jailbreak:" + who, site.Town.Name, "", text, JailbreakSource, 45, world.GameHours, site.Position.X, site.Position.Z,
                out _, NodeOf(site)) is not null) Refresh(world);
    }

    bool MemorialTalkHere(NewsItem item, Vector3 at)
    {
        if (item.Source != MemorialSource) return true;
        return data is not null && data.TownAt(at) is (>= 0 and var index) && index < data.Sites.Count &&
            NodeOf(data.Sites[index]) == item.Node;
    }

    internal void ReportLeader(World world, TownSite site, string record, bool captured, string faction, string text)
    {
        if (!LwMod.Settings.FallenLeaderStories) return;
        var item = board.Accept(LeaderStories.Kind(record, captured), site.Town.Name, faction, text, NewsBoard.LeaderSource, 85,
            world.GameHours, site.Position.X, site.Position.Z, out _, NodeOf(site));
        if (item is not null) Refresh(world);
    }

    static bool ConfirmedReport(NewsItem news, double now) =>
        Enabled(news) && !news.Heard && news.Source.Length > 0 && news.Source != "F10 test" &&
        news.Kind is ("town-fell" or "siege-broken" or "caravan-lost") &&
        news.Hours <= now && now - news.Hours < NewsBoard.LiveDays * 24;

    internal NewsItem? CourierReport(double now, int? id = null) =>
        board.Items.Where(news => ConfirmedReport(news, now) && (id is null || news.Id == id))
            .OrderByDescending(n => n.Weight).ThenByDescending(n => n.Hours).ThenBy(n => n.Id).FirstOrDefault();

    internal bool DeliverCourierReport(World world, NewsItem report)
    {
        if (CourierReport(world.GameHours, report.Id) != report) return false;
        HearOne(world, report);
        return true;
    }

    internal NewsItem? ShareNearbyReport(World world, Vector3 at)
    {
        const float radius = 20_000;
        var report = board.Items.Where(item =>
        {
            float dx = item.X - at.X, dz = item.Z - at.Z;
            return ConfirmedReport(item, world.GameHours) && dx * dx + dz * dz <= radius * radius &&
                   (item.Source != NewsBoard.TownSource || WitnessesTown(item.X, item.Z, item));
        }).OrderByDescending(n => n.Weight).ThenByDescending(n => n.Hours).ThenBy(n => n.Id).FirstOrDefault();
        if (report is not null) HearOne(world, report);
        return report;
    }

    internal static string NodeOf(TownSite site) => string.IsNullOrEmpty(site.InstanceId) ? "" : "town:" + site.InstanceId;

    TownSite? SiteOf(string node) => node.StartsWith("town:", StringComparison.Ordinal) && node.Length > 5
        ? data?.Sites.FirstOrDefault(site => NodeOf(site) == node) : null;

    internal int CourierOrigin(NewsItem report)
    {
        if (data is null) return -1;
        for (int i = 0; i < data.Sites.Count; i++)
        {
            var site = data.Sites[i];
            if (report.Node.Length > 0 ? NodeOf(site) == report.Node : site.Position.X == report.X && site.Position.Z == report.Z)
                return i;
        }
        return -1;
    }

    TownSite? SiteNamed(string place)
    {
        if (data is null || string.IsNullOrWhiteSpace(place)) return null;
        for (int i = 0; i < data.Sites.Count; i++)
            if (TownHeatSite.Named(data.Sites[i], place.Trim(), StringComparison.OrdinalIgnoreCase))
                return data.Sites[i];
        return null;
    }

    public void SlowWorld(World world)
    {
        Latest = this;
        if (!ReferenceEquals(seen, world))
        {
            asking.Clear();
            asked.Clear();
            topicTold.Clear();
            kindnessTold.Clear();
            hardshipTold.Clear();
            seen = world;
            byWorld.AddOrUpdate(world, this);
            NightlyHooks.Marks = [];
            NightlyHooks.InvalidateMarkerCache();
            NightlyHooks.MapHeat = null;
            Refresh(world);
            var silent = data?.Factions.Select((faction, id) => (faction.Name, faction.Id, id))
                .Where(item => !WorldKinds.CanShareNews(item.Name, item.Id)).Select(item => item.id).ToHashSet();
            asks = new NightlyHooks.AskSession(data?.Sites.Select(s => (s.Position.X, s.Position.Z)).ToArray() ?? [], silent);
            bathhouse.Reset(world, asks);
            NightlyHooks.CurrentAsks = asks;
        }
        if (Published.Due(world.Tick, 13)) Shown.Set(Summary);
        try { Talk(world); }
        catch (Exception e) { asking.Clear(); LwMod.Log($"ask for news: skipped after an error: {Trouble.Of(e, stack: false)}"); }
        if (world.Tick % PassEvery != 40) return;
        if (asks is { } hostileSession)
        {
            FillHostileFactions(world, hostileScratch);
            if (hostileSession.Hostile?.SetEquals(hostileScratch) != true)
                hostileSession.Hostile = new HashSet<int>(hostileScratch);      // the same set while nothing changed: a server sends it to every player
        }
        try
        {
            if (asks is { } guestSession)
            {
                bathhouse.Publish(world, guestSession);
                PublishSilent(world, guestSession, silentScratch);
            }
            NightlyHooks.Marks = LwMod.Settings.MapMarks || LwMod.Settings.JobMarks ? Marks(world) : [];
            NightlyHooks.MapHeat = LwMod.Settings.MapHeat && NightlyHooks.MapHeatRegistered ? MapHeat(world) : null;
        }
        catch (Exception e) { LwMod.Log($"news: skipped asks and map marks after an error: {Trouble.Of(e, stack: false)}"); }
        if (!LwMod.Settings.OtherModsNews && !LwMod.Settings.RememberOutposts &&
            !LwMod.Settings.TownHandovers && !LwMod.Settings.PrisonerCases && !LwMod.Settings.FallenLeaderStories &&
            !LwMod.Settings.MemorialTownTalk && !board.Items.Any(item => item.Source == OutlawCustodySource)) return;
        try
        {
            while (TestReports.TryDequeue(out var t)) Report(t.Kind, t.Place, "", "", 70, "F10 test");
            board.Prune(world.GameHours);
            MastersLink.Gossip(world, this);
            Refresh(world);
            Hear(world);
        }
        catch (Exception e) { LwMod.Log($"news: skipped a pass after an error: {Trouble.Of(e, stack: false)}"); }
    }

    volatile IReadOnlyList<(string Faction, string Place)> sieges = [];

    /// <summary>The sieges other mods (Dustlife, Supply Lines) have reported that are still on, for the talk of armies on the move.</summary>
    internal IReadOnlyList<(string Faction, string Place)> Sieges => LwMod.Settings.OtherModsNews ? sieges : [];

    static bool IsDustlife(string source) => source.Trim().Equals(DustlifeLink.NewsSource, StringComparison.OrdinalIgnoreCase);

    static bool? SiegeStands(NewsItem n) => IsDustlife(n.Source) ? DustlifeLink.Besieged(n.Node) : null;

    /// <summary>
    /// Another mod says a town fell, and this is that town. Dustlife's war is off screen, and its towns only change hands for real with its
    /// "Off-screen town takeovers" on (off by default): said among the guards of the old owner, the news is plainly untrue. When the town did
    /// change hands, our own "is held by ... now" says so there, once. Anywhere else it is a rumour like any other.
    /// </summary>
    bool WrongInTheTownItself(NewsItem n, Vector3 at)
    {
        if (n.Kind != "town-fell" || n.Source == NewsBoard.TownSource || n.Faction.Length == 0 || n.Node.Length == 0 || data is null ||
            data.TownAt(at) is not (>= 0 and var index) || index >= data.Sites.Count || index >= data.SiteFactions.Count ||
            NodeOf(data.Sites[index]) != n.Node || data.SiteFactions[index] is not (>= 0 and var owner) || owner >= data.Factions.Count) return false;
        return !WarNews.SameFaction(EnglishNames.Faction(n.Faction), data.Factions[owner].BaseName) ||
            LwMod.Settings.TownHandovers && board.Items.Any(o => o.Source == NewsBoard.TownSource && o.Node == n.Node && o.Faction == data.Factions[owner].Name);
    }

    /// <summary>The slots' texts: what the towns talk about now.</summary>
    void Refresh(World world)
    {
        talked = board.Talked(world.GameHours, Enabled);
        DustlifeLink.Refresh();
        sieges = board.Sieges(world.GameHours, Enabled, SiegeStands);
        if (data is null) return;
        for (int k = 0; k < Tokens.Count && k < NewsBoard.Slots; k++)
        {
            string text = k < talked.Count ? talked[k].Text : "Nothing much, these days.";
            if (shown[k] == text) continue;
            shown[k] = text;
            WordSwap.Set(data, Tokens[k], text);
        }
    }

    /// <summary>Not marked as heard: the Atlas and the map list what was. Only so that the log has it once.</summary>
    readonly HashSet<NewsItem> passedOver = new(ReferenceEqualityComparer.Instance);

    /// <summary>News the squad has come within reach of is heard: History, Recap, the Atlas, a message for weighty news.</summary>
    void Hear(World world)
    {
        var players = Pursuit.Players(world);
        if (players.Count == 0) return;
        int km = Math.Max(1, LwMod.Settings.NewsReach);
        foreach (var n in board.Items.Where(n => Enabled(n) && !n.Heard && NewsBoard.IsLive(n, world.GameHours)))
        {
            bool heard = n.Source == MemorialSource
                ? players.Any(p => MemorialTalkHere(n, new Vector3(p.X, 0, p.Z)))
                : n.Source == NewsBoard.TownSource
                ? players.Any(p => WitnessesTown(p.X, p.Z, n))
                : players.Any(p => CampRules.InReach(Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(n.X, n.Z)), km) && !WrongInTheTownItself(n, new Vector3(p.X, 0, p.Z)));
            if (!heard) continue;
            if (board.Overtaken(n, world.GameHours))
            {
                if (passedOver.Add(n)) LwMod.Log($"news: over before the squad heard: \"{n.Text}\"");
                continue;
            }
            HearOne(world, n);
        }
    }

    bool WitnessesTown(float x, float z, NewsItem report)
    {
        if (data is null || data.TownAt(new Vector3(x, 0, z)) is not (>= 0 and var index)
            || index >= data.Sites.Count || index >= data.SiteFactions.Count || NodeOf(data.Sites[index]) != report.Node)
            return false;
        int faction = data.SiteFactions[index];
        return faction >= 0 && faction < data.Factions.Count && data.Factions[faction].Name == report.Faction
            && !board.Items.Any(n => n.Source == NewsBoard.TownSource && n.Node == report.Node && n.Id > report.Id);
    }

    void HearOne(World world, NewsItem n)
    {
        n.Heard = true;
        n.HeardHours = world.GameHours;
        board.RememberHandover(n);
        // The same sentence about one town after another is told once a week, in the message too: a player got ten about seized contraband in four
        // days (Meitou #4579). Towns still talk about each.
        bool again = LwDeeds.For(world)?.Record.History is { } history && NewsBoard.ToldLately(n, history, world.GameHours);
        // another mod may have noted the same words already (Proving Grounds notes the squad's own arena wins and reports them as news too).
        // The squad's own custody cases write History in their own words ("The squad took X alive."), so the rumour of the same capture
        // stays out of it (play test cr, 2026-12-09: History said the capture twice)
        // So does the squad's own outpost: a raid on it was told twice, a minute apart (Meitou #3643). The word is for the towns.
        if (n.Source is not (NewsBoard.LeaderSource or PrisonerSource or OutpostSource or JailbreakSource) && LwDeeds.For(world)?.Record is { } record &&
            (n.Source == NewsBoard.TownSource || !record.History.Any(h => h.Text == n.Text && world.GameHours - h.Hours < 24)) &&
            !again)
        {
            record.Note(n.Text, n.HeardHours, n.Place);
            RecapLink.Moment(n.Text, n.Place, Math.Clamp(n.Weight, 30, 80), new Vector3(n.X, 0, n.Z));
        }
        if (n.Weight >= PostAtWeight && n.Source != OutpostSource && !again) world.PostRoadAlert("Word on the road: " + n.Text);
        if (n.Kind == CaravanRaidRules.Kind && LwMod.Settings.Atlas) AtlasSystem.For(world)?.HeardNews(n.Text, TownNames.Clean(n.Place), n.HeardHours);
        if (PlaytestLog.Enabled) PlaytestLog.Event(world, "news", $"report:{n.Id}", "heard", $"{n.Source} at {n.Place}: {n.Text}");
        LwMod.Log($"news: the squad heard \"{n.Text}\"");
        LogTally.Add("news heard");
    }

    /// <summary>
    /// Ask for news as a talk (roadmap 2.209): the squad member nearest whoever was clicked asks out loud at once, and the answer comes a
    /// moment later. Before, a lockpicking bar stood half full over the local until the next pass.
    /// </summary>
    void Talk(World world)
    {
        while (asks is { } session && session.Asks.TryDequeue(out var who))
        {
            if (!LwMod.Settings.AskForNews || asking.Any(a => a.Who == who) || AskSpeaker(world, who) is not { } local) continue;
            double wait = 0;
            CharacterId? askedBy = null;
            if (Asker(world, world.Characters.Next[local.Slot].Position) is { } asker)
            {
                ulong roll = (ulong)world.Tick * 31 ^ (ulong)local.Slot;
                double? since = AskedLately(GossipLink.Key(world, who), world.GameHours) is { } last ? world.GameHours - last.Hours : null;
                var pool = AskLines.Questions(EnglishNames.Race(asker.Cold.Race?.Name), since, roll);
                string question = said.Pick(pool, roll);
                Speech.Say(world, asker.Id, UiLanguage.Text(question));
                LwMod.Log($"ask for news: {asker.Cold.Name} asks {local.Cold.Name} \"{question}\"");
                (wait, askedBy) = (AskLines.AnswerAfter, asker.Id);
            }
            asking.Add((who, askedBy, world.Tick + (long)Math.Ceiling(wait / world.TickSeconds)));
        }
        for (int i = 0; i < asking.Count; i++)
        {
            if (asking[i].Due > world.Tick) continue;
            var (who, asker, _) = asking[i];
            asking.RemoveAt(i--);
            if (LwMod.Settings.AskForNews) AnswerAsk(world, who, asker);   // not if switched off since the click
        }
    }

    (int Times, double Hours)? AskedLately(string key, double now) =>
        asked.TryGetValue(key, out var a) && now >= a.Hours && now - a.Hours <= AskLines.Remembers ? a : null;

    /// <summary>The squad member who does the asking: the nearest within 50 m who can talk, is free to and isn't saying something already.</summary>
    static (CharacterId Id, CharacterCold Cold)? Asker(World world, Vector3 at)
    {
        var table = world.Characters;
        var hot = table.Next;
        (CharacterId, CharacterCold)? best = null;
        float nearest = 500f * 500f;
        for (int k = 0; k < hot.Length; k++)
        {
            float dx = hot[k].Position.X - at.X, dz = hot[k].Position.Z - at.Z, d = dx * dx + dz * dz;
            if (d > nearest || !hot[k].Alive || table.Cold(k) is not { IsPlayer: true, Animal: null, IsImprisoned: false, InCombat: false } cold ||
                cold.Medical is { Dead: true } or { Incapacitated: true } or { PlayingDead: true } || !cold.CarriedBy.IsNone ||
                cold.InSomething == HeldState.Bed || OtherModsPeople.Runs(world, cold) || Speech.Wordless(world, table.IdOf(k)) ||
                Speech.Speaking(world, table.IdOf(k))) continue;
            (best, nearest) = ((table.IdOf(k), cold), d);
        }
        return best;
    }

    static void PublishSilent(World world, NightlyHooks.AskSession session, HashSet<CharacterId> scratch)
    {
        scratch.Clear();
        var hot = world.Characters.Next;
        for (int s = 0; s < hot.Length; s++)
            if (hot[s].Alive && world.Characters.Cold(s) is { IsPlayer: false, Animal: null } cold &&
                (WorldKinds.NeverSpeaks(cold.RecordId, playersOwn: false) || Children.Is(world, world.Characters.IdOf(s), cold)))
                scratch.Add(world.Characters.IdOf(s));
        if (scratch.Count == 0) session.Silent = null;
        else if (session.Silent is not HashSet<CharacterId> old || !old.SetEquals(scratch))
            session.Silent = new HashSet<CharacterId>(scratch);
    }

    (int Slot, CharacterCold Cold)? AskSpeaker(World world, CharacterId who)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(who, out int slot) || !table.Next[slot].Alive ||
            table.Cold(slot) is not { IsPlayer: false, Animal: null } cold ||
            !WorldKinds.CanSpeak(hasBody: true, unconscious: cold.Medical?.Incapacitated == true, dead: cold.Medical?.Dead == true,
                playingDead: cold.Medical?.PlayingDead == true, carried: !cold.CarriedBy.IsNone,
                inBed: cold.InSomething == HeldState.Bed || Sleep.Is(world, who)) ||
            WorldKinds.NeverSpeaks(cold.RecordId, playersOwn: false) || Children.Is(world, who, cold) || BathhouseGuests.Contains(world, cold.SquadId) ||
            asks?.SilentFactions?.Contains(cold.Faction) == true)
            return null;
        return (slot, cold);
    }

    /// <summary>Factions at -30 or worse with the squad (the line Criers.cs and LocalKindness use for "won't talk to you").</summary>
    void FillHostileFactions(World world, HashSet<int> target)
    {
        target.Clear();
        if (data is null || world.Player.Faction < 0) return;
        for (int f = 0; f < data.Factions.Count; f++)
            if (f != world.Player.Faction && data.Relations.Get(world.Player.Faction, f) <= -30) target.Add(f);
    }

    /// <summary>Answers a news question with the most important local news the speaker can share.</summary>
    public void AnswerAsk(World world, CharacterId who, CharacterId? asker = null)
    {
        if (AskSpeaker(world, who) is not { } speaker) return;
        var (s, cold) = speaker;
        var table = world.Characters;
        if (data is not null && world.Player.Faction >= 0 && cold.Faction >= 0 && cold.Faction != world.Player.Faction &&
            data.Relations.Get(world.Player.Faction, cold.Faction) <= -30)
        {
            LwMod.Log($"ask for news: {cold.Name} is hostile to the squad and said nothing");
            return;
        }
        if (cold.InCombat)                                  // a guard holding off bandits doesn't stop for a chat (SWEEP.md F29)
        {
            LwMod.Log($"ask for news: {cold.Name} is in a fight and said nothing");
            return;
        }
        // a captive is in no mood to pass on news to the one holding them (play test of bf: the caged Queen told the squad she'd been taken)
        if (cold.IsImprisoned)
        {
            // in their own people's voice (CaptiveTalk); a Hive Queen screams
            Speech.Say(world, who, CaptiveTalk.Line(world.Uniques.RecordOf(who), LwDeeds.For(world)?.FactionName(cold.Faction), (ulong)world.Tick));
            LwMod.Log($"ask for news: {cold.Name} is a captive and said nothing");
            return;
        }
        var at = table.Next[s].Position;
        // and nobody passes on news about themselves
        var live = board.Items.Where(n => Enabled(n) && NewsBoard.IsLive(n, world.GameHours) && !board.Overtaken(n, world.GameHours) && MemorialTalkHere(n, at) && !WrongInTheTownItself(n, at)
            && !(cold.Name.Length >= 4 && n.Text.Contains(cold.Name, StringComparison.OrdinalIgnoreCase))).ToList();
        var squad = new List<string>();
        var hot = table.Next;
        for (int k = 0; k < hot.Length; k++)
            if (hot[k].Alive && table.Cold(k) is { IsPlayer: true, Animal: null } pc && !OtherModsPeople.Runs(world, pc))
                squad.Add(pc.Name);
        var (i, aboutYou, anyNews) = NewsAskRules.Choose(live.Select(n => (n.Text, n.X, n.Z, n.Weight, n.Hours)).ToList(), at.X, at.Z,
            Math.Max(1, LwMod.Settings.NewsReach) * 10000f, squad,
            live.Select(n => toldAt.TryGetValue(n, out double h) ? h : double.MinValue).ToList(), world.GameHours);
        ulong roll = (ulong)world.Tick ^ (ulong)s;
        string person = GossipLink.Key(world, who);
        int times = AskedLately(person, world.GameHours)?.Times ?? 0;
        var voice = AskVoice.Of(LwDeeds.For(world)?.FactionName(cold.Faction) is { } f ? EnglishNames.Faction(f) : null, EnglishNames.Race(cold.Race?.Name),
            LwMod.RecordNameOf(world, who), cold.SlaveState == 1);   // one on the run, or free again, is nobody's
        string line = "";
        string? rumour = null;                              // as it was first said: the same one in other opening words is no second rumour
        // a siege or hunger in the speaker's own town matters more to them than news from the roads; dear food or a short good comes after it
        var hardship = LocalHardship(world, cold, at, (ulong)world.Tick ^ (ulong)s);
        if (hardship is { Serious: true } urgent)
        {
            i = -1;
            line = Said(world, urgent);
        }
        // a caravan bound for somewhere the squad hasn't found (Supply Lines), before news they already know; news they don't know comes first
        else if ((i < 0 || live[i].Heard) && CaravanWord(cold, at) is { } word)
        {
            i = -1;
            line = word;
        }
        else if (i >= 0)
        {
            toldAt[live[i]] = world.GameHours;
            string opening = said.Pick(aboutYou ? AskLines.OpeningsAboutYou(voice) : times > 0 ? AskLines.OpeningsAgain(voice, times) : AskLines.Openings(voice), roll);
            line = LeaderStories.Reply(data, cold, at, live[i], UiLanguage.Format(opening, aboutYou ? live[i].Text : AskLines.After(opening, live[i].Text)));
        }
        else if (hardship is { } mild) line = Said(world, mild);
        else if (LocalKindness(world, cold, at) is { } local) line = local;
        // the board has nothing: what they told the squad themselves lately, or what the town has been saying, never "Haven't heard a
        // thing" from someone who just told a rumour (seen in play, bv)
        else if (times < 3 && roll % 2 == 0 && SquadTalk(world, cold, at, voice, asker, roll) is { } you) line = you;
        else if (times < 3 && RumourReply(world, who, at, s, out rumour) is { } heard) line = heard;
        else if (data?.TownAt(at) is >= 0 and var site && site < data.Sites.Count &&
                 !TownHeatSite.Closed(data, site) && OutlawCampsSystem.For(world) is { } camps &&
                 camps.LocalReport(world, data.Sites[site].Town.Name, cold, at) is { } camp &&
                 UiLanguage.Format("Word is, {0} has a camp near {1}.", camp.Name, TownNames.Clean(data.Sites[site].Town.Name)) is var campLine &&
                 !GossipLink.For(world).RelayedLately("town:" + data.Sites[site].Town.Name, campLine, world.GameHours))
        {
            // cv test (2026-12-13): four guards at Stoat's gate said the same camp line in a row; once per town every 12 game hours
            line = campLine;
            GossipLink.For(world).Relayed(GossipLink.Key(world, who), data.Sites[site].Town.Name, campLine, world.GameHours);
            if (AtlasSystem.TrackPlaces) camps.HeardCamp(world, camp.Index, who);
        }
        else if (times < 3 && OutlawTalk(world, cold, at, roll) is { } outlaws) line = outlaws;
        else if (times < 3 && SquadTalk(world, cold, at, voice, asker, roll) is { } yours) line = yours;
        else if (times < 2 && PlaceTalk(world, cold, at, voice, roll) is { } place) line = place;
        else line = UiLanguage.Text(said.Pick(AskLines.NothingLeft(voice, times, anyNews), roll));
        asked[person] = (times + 1, world.GameHours);
        foreach (var gone in toldAt.Keys.Where(k => !board.Items.Contains(k)).ToList()) toldAt.Remove(gone);
        Speech.Say(world, who, line);
        if (i >= 0 && !live[i].Heard) HearOne(world, live[i]);
        if (LwMod.Settings.Atlas) AtlasSystem.For(world)?.HeardAnswer(i >= 0 ? live[i].Text : rumour ?? line, at, world.GameHours);
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "news", i >= 0 ? $"report:{live[i].Id}" : "", "asked", $"{cold.Name}: {line}");
        LwMod.Log($"ask for news: {cold.Name} said \"{line}\"");
    }

    bool ToldLately(string where, string topic, double now, double hours)
    {
        if (topicTold.TryGetValue((where, topic), out double last) && now >= last && now - last < hours) return true;
        topicTold[(where, topic)] = now;
        return false;
    }

    /// <summary>
    /// What this town would know of the squad itself: a price on somebody's head here, a big fight close by, a rival on their trail, a name
    /// somebody present has made. Each once a day in a town. True things only, and never a price from whoever is there to collect it.
    /// </summary>
    string? SquadTalk(World world, CharacterCold speaker, Vector3 at, AskVoice voice, CharacterId? asker, ulong roll)
    {
        if (data is null || LwDeeds.For(world) is not { } deeds || data.TownAt(at) is not (>= 0 and var site) || site >= data.Sites.Count ||
            TownHeatSite.Closed(data, site)) return null;
        string town = data.Sites[site].Town.Name;
        double now = world.GameHours;
        var here = new List<(string Key, CharacterId Id, CharacterCold Cold)>();
        var table = world.Characters;
        for (int k = 0; k < table.Next.Length; k++)
            if (table.Next[k].Alive && table.Cold(k) is { IsPlayer: true, Animal: null, IsImprisoned: false, Medical: not { Dead: true } } pc &&
                Vector3.Distance(table.Next[k].Position, at) <= 500 && !OtherModsPeople.Runs(world, pc))
                here.Add((deeds.Who(world, table.IdOf(k), pc), table.IdOf(k), pc));
        if (here.Count == 0) return null;

        if (!voice.Collects && voice.Job != AskJob.Slave && speaker.Faction >= 0)
            foreach (var (key, id, pc) in here.OrderByDescending(m => m.Id == asker))
                if (pc.SlaveState == 0 && pc.Bounties?.BookedFor(data.Relations, speaker.Faction) is { Amount: >= 100, Claimed: false, Faction: >= 0 } price &&
                    !ToldLately(town, "price:" + key, now, 24))
                    return UiLanguage.Format(said.Pick(id == asker ? AskLines.PriceOnYou : AskLines.PriceOnYours, roll), deeds.Record.Display(key),
                        price.Amount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));

        if (LwMod.Settings.Heat && !voice.Collects && voice.Job != AskJob.Slave && site < data.SiteFactions.Count && data.SiteFactions[site] == speaker.Faction &&
            HeatMap.Tier(deeds.Heat.Here(town)) is not "quiet" and var tier && !ToldLately(town, "heat", now, 12))
            return UiLanguage.Text(said.Pick(tier == "noticed" ? AskLines.Watched : AskLines.Unwelcome, roll));

        if (deeds.Record.LastBigFight is { } fight && now >= fight.Hours && now - fight.Hours <= 72 &&
            string.Equals(EnglishNames.Town(fight.Place), EnglishNames.Town(town), StringComparison.OrdinalIgnoreCase) && !ToldLately(town, "fight", now, 72))
            return UiLanguage.Format(said.Pick(AskLines.Fought, roll), fight.Down);

        if (voice.Job != AskJob.Slave && RivalsSystem.For(world)?.All.FirstOrDefault(r => r.Told && r.Phase == RivalsSystem.Phase.Hunting && !r.PursuitPaused) is { } rival &&
            !ToldLately(town, "rival:" + rival.Name, now, 24))
            return UiLanguage.Format(said.Pick(AskLines.Hunted, roll), rival.Name);

        foreach (var (key, id, _) in here)
            if (deeds.Record.Members.TryGetValue(key, out var member) && member.Titles.LastOrDefault(t => deeds.Record.HoldsTop(key, t)) is { } title &&
                !ToldLately(town, "title:" + key, now, 24))
            {
                string shownTitle = UiLanguage.Text(deeds.Record.TitleName(title));
                return UiLanguage.Format(said.Pick(id == asker ? AskLines.KnownAsYou : AskLines.Known, roll), deeds.Record.Display(key), char.ToUpperInvariant(shownTitle[0]) + shownTitle[1..]);
            }
        return null;
    }

    /// <summary>What anyone who lives here could tell a stranger: who this town is at odds with, and where the next one is. Each once in half a
    /// day in a town, one of the two first by chance.</summary>
    string? PlaceTalk(World world, CharacterCold speaker, Vector3 at, AskVoice voice, ulong roll)
    {
        if (data is null || voice.Job == AskJob.Slave || data.TownAt(at) is not (>= 0 and var site) || site >= data.Sites.Count || site >= data.SiteFactions.Count ||
            data.SiteFactions[site] != speaker.Faction || TownHeatSite.Closed(data, site)) return null;
        string town = data.Sites[site].Town.Name;
        var here = data.Sites[site].Position;
        var others = Enumerable.Range(0, Math.Min(data.Sites.Count, data.SiteFactions.Count))
            .Where(i => i != site && data.SiteFactions[i] >= 0 && data.SiteFactions[i] != world.Player.Faction && TownHeatSite.LivedIn(data.Sites[i]) &&
                EnglishNames.Town(data.Sites[i].Town.Name) != EnglishNames.Town(town))
            .OrderBy(i => Vector3.DistanceSquared(data.Sites[i].Position, here)).ToList();
        string? AtOdds()
        {
            foreach (int f in others.Select(i => data.SiteFactions[i]).Distinct())
                if (f != speaker.Faction && data.Relations.Get(speaker.Faction, f) <= -50 && WorldKinds.KeepsLaw(data.Factions[f].Name))
                    return ToldLately(town, "at odds", world.GameHours, 12) ? null
                        : UiLanguage.Format(said.Pick(AskLines.AtOdds, roll), KeepsakeText.Faction(data.Factions[f].Name));
            return null;
        }
        string? Next()
        {
            foreach (int i in others)
                if (data.Relations.Get(world.Player.Faction, data.SiteFactions[i]) > -30 && data.Relations.Get(speaker.Faction, data.SiteFactions[i]) > -50)
                    return ToldLately(town, "next town", world.GameHours, 12) ? null
                        : UiLanguage.Format(said.Pick(AskLines.NextTown, roll), TownNames.Clean(data.Sites[i].Town.Name),
                            CampRules.TargetWhere("here", here.X, here.Z, data.Sites[i].Position.X, data.Sites[i].Position.Z));
            return null;
        }
        return (roll >> 3) % 2 == 0 ? AtOdds() ?? Next() : Next() ?? AtOdds();
    }

    /// <summary>What the nearest gangs are up to, each once a day in a town and one every few hours.</summary>
    string? OutlawTalk(World world, CharacterCold speaker, Vector3 at, ulong roll)
    {
        if (data?.TownAt(at) is not (>= 0 and var site) || site >= data.Sites.Count || TownHeatSite.Closed(data, site) ||
            OutlawCampsSystem.For(world) is not { } camps) return null;
        string town = data.Sites[site].Town.Name;
        if (topicTold.TryGetValue((town, "gangs"), out double last) && world.GameHours >= last && world.GameHours - last < AskLines.GangEvery) return null;
        foreach (var (name, doing) in camps.LocalDoings(world, speaker, at).Take(6))
            if (!ToldLately(town, $"outlaw:{name}:{doing}", world.GameHours, 24))
            {
                topicTold[(town, "gangs")] = world.GameHours;
                return UiLanguage.Format(said.Pick(doing switch
                {
                    OutlawNews.Raiding => AskLines.Raiding,
                    OutlawNews.Gathering => AskLines.Recruiting,
                    OutlawNews.Wounded => AskLines.Hurt,
                    _ => AskLines.Hiding,
                }, roll), name);
            }
        return null;
    }

    string? RumourReply(World world, CharacterId who, Vector3 at, int slot, out string? rumour)
    {
        rumour = null;
        var gossip = GossipLink.For(world);
        var topic = GossipLink.Preview ? GiverRules.SpeakerTopic(LwMod.RecordNameOf(world, who)) : RumourTopic.Any;
        string? town = data?.TownAt(at) is >= 0 and var site && site < data.Sites.Count &&
            !TownHeatSite.Closed(data, site) ? data.Sites[site].Town.Name : null;
        string key = GossipLink.Key(world, who);
        double now = world.GameHours;
        bool Told(string text) => gossip.RelayedLately(key, text, now) || town is not null && gossip.RelayedLately("town:" + town, text, now);
        string? own = gossip.LastBy(key, now) is { } o && !Told(o) ? o : null;
        string? heard = gossip.FromTown(town, now, (ulong)world.Tick, topic, Told);
        string? reply = NewsAskRules.Fallback(own, heard, (ulong)world.Tick ^ (ulong)slot, UiLanguage.Format);
        if (reply is not null) gossip.Relayed(key, town, rumour = own is not null && !NewsAskRules.Unanchored(own) ? own : heard!, now);
        return reply;
    }

    // The squad already knows the deed. Keep this as a local answer, outside the report board and its History.
    readonly Dictionary<int, double> kindnessTold = [];

    readonly record struct Hardship(int Site, string Topic, string Line, bool Serious);
    readonly Dictionary<(int Site, string Topic), double> hardshipTold = [];

    /// <summary>
    /// What a local would say about their own town's hardship, as an economy mod reports it (Supply Lines, roadmap 2.135 item 2): only a
    /// local of the town's own faction that shares news, in a town not hostile to the squad, each topic once per town every 12 game hours.
    /// </summary>
    Hardship? LocalHardship(World world, CharacterCold speaker, Vector3 at, ulong roll)
    {
        if (!LwMod.Settings.OtherModsNews || data is null || world.Player.Faction < 0 || speaker.Faction < 0 ||
            data.TownAt(at) is not (>= 0 and var site) || site >= data.SiteFactions.Count || TownHeatSite.Closed(data, site) ||
            data.SiteFactions[site] != speaker.Faction || data.Relations.Get(world.Player.Faction, speaker.Faction) <= -30 ||
            speaker.Faction >= data.Factions.Count || !WorldKinds.CanShareNews(data.Factions[speaker.Faction].Name, data.Factions[speaker.Faction].Id))
            return null;
        if (SupplyLinesLink.Hardship(NodeOf(data.Sites[site])) is not { } town || EconomyTalkRules.Topic(town) is not { } topic) return null;
        if (hardshipTold.TryGetValue((site, topic), out double last) && world.GameHours >= last && world.GameHours - last < 12) return null;
        if (EconomyTalkRules.Line(topic, roll) is not { } template) return null;
        string line = UiLanguage.Format(template, TownNames.Clean(data.Sites[site].Town.Name), UiLanguage.Text(EconomyTalkRules.Words(town.ScarceGood) ?? ""));
        return new Hardship(site, topic, line, EconomyTalkRules.Serious(topic));
    }

    // Supply Lines' word of a caravan, from anyone in a town who shares news (not only its own people: a bar's guests hear things too)
    string? CaravanWord(CharacterCold speaker, Vector3 at)
    {
        if (!LwMod.Settings.OtherModsNews || data is null || speaker.Faction < 0 || speaker.Faction >= data.Factions.Count ||
            data.TownAt(at) is not (>= 0 and var site) || site >= data.Sites.Count || TownHeatSite.Closed(data, site) ||
            !WorldKinds.CanShareNews(data.Factions[speaker.Faction].Name, data.Factions[speaker.Faction].Id)) return null;
        return SupplyLinesLink.CaravanWord(NodeOf(data.Sites[site]));
    }

    // a hardship line is said: logged, and not said again in that town for 12 game hours
    string Said(World world, Hardship said)
    {
        hardshipTold[(said.Site, said.Topic)] = world.GameHours;
        LwMod.Log($"ask for news: hardship in {data!.Sites[said.Site].Town.Name} ({said.Topic}, from Supply Lines)");
        return said.Line;
    }

    string? LocalKindness(World world, CharacterCold speaker, Vector3 at)
    {
        if (!KindnessWatch.Enabled || KindnessVoices.Current is not { } voices || data is null ||
            LwDeeds.For(world) is not { } deeds || world.Player.Faction < 0 || speaker.Faction < 0 ||
            data.TownAt(at) is not (>= 0 and var site) || site >= data.SiteFactions.Count || TownHeatSite.Closed(data, site) ||
            data.SiteFactions[site] != speaker.Faction || data.Relations.Get(world.Player.Faction, speaker.Faction) <= -30 ||
            kindnessTold.TryGetValue(site, out double last) && world.GameHours >= last && world.GameHours - last < 24)
            return null;

        string faction = deeds.FactionName(speaker.Faction);
        if (!WorldKinds.CanShareNews(faction)) return null;
        foreach (var memory in deeds.Kindness.People)
        {
            if (memory.Faction != faction || memory.Name == speaker.Name ||
                !deeds.Kindness.HasReunited(memory.Actor) ||
                deeds.Kindness.Home(memory.Actor) is not { } home ||
                data.TownAt(new Vector3(home.X, at.Y, home.Z)) != site ||
                voices.Gossip(memory) is not { Length: > 0 } line) continue;
            kindnessTold[site] = world.GameHours;
            return line;
        }
        return null;
    }

    /// <summary>When each piece of news was last told to the squad by someone asked (not saved: a load starts afresh).</summary>
    readonly Dictionary<NewsItem, double> toldAt = [];

    NightlyHooks.MapHeatView MapHeat(World world)
    {
        var towns = new Dictionary<string, (Vector2 At, Vector3 Tint)>(StringComparer.Ordinal);
        if (LwMod.Settings.Heat && data is not null && LwDeeds.For(world)?.Heat is { } heat)
            for (int i = 0; i < data.Sites.Count; i++)
            {
                var site = data.Sites[i];
                if (!TownHeatSite.Inhabited(site)) continue;
                Vector3? tint = HeatMap.Tier(heat.Here(site.Town.Name)) switch
                {
                    "noticed" => new(1f, .78f, .19f),
                    "wanted" => new(1f, .44f, .11f),
                    "hunted" => new(.9f, .15f, .14f),
                    _ => null,
                };
                if (tint is { } hot) towns.Add($"map-town-{i}", (new Vector2(site.Position.X, site.Position.Z), hot));
            }

        var camps = new HashSet<Vector2>();
        if (OutlawCampsSystem.For(world) is { } outlaws)
        {
            if (AtlasSystem.TrackPlaces && AtlasSystem.For(world)?.Locations is { } locations)
                foreach (var mark in outlaws.ObservedMarks(world, locations)) camps.Add(new Vector2(mark.X, mark.Z));
            else
                foreach (var camp in outlaws.KnownCamps(world)) camps.Add(new Vector2(camp.X, camp.Z));
        }
        return new(towns, camps);
    }

    /// <summary>The map marks (NightlyHooks): rivals about, known outlaw camps, news heard this week.</summary>
    List<MapMark> Marks(World world)
    {
        var jobs = LwMod.Settings.JobMarks && AtlasSystem.For(world)?.Locations is { } known
            ? OutlawCampsSystem.For(world)?.JobMarks(world, known).ToList() ?? [] : [];
        if (!LwMod.Settings.MapMarks) return jobs;
        var rivals = RivalsSystem.For(world);
        var outlaws = OutlawCampsSystem.For(world);
        var locations = AtlasSystem.TrackPlaces ? AtlasSystem.For(world)?.Locations : null;
        var marks = MapMarkRules.Build(
            locations is null ? rivals?.Told().Select(r => (r.Name, r.Phase, r.X, r.Z, r.Grudge)) ?? [] : [],
            locations is null ? outlaws?.KnownCamps(world) ?? [] : [],
            board.Items.Where(n => n.Heard && (n.Source is not (OutpostSource or NewsBoard.TownSource or PrisonerSource or NewsBoard.LeaderSource or MemorialSource or JailbreakSource) || Enabled(n)))
                .Select(n => (n.Text, n.Place, n.X, n.Z, n.HeardHours)), world.GameHours, name => rivals?.MapCondition(name));
        if (locations is not null)
        {
            if (outlaws is not null) marks.InsertRange(0, outlaws.ObservedMarks(world, locations).Take(MapMarkRules.MaxOutlaws));
            if (rivals is not null) marks.InsertRange(0, rivals.ObservedMarks(locations, world.GameHours));
        }
        marks.RemoveAll(m => m.Kind == MarkKind.Outlaw && jobs.Any(j => j.Label == m.Label));      // one mark each: the job's
        marks.InsertRange(0, jobs);
        return marks;
    }

    /// <summary>What a speaker's news condition sees for slot k: 1 when that news is live and the speaker is within reach of its place.</summary>
    public int SlotValue(World world, int slot, CharacterId speaker)
    {
        if (slot >= talked.Count || !Enabled(talked[slot]) || !world.Characters.TryResolveNext(speaker, out int s)) return 0;
        var n = talked[slot];
        if (data is not null && world.Characters.Cold(s) is { Faction: >= 0 } cold && cold.Faction < data.Factions.Count)
        {
            var faction = data.Factions[cold.Faction];
            if (n.Source is NewsBoard.LeaderSource or OutlawCustodySource or MemorialSource or JailbreakSource && !WorldKinds.CanShareNews(faction.Name, faction.Id)) return 0;
            if (n.Source != OutlawCustodySource && faction.Id == "1084-gamedata.base") return 0;
        }
        var at = world.Characters.Next[s].Position;
        return MemorialTalkHere(n, at) && !WrongInTheTownItself(n, at) && CampRules.InReach(Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(n.X, n.Z)), Math.Max(1, LwMod.Settings.NewsReach)) ? 1 : 0;

    }

    /// <summary>The Atlas's News section: what the squad has heard, newest first (id, row, page).</summary>
    public IEnumerable<(string Id, string Row, List<string> Page)> AtlasRows() =>
        board.Items.Where(n => n.Heard && (n.Source is not (OutpostSource or NewsBoard.TownSource or PrisonerSource or NewsBoard.LeaderSource or MemorialSource or JailbreakSource) || Enabled(n))).OrderByDescending(n => n.HeardHours).Take(15).Select(n => (n.Id.ToString(), n.Text, new List<string>
        {
            n.Text,
            "",
            PlaceWords.Tidy($"Heard on day {GameDay.FromHours(n.HeardHours)}, near {n.Place}."),
        }));

    internal IEnumerable<(string Node, string Name, IEnumerable<string> History)> TownHistory() =>
        LwMod.Settings.TownHandovers
            ? board.Handovers.GroupBy(n => n.Node, StringComparer.Ordinal).Select(group =>
            {
                var entries = group.OrderByDescending(n => n.Hours).ThenByDescending(n => n.Id).ToList();
                return (group.Key, data is not null && SiteOf(group.Key) is { } site ? Which(data, site) : entries[0].Place,
                    entries.Select(n => $"Day {GameDay.FromHours(n.Hours)}: {n.Text}"));
            })
            : [];

    public readonly Published Shown = new();                // the F10 row's line

    public string Summary() =>
        !LwMod.Settings.OtherModsNews ? "news from other mods is off (the Squad record window's Settings tab)"
        : board.Items.Count == 0 ? "no news from other mods yet"
        : string.Join("; ", board.Items.OrderByDescending(n => n.Hours).Take(6)
            .Select(n => $"{n.Text} ({n.Source}, day {GameDay.FromHours(n.Hours)}{(n.Heard ? ", heard" : "")}{(talked.Contains(n) ? ", talked about" : "")})"));

    // "LWTN": when the squad was last told each item, after the board. It is hashed and steers which news an asked person passes on, so a
    // loaded world forgot it, hashed differently from the one saved, and retold what the squad had just heard.
    const int ToldTag = 0x4C57544E;

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        board.Write(w);
        var told = board.Items.Where(toldAt.ContainsKey).ToList();
        if (told.Count == 0) return;
        w.Write(ToldTag);
        w.Write(told.Count);
        foreach (var item in told) { w.Write(item.Id); w.Write(toldAt[item]); }
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        board.Read(r);
        asking.Clear();
        seen = null;
        Latest = null;   // until this world's first pass: a mod asking before it must not reach the last game's news
        toldAt.Clear();
        Array.Clear(shown);
        if (stream.Length - stream.Position < 2 * sizeof(int) || r.ReadInt32() != ToldTag) return;
        var byId = new Dictionary<int, NewsItem>();
        foreach (var item in board.Items) byId.TryAdd(item.Id, item);
        for (int count = r.ReadInt32(); count > 0 && stream.Length - stream.Position >= sizeof(int) + sizeof(double); count--)
        {
            int id = r.ReadInt32();
            double hours = r.ReadDouble();
            if (byId.TryGetValue(id, out var item)) toldAt[item] = hours;
        }
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(board.NextId);
        h.Add(board.Items.Count);
        foreach (var item in board.Items)
        {
            HashItem(ref h, item);
            h.Add(toldAt.TryGetValue(item, out double hours) ? hours : double.MinValue);
        }
        h.Add(board.Handovers.Count);
        foreach (var item in board.Handovers) HashItem(ref h, item);
    }

    static void HashItem(ref StateHasher h, NewsItem item)
    {
        h.Add(item.Id);
        h.Add(SquadRecord.StableHash(item.Kind));
        h.Add(SquadRecord.StableHash(item.Node));
        h.Add(SquadRecord.StableHash(item.Place));
        h.Add(SquadRecord.StableHash(item.Faction));
        h.Add(SquadRecord.StableHash(item.Text));
        h.Add(SquadRecord.StableHash(item.Source));
        h.Add(item.Hours);
        h.Add(item.X);
        h.Add(item.Z);
        h.Add(item.Weight);
        h.Add(item.Heard);
        h.Add(item.HeardHours);
    }
}
