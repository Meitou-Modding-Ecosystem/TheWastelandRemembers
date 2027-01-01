// Moving outlaw camps (Meitou only, behind the "Outlaw camps" setting, off by default until play-tested). Design and the engine
// findings it rests on: modgen/docs/OUTLAWS_LIVE_DESIGN.md. Pure rules: CampRules.cs.
//
// Each living outlaw with a camp entry in lw_codes.json gets one persistent squad in its regions. Where it sits follows the outlaw news
// (OutlawNews.Doing): raiding near towns, lying low far from them, the rest in between; it moves when a new stretch starts, only while
// it is not loaded and no player character is near the old or the new spot. Gathering men makes a fresh camp bigger, licking wounds
// smaller. Platoon ids change on every load and a camp nobody went near is not in the save, so every pass finds the camp by its squad
// template (adopting the engine's own spawn of it, if there is one) and makes a new one when there is none. Only the official API.
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using System.Runtime.CompilerServices;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>One outlaw's camp entry from lw_codes.json: its news index, name, character and squad template ids, region (biome group) ids.</summary>
public sealed record CampCode(int Index, string Name, string Character, string Squad, List<string> Biomes, string? Reprisal = null,
    SuccessorCode? Successor = null, string? Infiltrators = null, string? Captive = null, bool Cave = false,
    List<string>? Furniture = null, string? Lamp = null, string? Note = null, List<CaveGoods>? Goods = null, List<CaveGoods>? Stores = null, string? Guests = null);

/// <summary>Something a cave outlaw keeps lying about: an item and how many (OutlawCamps.Caves.cs).</summary>
public sealed record CaveGoods(string Item, int Count);

/// <summary>One of the gang who takes over the outlaw's ground some days after the outlaw dies or is jailed: a unique character of its own and
/// its squad, placed only by the helper (never in a spawn list).</summary>
public sealed record SuccessorCode(string Name, string Character, string Squad, int Bounty = 0);

/// <summary>The outlaws the camp gossip names (lw_codes.json "campNews"): the towns its word swaps list, and each outlaw's three codes.</summary>
public sealed record CampNewsTable(List<string> Towns, List<CampNewsCode> Outlaws, int Report = 0, Dictionary<string, List<string>>? TownIds = null);
public sealed record CampNewsCode(string Name, int Town, int Dir, int Struck, int Pay = 0, int Reach = 0, int Tier = 0, int Reprisal = 0, int NewsReach = 0,
    int Successor = 0, int InCave = 0);

public sealed partial class OutlawCampsSystem(IReadOnlyList<CampCode> outlaws, PopulationSystem? population, PopulationData? data)
    : ICombatHitObserver, IModSaveData, IStateHashed
{
    static readonly ConditionalWeakTable<World, OutlawCampsSystem> byWorld = new();

    /// <summary>The system of a world (for the dialogue conditions); null before its first tick.</summary>
    public static OutlawCampsSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;

    internal IEnumerable<string> KilledOutlaws(SquadRecord record)
    {
        foreach (var outlaw in outlaws)
        {
            if (record.KilledNamed(outlaw.Name)) yield return outlaw.Name;
            if (outlaw.Successor is { } successor && record.KilledNamed(successor.Name)) yield return successor.Name;
        }
    }

    // ---- the public API (WastelandApi version 4) ----

    /// <summary>One row per named outlaw (WastelandApi.Outlaws): who, which faction, alive or not, the successor, the mood, the price, the
    /// home regions and the camp (when moving camps keep one), and whether the squad has heard of them.</summary>
    public List<IReadOnlyDictionary<string, object>> ApiRows(World world)
    {
        var rows = new List<IReadOnlyDictionary<string, object>>();
        string atlas = RecordHost.AtlasList;
        foreach (var o in outlaws)
        {
            var state = world.Uniques.StateOf(o.Character);
            if (state == UniqueState.Alive && Unsettled(o)) continue;       // not in this world (yet): without Excavation they never are
            bool succeeded = o.Successor is not null && SuccessorActive(world, o.Index);
            bool enslaved = state == UniqueState.Alive ? InChains(o.Character)
                : succeeded && InChains(o.Successor!.Character);
            string status = JoinedPlayer(world, o) ? "joined" : enslaved ? "enslaved" : state == UniqueState.Alive ? "alive" : succeeded ? "succeeded"
                : state == UniqueState.Imprisoned ? "jailed" : "dead";
            bool active = status is "alive" or "succeeded";
            int bounty = status == "alive" ? (int)Math.Round((data?.Db.Find(o.Character)?.GetInt("bounty amount") ?? 0) * (1 + GrowthOf(world, o.Index)))
                : succeeded ? (int)Math.Round((data?.Db.Find(o.Successor!.Character)?.GetInt("bounty amount") ?? o.Successor!.Bounty) * (1 + SuccessorGrowth(world, o.Index))) : 0;
            var camp = book.Get(o.Index);
            rows.Add(new Dictionary<string, object>
            {
                ["Name"] = o.Name, ["Faction"] = FactionOf(o), ["Status"] = status, ["Successor"] = succeeded ? o.Successor!.Name : "",
                ["Mood"] = active ? Mood(DoingOf(world, o.Index)) : "",
                ["Bounty"] = bounty, ["Regions"] = string.Join(",", o.Biomes), ["HasCamp"] = camp is not null,
                ["CampX"] = camp?.X ?? 0f, ["CampZ"] = camp?.Z ?? 0f,
                ["Known"] = atlas.Contains($"@@w:{o.Name}|", StringComparison.Ordinal),
            });
        }
        return rows;
    }

    static string Mood(int doing) => doing switch
    {
        OutlawNews.Raiding => "raiding", OutlawNews.LyingLow => "lying-low", OutlawNews.Gathering => "gathering", OutlawNews.Wounded => "wounded", _ => "",
    };

    string FactionOf(CampCode o) =>
        data is not null && data.Db.Find(o.Squad) is { } rec && SquadTemplate.From(rec).Faction is { } f && data.FactionIndex(f) is int i and >= 0
            && i < data.Factions.Count ? data.Factions[i].Name : "";

    /// <summary>The outlaw whose ground the point is in or nearest (camp, else the nearest cell of its regions), within
    /// <paramref name="within"/> world units; "" when none.</summary>
    public string OutlawAt(World world, float x, float z, float within)
    {
        string best = "";
        float bestD = within;
        foreach (var o in outlaws)
        {
            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive && !(o.Successor is not null && SuccessorActive(world, o.Index))) continue;
            float d = DistanceToGround(o.Index, x, z);
            if (d <= bestD) { bestD = d; best = o.Name; }
        }
        return best;
    }

    /// <summary>Another mod's band struck an outlaw's camp (WastelandApi.HideoutStruck): the outlaw lies low (or licks wounds) as after the
    /// squad's blows, but no reprisal comes after the squad. False for an unknown or dead outlaw.</summary>
    public bool StruckByOthers(World world, string name, bool bloodied, string by = "")
    {
        var o = outlaws.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (o is null || o.Cave || world.Uniques.StateOf(o.Character) != UniqueState.Alive && !(o.Successor is not null && SuccessorActive(world, o.Index))) return false;
        // their own people don't strike them (Dustlife's Slave Trader patrols walk past Slave Trader outlaws' camps)
        if (by.Length > 0 && ApiRows(world).First(r => (string)r["Name"] == o.Name)["Faction"] is string { Length: > 0 } own &&
            WarNews.SameFaction(EnglishNames.Faction(by.Trim()), EnglishNames.Faction(own))) return false;
        // a new mark is the band's doing: answered, so no reprisal; one still fresh from the squad's own blows keeps its reprisal
        if (book.Strike(o.Index, world.GameHours, bloodied)) book.Answer(o.Index, world.GameHours);
        LwState.For(world).Core.Set(OtherStrikeKey(o.Index), (int)world.GameHours + 1);
        return true;
    }

    /// <summary>When and whether another mod may strike an outlaw (WastelandApi version 6): the row's status, mood and Known, when they
    /// rose (a successor's takeover, else the game's start), the last strike by another mod, and whether their men are out after the squad.</summary>
    public (double After, string Answer) StrikeRules(World world, string name)
    {
        var o = outlaws.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(x.Successor?.Name, name, StringComparison.OrdinalIgnoreCase));
        if (o is null || o.Cave) return (-1, "unknown");      // nobody else's war band finds its way down there
        var row = ApiRows(world).First(r => (string)r["Name"] == o.Name);
        string status = (string)row["Status"];
        var core = LwState.For(world).Core;
        double rose = status == "succeeded" && core.Get(AtKey(o.Index)) is > 0 and var at ? at - 1 : 0;
        double? last = core.Get(OtherStrikeKey(o.Index)) is > 0 and var h ? h - 1 : null;
        bool story = book.Reprisals.Any(r => r.Outlaw == o.Index);
        return (CampRules.StrikableAfter(status, rose, last),
            CampRules.StrikeAnswer(status, (bool)row["Known"], (string)row["Mood"], story, world.GameHours, rose, last));
    }

    /// <summary>Living outlaws with a camp whose page the Atlas shows (the squad has heard of them): name, mood, camp (map marks).</summary>
    public IEnumerable<(string Name, string Doing, float X, float Z)> KnownCamps(World world)
    {
        string atlas = RecordHost.AtlasList;
        foreach (var o in outlaws)
            if (book.Get(o.Index) is { } e && world.Uniques.StateOf(o.Character) == UniqueState.Alive && atlas.Contains($"@@w:{o.Name}|", StringComparison.Ordinal))
                yield return (o.Name, InChains(o.Character) ? "in chains" : MapMarkRules.Doing(DoingOf(world, o.Index)), e.X, e.Z);
    }

    internal (float X, float Z)? TestCampPosition(string name)
    {
        if (!PlayTest.On) return null;
        var outlaw = outlaws.FirstOrDefault(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return outlaw is not null && book.Get(outlaw.Index) is { } camp ? (camp.X, camp.Z) : null;
    }

    internal IEnumerable<MapMark> ObservedMarks(World world, AtlasBook locations)
    {
        foreach (var o in outlaws)
            if (locations.Position("camp:" + o.Name, o.Name) is { } place && world.Uniques.StateOf(o.Character) == UniqueState.Alive &&
                !JoinedPlayer(world, o))
            {
                // seen in play (2026-12-04): Tchik of Seven Voices' camp moved about 1.6 km after it was heard of, and the squad found
                // the old spot empty. Word that's out of date says so (the new place isn't given away)
                bool moved = book.Get(o.Index) is { } now && MovedFrom(now.X, now.Z, place.X, place.Z);
                yield return new MapMark(MarkKind.Outlaw, place.X, place.Z, o.Name,
                    $"\t{(o.Cave ? "Outlaw's cave" : "Outlaw's camp")}\n\t{place.Line(world.GameHours)}{(moved ? "\n\tThey may have moved on since." : "")}", 1);
            }
    }

    /// <summary>Whether a camp now stands far enough from the place the squad knows of (more than 300 m) for that word to be out of date.</summary>
    internal static bool MovedFrom(float x, float z, float knownX, float knownZ) =>
        (x - knownX) * (x - knownX) + (z - knownZ) * (z - knownZ) > 3000f * 3000f;

    internal void HeardCamp(World world, int index, CharacterId speaker)
    {
        var table = world.Characters;
        if (!LwMod.Settings.OutlawCamps || AtlasSystem.For(world) is not { } atlas ||
            !table.TryResolveNext(speaker, out int slot) || table.Cold(slot) is not { IsPlayer: false } ||
            !GossipLink.InEarshot(world, table.Next[slot].Position) ||
            outlaws.FirstOrDefault(c => c.Index == index) is not { } camp || book.Get(index) is not { } entry ||
            CampTown(index) is not (> 0 and var town) || town > NewsTowns.Count) return;
        var cell = CampRules.CellOf(entry.X, entry.Z);
        var area = CampRules.CellCentre(cell.X, cell.Z);
        atlas.Locate(world, "camp:" + camp.Name, camp.Name, area.X, area.Z, NewsTowns[town - 1]);
    }

    /// <summary>The town names the camp word swaps list, in code order (set from lw_codes.json).</summary>
    internal static List<string> NewsTowns = [];

    /// <summary>The place in <see cref="NewsTowns"/> of <paramref name="site"/>, matching its current name first, then its translation and
    /// base TOWN record id; -1 when the list does not know it.</summary>
    internal static int NewsTownIndex(PopulationData? data, TownSite site)
    {
        for (int i = 0; i < NewsTowns.Count; i++)
            if (TownHeatSite.NameMatches(site, NewsTowns[i], StringComparison.OrdinalIgnoreCase)) return i;
        for (int i = 0; i < NewsTowns.Count; i++)
            if (TownHeatSite.Named(site, NewsTowns[i], StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The site <see cref="NewsTowns"/> names <paramref name="name"/> is, following renames by base record id; null when the world has none.</summary>
    internal static TownSite? NewsTownSite(PopulationData? data, string name)
    {
        if (data is null) return null;
        foreach (var site in data.Sites)
            if (TownHeatSite.Named(site, name, StringComparison.OrdinalIgnoreCase)) return site;
        return null;
    }

    /// <summary>The place in <see cref="NewsTowns"/> of a town given by any of its names, following renames by base record id; -1 when unknown.</summary>
    internal static int NewsTownIndexByName(PopulationData? data, string name)
    {
        string english = TownNames.Clean(TownNames.English(name));
        for (int i = 0; i < NewsTowns.Count; i++)
            if (string.Equals(TownNames.Clean(NewsTowns[i]), english, StringComparison.OrdinalIgnoreCase)) return i;
        if (data is not null)
        {
            foreach (var site in data.Sites)
            {
                if (!TownHeatSite.Named(site, name, StringComparison.OrdinalIgnoreCase)) continue;
                int index = NewsTownIndex(data, site);
                if (index >= 0) return index;
            }
        }
        return -1;
    }

    const int PassEvery = 300;                  // ticks between passes (10 game seconds)
    const float HoldStill = 1e9f;               // WaitLeft for a stand-in that must stay where it is
    const float HomeRadius = 60f;               // how far a loaded camp's people may stray from the spot

    static readonly string[] DoingNames = ["", "raiding", "lying low", "gathering men", "licking wounds"];

    /// <summary>The system of the world that ticked last; the F10 row reads it.</summary>
    internal static OutlawCampsSystem? Latest;
    /// <summary>The world this system last ticked in (the API's reads).</summary>
    internal World? LastWorld;

    readonly CampBook book = new();
    readonly bool hasCaves = outlaws.Any(o => o.Cave);

    /// <summary>The reprisal parties out after the squad, by outlaw name (WastelandApi).</summary>
    internal IEnumerable<(string Outlaw, float X, float Z)> ReprisalParties() =>
        book.Reprisals.Select(r => (outlaws.FirstOrDefault(o => o.Index == r.Outlaw)?.Name ?? "?", r.X, r.Z));
    readonly Dictionary<int, List<(int X, int Z)>> cellsOf = [];
    readonly Dictionary<int, int> pinned = [];      // platoon id -> the squad id last pinned (a camp gets a new squad each time it loads)
    List<(float X, float Z)>? towns;
    string lastSummary = "camps are off (the Squad record window's Settings tab)";
    bool warned;

    // ---- outlaws who react ----

    /// <summary>Blows on an outlaw or its people by the squad (or its hired blades), queued by the hit observer and applied in the slow step.</summary>
    readonly List<(int Outlaw, bool Bloodied)> blows = [];
    Dictionary<string, CampCode>? bySquad, byCharacter;

    public void HitResolved(World world, in CombatHit hit)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(hit.Attacker, out int a) || table.Cold(a) is not { } attacker) return;
        NoteCustodyKnockout(world, hit, attacker);
        if (attacker.IsPlayer ? OtherModsPeople.Runs(world, attacker) : !IsHiredBy(world, attacker)) return;
        if (ArenaLink.Sport(world, hit.Attacker, hit.Victim)) return;          // a bout in Proving Grounds' arena strikes no outlaw
        if (!table.TryResolveNext(hit.Victim, out int v) || table.Cold(v) is not { IsPlayer: false } victim) return;
        bySquad ??= outlaws.ToDictionary(o => o.Squad);
        byCharacter ??= outlaws.ToDictionary(o => o.Character);
        CampCode? o = world.Uniques.RecordOf(hit.Victim) is { } rec && byCharacter.TryGetValue(rec, out var named) ? named : null;
        if (o is null && victim.SquadId >= 0)
        {
            foreach (var p in world.Platoons.All)
                if (p is not null && p.SquadId == victim.SquadId) { bySquad.TryGetValue(p.TemplateId, out o); break; }
        }
        if (o is null || o.Cave) return;                     // they don't move camp or send men after anyone
        bool bloodied = victim.Medical is { } m && (m.Dead || m.Incapacitated);
        blows.Add((o.Index, bloodied));
    }

    static bool IsHiredBy(World world, CharacterCold c) => LwDeedsSystem.IsHired(world, c);

    /// <summary>What an outlaw is doing in this world (the news roll, unless the squad shook them lately).</summary>
    public int DoingOf(World world, int outlaw) =>
        outlaws.FirstOrDefault(o => o.Index == outlaw) is { } person && (person.Cave || InChains(person.Character))
            ? 0 : CampRules.Doing(world.Seed, outlaw, world.GameHours, book.StruckOf(outlaw));

    /// <summary>For the dialogue conditions when no system has ticked yet: the plain news roll.</summary>
    public static int DoingIn(World world, int outlaw) => For(world) is { } camps
        ? camps.Jailed(world, outlaw) ? 0 : camps.DoingOf(world, outlaw)
        : OutlawNews.Doing(world.Seed, outlaw, world.GameHours);

    /// <summary>Whether this outlaw sits in a cage (a town jail or the squad's own): no raiding or recruiting news about them, and no
    /// growing price (seen in a player's log: a jailed boss was still "gathering men" and her bounty kept rising).</summary>
    public bool Jailed(World world, int outlaw) =>
        outlaws.FirstOrDefault(x => x.Index == outlaw) is { } o && world.Uniques.StateOf(o.Character) == UniqueState.Imprisoned;

    void ApplyBlows(World world)
    {
        foreach (var (index, bloodied) in blows)
        {
            if (!book.Strike(index, world.GameHours, bloodied)) continue;
            var o = outlaws.First(x => x.Index == index);
            if (world.Uniques.StateOf(o.Character) == UniqueState.Alive)
                LwMod.Log($"outlaws react: your squad struck {o.Name}'s people (day {world.GameHours / 24:0.0}); they {(bloodied ? "lick their wounds" : "lie low")} and move camp");
        }
        blows.Clear();
    }

    // ---- outlaw reprisals ----

    /// <summary>Squads (by squad id) that are an outlaw's reprisal party, for the demand line's condition (rebuilt every pass).</summary>
    volatile Dictionary<int, int> reprisalSquads = [];

    /// <summary>Why a play test's asked-for party can't be sent, or null (PlayTestShortcuts).</summary>
    internal string? WhyNoReprisal(World world, CampCode o) =>
        !LwMod.Settings.OutlawReprisals ? "Turn on outlaw reprisals first."
        : o.Reprisal is null ? $"{o.Name} has no men to send."
        : world.Uniques.StateOf(o.Character) != UniqueState.Alive || InChains(o.Character) ? $"{o.Name} is dead or locked up."
        : JoinedPlayer(world, o) ? $"{o.Name} is in your squad."
        : book.Reprisals.Any(r => r.Outlaw == o.Index) ? $"{o.Name}'s men are already on their way." : null;

    /// <summary>Whether a character is one of this outlaw's reprisal party.</summary>
    public bool InReprisalOf(World world, CharacterId who, int outlaw)
    {
        var table = world.Characters;
        return table.TryResolveNext(who, out int s) && table.Cold(s) is { } c && reprisalSquads.TryGetValue(c.SquadId, out int o) && o == outlaw;
    }

    readonly Presence<(int, double)> parties = new();

    readonly HashSet<(int, double)> reprisalsWaiting = [];  // parties told of in the log as waiting outside a town
    bool reprisalsNow;                                      // a save just loaded (WorldReady): pass at the next tick the squad is seen

    void Reprisals(World world, PopulationSystem pop, PopulationData d)
    {
        var players = Pursuit.Players(world);
        if (players.Count == 0) return;                     // (the first ticks after a load: kept for the next tick)
        reprisalsNow = false;
        double now = world.GameHours;
        foreach (var o in outlaws)
        {
            var mark = book.StruckOf(o.Index);
            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive || JoinedPlayer(world, o) || InChains(o.Character)
                || o.Reprisal is null || !PlayTestShortcuts.WantsReprisal(world, o.Character) &&
                    !ReprisalRules.Due(world.Seed, o.Index, mark, now, book.AnsweredOf(o.Index)) || book.Reprisals.Any(r => r.Outlaw == o.Index)) continue;
            var near = players[0];
            if (Pursuit.StartNear(world, $"reprisal:{o.Name}:{mark?.Hours ?? now}", near, players) is not { } at
                || !(PlayTestShortcuts.WantsReprisal(world, o.Character) ? RivalryLink.MaySend(world, PartyClaims.Reprisal(o.Name, now))
                    : ComposerLink.MaySend(world, PartyClaims.Reprisal(o.Name, now), new("reprisal", "outlaw:" + o.Name, BeatRules.Reprisal, HunterRules.GiveUpAfter)))) continue;
            if (Pursuit.Make(world, pop, d, o.Reprisal, $"lw:reprisal:{o.Name}:{world.Tick}", at, near) is not { } party) continue;
            var reprisal = new Reprisal(o.Index, now, at.X, at.Z);
            book.Sent(reprisal with { Tagged = Pursuit.Mark(party, ReprisalTag(reprisal)) }, mark?.Hours ?? now);
            PlayTestShortcuts.ReprisalSent(world, o.Character);
            world.PostRoadAlert($"Word on the road: {o.Name} has not forgotten you. Men are coming.", keep: true);
            LwMod.Log($"outlaw reprisal: {o.Name} sent a party from {at.X:0} {at.Z:0}, day {now / 24:0.0}");
            RecapLink.Moment($"{o.Name} sent men after your squad.", "the road", 70);
        }

        var claimed = new HashSet<int>();
        var squads = new Dictionary<int, int>();
        foreach (var r in book.Reprisals.ToList())
        {
            var o = outlaws.First(x => x.Index == r.Outlaw);
            string tag = ReprisalTag(r);
            var (p, ambiguous, legacyDead) = o.Reprisal is null ? (null, false, false)
                : Pursuit.MatchParty(world, o.Reprisal, tag, r.X, r.Z, r.Tagged, claimed);
            if (ambiguous) continue;
            bool tagged = r.Tagged;
            if (p is { Dead: false }) tagged = Pursuit.Mark(p, tag) || tagged;
            bool late = now - r.SentHours > ReprisalRules.GiveUpAfter || now < r.SentHours;
            var key = (r.Outlaw, r.SentHours);
            Func<float, float, bool> inTown = (x, z) => HuntersSystem.TownAround(d, [(x, z)]) is not null;
            var party = new PursuitWins.Party(tag, o.Name, $"The men {o.Name} sent", "the road", Crew: false, (int)r.SentHours);
            var stage = PursuitWins.Look(world, p, party, players, inTown);
            if (stage != PursuitWins.Stage.Hunting)
            {
                if (stage == PursuitWins.Stage.Leaving)
                {
                    claimed.Add(p!.Id);
                    PlatoonRetention.Track(world, p, tag, PlatoonRetention.Kind.Reprisal, r.SentHours, r.SentHours + ReprisalRules.GiveUpAfter);
                    book.Update(r, r with { X = p.Position.X, Z = p.Position.Y, Tagged = tagged });
                    continue;
                }
                if (p is not null)
                {
                    PlatoonRetention.Release(world, p, tag);
                    Pursuit.Release(p);
                    Pursuit.EndFollow(world, p);
                }
                book.Done(r);
                parties.Forget(key);
                reprisalsWaiting.Remove(key);
                LwMod.Log($"outlaw reprisal: {o.Name}'s party did what it came for and went home");
                continue;
            }
            var seen = parties.Check(world, key, p is not null, waitForNotice: tagged && !late && PlatoonFates.Available);
            string? gone = p is null && tagged ? PlatoonFates.Take(world, tag) : null;
            if (gone is null && seen == Presence<(int, double)>.Verdict.AwaitNotice) continue;

            if (gone is not null && PlatoonFates.KilledByOthers(gone))
            {
                FinishReprisalWipe(world, r, tag, o.Name);
                continue;
            }
            bool replace = gone is not null ? PlatoonFates.NotBeaten(gone) : seen == Presence<(int, double)>.Verdict.PlaceAgain && !legacyDead;
            if (p is null && replace && !late && o.Reprisal is not null)
            {
                var at = (r.X, r.Z);
                if (CampRules.MayMove(at, at, players))
                    p = Pursuit.Make(world, pop, d, o.Reprisal, $"lw:reprisal:{o.Name}:{r.SentHours:0.00}", at, players[0]);
                if (p is null)
                {
                    if (gone is not null) PlatoonFates.Tell(world, tag, gone);
                    else parties.Forget(key);
                    continue;
                }
                tagged = Pursuit.Mark(p, tag) || tagged;
                parties.Check(world, key, found: true);
                if (gone is null) LwMod.Log($"outlaw reprisal: {o.Name}'s party missing from the save was placed again at {r.X:0} {r.Z:0}");
                else PlaytestLog.Event(world, "outlaw reprisal", tag, "restored after removal", gone);
            }
            bool lost = p is not null && !p.Dead && Pursuit.Beaten(world, p);
            if (p is null || p.Dead || late || lost)
            {
                bool beaten = !late && (p is null || p.Dead || lost);
                if (p is not null && !p.Dead)
                {
                    PlatoonRetention.Release(world, p, tag);
                    Pursuit.Release(p);
                    Pursuit.EndFollow(world, p);
                }
                book.Done(r);
                parties.Forget(key);
                reprisalsWaiting.Remove(key);
                if (beaten)
                {
                    long back = PursuitWins.Beaten(world, party, p);
                    if (back > 0) world.PostShown(FormattableString.Invariant($"The men {o.Name} sent are finished. You took back the {back:N0} cats."));
                    RecapLink.Moment($"The men {o.Name} sent after your squad were cut down.", "the road", 70);
                }
                else PursuitWins.Ended(world, tag);
                LwMod.Log($"outlaw reprisal: {o.Name}'s party is {(beaten ? "gone (beaten)" : "giving up")}");
                continue;
            }
            claimed.Add(p.Id);
            PlatoonRetention.Track(world, p, tag, PlatoonRetention.Kind.Reprisal, r.SentHours, r.SentHours + ReprisalRules.GiveUpAfter);
            // Like bounty crews and rivals: they go for squad members outside any town, and wait outside it while everyone is in one. They
            // used to follow the squad in and die to the gate guards (SWEEP.md F5).
            var prey = players.Where(pl => !inTown(pl.X, pl.Z)).ToList();
            if (prey.Count == 0 && HuntersSystem.TownAround(d, players) is { } town)
            {
                Pursuit.WaitOutside(world, p, town.Centre, Pursuit.WaitRadius(world, d, p, town.Radius, town.Node, out bool siege), approach: true);
                if (reprisalsWaiting.Add(key))
                    LwMod.Log($"outlaw reprisal: {o.Name}'s party waits outside {town.Name}{(siege ? ", clear of the siege" : "")}");
            }
            else
            {
                if (reprisalsWaiting.Remove(key)) LwMod.Log($"outlaw reprisal: {o.Name}'s party comes on again: the squad is out of town");
                var (won, lostTo) = PursuitWins.History(world, o.Name);
                Pursuit.Steer(world, p, prey, BarkLines.Reprisal(o.Name, (int)r.SentHours, won, lostTo), null, rivalCue: false, inTown);
            }
            if (p.State == PlatoonState.Loaded && p.SquadId >= 0) squads[p.SquadId] = o.Index;
            book.Update(r, r with { X = p.Position.X, Z = p.Position.Y, Tagged = tagged });
        }
        reprisalSquads = squads;
        RivalryLink.Keep(world, "reprisal:", book.Reprisals
            .Select(r => PartyClaims.Reprisal(outlaws.First(x => x.Index == r.Outlaw).Name, r.SentHours)).ToList());
    }

    internal bool ReprisalWipedOut(World world, Platoon platoon, string tag)
    {
        foreach (var reprisal in book.Reprisals)
        {
            if (ReprisalTag(reprisal) != tag) continue;
            var outlaw = outlaws.FirstOrDefault(o => o.Index == reprisal.Outlaw);
            if (outlaw?.Reprisal != platoon.TemplateId) return false;
            FinishReprisalWipe(world, reprisal, tag, outlaw.Name);
            return true;
        }
        return false;
    }

    void FinishReprisalWipe(World world, Reprisal reprisal, string tag, string outlaw)
    {
        PursuitWins.Ended(world, tag);
        book.Done(reprisal);
        parties.Forget((reprisal.Outlaw, reprisal.SentHours));
        world.PostRoadAlert($"The men {outlaw} sent after your squad are gone. The road finished them first.", keep: true);
        PlaytestLog.Event(world, "outlaw reprisal", tag, "wiped out off screen", outlaw);
    }

    static string ReprisalTag(Reprisal r) => FormattableString.Invariant($"lw:reprisal:{r.Outlaw}:{r.SentHours:R}");

    // ---- gossip that points ----

    List<(float X, float Z)>? newsTownPos;

    /// <summary>1 + the place in <see cref="NewsTowns"/> of the town nearest the outlaw's camp; 0 when no camp is known.</summary>
    public int CampTown(int outlaw) => Place(outlaw).Town;

    /// <summary>Which way the camp lies from that town (1-8 from north clockwise, 9 right by it); 0 when no camp is known.</summary>
    public int CampDir(int outlaw) => Place(outlaw).Dir;

    internal CampCode? LocalReport(World world, string town, CharacterCold speaker, Vector3 at)
    {
        if (!LwMod.Settings.OutlawCamps) return null;
        int townCode = NewsTownIndexByName(data, town) + 1;
        if (townCode == 0) return null;

        CampCode? closest = null;
        float best = Math.Max(1, LwMod.Settings.NewsReach) * CampRules.Km;
        foreach (var outlaw in outlaws)
        {
            if (outlaw.Cave || book.Get(outlaw.Index) is not { } camp || speaker.RecordId == outlaw.Character ||
                world.Uniques.StateOf(outlaw.Character) != UniqueState.Alive ||
                JoinedPlayer(world, outlaw) || InChains(outlaw.Character)) continue;
            float distance = Vector2.Distance(new Vector2(camp.X, camp.Z), new Vector2(at.X, at.Z));
            if (distance > best || CampTown(outlaw.Index) != townCode) continue;
            closest = outlaw;
            best = distance;
        }
        return closest;
    }

    /// <summary>Whoever leads a gang that is up to something within the news reach of a place, raiders first, then those taking on men, then the nearest:
    /// what a townsman asked for news has left when the board is empty and no camp is known (moving camps are off by default). Meitou #3428:
    /// asked twice on days 69 to 71, with two dozen outlaws about, people said "Same as ever." both times.</summary>
    internal List<(string Name, int Doing)> LocalDoings(World world, CharacterCold speaker, Vector3 at)
    {
        float reach = Math.Max(1, LwMod.Settings.NewsReach) * CampRules.Km;
        var near = new List<(string Name, int Doing, float Distance)>();
        foreach (var o in outlaws)
        {
            bool alive = world.Uniques.StateOf(o.Character) == UniqueState.Alive && !JoinedPlayer(world, o);
            if (!alive && !SuccessorLeads(world, o.Index)) continue;
            string character = alive ? o.Character : o.Successor!.Character;
            if (speaker.RecordId == character || InChains(character)) continue;
            int doing = DoingOf(world, o.Index);
            if (doing is not (OutlawNews.Raiding or OutlawNews.Gathering or OutlawNews.LyingLow or OutlawNews.Wounded)) continue;
            float distance = DistanceToGround(o.Index, at.X, at.Z);
            if (distance <= reach) near.Add((alive ? o.Name : o.Successor!.Name, doing, distance));
        }
        return near.OrderBy(n => n.Doing switch { OutlawNews.Raiding => 0, OutlawNews.Gathering => 1, _ => 2 }).ThenBy(n => n.Distance)
            .Select(n => (n.Name, n.Doing)).ToList();
    }

    (int Town, int Dir) Place(int outlaw)
    {
        if (book.Get(outlaw) is not { } e || data is null || NewsTowns.Count == 0) return (0, 0);
        newsTownPos ??= NewsTowns.Select(name => NewsTownSite(data, name))
            .Select(site => site is null ? (float.NaN, float.NaN) : (site.Position.X, site.Position.Z)).ToList();
        var known = newsTownPos.Select((p, i) => (p, i)).Where(t => !float.IsNaN(t.p.Item1)).ToList();
        int k = CampRules.NearestIndex(e.X, e.Z, known.Select(t => t.p).ToList());
        if (k < 0) return (0, 0);
        var (tx, tz) = known[k].p;
        return (known[k].i + 1, CampRules.Direction(tx, tz, e.X, e.Z));
    }

    /// <summary>How far a point is from the outlaw's ground: its camp when the helper knows it, else the nearest cell of its zones;
    /// float.MaxValue when neither is known (no region map).</summary>
    public float DistanceToGround(int outlaw, float x, float z)
    {
        float best = float.MaxValue;
        if (CodeOf(outlaw) is { Cave: true } inCave)         // the way in, and nowhere at all until they have a cave
            return homes.TryGetValue(inCave.Character, out var home) ? Vector2.Distance(new(home.X, home.Z), new(x, z)) : best;
        if (book.Get(outlaw) is { } e) best = MathF.Sqrt((e.X - x) * (e.X - x) + (e.Z - z) * (e.Z - z));
        if (data?.Biomes is not null && outlaws.FirstOrDefault(o => o.Index == outlaw) is { } code)
        {
            foreach (var (cx, cz) in CellsOf(data, code))
            {
                var (mx, mz) = CampRules.CellCentre(cx, cz);
                best = Math.Min(best, MathF.Sqrt((mx - x) * (mx - x) + (mz - z) * (mz - z)));
            }
        }
        return best;
    }

    /// <summary>How far whoever offers a contract is from the outlaw: from their camp or their squad where one is out in the world (it may be
    /// at the other end of their ground), else from their ground. The outlaw is then placed on the near side of it.</summary>
    public float DistanceToOffer(World world, int outlaw, float x, float z)
    {
        if (Unsettled(outlaw)) return float.MaxValue;
        if (book.Get(outlaw) is { } camp) return MathF.Sqrt((camp.X - x) * (camp.X - x) + (camp.Z - z) * (camp.Z - z));
        if (outlaws.FirstOrDefault(o => o.Index == outlaw) is { } code &&
            SquadsOut(world).TryGetValue(code.Successor is { } heir && SuccessorLeads(world, outlaw) ? heir.Squad : code.Squad, out var at))
            return Vector2.Distance(at, new Vector2(x, z));
        return DistanceToGround(outlaw, x, z);
    }

    World? squadsOutIn;
    long squadsOutTick = -1;
    readonly Dictionary<string, Vector2> squadsOut = new(StringComparer.Ordinal);

    /// <summary>Where each outlaw's squad is now, read once a tick: everyone in sight is asked about every contract.</summary>
    Dictionary<string, Vector2> SquadsOut(World world)
    {
        if (ReferenceEquals(squadsOutIn, world) && squadsOutTick == (long)world.Tick) return squadsOut;
        squadsOutIn = world;
        squadsOutTick = (long)world.Tick;
        squadsOut.Clear();
        if (squadLeaders is null)
        {
            squadLeaders = new(StringComparer.Ordinal);
            foreach (var o in outlaws)
            {
                squadLeaders.TryAdd(o.Squad, o.Character);
                if (o.Successor is { } heir) squadLeaders.TryAdd(heir.Squad, heir.Character);
            }
        }
        foreach (var p in world.Platoons.All)
            if (p is not null && !p.Dead && !p.Imprisoned && squadLeaders.TryGetValue(p.TemplateId, out var leader) && !HeldByAnotherMod(p) &&
                !ARivalsWithout(world, leader, p) &&
                (IsPersistent(p) || !squadsOut.ContainsKey(p.TemplateId))) squadsOut[p.TemplateId] = p.Position;
        return squadsOut;
    }

    Dictionary<string, string>? squadLeaders;

    // ---- successors ----

    World? seenWorld;                                  // for the F10 row (the debug context carries no world)
    readonly HashSet<int> remadeSuccessors = [];
    object? remadeIn;                                  // the world remadeSuccessors belongs to (a game loaded in the same run starts again)
    // The user (2026-12-22): wait before a successor takes over, in case the outlaw gets out, and have them step down once the outlaw is out
    // and hasn't been caught again within a few hours.
    public const double SuccessorDelayHours = 72;     // three game days after the outlaw is first seen dead
    public const double SuccessorJailedHours = 120;   // five for one in a cell, who may yet get out
    public const double StepDownHours = 6;            // how long an outlaw must be free before the successor gives the gang back
    static string RoadDeathKey(int index) => $"@outlaw road death {index}";

    internal void OutsideDeath(World world, string record, LwDeeds deeds, int killerFaction, Vector3? at)
    {
        var outlaw = outlaws.FirstOrDefault(o => o.Character == record);
        if (outlaw is null || !RecordHost.AtlasList.Contains($"@@w:{outlaw.Name}|", StringComparison.Ordinal)) return;
        var core = LwState.For(world).Core;
        string key = RoadDeathKey(outlaw.Index);
        if (core.Get(key) != 0) return;
        core.Set(key, 1);

        string faction = deeds.FactionName(killerFaction);
        string? town = at is { } point ? deeds.TownAt(point).Town : null;
        string whom = deeds.Record.SoldAlive(outlaw.Name) ? $"{outlaw.Name} got loose after the squad turned them in, and" : outlaw.Name;
        string description = $"{whom} was killed{(faction.Length > 0 ? $" by {faction}" : "")}{(town is null ? " on the road" : $" near {town}")}.";
        deeds.Record.Note(description, world.GameHours, town ?? "the road");
        if (LwMod.Settings.RoadAlerts) deeds.Pending.Add("Word on the road: " + description);
        PlaytestLog.Event(world, "outlaw", record, "killed off screen", faction);
    }

    static string DownKey(int index) => $"@succdown {index}";
    static string UpKey(int index) => $"@succup {index}";
    static string AtKey(int index) => $"@succat {index}";
    static string BackKey(int index) => $"@succback {index}";    // game hour + 1 the outlaw was first seen free again after the takeover (0: isn't)

    static double WaitFor(World world, CampCode o) =>
        world.Uniques.StateOf(o.Character) == UniqueState.Dead ? SuccessorDelayHours : SuccessorJailedHours;
    static string OtherStrikeKey(int index) => $"@otherstrike {index}";   // game hour + 1 of the last strike by another mod (0: none)

    /// <summary>
    /// How much a successor's price has grown since they took over (0 to 1: up to double): a tenth for each stretch the gang spent raiding
    /// since then, the same rule as the outlaw before them (the gang's stretches carry on from the outlaw's).
    /// </summary>
    public double SuccessorGrowth(World world, int index)
    {
        if (!SuccessorActive(world, index)) return 0;
        int at = LwState.For(world).Core.Get(AtKey(index)) - 1;
        if (at < 0) return 0;
        long from = OutlawNews.Period(index, at), now = OutlawNews.Period(index, world.GameHours);
        int n = 0;
        for (long p = from + 1; p <= now && p - from <= 400; p++)
            if (OutlawNews.DoingIn(world.Seed, index, p) == OutlawNews.Raiding) n++;
        return CampRules.Growth(n + CaravansOf(world, outlaws.First(x => x.Index == index).Successor!.Character));
    }

    /// <summary>Whether outlaw <paramref name="index"/>'s successor has taken over and is still alive (in slavers' chains or not: <see cref="SuccessorLeads"/>).</summary>
    public bool SuccessorActive(World world, int index)
    {
        if (outlaws.FirstOrDefault(x => x.Index == index) is not { Successor: { } sc }) return false;
        return LwState.For(world).Core.Get(UpKey(index)) == 1 && CanLead(world, sc);
    }

    CampCode? CodeOf(int index) => outlaws.FirstOrDefault(x => x.Index == index);

    /// <summary>Who the outlaw log speaks of: the outlaw while alive, their successor once one leads, null with neither (Meitou #3428: Sarn
    /// Ashvael, killed by wolves on day 60, was logged as "raiding" on day 70 while Gristle Mott led the gang).</summary>
    internal static string? LoggedAs(World world, int index, string name)
    {
        if (For(world) is not { } camps || camps.CodeOf(index) is not { } o ||
            world.Uniques.StateOf(o.Character) != UniqueState.Dead && !JoinedPlayer(world, o)) return name;
        return o.Successor is { } sc && camps.SuccessorActive(world, index) ? $"{sc.Name} (after {name})" : null;
    }

    /// <summary>Whether they lead the gang now: a successor in slavers' chains doesn't, and there is no contract on them (SWEEP.md F4).</summary>
    public bool SuccessorLeads(World world, int index) =>
        SuccessorActive(world, index) && outlaws.First(x => x.Index == index).Successor is { } sc && !InChains(sc.Character);

    /// <summary>
    /// Places each successor whose outlaw has been dead or jailed long enough: one of the gang, under a new name, on the same ground (a camp-like
    /// spot out of every player's sight), walking the ground from spot to spot afterwards. An outlaw who gets out and stays out
    /// for <see cref="StepDownHours"/> has the gang back, and the wait starts afresh if they are lost again (SWEEP.md F6).
    /// </summary>
    void Successors(World world, PopulationSystem pop, PopulationData d)
    {
        var core = LwState.For(world).Core;
        var players = PlayerPositions(world);
        towns ??= d.Sites.Select(s => (s.Position.X, s.Position.Z)).ToList();
        foreach (var o in outlaws)
        {
            if (o.Successor is not { } sc || HeldTruth.Unsettled(world, o.Character)) continue;
            // one who joined the squad is as gone to the gang as a jailed one
            bool joined = JoinedPlayer(world, o);
            if (!joined && world.Uniques.StateOf(o.Character) == UniqueState.Alive)
            {
                // back on their feet before anyone took over: the wait starts afresh next time
                if (core.Get(UpKey(o.Index)) != 1)
                {
                    if (core.Get(DownKey(o.Index)) == 0) continue;
                    core.Set(DownKey(o.Index), 0);
                    core.Set(UpKey(o.Index), 0);
                    LwMod.Log($"outlaw successors: {o.Name} is back; {sc.Name} stays put");
                    continue;
                }
                if (StepsDown(world, core, o, sc)) continue;
                KeepOut(world, pop, d, o, sc, players);
                continue;
            }
            if (core.Get(BackKey(o.Index)) != 0)
            {
                core.Set(BackKey(o.Index), 0);
                LwMod.Log($"outlaw successors: {o.Name} didn't stay out for long; {sc.Name} keeps the gang");
            }
            int day = (int)(world.GameHours / 24);
            int down = core.Get(DownKey(o.Index));
            if (down == 0)
            {
                core.Set(DownKey(o.Index), day + 1);
                bool bySquad = SquadKilled.Contains(o.Character);
                LwMod.Log($"outlaw successors: {o.Name} is gone (day {day}{(joined ? ", in the squad" : bySquad ? ", killed by the squad" : "")}); {sc.Name} takes over in a few days");
                // killed by someone else: say so, once the squad has heard of them (the squad's own kills are in its record already)
                if (!bySquad && core.Get(RoadDeathKey(o.Index)) == 0 && world.Uniques.StateOf(o.Character) == UniqueState.Dead && RecordHost.AtlasList.Contains($"@@w:{o.Name}|", StringComparison.Ordinal))
                    world.PostRoadAlert($"Word on the road: {o.Name} is dead, and not by your hand. Someone else got there first.", keep: true);
                continue;
            }
            int up = core.Get(UpKey(o.Index));
            if (up == 1)
            {
                KeepOut(world, pop, d, o, sc, players);
                continue;
            }
            if (up != 0 || world.GameHours - (down - 1) * 24.0 < WaitFor(world, o) &&
                !PlayTestShortcuts.FastSuccessor(world, o.Character)) continue;
            if (!CanLead(world, sc)) continue;         // dead, held or with the squad since the last time: nobody takes over
            long period = CampRules.Key(o.Index, world.GameHours, null);
            int doing = CampRules.Doing(world.Seed, o.Index, world.GameHours, null);
            // one who led before and stepped down may still be about with the gang
            var gang = world.Platoons.All.FirstOrDefault(x => x is not null && !x.Dead && x.TemplateId == sc.Squad);
            (float X, float Z) at;
            if (gang is not null)
            {
                gang.Persistent = true;
                at = (gang.Position.X, gang.Position.Y);
            }
            else
            {
                if (SpotFor(world, d, o, period, doing) is not { } spot || !CampRules.MayMove(spot, spot, players)) continue;
                var next = SpotFor(world, d, o, period + 1, doing) ?? spot;
                if (Pursuit.Make(world, pop, d, sc.Squad, "lw:succ:" + sc.Name, spot, next) is null) { core.Set(UpKey(o.Index), 2); continue; }
                at = spot;
            }
            core.Set(UpKey(o.Index), 1);
            PlayTestShortcuts.ClearSuccessor(world, o.Character);
            core.Set(AtKey(o.Index), (int)world.GameHours + 1);
            world.PostRoadAlert($"Word on the road: {sc.Name} has taken over {o.Name}'s gang.", keep: true);
            RecapLink.Moment($"{sc.Name} took over {o.Name}'s gang.", "the wastes", 55);
            LwMod.Log($"outlaw successors: {sc.Name} took over {o.Name}'s gang at {at.X:0} {at.Z:0}, day {day}");
        }
    }

    static bool CanLead(World world, SuccessorCode sc) =>
        world.Uniques.StateOf(sc.Character) == UniqueState.Alive && !(world.Uniques.Find(sc.Character) is { } who && !who.Handle.IsNone
            && world.Characters.TryResolveNext(who.Handle, out int slot) && world.Characters.Cold(slot) is { IsPlayer: true });

    /// <summary>
    /// The outlaw is alive while their successor has the gang: once they've been free long enough the successor steps down. Not while they are
    /// in slavers' chains, and not while the squad has a contract on the successor (whoever hired them said that one runs the gang, and a
    /// target who goes back to the ranks might never be met). True when it's done.
    /// </summary>
    bool StepsDown(World world, LwCore core, CampCode o, SuccessorCode sc)
    {
        if (InChains(o.Character))
        {
            if (core.Get(BackKey(o.Index)) != 0) core.Set(BackKey(o.Index), 0);
            return false;
        }
        int back = core.Get(BackKey(o.Index));
        if (back == 0)
        {
            core.Set(BackKey(o.Index), (int)world.GameHours + 1);
            LwMod.Log($"outlaw successors: {o.Name} is out again; {sc.Name} steps down if they're still free in {StepDownHours:0} hours");
            return false;
        }
        if (world.GameHours - (back - 1) < StepDownHours) return false;
        bool led = SuccessorLeads(world, o.Index);
        var state = LwState.For(world);
        if (led && JobsPage.Details.Any(job => job.Value.TargetRecord == sc.Character && LwCore.IsOpen(job.Key, state.Get(job.Key)))) return false;

        core.Set(UpKey(o.Index), 0);
        core.Set(DownKey(o.Index), 0);
        core.Set(AtKey(o.Index), 0);
        core.Set(BackKey(o.Index), 0);
        remadeSuccessors.Remove(o.Index);
        foreach (var p in world.Platoons.All)
            if (p is not null && !p.Dead && p.TemplateId == sc.Squad)
            {
                p.Persistent = false;                  // back in the ranks: their squad goes its own way
                if (p.State == PlatoonState.Unloaded) p.WaitLeft = 0;
            }
        world.PostRoadAlert(led ? $"Word on the road: {o.Name} is out and has the gang back. {sc.Name} stepped down."
            : $"Word on the road: {o.Name} is out and has the gang back.", keep: true);
        RecapLink.Moment($"{o.Name} got out and took the gang back.", "the wastes", 55);
        LwMod.Log($"outlaw successors: {o.Name} has the gang back; {sc.Name} {(led ? "stepped down" : "was gone already")}");
        return true;
    }

    /// <summary>Keeps the successor's gang in the world and moving while they lead.</summary>
    void KeepOut(World world, PopulationSystem pop, PopulationData d, CampCode o, SuccessorCode sc, List<(float X, float Z)> players)
    {
        if (!CanLead(world, sc) && world.Uniques.StateOf(sc.Character) == UniqueState.Alive) return;     // with the squad now: no gang to keep
        // a successor's squad never loaded near the squad is not in Meitou's save: after a load, place it again on the ground (once)
        if (!ReferenceEquals(remadeIn, world)) { remadeSuccessors.Clear(); remadeIn = world; }
        bool there = world.Platoons.All.Any(x => x is not null && !x.Dead && x.TemplateId == sc.Squad);
        // the session's one placing is spent only once the gang is found or placed: a spot the squad stood on used to spend it, and
        // the gang never came back (from a review of the code). Seen and then gone this session: beaten, not placed again.
        if (there) remadeSuccessors.Add(o.Index);
        else if (world.Uniques.StateOf(sc.Character) == UniqueState.Alive && !remadeSuccessors.Contains(o.Index))
        {
            long per = CampRules.Key(o.Index, world.GameHours, null);
            int doingNow = CampRules.Doing(world.Seed, o.Index, world.GameHours, null);
            if (SpotFor(world, d, o, per, doingNow) is { } spot && CampRules.MayMove(spot, spot, players)
                && Pursuit.Make(world, pop, d, sc.Squad, "lw:succ:" + sc.Name, spot, SpotFor(world, d, o, per + 1, doingNow) ?? spot) is not null)
            {
                remadeSuccessors.Add(o.Index);
                LwMod.Log($"outlaw successors: {sc.Name}'s gang was not in the save; placed again on {o.Name}'s ground");
            }
        }
        Roam(world, d, o, sc);
    }

    /// <summary>The F10 row: each outlaw that is gone, and where their successor stands.</summary>
    public string SuccessorSummary()
    {
        if (seenWorld is not { } world) return "no world yet";
        var core = LwState.For(world).Core;
        var rows = new List<string>();
        foreach (var o in outlaws)
        {
            int down = core.Get(DownKey(o.Index)), up = core.Get(UpKey(o.Index)), back = core.Get(BackKey(o.Index));
            bool alive = world.Uniques.StateOf(o.Character) == UniqueState.Alive;
            if (o.Successor is not { } sc || alive && up != 1) continue;
            string st = alive ? back == 0 ? "has the gang still" : FormattableString.Invariant($"steps down in {Math.Max(0, StepDownHours - (world.GameHours - (back - 1))):0.0} hours ({o.Name} is out)")
                : up == 1 ? (world.Uniques.StateOf(sc.Character) == UniqueState.Alive ? "has taken over" : "is gone too")
                : !CanLead(world, sc) ? "can't take over" : up == 2 ? "could not be placed" : down == 0 ? "not noticed yet"
                : $"takes over in {Math.Max(0, WaitFor(world, o) - (world.GameHours - (down - 1) * 24.0)) / 24:0.0} days";
            rows.Add($"{o.Name} -> {sc.Name}: {st}");
        }
        return rows.Count == 0 ? "no outlaw is gone yet" : string.Join("; ", rows);
    }

    /// <summary>Keeps a placed successor's squad moving about its ground: a new spot each time the unloaded stand-in reaches the last one.</summary>
    void Roam(World world, PopulationData d, CampCode o, SuccessorCode sc)
    {
        if (world.Uniques.StateOf(sc.Character) != UniqueState.Alive) return;
        MarkSuccessor(world, sc);
        Platoon? p = null;
        foreach (var x in world.Platoons.All)
            if (x is not null && !x.Dead && x.TemplateId == sc.Squad) { p = x; break; }
        if (p is null || p.State != PlatoonState.Unloaded || (p.Point is { } aim && Vector2.Distance(p.Position, aim) > 500)) return;
        long period = CampRules.Key(o.Index, world.GameHours, null) + (long)(world.Tick / PassEvery % 7);
        if (SpotFor(world, d, o, period, CampRules.Doing(world.Seed, o.Index, world.GameHours, null)) is { } next)
        {
            p.Job = PlatoonJob.PatrolShortRange;       // as Pursuit.Steer: walks to the point (no job: never moves; travel: goes home)
            p.WaitLeft = 0;
            p.Point = new Vector2(next.X, next.Z);
        }
    }

    // ---- growing bounties ----

    readonly Dictionary<int, (long Period, int Count)> raids = [];

    /// <summary>How much the outlaw's price has grown (0 to 1: up to double), from the stretches it spent raiding.</summary>
    public double GrowthOf(World world, int outlaw)
    {
        if (CodeOf(outlaw) is { Cave: true }) return 0;      // they raid nobody we hear of, so the price stays put
        long now = OutlawNews.Period(outlaw, world.GameHours);
        if (!raids.TryGetValue(outlaw, out var r) || r.Period != now)
            raids[outlaw] = r = (now, CampRules.RaidingStretches(world.Seed, outlaw, world.GameHours));
        return CampRules.Growth(r.Count + (outlaws.FirstOrDefault(o => o.Index == outlaw) is { } who ? CaravansOf(world, who.Character) : 0));
    }

    public int TierOf(World world, int outlaw) => CampRules.Tier(GrowthOf(world, outlaw));

    readonly Dictionary<int, int> tiersSeen = [];

    /// <summary>Raises the live bounty on each loaded outlaw to its grown price (never lowers one; crimes may have raised it further).</summary>
    void RaiseBounties(World world)
    {
        var table = world.Characters;
        foreach (var o in outlaws)
        {
            if (InChains(o.Character) || JoinedPlayer(world, o)) continue;      // nobody raids for them any more, so their price stays put
            // a price grown to a fortune is a moment for Recap (tiers 2 and 3; the first pass after a load only notes where each stands)
            int tier = world.Uniques.StateOf(o.Character) == UniqueState.Alive ? TierOf(world, o.Index) : 0;
            // only for an outlaw the squad has heard of (listed in the Atlas, not a blur): an unknown name means nothing in a recap
            bool known = RecordHost.AtlasList.Contains($"@@w:{o.Name}|", StringComparison.Ordinal);
            if (known && tiersSeen.TryGetValue(o.Index, out int was) && tier > was && tier >= 2)
                RecapLink.Moment(tier >= 3 ? $"The price on {o.Name}'s head is now the biggest on any road." : $"{o.Name}'s bounty has grown to a small fortune.",
                    CampTown(o.Index) is int t and > 0 && t <= NewsTowns.Count ? NewsTowns[t - 1] : "the wastes", tier >= 3 ? 60 : 50);
            tiersSeen[o.Index] = tier;

            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive) continue;   // a jailed outlaw's price stays where it was
            if (world.Uniques.Find(o.Character) is not { } u || u.Handle.IsNone || !table.TryResolveNext(u.Handle, out int s)
                || table.Cold(s) is not { Bounties: { } ledger } || data?.Db.Find(o.Character) is not { } record) continue;
            int target = (int)Math.Round(record.GetInt("bounty amount") * (1 + GrowthOf(world, o.Index)));
            foreach (var e in ledger.Entries)
            {
                if (e.Claimed || e.Amount >= target) continue;
                if (LwMod.Settings.LogChanges) LwMod.Log($"growing bounty: {o.Name} {e.Amount} -> {target} ({e.FactionName})");
                e.Amount = target;
            }
        }
    }

    void MarkKnownOutlaws(World world)
    {
        var table = world.Characters;
        foreach (var outlaw in outlaws)
            if (world.Uniques.Find(outlaw.Character) is { Handle: var actor } && table.TryResolveNext(actor, out int slot) &&
                table.Cold(slot) is { IsPlayer: false, Medical.Dead: false } cold && cold.RecordId == outlaw.Character)
                OwnedCharacterTags.MarkRole(world, actor, OwnedCharacterTags.Outlaw, outlaw.Character);
    }

    static void MarkSuccessor(World world, SuccessorCode successor)
    {
        if (!OwnedCharacterTags.Available) return;
        var table = world.Characters;
        if (world.Uniques.Find(successor.Character) is { Handle: var actor } && table.TryResolveNext(actor, out int slot) &&
            table.Cold(slot) is { IsPlayer: false } cold && cold.RecordId == successor.Character)
            OwnedCharacterTags.Mark(world, actor, "successor:", successor.Character);
    }

    /// <summary>Rebinds placed successors and, if enabled, raises their bounties to the grown price.</summary>
    void UpdateSuccessorDetails(World world, bool growBounties)
    {
        var table = world.Characters;
        foreach (var o in outlaws)
        {
            if (o.Successor is not { } sc || !SuccessorActive(world, o.Index)) continue;
            if (world.Uniques.Find(sc.Character) is not { } u || u.Handle.IsNone || !table.TryResolveNext(u.Handle, out int s)
                || table.Cold(s) is not { } cold) continue;
            if (!cold.IsPlayer && cold.RecordId == sc.Character)
                OwnedCharacterTags.Mark(world, u.Handle, "successor:", sc.Character);
            if (!growBounties || InChains(sc.Character) || cold.Bounties is not { } ledger || data?.Db.Find(sc.Character) is not { } record) continue;
            int target = (int)Math.Round(record.GetInt("bounty amount") * (1 + SuccessorGrowth(world, o.Index)));
            foreach (var e in ledger.Entries)
            {
                if (e.Claimed || e.Amount >= target) continue;
                if (LwMod.Settings.LogChanges) LwMod.Log($"growing bounty: {sc.Name} {e.Amount} -> {target} ({e.FactionName})");
                e.Amount = target;
            }
        }
    }

    // ---- a few days' grace at the start ----

    /// <summary>For the first three game days a downed named outlaw does not bleed out (seen in play: in two games out of two, named outlaws
    /// were dead by day 2, before the squad had heard of them). Their blood is kept at 40% of the most seen; a killing blow still kills.</summary>
    public const double GraceHours = 72;

    /// <summary>Unique characters the squad killed this session (Notoriety's kill record): an outlaw's death is the squad's deed or another's.</summary>
    public static readonly HashSet<string> SquadKilled = new(StringComparer.Ordinal);
    readonly Dictionary<string, float> fullBlood = [];
    readonly HashSet<string> graced = [];

    /// <summary>How near the squad an engine-spawned outlaw band is kept away from in the first days (play test 2026-12-05: Rennik Salt's
    /// and Orsa Quillon's bands both attacked a new squad in The Hub on day one, with the nest multiplier at 2.5).</summary>
    public const float GraceKeepAway = 4000f;

    void Grace(World world)
    {
        KeepBandsAway(world);
        var table = world.Characters;
        foreach (var o in outlaws)
        {
            if (world.Uniques.Find(o.Character) is not { } u || u.Handle.IsNone || !table.TryResolveNext(u.Handle, out int s)) continue;
            if (table.Cold(s) is not { IsPlayer: false, Medical: { Dead: false } med }) continue;
            float full = fullBlood[o.Character] = Math.Max(fullBlood.GetValueOrDefault(o.Character), med.Blood);
            if (med.Incapacitated && med.Blood < full * 0.4f)
            {
                if (graced.Add(o.Character) && LwMod.Settings.LogChanges) LwMod.Log($"outlaw grace: {o.Name} is down early in the game; kept from bleeding out");
                med.Blood = full * 0.4f;
            }
        }
    }

    /// <summary>
    /// In the first days, an outlaw band the engine drew from the zone lists (not our camp) that is still off screen (no squad yet) and
    /// near the squad is taken out of the world before it loads: the named bosses are for later, not the first hour. Our own camps are
    /// placed away from the squad already.
    /// </summary>
    void KeepBandsAway(World world)
    {
        // not tied to the camps setting: the zone lists spawn the bands with camps off too (and camps are off by default)
        var players = PlayerPositions(world);
        if (players.Count == 0) return;
        var squads = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var o in outlaws) squads[o.Squad] = o.Name;
        List<(int Id, string Name, float Distance)>? away = null;
        foreach (var p in world.Platoons.All)
        {
            if (p is null || p.Dead || p.SquadId >= 0 || IsPersistent(p) || HeldByAnotherMod(p) || !squads.TryGetValue(p.TemplateId, out var name)) continue;
            float nearest = players.Min(q => Vector2.Distance(new Vector2(q.X, q.Z), p.Position));
            if (nearest < GraceKeepAway) (away ??= []).Add((p.Id, name, nearest));
        }
        if (away is null) return;
        foreach (var (id, name, distance) in away)
            if (world.Platoons.Remove(id))
                LwMod.Log($"outlaw grace: {name}'s band, {distance:0} m from the squad on day {world.GameHours / 24:0.0}, kept away (early game)");
    }

    public double DaysSinceStruck(World world, int outlaw) => CampRules.DaysSince(book.StruckOf(outlaw), world.GameHours);

    public void SlowWorld(World world)
    {
        Latest = this;
        LastWorld = world;
        if (!ReferenceEquals(seenWorld, world))
        {
            byWorld.AddOrUpdate(world, this);
            seenWorld = world;
            SetWildDraw(world);
        }
        if (world.Tick % PassEvery == 0) SetWildDraw(world);
        if (Published.Due(world.Tick, 14)) { Shown.Set(() => Summary(null)); ShownSuccessors.Set(SuccessorSummary); }
        if (world.Tick % 30 == 7)
        {
            HeldTruth.Observe(world, CustodyNames);
            ObserveCustody(world);
            KeepTurnedIn(world);
        }
        if (blows.Count > 0) ApplyBlows(world);
        if (world.Tick % 30 == 7 && world.GameHours < GraceHours) Grace(world);
        if (world.Tick % PassEvery == 150)
        {
            if (OwnedCharacterTags.Preview) MarkKnownOutlaws(world);
            bool growBounties = LwMod.Settings.GrowingBounties;
            if (growBounties) RaiseBounties(world);
            if (growBounties || (LwMod.Settings.OutlawSuccessors && OwnedCharacterTags.Available))
                UpdateSuccessorDetails(world, growBounties);
        }
        if (WorldReady.TakeLoaded(world, "reprisals")) reprisalsNow = true;          // just loaded: place parties the save left out now
        if (LwMod.Settings.OutlawReprisals && (world.Tick % PassEvery == 250 || reprisalsNow) && population is not null && data is not null) Reprisals(world, population, data);
        if (LwMod.Settings.OutlawSuccessors && world.Tick % PassEvery == 290 && population is not null && data?.Biomes is not null)
        {
            try { Successors(world, population, data); }
            catch (Exception e) { LwMod.Log($"outlaw successors: skipped a pass after an error: {Trouble.Of(e, stack: false)}"); }
        }
        if (world.Tick % PassEvery == 190) TreadGround(world, Pursuit.Players(world));
        if (hasCaves) dressed = world;
        if (hasCaves && world.Tick % 30 == 17)
        {
            try
            {
                GiveBackStores(world);
                if (homes.Count > 0)
                {
                    CageGuests(world);
                    Greet(world, Pursuit.Players(world));
                }
            }
            catch (Exception e) { LwMod.Log($"cave outlaws: skipped a look after an error: {Trouble.Of(e, stack: false)}"); }
        }
        if (hasCaves && world.Tick % PassEvery == 110 && population is not null && data?.Biomes is not null)
        {
            try { CavePass(world, population, data); }
            catch (Exception e) { LwMod.Log($"cave outlaws: skipped a pass after an error: {Trouble.Of(e, stack: false)}"); }
        }
        if (PlacesContractTargets && world.Tick % PassEvery == 200 && population is not null && data?.Biomes is not null)
        {
            try { ContractTargets(world, population, data); }
            catch (Exception e) { LwMod.Log($"contract targets: skipped a pass after an error: {Trouble.Of(e, stack: false)}"); }
        }
        else if (LwMod.Settings.ContractTargets && LwMod.Settings.OutlawCamps && world.Tick % PassEvery == 200)
        {
            try { CampWord(world); }
            catch (Exception e) { LwMod.Log($"contract targets: skipped word of a camp after an error: {Trouble.Of(e, stack: false)}"); }
        }
        if (!LwMod.Settings.OutlawCamps)
        {
            lastSummary = "camps are off (the Squad record window's Settings tab)";
            return;
        }
        if (world.Tick % PassEvery != 0) return;
        if (population is null || data?.Biomes is null)
        {
            if (!warned) LwMod.Log("outlaw camps: no population system or region map in this world; camps stay off");
            warned = true;
            return;
        }
        try
        {
            Pass(world, population, data);
        }
        catch (Exception e)
        {
            // never risk the game for this feature: switch it off and say why
            LwMod.Settings.OutlawCamps = false;
            LwMod.Log($"outlaw camps: switched off after an error: {Trouble.Of(e)}");
            world.PostShown("Wasteland Remembers: outlaw camps hit an error and switched off (details in log.txt).");
        }
    }

    void Pass(World world, PopulationSystem pop, PopulationData d)
    {
        towns ??= d.Sites.Select(s => (s.Position.X, s.Position.Z)).ToList();
        var players = PlayerPositions(world);
        var squad = Pursuit.Players(world);
        int alive = 0, made = 0, moved = 0;
        foreach (var o in outlaws)
        {
            if (o.Cave || HeldTruth.Unsettled(world, o.Character)) continue;
            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive)
            {
                if (book.Remove(o.Index)) LwMod.Log($"outlaw camps: {o.Name} is {world.Uniques.StateOf(o.Character).ToString().ToLowerInvariant()}; the camp is left to the world");
                continue;
            }
            if (JoinedPlayer(world, o))
            {
                if (book.Remove(o.Index)) LwMod.Log($"outlaw camps: {o.Name} rides with you now; no camp");
                continue;
            }
            alive++;
            if (InChains(o.Character)) continue;
            var shaken = book.StruckOf(o.Index);
            long period = CampRules.Key(o.Index, world.GameHours, shaken);
            int doing = CampRules.Doing(world.Seed, o.Index, world.GameHours, shaken);
            var entry = book.Get(o.Index);
            var platoon = Find(world, o, entry);
            if (platoon is not null && Remade(world, o, platoon, players))
            {
                platoon = null;
                present.Remove(o.Index);
            }

            if (platoon is null)
            {
                // a camp this session saw and has lost since (an off-screen fight wiped it out) regroups for a day before it's made again;
                // one missing from a loaded save (Meitou drops squads that never loaded) is placed again at once
                if (!CampRules.MayRemake(lostAt, present.Remove(o.Index), o.Index, world.GameHours)) continue;
                // a new camp: where this stretch puts it, made only out of every player's sight
                var at = entry is { } e && e.Period == period ? (e.X, e.Z) : SpotFor(world, d, o, period, doing);
                if (at is not { } spot || !CampRules.MayMove(spot, spot, players)) continue;
                if (Make(world, pop, d, o, spot, doing) is null) continue;
                book.Set(o.Index, new CampEntry(spot.X, spot.Z, period, doing));
                made++;
                LwMod.Log($"outlaw camps: {o.Name} made camp at {spot.X:0} {spot.Z:0} ({DoingNames[doing]}, day {world.GameHours / 24:0.0})");
                continue;
            }

            present.Add(o.Index);
            platoon.Persistent = true;
            Visit(world, o, platoon, squad);
            if (OutWithARival(world, platoon)) continue;
            if (platoon.State == PlatoonState.Loaded)
            {
                Pin(world, platoon, entry);
                continue;
            }
            if (platoon.State != PlatoonState.Unloaded) continue;
            // A camp's template can give it a mission destination. That job runs before the wait timer on 0.24.
            // Restore our stand-in's camp job after unload without changing a native roam's job.
            if (platoon.Key == KeyOf(o)) platoon.Job = PlatoonJob.None;
            platoon.WaitLeft = HoldStill;
            if (entry is not null && entry.Period == period) continue;

            // a new stretch: move the stand-in if nobody can see either end
            var from = (platoon.Position.X, platoon.Position.Y);
            if (!CampRules.MayMove(from, from, players)) continue;
            var to = SpotFor(world, d, o, period, doing, from) ?? from;
            if (!CampRules.MayMove(from, to, players)) continue;
            platoon.Position = new Vector2(to.X, to.Z);
            if (platoon.Stored is null) platoon.Size = CampRules.Size(Planned(world, pop, d, o), doing);
            book.Set(o.Index, new CampEntry(to.X, to.Z, period, doing));
            if (to == from) continue;
            moved++;
            LwMod.Log($"outlaw camps: {o.Name} moved {Vector2.Distance(new Vector2(from.X, from.Y), new Vector2(to.X, to.Z)):0} to {to.X:0} {to.Z:0} ({DoingNames[doing]}, size {platoon.Size}, day {world.GameHours / 24:0.0})");
        }
        lastSummary = $"{book.All.Count} camps for {alive} living outlaws" + (made + moved > 0 ? $"; this pass made {made}, moved {moved}" : "");
    }

    /// <summary>
    /// The outlaw's camp: a living platoon of its squad template (ids change on load). A persistent one (ours, or one saved as ours) beats
    /// one the engine spawned from the zone lists (which, while the outlaw is ours, holds only henchmen); then the one nearest the last spot.
    /// </summary>
    static Platoon? Find(World world, CampCode o, CampEntry? entry)
    {
        Platoon? best = null;
        (bool, float) bestRank = (false, float.MaxValue);
        foreach (var p in world.Platoons.All)
        {
            if (p is null || p.Dead || p.Imprisoned || p.TemplateId != o.Squad || HeldByAnotherMod(p) || ARivalsWithout(world, o.Character, p)) continue;
            float dist = entry is null ? 0 : Vector2.Distance(p.Position, new Vector2(entry.X, entry.Z));
            var rank = (!IsPersistent(p), dist);
            if (best is null || rank.CompareTo(bestRank) < 0) { best = p; bestRank = rank; }
        }
        return best;
    }

    static readonly PropertyInfo? holdOwner = typeof(Platoon).GetProperty("HoldOwner") is { CanRead: true } h && h.PropertyType == typeof(string) ? h : null;

    /// <summary>
    /// Whether another mod holds this platoon (`HoldOwner`, read by reflection: older Meitou has none). Excavation settles caves with squads from the zone's spawn list,
    /// which holds our outlaws' squads: such a crew is that mod's cave, not the outlaw's camp to pin, clear and move.
    /// </summary>
    internal static bool HeldByAnotherMod(Platoon p) =>
        holdOwner?.GetValue(p) is string { Length: > 0 } owner && owner != "LivingWastelandMeitou";

    static bool IsPersistent(Platoon p) => p.Persistent || (p.Saved?.Source.Record.Bools.GetValueOrDefault("persistent") ?? false);

    /// <summary>Whether the outlaw (a recruitable one) is now one of the player's characters.</summary>
    static bool JoinedPlayer(World world, CampCode o)
    {
        if (world.Uniques.Find(o.Character) is not { } entry || entry.Handle.IsNone) return false;
        var table = world.Characters;
        return table.TryResolveNext(entry.Handle, out int slot) && table.Cold(slot) is { IsPlayer: true };
    }

    (float X, float Z)? SpotFor(World world, PopulationData d, CampCode o, long period, int doing, (float X, float Z)? from = null, int? nearCell = null)
    {
        var walk = world.Walkability;
        // and away from every other camp (seen in the by play test: two rival outlaws' camps 30 m apart fought off screen, the loser's camp
        // was made again on the spot, and they fought again, about 120 times each)
        var others = book.All.Where(kv => kv.Key != o.Index).Select(kv => (kv.Value.X, kv.Value.Z)).ToList();
        bool Open(float x, float z) => Pursuit.Walkable(world, x, z) && CampRules.ApartFrom(others, x, z);
        (float X, float Z)? On(IReadOnlyList<(int X, int Z)> cells, Func<float, float, bool> ok, int tries) => CampRules.Spot(world.Seed, o.Index, period, doing, cells, towns!, ok, from, tries);
        (float X, float Z)? In(IReadOnlyList<(int X, int Z)> cells) => On(cells, (x, z) => Open(x, z) && CampRules.Level(walk.TerrainHeight, x, z), CampRules.LevelTries) ?? On(cells, Open, CampRules.Tries);
        return (nearCell is { } cell ? In(CampRules.NearestGround(CellsOf(d, o), cell)) : null) ?? In(CellsOf(d, o));
    }

    /// <summary>The region-map cells of the outlaw's regions (worked out once).</summary>
    List<(int X, int Z)> CellsOf(PopulationData d, CampCode o)
    {
        if (cellsOf.TryGetValue(o.Index, out var cells)) return cells;
        cells = [];
        var biomes = d.Biomes!;
        var wanted = new HashSet<int>();
        for (int g = 0; g < biomes.Groups.Count; g++)
            if (o.Biomes.Contains(biomes.Groups[g].Id)) wanted.Add(g);
        for (int cz = 0; cz < CampRules.Cells; cz++)
            for (int cx = 0; cx < CampRules.Cells; cx++)
                if (wanted.Contains(biomes.GroupOf(cx, cz))) cells.Add((cx, cz));
        if (cells.Count == 0) LwMod.Log($"outlaw camps: no map cells for {o.Name}'s regions; no camp");
        cellsOf[o.Index] = cells;
        return cells;
    }

    static ulong KeyOf(CampCode o) => Rng.StableHash("lw:camp:" + o.Name);

    static int Planned(World world, PopulationSystem pop, PopulationData d, CampCode o)
    {
        var record = d.Db.Find(o.Squad);
        return record is null ? 0
            : SquadFactory.Plan(d.Db, SquadTemplate.From(record), pop.Settings.SquadSizeMultiplier, world.Seed, KeyOf(o), pop.States).TotalMembers;
    }

    /// <summary>A new persistent, held-still stand-in for the outlaw's squad (the same steps the engine and Guild & Quests use).</summary>
    static Platoon? Make(World world, PopulationSystem pop, PopulationData d, CampCode o, (float X, float Z) at, int doing) =>
        MakeSquad(world, pop, d, o.Name, o.Squad, KeyOf(o), at, total => CampRules.Size(total, doing));

    static Platoon? MakeSquad(World world, PopulationSystem pop, PopulationData d, string name, string squad, ulong key, (float X, float Z) at, Func<int, int> size)
    {
        var record = d.Db.Find(squad);
        if (record is null)
        {
            LwMod.Log($"outlaw camps: squad record {squad} for {name} is not in the game data; no camp");
            return null;
        }
        var template = SquadTemplate.From(record);
        var plan = SquadFactory.Plan(d.Db, template, pop.Settings.SquadSizeMultiplier, world.Seed, key, pop.States);
        var (package, _) = AiCompat.JobsFor(d.Ai, template);
        // built by property name: see Pursuit.NewPlatoon (Platoon.Origin's setter changed between Meitou 0.17.3 and 0.23)
        var platoon = Pursuit.NewPlatoon(
            ("Id", world.Platoons.NextId()),
            ("Origin", Pursuit.OriginFor(d, at.X, at.Z, template.Faction is { } f0 ? d.FactionIndex(f0) : -1)),
            ("TemplateId", template.Id),
            ("Faction", template.Faction is { } f ? d.FactionIndex(f) : -1),
            ("Key", key),
            ("Size", size(plan.TotalMembers)),
            ("Position", new Vector2(at.X, at.Z)),
            ("Package", package?.Id),
            ("Job", PlatoonJob.None),
            ("Persistent", true),
            ("WaitLeft", HoldStill));
        world.Platoons.Add(platoon);
        return platoon;
    }

    /// <summary>Once a camp is loaded, keep its people at the spot instead of letting them wander (as Guild & Quests does).</summary>
    readonly Dictionary<int, string> visited = [];
    readonly Dictionary<int, double> lostAt = [];   // outlaw index -> game hour its camp was found gone (not saved)
    readonly HashSet<int> present = [];             // outlaws whose camp this session has found in the world

    /// <summary>
    /// Seen in play (bv): two camps were empty when the squad got there, with nothing in the log to say why. When a player character is within
    /// 300 m of a camp, its state goes to log.txt once until it changes: its people in the world (how many standing), or why not.
    /// </summary>
    void Visit(World world, CampCode o, Platoon p, List<(float X, float Z)> players)
    {
        bool near = players.Any(q => Vector2.Distance(new Vector2(q.X, q.Z), p.Position) < 3000f);
        if (!near) { visited.Remove(o.Index); return; }
        if (AtlasSystem.TrackPlaces && p.State == PlatoonState.Loaded && world.Squads.Find(p.SquadId) is { Members.Count: > 0 }
            && AtlasSystem.For(world) is { } atlas &&
            players.Any(q => Vector2.DistanceSquared(new Vector2(q.X, q.Z), p.Position) <= 900 * 900))
            atlas.Locate(world, "camp:" + o.Name, o.Name, p.Position.X, p.Position.Y);
        string state = p.State switch
        {
            PlatoonState.Loaded => world.Squads.Find(p.SquadId) is { } squad
                ? $"in the world, {squad.Members.Count(m => world.Characters.TryResolveNext(m, out int s) && world.Characters.Next[s].Alive)} standing"
                : "in the world, no squad",
            PlatoonState.Activating => "being made by the game",
            _ => Pursuit.AwaitsLeave(p) ? "held back by the game until the squad leaves (its people could not be made)"
                : p.Regenerate ? "to be made afresh by the game" : "not loaded yet",
        };
        if (visited.TryGetValue(o.Index, out var was) && was == state) return;
        visited[o.Index] = state;
        LwMod.Log($"outlaw camps: {o.Name}'s camp, with the squad near: {state} (size {p.Size})");
    }

    void Pin(World world, Platoon platoon, CampEntry? entry)
    {
        if (entry is null || world.Squads.Find(platoon.SquadId) is not { } squad) return;
        if (pinned.TryGetValue(platoon.Id, out int done) && done == squad.Id) return;
        pinned[platoon.Id] = squad.Id;
        squad.HomeCentre = new Vector2(entry.X, entry.Z);
        squad.HomeRadius = HomeRadius;
    }

    static List<(float X, float Z)> PlayerPositions(World world)
    {
        var list = new List<(float X, float Z)>();
        var table = world.Characters;
        var hot = table.Previous;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } cold || cold.Medical is { Dead: true }) continue;
            list.Add((hot[s].Position.X, hot[s].Position.Z));
        }
        return list;
    }

    /// <summary>The F10 row's line; each camp's outlaw, activity and spot go to log.txt.</summary>
    public readonly Published Shown = new(), ShownSuccessors = new();   // the F10 rows' lines

    // A camp's line goes to log.txt when it changes, not every time the row is refreshed: logged each refresh, 36 camps filled a play
    // test's log.txt and the play-test timeline (4,095 of its 4,096 rows, 386,673 older events lost; build bf).
    readonly Dictionary<int, string> campLogged = [];

    public string Summary(World? world)
    {
        foreach (var o in outlaws)
        {
            if (o.Cave || book.Get(o.Index) is not { } e) continue;
            var (cx, cz) = CampRules.CellOf(e.X, e.Z);
            string line = $"outlaw camp: {o.Name}, {DoingNames[e.Doing]}, at {e.X:0} {e.Z:0} (map cell {cx},{cz}), stretch {e.Period}";
            if (campLogged.TryGetValue(o.Index, out var last) && last == line) continue;
            campLogged[o.Index] = line;
            LwMod.Log(line);
        }
        string summary = lastSummary + (LwMod.Settings.OutlawCamps ? "" : targetSummary) + caveSummary + CustodySummary();
        if (!LwMod.Settings.OutlawReprisals) return summary;
        var senders = book.Reprisals.Select(r => outlaws.FirstOrDefault(o => o.Index == r.Outlaw)?.Name ?? "?").ToList();
        return summary + (senders.Count == 0 ? "; no outlaw has sent men after you" : $"; men out after you from {string.Join(", ", senders)}");
    }

    // "LWKO": the knockouts a crew is credited with for two game hours, after the book. They are hashed, so a save made inside those two
    // hours has to keep them: lost, the world hashed differently after a load and the crew's people were told as nameless "Slavers".
    const int KnockoutsTag = 0x4C574B4F;

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        book.Write(w, closeCustody: custodyKnockouts.Count > 0 || homes.Count + leftCaves.Count > 0);
        if (custodyKnockouts.Count == 0 && homes.Count + leftCaves.Count == 0) return;
        w.Write(KnockoutsTag);
        w.Write(custodyKnockouts.Count);
        foreach (var (record, source) in custodyKnockouts) { w.Write(record); w.Write(source.Crew); w.Write(source.Faction); w.Write(source.Hours); }
        if (homes.Count + leftCaves.Count > 0)
        {
            CaveRules.Write(w, WithStores(homes));
            CaveRules.Write(w, WithStores(leftCaves));
        }
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        book.Read(r);
        custodyKnockouts.Clear();
        homes.Clear();
        leftCaves.Clear();
        if (stream.Length - stream.Position < 2 * sizeof(int) || r.ReadInt32() != KnockoutsTag) return;
        for (int count = r.ReadInt32(); count > 0 && stream.Position < stream.Length; count--)
            custodyKnockouts[r.ReadString()] = (r.ReadString(), r.ReadInt32(), r.ReadDouble());
        CaveRules.Read(r, homes);
        CaveRules.Read(r, leftCaves);
    }

    public void Hash(ref StateHasher h)
    {
        foreach (var (record, hold) in book.Custody) { h.Add(SquadRecord.StableHash(record)); h.Add((int)hold); }
        foreach (var (record, source) in custodyKnockouts)
        {
            h.Add(SquadRecord.StableHash(record)); h.Add(SquadRecord.StableHash(source.Crew)); h.Add(source.Faction); h.Add(source.Hours);
        }
        foreach (var (who, home) in homes)
        {
            h.Add(SquadRecord.StableHash(who)); h.Add(SquadRecord.StableHash(home.Cave)); h.Add(home.InsideX); h.Add(home.InsideZ); h.Add(home.Claimed);
            h.Add(home.NoteTaken ? 1 : 0); h.Add(home.GuestsHeld ? 1 : 0); h.Add(home.Pieces.Count);
        }
        foreach (string cave in leftCaves.Keys) h.Add(SquadRecord.StableHash(cave));
        h.Add(book.Struck.Count);
        foreach (var (k, st) in book.Struck) { h.Add(k); h.Add(st.Hours); h.Add(st.Bloodied ? 1 : 0); }
        h.Add(book.All.Count);
        foreach (var (k, e) in book.All) { h.Add(k); h.Add(e.X); h.Add(e.Z); h.Add(e.Period); h.Add(e.Doing); }
    }
}
