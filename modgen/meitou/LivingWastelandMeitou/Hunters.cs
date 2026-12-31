// Bounty hunters (Meitou only, setting "Towns hire bounty hunters", on by default since build ai). Data: content/bounty_hunters.json (the "Bounty
// Crews" faction, hostile to the player only, and its "Bounty crew" squad).
//
// While a town has the squad marked as hunted (town heat 24+, Heat.cs), it hires one crew at most every three days. The crew is a
// persistent stand-in made 2.5 to 3.5 km from the nearest of the player's people, out of everyone's sight, with the engine's travel job
// (a short-range patrol job: see Pursuit.Steer) and the player's position as its point, so the population system walks it along the roads (StandIn). Every
// pass the point follows the player; once the crew is loaded its people are walked at the nearest player character (TaskStart.Walk, as
// Raid Commander does) and, being hostile, fight on sight. After three days, or when it is dead, the crew is let go (no longer persistent).
// Platoon ids change on load. New crews use a saved party tag where supported; old saves fall back to template and last position.
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed class HuntersSystem(string crewSquad, PopulationSystem? population, PopulationData? data) : ITickSystem, IModSaveData, IStateHashed
{
    const int PassEvery = 300;
    const int Format = 1;

    readonly List<Crew> crews = [];
    public readonly Published Shown = new();                // the F10 row's line
    bool placeNow;                                          // a save just loaded (WorldReady): pass at the next tick the squad is seen

    /// <summary>The bounty crews on the hunt (WastelandApi).</summary>
    public IReadOnlyList<Crew> Crews => crews;
    // crews found (or placed again) since the game loaded, by town and send time: a crew missing before it was ever seen is not in the save
    // (placed again, once); one missing after it was seen has been beaten
    readonly Presence<(string, double)> presence = new();
    readonly HashSet<string> waitedFor = new(StringComparer.Ordinal);   // crews missing for one pass, waiting for the engine's reason
    readonly SortedDictionary<string, double> lastSent = new(StringComparer.Ordinal);
    readonly HashSet<(string, double)> waitingOutside = [];
    bool failed;

    public void SlowWorld(World world)
    {
        Latest = this;
        seenWorld = world;
        PlatoonRetention.Report(world);
        if (Published.Due(world.Tick, 11)) Shown.Set(Summary);
        if (crews.Count > 0 && WorldReady.TakeLoaded(world, "hunters")) placeNow = true;   // just loaded: place crews the save left out now
        if (failed || !LwMod.Settings.BountyHunters || (world.Tick % PassEvery != 200 && !placeNow) || population is null || data is null) return;
        try
        {
            Pass(world, population, data);
        }
        catch (Exception e)
        {
            failed = true;
            LwMod.Log($"bounty hunters: stopped after an error: {Trouble.Of(e)}");
        }
    }

    void Pass(World world, PopulationSystem pop, PopulationData d)
    {
        var players = Pursuit.Players(world);
        if (players.Count == 0) return;                     // (the first ticks after a load: kept for the next tick)
        placeNow = false;
        double now = world.GameHours;

        // crews other mods asked for (WastelandApi.SendHunters), first; a request waits its turn under Rivalry Core's cap, a day at most
        for (int i = 0; i < requests.Count; i++)
            if (requests[i].Hours < 0) requests[i] = requests[i] with { Hours = now };      // stamped at the first pass after the ask
        foreach (var ask in requests.ToList())
        {
            if (TownHeatSite.Closed(d, ask.Town)) { requests.Remove(ask); continue; }
            if (crews.Any(c => c.Town == ask.Town)) { requests.Remove(ask); LwMod.Log($"bounty hunters: {ask.Town} already has a crew out ({ask.Reason})"); continue; }
            if (now - ask.Hours > HunterRules.RequestWaits || now < ask.Hours) { requests.Remove(ask); LwMod.Log($"bounty hunters: dropped the request for a crew from {ask.Town} ({ask.Reason}): no turn within a day"); continue; }
            if (Send(world, pop, d, players, ask.Town, now, ask.Reason, asked: true)) requests.Remove(ask);
        }

        // New crews from hunted towns are a reaction to heat. Explicit requests above have their own cause.
        if (LwMod.Settings.Heat && LwDeeds.For(world) is { } deeds)
        {
            foreach (var (town, _, crime, blood) in deeds.Heat.All())
            {
                double heat = deeds.Heat.Here(town);
                if (crews.Any(c => c.Town == town) || !HunterRules.Sends(heat, now, lastSent.TryGetValue(town, out var t) ? t : null)) continue;
                Send(world, pop, d, players, town, now, $"heat {heat:0}");
            }
        }

        // crews on the hunt
        var list = crews.ToList();
        var matched = MatchCrews(world, list);
        for (int ci = 0; ci < list.Count; ci++)
        {
            var crew = list[ci];
            var p = matched[ci];
            string tag = Tag(crew);
            var party = new PursuitWins.Party(tag, crew.Town, $"The bounty hunters {crew.Town} hired", crew.Town, Crew: true, (int)crew.SentHours);
            bool matchedTag = p is not null && Pursuit.ReadTag(p) == tag;
            bool tagged = crew.Tagged || matchedTag;
            if (matchedTag && !p!.Dead) Pursuit.Mark(p, tag);  // also promote a legacy-only match on current clients
            // Old saves and the fallback spawner may omit a crew that has never loaded. Restore it where it was, once per session.
            var key = (crew.Town, crew.SentHours);
            bool late = now - crew.SentHours > HunterRules.GiveUpAfter || now < crew.SentHours || TownHeatSite.Closed(d, crew.Town);
            Func<float, float, bool>? inTown = LwMod.Settings.BountyCrewsWaitOutside ? (x, z) => TownAround(d, [(x, z)]) is not null : null;
            var stage = PursuitWins.Look(world, p, party, players, inTown);
            if (stage != PursuitWins.Stage.Hunting)
            {
                if (stage == PursuitWins.Stage.Leaving)
                {
                    PlatoonRetention.Track(world, p!, tag, PlatoonRetention.Kind.Crew, crew.SentHours, crew.SentHours + HunterRules.GiveUpAfter);
                    crews[crews.IndexOf(crew)] = crew with { X = p!.Position.X, Z = p.Position.Y, Tagged = tagged };
                    continue;
                }
                if (p is not null)
                {
                    PlatoonRetention.Release(world, p, tag);
                    Pursuit.ReleaseCrew(p, tag);
                    Pursuit.EndFollow(world, p);
                }
                presence.Forget(key);
                waitedFor.Remove(tag);
                crews.Remove(crew);
                lastSent[crew.Town] = now;                     // they've had their pay: the town's next crew is at least three days off
                LwMod.Log($"bounty hunters: the crew from {crew.Town} did its job and went home");
                continue;
            }
            var seen = presence.Check(world, key, p is not null);
            // killed just before a save: Meitou keeps a killed squad in the save as a dead platoon (v0.20.2-nightly.20261117, #860); it was
            // beaten, not missing, so it is not placed again
            if (seen == Presence<(string, double)>.Verdict.PlaceAgain && (!tagged || !Pursuit.HasTags) &&
                Pursuit.DeadNear(world, crewSquad, crew.X, crew.Z, eligible: Pursuit.IsUntagged))
                LwMod.Log($"bounty hunters: the crew from {crew.Town} is in the save as dead");
            else if (seen == Presence<(string, double)>.Verdict.PlaceAgain && !late)
            {
                p = Pursuit.MakeCrew(world, pop, d, crewSquad, $"lw:crew:{crew.Town}:{crew.SentHours:0.00}", (crew.X, crew.Z), players[0]);
                if (p is not null)
                {
                    tagged = Mark(p, crew);
                    LwMod.Log($"bounty hunters: the crew from {crew.Town} was not in the save; placed again at {crew.X:0} {crew.Z:0}");
                }
                else { presence.Forget(key); continue; }          // try again next pass
            }
            // Meitou 0.22.2+ says why a squad left the world: one the engine took out was not beaten (place it again), and one beaten far
            // off by someone else was no win of the squad's (PlatoonFates)
            string? gone = null;
            if (p is null && !late && PlatoonFates.Available)
            {
                // the engine tells why after the systems' pass of the tick it happened in: wait one pass for its word before judging
                gone = PlatoonFates.Take(world, tag);
                if (gone is null && waitedFor.Add(tag)) continue;
            }
            waitedFor.Remove(tag);
            if (gone is not null)
            {
                if (PlatoonFates.NotBeaten(gone))
                {
                    p = Pursuit.MakeCrew(world, pop, d, crewSquad, $"lw:crew:{crew.Town}:{crew.SentHours:0.00}", (crew.X, crew.Z), players[0]);
                    if (p is not null) tagged = Mark(p, crew);
                    LwMod.Log($"bounty hunters: the crew from {crew.Town} was taken out by the game ({gone}); {(p is null ? "placing it again next pass" : $"placed again at {crew.X:0} {crew.Z:0}")}");
                    if (p is null) { PlatoonFates.Tell(world, tag, gone); continue; }
                }
                else if (PlatoonFates.KilledByOthers(gone))
                {
                    crews.Remove(crew);
                    PursuitWins.Ended(world, tag);
                    world.PostRoadAlert($"The bounty hunters {crew.Town} hired never reached you. The road finished them first.", keep: true);
                    LwMod.Log($"bounty hunters: the crew from {crew.Town} was beaten far off by someone else");
                    continue;
                }
            }
            bool lost = p is not null && !p.Dead && Pursuit.Beaten(world, p);
            if (p is null || p.Dead || late || lost)
            {
                // seen this session and now gone, dead, or nobody left standing: beaten. Out of time: let go (no Recap moment for a crew that
                // just went home)
                bool beaten = lost || !late && (p is null || p.Dead);
                if (p is not null && !p.Dead)
                {
                    PlatoonRetention.Release(world, p, tag);
                    Pursuit.ReleaseCrew(p, tag);
                    Pursuit.EndFollow(world, p);
                }
                bool warrant = beaten && lost && Trophies.DropWarrant(world, p!.SquadId, crew.Town);
                long back = beaten ? PursuitWins.Beaten(world, party, p) : 0;
                if (!beaten) PursuitWins.Ended(world, tag);
                if (beaten)
                {
                    string finished = LineLanguage.Shown(warrant
                        ? $"The bounty hunters {crew.Town} hired are finished. One of them carried a warrant with your squad's name on it."
                        : $"The bounty hunters {crew.Town} hired are finished.");
                    if (back > 0) finished += " " + LineLanguage.Shown(FormattableString.Invariant($"You took back the {back:N0} cats."));
                    world.Post(finished);
                }
                if (beaten) RecapLink.Moment((lost ? $"The bounty hunters {crew.Town} hired were beaten." : $"The bounty hunters {crew.Town} hired were wiped out."), crew.Town, 70);
                if (beaten) LwDeeds.For(world)?.Record.Note((lost ? $"The bounty hunters {crew.Town} hired were beaten." : $"The bounty hunters {crew.Town} hired were wiped out."));
                crews.Remove(crew);
                LwMod.Log($"bounty hunters: the crew from {crew.Town} is {(beaten ? "gone (beaten)" : "giving up")}");
                continue;
            }
            PlatoonRetention.Track(world, p, tag, PlatoonRetention.Kind.Crew, crew.SentHours, crew.SentHours + HunterRules.GiveUpAfter);
            // like rivals (Bric3d, 2026-12-14): a crew goes for squad members outside any town and waits only while all of them are in one.
            // Seen in a player's log (Meitou #3077, cz): with one member always at home in Fishing Village, a crew waited there all day
            // while the others came and went.
            var prey = inTown is null ? players : players.Where(pl => !inTown(pl.X, pl.Z)).ToList();
            if (prey.Count == 0 && Shelter(d, players) is { } town)
            {
                Pursuit.WaitOutside(world, p, town.Centre, Pursuit.WaitRadius(world, d, p, town.Radius, town.Node, out bool siege), approach: true);
                if (waitingOutside.Add(key))
                    LwMod.Log($"bounty hunters: the crew from {crew.Town} is waiting outside {town.Name}{(siege ? ", clear of the siege" : "")}");
            }
            else if (prey.Count > 0)
            {
                if (waitingOutside.Remove(key))
                    LwMod.Log($"bounty hunters: the crew from {crew.Town} resumed the hunt");
                var (won, lostTo) = PursuitWins.History(world, crew.Town);
                Pursuit.Steer(world, p, prey, BarkLines.Crew(crew.Town, (int)crew.SentHours, won, lostTo), null, rivalCue: false, inTown);
            }
            int i = crews.IndexOf(crew);
            crews[i] = crew with { X = p.Position.X, Z = p.Position.Y, Tagged = tagged };
        }
        waitingOutside.RemoveWhere(key => !crews.Any(c => (c.Town, c.SentHours) == key));
        RivalryLink.Keep(world, "crew:", crews.Select(c => PartyClaims.Crew(c.Town, c.SentHours)).ToList());
        if (crews.Count > 0 && (int)now != loggedHour)            // once a game hour: where the crews are, for play logs
        {
            loggedHour = (int)now;
            LwMod.Log($"bounty hunters: {Summary()}");
        }
    }

    int loggedHour = -1;

    /// <summary>Makes a crew from the town and sends it after the squad: false when no start point was found, the hostile slot is taken
    /// (Rivalry Core) or the crew could not be made.</summary>
    static string? FactionOf(PopulationData d, string town)
    {
        for (int i = 0; i < d.Sites.Count; i++)
            if (TownHeatSite.Named(d.Sites[i], town))
                return i < d.SiteFactions.Count && d.SiteFactions[i] is int f && f >= 0 && f < d.Factions.Count ? d.Factions[f].Name : null;
        return null;
    }

    readonly Dictionary<string, int> heldSaid = new(StringComparer.Ordinal);

    bool Send(World world, PopulationSystem pop, PopulationData d, List<(float X, float Z)> players, string town, double now, string why, bool asked = false)
    {
        if (TownHeatSite.Closed(d, town)) return false;
        if (FactionOf(d, town) is { } owner && !WorldKinds.KeepsLaw(owner))
        {
            LwMod.Log($"bounty hunters: {town} ({owner}) hires no one ({why})");
            return false;
        }
        if (Shelter(d, players, town) is { } inside)
        {
            int day = (int)(now / 24);
            if (!heldSaid.TryGetValue(town, out int said) || said != day)
            {
                heldSaid[town] = day;    // once a day a town: a squad that stays in a town it robs is never hunted (a player's log, #2188)
                LwMod.Log($"bounty hunters: {town} ({why}) holds its crew while the squad is inside {inside.Name}, day {now / 24:0.0}");
            }
            return false;
        }
        var near = players[0];
        var start = Pursuit.StartNear(world, town, near, players);
        if (start is not { } at || !(asked ? RivalryLink.MaySend(world, PartyClaims.Crew(town, now))          // another mod picked the moment
                : ComposerLink.MaySend(world, PartyClaims.Crew(town, now), new("bounty crew", "bounty:" + town, BeatRules.Crew, HunterRules.GiveUpAfter, Place: town)))
            || Pursuit.MakeCrew(world, pop, d, crewSquad, $"lw:crew:{world.Tick}", at, near) is not { } platoon) return false;
        var crew = new Crew(town, now, at.X, at.Z);
        crews.Add(crew with { Tagged = Mark(platoon, crew) });
        lastSent[town] = now;
        world.PostRoadAlert($"Word on the road: {town} has hired blades to bring you in.");
        RecapLink.Moment($"{town} hired bounty hunters to bring your squad in.", town, 65);
        LwDeeds.For(world)?.Record.Note($"{town} hired bounty hunters to bring the squad in.", now, town);   // the chronicle (seen in bv: missing)
        LwMod.Log($"bounty hunters: {town} ({why}) sent a crew from {at.X:0} {at.Z:0}, day {now / 24:0.0}");
        return true;
    }

    /// Any inhabited town the squad is in shelters it: a crew that followed the squad into a town that never hired it fought that town's
    /// people in its streets (Meitou report 2048's log, Mongrel, cd3).
    /// Ruins and nests are no shelter. With `only`, just that town (an employer holds back a new crew while the squad is in it).
    static (Vector2 Centre, float Radius, string Name, string Node)? Shelter(PopulationData data, List<(float X, float Z)> players, string? only = null) =>
        LwMod.Settings.BountyCrewsWaitOutside ? TownAround(data, players, only) : null;

    /// <summary>The inhabited town a player character is in (or near its walls), if any.</summary>
    internal static (Vector2 Centre, float Radius, string Name, string Node)? TownAround(PopulationData data, List<(float X, float Z)> players, string? only = null)
    {
        foreach (var site in data.Sites)
        {
            if (site.Town.Radius <= 0 || !TownHeatSite.Inhabited(site)) continue;
            if (only is not null && !string.Equals(site.Town.Name, only, StringComparison.Ordinal)) continue;
            var centre = new Vector2(site.Position.X, site.Position.Z);
            float radius = site.Town.Radius + 300f;
            if (players.Any(p => Vector2.DistanceSquared(centre, new(p.X, p.Z)) <= radius * radius))
                return (centre, radius, site.Town.Name, NewsSystem.NodeOf(site));
        }
        return null;
    }

    static string Tag(Crew crew) => FormattableString.Invariant($"lw:bounty:{crew.Town}:{crew.SentHours:R}");

    static bool Mark(Platoon platoon, Crew crew) => Pursuit.Mark(platoon, Tag(crew));

    Platoon?[] MatchCrews(World world, IReadOnlyList<Crew> active)
    {
        if (active.Count == 0) return Array.Empty<Platoon?>();

        // An exact tag also matches a dead platoon. An older save only gets the proximity fallback on untagged parties.
        var tagged = world.Platoons.All.Where(p => p is not null && p.TemplateId == crewSquad)
            .Select(p => (Party: p!, Tag: Pursuit.ReadTag(p!)))
            .Where(entry => !string.IsNullOrEmpty(entry.Tag))
            .ToLookup(entry => entry.Tag, entry => entry.Party, StringComparer.Ordinal);
        var resolved = new Platoon?[active.Count];
        var legacy = new List<int>();
        for (int i = 0; i < active.Count; i++)
        {
            var crew = active[i];
            var exact = tagged[Tag(crew)].Take(2).ToArray();
            if (exact.Length == 1) resolved[i] = exact[0];
            else if (!Pursuit.HasTags || !crew.Tagged && exact.Length == 0) legacy.Add(i);
        }
        if (legacy.Count == 0) return resolved;

        var lastKnown = new (float X, float Z)[legacy.Count];
        for (int i = 0; i < legacy.Count; i++)
        {
            var crew = active[legacy[i]];
            lastKnown[i] = (crew.X, crew.Z);
        }
        var near = Pursuit.Match(world, crewSquad, lastKnown, Pursuit.IsUntagged);
        for (int i = 0; i < legacy.Count; i++) resolved[legacy[i]] = near[i];
        return resolved;
    }

    readonly List<CrewRequest> requests = [];

    /// <summary>Queues a crew from a town for the next pass (WastelandApi.SendHunters); false when one is already out or asked for.</summary>
    public bool Request(string town, string reason)
    {
        if (TownHeatSite.Closed(data, town) || crews.Any(c => c.Town == town) || requests.Any(r => r.Town == town)) return false;
        requests.Add(new CrewRequest(town, reason, -1));
        LwMod.Log($"bounty hunters: asked for a crew from {town} ({reason})");
        return true;
    }

    /// <summary>The F10 row's line.</summary>
    public string Summary()
    {
        if (crews.Count == 0) return "no crews hunting you";
        var w = seenWorld;
        var players = w is null ? [] : Pursuit.Players(w);
        var matched = w is null ? null : MatchCrews(w, crews);
        return string.Join("; ", crews.Select((c, i) =>
        {
            string far = "";
            var found = matched?[i];
            // loaded, its people are where it is (the platoon's own point can stay put: seen in play, 375 m for 13 game hours)
            var at = found is { State: PlatoonState.Loaded } && w!.Squads.Find(found.SquadId) is { } sq && Pursuit.MembersAt(w, sq) is { } m
                ? m : new Vector2(c.X, c.Z);
            if (players.Count > 0)
            {
                var n = Pursuit.Nearest(players, at.X, at.Y);
                far = $", about {MathF.Sqrt((n.X - at.X) * (n.X - at.X) + (n.Z - at.Y) * (n.Z - at.Y)) / 10:0} m from you";
            }
            string ago = w is null ? "" : $", sent {Math.Max(0, w.GameHours - c.SentHours):0.0} game hours ago";
            string state = waitingOutside.Contains((c.Town, c.SentHours)) ? ", waiting outside town"
                : w is not null && found is { Dead: false } p
                ? p.State == PlatoonState.Loaded ? (Pursuit.Stage(w, p.SquadId) is { } st ? $", in the world ({st})" : ", in the world (no order yet)")
                    : p.State == PlatoonState.Unloaded ? ", on the road (off screen)" : ", arriving"
                : ", not found";
            return $"a crew from {c.Town}{far}{ago}{state}";
        }));
    }

    World? seenWorld;

    internal static HuntersSystem? Latest;

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Format);
        w.Write(crews.Count);
        foreach (var c in crews) { w.Write(c.Town); w.Write(c.SentHours); w.Write(c.X); w.Write(c.Z); }
        w.Write(lastSent.Count);
        foreach (var (t, h) in lastSent) { w.Write(t); w.Write(h); }
        // after the rest, so builds before 20261116ap still read this save
        w.Write(RequestsTag);
        w.Write(requests.Count);
        foreach (var q in requests) { w.Write(q.Town); w.Write(q.Reason); w.Write(q.Hours); }
        if (crews.Any(c => c.Tagged))
        {
            w.Write(CrewTags);
            foreach (var c in crews) w.Write(c.Tagged);
        }
    }

    const int CrewTags = 0x4C435447;
    const int RequestsTag = 0x4C525153;   // "LRQS"

    public void Read(Stream stream)
    {
        crews.Clear();
        lastSent.Clear();
        requests.Clear();
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Position >= stream.Length || r.ReadInt32() != Format) return;
        for (int n = r.ReadInt32(); n > 0; n--) crews.Add(new Crew(r.ReadString(), r.ReadDouble(), r.ReadSingle(), r.ReadSingle()));
        for (int n = r.ReadInt32(); n > 0; n--) lastSent[r.ReadString()] = r.ReadDouble();
        if (stream.Length - stream.Position >= 8 && r.ReadInt32() == RequestsTag)
        {
            for (int n = r.ReadInt32(); n > 0; n--) requests.Add(new CrewRequest(r.ReadString(), r.ReadString(), r.ReadDouble()));
            if (stream.Length - stream.Position >= sizeof(int) + crews.Count && r.ReadInt32() == CrewTags)
                for (int i = 0; i < crews.Count; i++) crews[i] = crews[i] with { Tagged = r.ReadBoolean() };
        }
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(crews.Count);
        foreach (var c in crews) { h.Add(SquadRecord.StableHash(c.Town)); h.Add(c.SentHours); if (c.Tagged) h.Add(CrewTags); }
        h.Add(lastSent.Count);
        h.Add(requests.Count);
    }
}

/// <summary>
/// A squad sent after the player (bounty crews, outlaw reprisals): made as a persistent stand-in with the travel job, steered at the nearest
/// player character every pass (the stand-in's point while unloaded, a walk order for each member once loaded), found again after a load
/// by template and last position.
/// </summary>
public static class Pursuit
{
    const string TagNamespace = "LivingWastelandMeitou";
    static readonly PropertyInfo? modTags = typeof(Platoon).GetProperty("ModTags") is { CanRead: true } map
        && typeof(IDictionary<string, string>).IsAssignableFrom(map.PropertyType) ? map : null;
    static readonly PropertyInfo? modTag = typeof(Platoon).GetProperty("ModTag") is
        { CanRead: true, CanWrite: true, PropertyType: var type } property && type == typeof(string) ? property : null;

    internal static string? SharedTag(Platoon platoon) => modTag?.GetValue(platoon) as string;

    internal static bool HasSharedTag => modTag is not null;

    internal static bool HasTags => modTags is not null || modTag is not null;

    static IDictionary<string, string>? Tags(Platoon platoon) => modTags?.GetValue(platoon) as IDictionary<string, string>;

    internal static bool IsTwrTag(string? tag) => tag?.StartsWith("lw:", StringComparison.Ordinal) == true;

    static readonly string[] HuntingTags = ["lw:crew:", "lw:bounty:", "lw:rival:", "lw:hired:", "lw:reprisal:", "lw:raid:"];

    /// <summary>
    /// A party TWR sent against the player (bounty crew, rival, reprisal, raid). Their follow contract names the hunted squadmate as both
    /// target and employer (Meitou's StartContract), so to the engine they look hired by the player: their blows are not the squad's
    /// (play log 2026-12-05: a Stack crew's fight with Grey Ribbon ninjas was logged as "your squad struck").
    /// </summary>
    internal static bool IsHunting(string? tag) => tag is not null && HuntingTags.Any(prefix => tag.StartsWith(prefix, StringComparison.Ordinal));

    internal static bool HuntsPlayer(World world, int squadId)
    {
        foreach (var p in world.Platoons.All)
            if (p is not null && p.SquadId == squadId) return IsHunting(ReadTag(p));
        return false;
    }

    /// <summary>The namespaced mark takes precedence. Older saves and clients still use the shared mark.</summary>
    internal static string? ReadTag(Platoon platoon) =>
        Tags(platoon)?.TryGetValue(TagNamespace, out var own) == true && !string.IsNullOrEmpty(own)
            ? own : modTag?.GetValue(platoon) as string;

    /// <summary>
    /// A party another mod runs: held in that mod's name (<c>HoldOwner</c>), or held without a name while it carries another mod's mark and none
    /// of ours. A mark alone is not enough: other mods tag parties they only note (a traveller, a party number) and leave the walking to the
    /// game, and those stay the rival's own. PZA's Supply Lines (0.11.0, read 2026-12-20) holds and sends its caravans with an unnamed hold and
    /// despawns them on arrival, marked "pza.supply:": steering one after a caravan guard turned rival would have both mods send the same party,
    /// and it would vanish with the caravan.
    /// </summary>
    internal static bool AnotherModsParty(Platoon platoon)
    {
        if (OutlawCampsSystem.HeldByAnotherMod(platoon)) return true;
        if (held?.GetValue(platoon) is not true) return false;
        if (ReadTag(platoon) is { } own && IsTwrTag(own)) return false;
        if (SharedTag(platoon) is { Length: > 0 } shared && !IsTwrTag(shared)) return true;
        if (Tags(platoon) is { } tags)
            foreach (var (mod, value) in tags)
                if (mod != TagNamespace && !string.IsNullOrEmpty(value)) return true;
        return false;
    }

    /// <summary>
    /// <c>Platoon.Held</c>, read by reflection: Meitou before holds has none.
    /// </summary>
    static readonly PropertyInfo? held = typeof(Platoon).GetProperty("Held") is { CanRead: true } h && h.PropertyType == typeof(bool) ? h : null;

    // Proximity fallback must also exclude squads marked exclusively in another mod's namespace.
    internal static bool IsUntagged(Platoon platoon) =>
        Tags(platoon) is not { Count: > 0 } && string.IsNullOrEmpty(modTag?.GetValue(platoon) as string);

    /// <summary>Another mod's mark on a party, or null; and taking it off.</summary>
    internal static string? MarkOf(Platoon platoon, string mod) => Tags(platoon)?.TryGetValue(mod, out var mark) == true ? mark : null;

    internal static void Unmark(Platoon platoon, string mod) => Tags(platoon)?.Remove(mod);

    internal static bool Mark(Platoon platoon, string tag)
    {
        var tags = Tags(platoon);
        string? old = null;
        tags?.TryGetValue(TagNamespace, out old);
        string? shared = modTag?.GetValue(platoon) as string;

        // Update the old mirror only while it is ours. Another mod may have replaced the shared value.
        bool canMirror = modTag is not null && (string.IsNullOrEmpty(shared) ||
            (old is not null ? shared == old : IsTwrTag(shared)));
        if (tag.Length == 0)
        {
            tags?.Remove(TagNamespace);
            if (canMirror && !string.IsNullOrEmpty(shared)) modTag!.SetValue(platoon, "");
            return tags is not null || canMirror;
        }

        bool scoped = tags is not null && IsTwrTag(tag);
        if (scoped && old != tag) tags![TagNamespace] = tag;
        if (canMirror && shared != tag) modTag!.SetValue(platoon, tag);
        return scoped || canMirror;
    }

    /// <summary>
    /// The town a placed squad counts as coming from. Meitou makes a fresh roaming squad (no saved or stored characters) at its origin town's
    /// site (PopulationSystem.FinishRoamer reads Sites[Origin], 0.17 to 0.19.1), so Origin -1 would throw when it loads. The nearest town of
    /// another faction: never one that would draft it into its own campaigns. -1 only when the world has no town.
    /// </summary>
    public static int OriginFor(PopulationData d, float x, float z, int faction)
    {
        int best = -1, any = -1;
        float bestD = float.MaxValue, anyD = float.MaxValue;
        for (int i = 0; i < d.Sites.Count; i++)
        {
            var at = d.Sites[i].Position;
            float dd = (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z);
            if (dd < anyD) { anyD = dd; any = i; }
            int owner = i < d.SiteFactions.Count ? d.SiteFactions[i] : -1;
            if (owner != faction && dd < bestD) { bestD = dd; best = i; }
        }
        return best >= 0 ? best : any;
    }

    static readonly MethodInfo? spawnCrew = typeof(PopulationSystem).GetMethod("SpawnPlatoon",
        [typeof(World), typeof(int), typeof(string), typeof(int), typeof(Vector2), typeof(float), typeof(float), typeof(long), typeof(int)]);
    static readonly PropertyInfo? modSpawned = typeof(Platoon).GetProperty("ModSpawned") is
        { CanRead: true, CanWrite: true, PropertyType: var propertyType } property && propertyType == typeof(bool) ? property : null;

    public static Platoon? Make(World world, PopulationSystem pop, PopulationData d, string templateId, string keyText,
        (float X, float Z) at, (float X, float Z) toward) => Make(world, pop, d, templateId, keyText, at, toward, native: false);

    // A Platoon built by property name. Meitou 0.17.3 (the build floor) declares Platoon.Origin `required` with an init-only setter, so an
    // object initializer compiles a call to set_Origin with the init marker; from Meitou 0.23 the setter is ordinary and that call fails
    // with MissingMethodException ("Method not found: set_Origin"), switching off outlaw camps, reprisals, successors and raids (seen on
    // 0.23.3, Workshop build bt). Setting through reflection works with either setter. Spawning is rare, so the cost doesn't matter.
    static readonly Dictionary<string, PropertyInfo> platoonProps = new(StringComparer.Ordinal);

    internal static Platoon NewPlatoon(params (string Name, object? Value)[] values)
    {
        var platoon = (Platoon)Activator.CreateInstance(typeof(Platoon))!;
        foreach (var (name, value) in values)
        {
            PropertyInfo? prop;
            lock (platoonProps)
                if (!platoonProps.TryGetValue(name, out prop))
                    platoonProps[name] = prop = typeof(Platoon).GetProperty(name) ?? throw new MissingMemberException(nameof(Platoon), name);
            prop.SetValue(platoon, value);
        }
        return platoon;
    }

    internal static Platoon? MakeCrew(World world, PopulationSystem pop, PopulationData d, string templateId, string keyText,
        (float X, float Z) at, (float X, float Z) toward, int most = 0) => Make(world, pop, d, templateId, keyText, at, toward, native: true, most);

    static Platoon? Make(World world, PopulationSystem pop, PopulationData d, string templateId, string keyText,
        (float X, float Z) at, (float X, float Z) toward, bool native, int most = 0)
    {
        if (d.Db.Find(templateId) is not { } record) { LwMod.Log($"pursuit: squad {templateId} is not in the game data"); return null; }
        var template = SquadTemplate.From(record);
        int faction = template.Faction is { } f ? d.FactionIndex(f) : -1;
        int origin = OriginFor(d, at.X, at.Z, faction);
        var goal = new Vector2(toward.X, toward.Z);
        // Meitou's native spawner saves the stand-in before it first loads. Use the start point the hunt already chose.
        if (native && spawnCrew is not null && modSpawned is not null && HasTags &&
            spawnCrew.Invoke(pop, [world, faction, templateId, origin, new Vector2(at.X, at.Z), 0f, 0f, 0L, most]) is int id &&
            id >= 0 && world.Platoons.Find(id) is { } savedCrew)
        {
            savedCrew.Persistent = true;
            savedCrew.Job = PlatoonJob.PatrolShortRange;
            savedCrew.Point = goal;
            return savedCrew;
        }

        ulong key = Rng.StableHash(keyText);
        var plan = SquadFactory.Plan(d.Db, template, pop.Settings.SquadSizeMultiplier, world.Seed, key, pop.States);
        var (package, _) = AiCompat.JobsFor(d.Ai, template);
        var platoon = NewPlatoon(
            ("Id", world.Platoons.NextId()),
            ("Origin", origin),
            ("TemplateId", template.Id),
            ("Faction", faction),
            ("Key", key),
            ("Size", Math.Max(2, plan.TotalMembers)),
            ("Position", new Vector2(at.X, at.Z)),
            ("Package", package?.Id),
            ("Job", PlatoonJob.PatrolShortRange),         // see Steer: the one job that walks a persistent stand-in to the point
            ("Point", goal),
            ("Persistent", true));
        world.Platoons.Add(platoon);
        return platoon;
    }

    /// <summary>Platoons of a template for several last known points at once, closest pairs first, each platoon given once; null where none is left.</summary>
    public static Platoon?[] Match(World world, string templateId, IReadOnlyList<(float X, float Z)> points, Func<Platoon, bool>? eligible = null)
    {
        var result = new Platoon?[points.Count];
        var live = world.Platoons.All.Where(p => p is not null && !p.Dead && p.TemplateId == templateId && (eligible is null || eligible(p))).Select(p => p!).ToList();
        var pairs = new List<(float D, int Point, Platoon P)>();
        for (int i = 0; i < points.Count; i++)
            foreach (var p in live) pairs.Add((Vector2.Distance(p.Position, new Vector2(points[i].X, points[i].Z)), i, p));
        var used = new HashSet<int>();
        foreach (var (_, i, p) in pairs.OrderBy(x => x.D))
        {
            if (result[i] is not null || used.Contains(p.Id)) continue;
            result[i] = p;
            used.Add(p.Id);
        }
        return result;
    }

    public static Platoon? Find(World world, string templateId, float x, float z, HashSet<int> claimed) =>
        Find(world, templateId, x, z, claimed, eligible: null);

    internal static Platoon? Find(World world, string templateId, float x, float z, HashSet<int> claimed, Func<Platoon, bool>? eligible)
    {
        Platoon? best = null;
        float bestD = float.MaxValue;
        foreach (var p in world.Platoons.All)
        {
            if (p is null || p.Dead || p.TemplateId != templateId || claimed.Contains(p.Id) || (eligible is not null && !eligible(p))) continue;
            float dd = Vector2.Distance(p.Position, new Vector2(x, z));
            if (dd < bestD) { best = p; bestD = dd; }
        }
        return best;
    }

    /// <summary>Matches a managed party by exact tag, using proximity only for a record that predates tagging.</summary>
    internal static (Platoon? Party, bool Ambiguous, bool LegacyDead) MatchParty(World world, string templateId, string tag,
        float x, float z, bool tagged, HashSet<int> claimed)
    {
        Platoon? exact = null, nearest = null;
        float best = float.MaxValue;
        bool deadNear = false;
        var at = new Vector2(x, z);
        foreach (var p in world.Platoons.All)
        {
            if (p.TemplateId != templateId) continue;
            if (HasTags && ReadTag(p) == tag)
            {
                if (exact is not null || claimed.Contains(p.Id)) return (null, true, false);
                exact = p;
                continue;
            }
            if (HasTags && tagged || !IsUntagged(p)) continue;
            float distance = Vector2.DistanceSquared(at, p.Position);
            if (p.Dead)
            {
                if (distance <= 3000 * 3000) deadNear = true;
            }
            else if (distance < best && !claimed.Contains(p.Id))
            {
                best = distance;
                nearest = p;
            }
        }
        return (exact ?? nearest, false, deadNear);
    }

    /// <summary>Whether a dead platoon of the template lies within <paramref name="within"/> of a last known position: a squad killed before
    /// a save, kept in it as dead (Meitou #860).</summary>
    public static bool DeadNear(World world, string templateId, float x, float z, float within = 3000, Func<Platoon, bool>? eligible = null)
    {
        foreach (var p in world.Platoons.All)
            if (p is { Dead: true } && p.TemplateId == templateId && (eligible is null || eligible(p)) && Vector2.Distance(p.Position, new Vector2(x, z)) <= within) return true;
        return false;
    }

    /// <summary>Points the stand-in (or, loaded, each able member) at the nearest player character.</summary>
    sealed class RoadProgress
    {
        public Vector2? Last, Destination;
        public bool Held, Boxed;
        public int Side;
        public Vector2 Placed = new(float.NaN);
        /// <summary>The way round what's in front of them, once the engine has found it: its points still ahead, and who it was asked for.</summary>
        public Queue<Vector2>? Way;
        public Task<Queue<Vector2>?>? Asked;
        public Vector2 WayTo;
        public long AskAgain;
    }

    /// <summary>
    /// The engine's own way over land that isn't loaded (its long-range router, in every Meitou since 0.17), asked for once something is in front of a
    /// stand-in. Feeling along the obstacle isn't enough on the real land: a party of Cuddy Pell's stood boxed in 1.1 km short of the squad for ten game
    /// hours, with a way round of 13 km (the real-world bench, 2026-12-27). FindPath may be slow and never runs inside a tick (IWalkability), so it
    /// runs beside the game and is picked up on a later pass.
    /// </summary>
    static void AskWay(World world, RoadProgress progress, Vector2 from, Vector2 to)
    {
        if (progress.Asked is not null || world.Tick < progress.AskAgain) return;
        var walk = world.Walkability;
        progress.WayTo = to;
        progress.AskAgain = world.Tick + (long)(WayPause / world.TickSeconds);
        progress.Asked = Task.Run(() =>
        {
            try
            {
                var path = walk.FindPath(new Vector3(from.X, walk.GroundHeight(from.X, from.Y), from.Y), new Vector3(to.X, walk.GroundHeight(to.X, to.Y), to.Y));
                // two points: straight on, which is what's blocked (also the engine's answer when it finds no way)
                return path.Points.Count > 2 ? new Queue<Vector2>(path.Points.Skip(1).Select(at => new Vector2(at.X, at.Z))) : null;
            }
            catch (Exception) { return null; }
        });
    }

    const float WayPause = 120f;        // game seconds between two asks for one party
    const float WayDrift = 1500f;       // the squad has gone this far from where the way leads (150 m): it's no longer the way to them

    /// <summary>Where a stand-in heads now: the next point of its way round, or the squad itself.</summary>
    static Vector2 Heading(Platoon p, RoadProgress progress, Vector2 target)
    {
        if (progress.Asked is { IsCompleted: true } done)
        {
            progress.Asked = null;
            progress.Way = done.Result;
            progress.Side = 0;
            if (progress.Way is { } way) LwMod.Log(FormattableString.Invariant($"pursuit: party {p.Id} takes the way round ({way.Count} points)"));
        }
        if (progress.Way is null) return target;
        while (progress.Way.TryPeek(out var next) && Vector2.Distance(p.Position, next) < 100f) progress.Way.Dequeue();
        if (progress.Way.Count == 0 || Vector2.Distance(target, progress.WayTo) > WayDrift) progress.Way = null;
        return progress.Way?.Peek() ?? target;
    }
    sealed class SquadProgress
    {
        public string? Package;
        public float Best = float.MaxValue;
        public int Still;
        public double Given;                                                        // when the follow contract was given (game hours)
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Platoon, RoadProgress> roadProgress = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Squad, SquadProgress> squadProgress = new();
    public const string AssaultPackage = "2666-gamedata.base";   // Assault target squad (agg): attack enemies, follow leader, assault the target
    public const string FollowPackage = "5090-gamedata.base";    // Bodyguard: follow mission target (closes the distance), attack enemies

    /// <summary>Every standing member not already fighting is ordered to attack the target (the order vanilla dialogue's Assault gives).</summary>
    /// <param name="shut">The target is behind its own locked door: the plain attack order instead, which rivals always get. The engine drops the usual
    /// one at once when the way ends at a locked door; on the plain one those the game lets break in do (Meitou 0.52: bandits, and factions
    /// hostile to the player), and the rest are left standing by the house until somebody comes out.</param>
    static void Assault(World world, Squad squad, CharacterId target, bool shut = false, string? sender = null)
    {
        if (shut)
        {
            CharacterId[] free = [.. squad.Members.Where(m => world.Characters.TryResolveNext(m, out int s) && world.Characters.Cold(s) is { } c
                && !Captive(c) && !c.InCombat && c.Medical is not { Incapacitated: true })];
            if (free.Length > 0) world.Defer(AiCompat.WithCause(new AttackOrder(free, target) { Tick = world.Tick + 1 }, AttackCauses.Sent(sender)));
            squadProgress.GetOrCreateValue(squad).Package = AssaultPackage;
            return;
        }
        if (!AiCompat.CanOrderAttack) return;
        var ai = world.Systems.OfType<Meitou.Simulation.Ai.AiSystem>().FirstOrDefault();
        var table = world.Characters;
        bool any = false;
        foreach (var m in squad.Members)
        {
            if (!table.TryResolveNext(m, out int s) || table.Cold(s) is not { } c || Captive(c) || c.InCombat || c.Medical is { Incapacitated: true }) continue;
            any |= AiCompat.OrderAttack(ai, world, m, target);
        }
        if (any) squadProgress.GetOrCreateValue(squad).Package = AssaultPackage;
    }

    /// <summary>What a loaded pursuer was last told (the F10 rows): following, attacking, or null.</summary>
    public static string? Stage(World world, int squadId) =>
        world.Squads.Find(squadId) is { } squad && squadProgress.TryGetValue(squad, out var progress) && progress.Package is { } package
            ? package == AssaultPackage ? "attacking" : "following you"
            : null;

    static System.Numerics.Vector3? table0(World world, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int s) ? world.Characters.Next[s].Position : null;

    /// <summary>In deep water, where the game lets nobody fight or be fought hand to hand (on the bench a rival trod water beside a swimmer for hours,
    /// with the rest of the squad on the bank).</summary>
    static bool Swims(CharacterCold c) => c.WaterState == 3;

    internal static CharacterId? NearestPlayer(World world, Vector2 at, Func<float, float, bool>? skip = null)
    {
        var table = world.Characters;
        CharacterId? best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true, Animal: null } c || c.Medical is { Incapacitated: true } ||
                Children.Is(world, table.IdOf(i), c) ||                  // nobody is sent after a child
                OtherModsPeople.Runs(world, c)) continue;                // Fiefdom's townsfolk and caravans are not the squad being hunted
            var pos = table.Next[i].Position;
            float d = (pos.X - at.X) * (pos.X - at.X) + (pos.Z - at.Y) * (pos.Z - at.Y);
            // whoever is on their feet first: an ordered attack never picks a crawler. Only among those about (100 m), not across the map
            if (c.Medical is { Prone: true } || Swims(c)) d = MathF.Pow(MathF.Sqrt(d) + 1000, 2);
            if (d < bestD && skip?.Invoke(pos.X, pos.Z) != true) { bestD = d; best = table.IdOf(i); }
        }
        return best;
    }   // platoon -> where it stood at the last pass (not state: rebuilt after a load)

    /// <summary>Squads that have spoken their line on closing in, per loaded game (once each).</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, HashSet<int>> barked = new();

    /// <summary>Steers a pursuer to the nearest player character. <paramref name="bark"/>: the line one of them says over their head
    /// (World.Bark) the first time they close in to attack; <paramref name="speakerName"/>: who says it (a rival), else whoever leads.</summary>
    public static void Steer(World world, Platoon p, List<(float X, float Z)> players, string? bark = null, string? speakerName = null) =>
        Steer(world, p, players, bark, speakerName, rivalCue: false);

    // A walking slave can still belong to the original squad. Its owner, not the squad, directs it.
    // Escaped (2) and former (3) slaves are independent even when the old owner is recorded.
    internal static bool Captive(CharacterCold c) => c.SlaveState == 1 || c.IsImprisoned || !c.CarriedBy.IsNone;

    // A stand-in moves everyone together. A saved member may have left the world again since
    // loading, in which case the retained character supersedes the original disk record.
    /// <param name="but">Somebody on a friend's shoulder, not in anybody's hands (Rivals.Limbs.cs).</param>
    internal static bool HasCaptives(World world, Platoon p, CharacterId? but = null)
    {
        if (p.State == PlatoonState.Loaded)
            return world.Squads.Find(p.SquadId) is { } squad && squad.Members.Any(id =>
                id != but && world.Characters.TryResolveNext(id, out int s) && world.Characters.Next[s].Alive &&
                world.Characters.Cold(s) is { Medical: not { Dead: true } } c && Captive(c));
        if (p.Stored is { } stored)
            return stored.Members.Any(m => m.Cold.Medical is not { Dead: true } && Captive(m.Cold));
        return p.Saved?.Members.Any(m => !m.Gone && !m.Dead &&
            (LastingActors.SavedCold(m) is { } cold ? cold.Medical is not { Dead: true } && Captive(cold)
                : m.Source.GameState is { } state && (state.Ints.GetValueOrDefault("slavestate") == 1 ||
                    state.Ints.GetValueOrDefault("in something") == (int)Meitou.Simulation.Locks.HeldState.Imprisoned))) == true;
    }

    // A captive party can be marched far away. Never resume from the old progress point,
    // or clear a destination the engine has since replaced.
    internal static void DropRoute(Platoon party)
    {
        if (!roadProgress.TryGetValue(party, out var route)) return;
        if (party.Job == PlatoonJob.PatrolShortRange && party.Point == route.Destination) party.Point = null;
        roadProgress.Remove(party);
    }

    /// <summary>Told of each walk a loaded pursuer is given (tests).</summary>
    internal static Action<World, int, Vector2>? Walking;

    internal enum Steering { None, Road, Walk, Attack }

    /// <param name="skip">Player characters at these spots are left alone (a rival skips those in a town).</param>
    /// <summary>Their arrival line has been said, or something else in its place.</summary>
    internal static void LineSaid(World world, int squad) => barked.GetOrCreateValue(world).Add(squad);

    /// <param name="lead">Whose hunt it is: the rest of the band keep their pace, and nobody charges before they are there to do it too (Jame on
    /// Discord, 2026-12-30: his rival limped in on her iron leg well after her crew was dead).</param>
    /// <param name="hangsBack">The lead does no fighting and is walked by somebody else (Rivals.HangBack).</param>
    /// <param name="busy">One of them with something else to do: carrying the lead.</param>
    internal static Steering Steer(World world, Platoon p, List<(float X, float Z)> players, string? bark, string? speakerName, bool rivalCue,
        Func<float, float, bool>? skip = null, CharacterId? lead = null, bool hangsBack = false, CharacterId? busy = null)
    {
        bool mixed = HasCaptives(world, p, hangsBack ? lead : null);
        if (mixed && (rivalCue || p.State == PlatoonState.Unloaded))
        {
            DropRoute(p);
            return Steering.None;
        }
        var target = Nearest(players, p.Position.X, p.Position.Y);
        if (p.State == PlatoonState.Unloaded)
        {
            // the job matters (PopulationSystem.StandIn / MissionGoal, read in 0.19.1): a travel job walks the stand-in to its origin town
            // and clears the point; no job on a persistent platoon never moves at all; a short-range patrol walks to the point (Goal),
            // which this pass sets again every time
            var prey = new Vector2(target.X, target.Z);
            var progress = roadProgress.GetOrCreateValue(p);
            var aim = Heading(p, progress, prey);
            p.Point = aim;
            p.Job = PlatoonJob.PatrolShortRange;
            p.WaitLeft = 0;
            // the fallback: a stand-in the engine moves too little (a save's wild squad; or one inside the loaded area round the squad, where
            // stand-ins mostly wait to be made: seen in play crawling 70 m an hour) is walked on by hand to walking pace, 2.5 m/s (Meitou's
            // own travel pace) over the pass's ten game seconds, never closer than 30 m (from there it is loaded and walks itself)
            // Judged by how much nearer it got, not how far it went: seen in play (build au), crews drifted AWAY from a squad that waited
            // two game hours (the engine moving the stand-in elsewhere, likely home), and a stand-in that moved at all was never walked on.
            // One that went the wrong way is walked on from where it was.
            progress.Destination = p.Point;
            // Meitou 0.24 (PopulationSystem.HoldsDead, read in 0.24.0): a stand-in whose people could not be made again waits for the
            // squad to leave before it loads; walked on into the squad's area it never loads (seen in play, bv: a rival 25 m off, nobody
            // there). Not walked on; logged once. Reflection: the property is newer than the 0.17.3 build floor.
            if (AwaitsLeave(p))
            {
                if (!progress.Held) LwMod.Log($"pursuit: party {p.Id} waits for the squad to leave before the game loads it; not walked on");
                progress.Held = true;
                progress.Last = null;
                return Steering.None;
            }
            if (progress.Last is { } was)
            {
                float closed = Vector2.Distance(was, aim) - Vector2.Distance(p.Position, aim);
                var from = closed < 0 && p.Position != progress.Placed ? was : p.Position;   // a step of our own along an obstacle is kept
                var to = aim - from;
                float len = to.Length();
                float left = Vector2.Distance(from, prey);
                if (progress.Way is { } way)
                {
                    // along the way the engine found, which goes where a straight look would call it steep: the same pace, up to 30 m short
                    float stride = MathF.Min(closed < 0 ? 250f : 250f - closed, left - 300f);
                    if (stride > 0f && closed < 200f)
                    {
                        while (way.TryPeek(out var next) && Vector2.Distance(from, next) is var gap)
                        {
                            if (gap > stride) { from += (next - from) / gap * stride; break; }
                            from = next;
                            stride -= gap;
                            way.Dequeue();
                        }
                        p.Position = progress.Placed = from;
                    }
                    progress.Boxed = false;
                }
                else if (len > 300f && closed < 200f)
                {
                    var direction = to / len;
                    float stride = MathF.Min(closed < 0 ? 250f : 250f - closed, len - 300f);
                    // seen in play (2026-12-20, Merrow the Unbowed): the walk checked only straight on and 5 or 10 m to either side, so any rock
                    // or cliff wider than that stopped a stand-in dead for ten game hours, 2 km out. It now walks round the obstacle.
                    bool moved = false;
                    // straight on first; blocked, it turns away on one side and keeps to that side (wall-following) until straight on is clear
                    // again; turns of 90 degrees or more may end no nearer, the price of getting round
                    ReadOnlySpan<float> turns = [0, 20, 40, 60, 80, 100, 120, 135];
                    foreach (float turn in turns)
                    {
                        int sides = turn == 0 || progress.Side != 0 ? 1 : 2;
                        for (int k = 0; k < sides && !moved; k++)
                        {
                            int side = progress.Side != 0 ? progress.Side : k == 0 ? 1 : -1;
                            float a = turn * side * MathF.PI / 180f;
                            var heading = new Vector2(direction.X * MathF.Cos(a) - direction.Y * MathF.Sin(a), direction.X * MathF.Sin(a) + direction.Y * MathF.Cos(a));
                            var step = from + heading * stride;
                            if (turn < 90 && Vector2.DistanceSquared(step, aim) >= len * len || !ClearGroundStep(world.Walkability, from, step)) continue;
                            p.Position = progress.Placed = step;
                            progress.Side = turn == 0 ? 0 : side;
                            moved = true;
                        }
                        if (moved) break;
                    }
                    if (!moved || progress.Side != 0) AskWay(world, progress, p.Position, prey);
                    if (!moved && !progress.Boxed)
                        LwMod.Log(FormattableString.Invariant($"pursuit: party {p.Id} is boxed in off screen at ({from.X:0}, {from.Y:0}), {len / 10:0} m short; left to the game's own walk"));
                    progress.Boxed = !moved;
                }
            }
            progress.Last = p.Position;
            return Steering.Road;
        }
        else if (p.State == PlatoonState.Loaded && world.Squads.Find(p.SquadId) is { } squad)
        {
            // Loaded near the squad, its own AI decides what it does and walk orders alone lose to it. Far off (over 60 m), it gets the
            // vanilla Bodyguard contract aimed at the nearest player character (Meitou 0.19+ StartContract), whose "follow mission target"
            // goal walks it over (Meitou 0.19.1+ made that goal follow properly). Given once: a running contract cannot be re-aimed or
            // replaced. Close (60 m), each member gets the Assault order vanilla dialogue gives (AiSystem.OrderAssault), again each pass
            // while it is not fighting.
            // The distance is from its nearest standing member, not the platoon's point: seen in play (build aw), a loaded crew's point stayed
            // 375 m off for 13 game hours, so it never got the Assault order. One that has not got nearer for StallPasses passes is ordered
            // to attack from wherever it is (the order walks it over).
            var issued = Steering.None;
            bool paced = false;
            Vector2? outside = null, wade = null;                                       // wade: whoever is in the water walks out to them
            if (NearestPlayer(world, MembersAt(world, squad) ?? p.Position, skip) is { } prey && table0(world, prey) is { } preyAt)
            {
                var from = MembersAt(world, squad, new Vector2(preyAt.X, preyAt.Z)) ?? p.Position;
                outside = ShutIn(world, prey) ? Outside(world, from, new Vector2(preyAt.X, preyAt.Z)) : null;
                float d = Vector2.Distance(from, new Vector2(preyAt.X, preyAt.Z));
                var progress = squadProgress.GetOrCreateValue(squad);
                if (rivalCue)
                {
                    EndRivalFollow(world, p, squad);
                    TakeOldJob(world, squad);
                }
                else
                {
                    // the squad got away from an attack: followed again (not where following got it nowhere)
                    if (d > 800f && progress.Still < StallPasses && squad.Ai is { Contract.Id: AssaultPackage, MissionTarget.IsNone: true }) EndFollow(world, p);
                    // one about to run out, or from before a load, makes way for a new one: run out, its leader says "Job's finished, time to
                    // go" to the squad they hunt, and nobody follows any more
                    if (!mixed && (progress.Package == FollowPackage && world.GameHours - progress.Given is > FollowHours - 4 or < 0 ||
                        progress.Package is null && squad.Ai is { Contract.Id: FollowPackage })) EndFollow(world, p, quiet: true);
                }
                int still = progress.Still = d < progress.Best - 100f ? 0 : progress.Still + 1;
                progress.Best = Math.Min(progress.Best, d);
                if (still == StallPasses && outside is null)
                {
                    string who = Speaker(world, squad, speakerName) is { } sp ? world.Characters.Cold(sp.Slot)?.Name ?? "a pursuer" : "a pursuer";
                    LwMod.Log($"pursuit: {who}'s party got no nearer in {StallPasses} passes ({d / 10:0} m off): ordered to {(d < 600f ? "attack" : "come straight on")}");
                }
                // far off, not every pass: each order is a new path to work out, and see OnTheWay
                float left = LeadLeft(world, squad, lead, preyAt);
                bool early = still < StallPasses && PaceRules.TooEarly(d, left);         // one who can't get here isn't waited for
                paced = still < StallPasses;
                bool attack = early ? false : outside is null ? d < 600f || still > 0 && still % StallPasses == 0 : d < 600f && BreaksIn(world, squad, prey);
                // An attack ordered from far off is a chase of somebody nobody sees: the game drops it within seconds and the leader says "they got
                // away", a kilometre from the squad (on the bench, 2026-12-27). So a stalled party is ordered to walk over instead, where it can be.
                if (attack && d >= 600f)
                    foreach (var m in squad.Members)
                        if (table0(world, m) is { } && world.Characters.TryResolveNext(m, out int s) && world.Characters.Cold(s) is { InCombat: false, Medical: { Incapacitated: false } } c
                            && !Captive(c) && !Swims(c) && AiCompat.OrderWalk(world, m, preyAt)) (attack, issued) = (false, Steering.Walk);
                // not in a pass that attacks: this order is carried out after the attack's, and hired they'd be the squad's friends again (NotHired)
                if (!rivalCue && !attack && !mixed && progress.Package is null && SquadRoles.Contract(squad.Id, FollowPackage, FollowHours, prey))
                    (progress.Package, progress.Given) = (FollowPackage, world.GameHours);
                if (!early && (attack || d < 600f))
                {
                    if (!attack) progress.Package = FollowPackage;                      // to the house, and there they wait
                    else if (rivalCue)
                    {
                        var attackers = squad.Members.Where(id => world.Characters.TryResolveNext(id, out int slot)
                            && world.Characters.Next[slot].Alive
                            && world.Characters.Cold(slot) is { InCombat: false, Medical.Incapacitated: false,
                                SlaveState: not 1, IsImprisoned: false, CarriedBy.IsNone: true, WaterState: not 3, Medical.Maimed: false }
                            && !(hangsBack && id == lead) && id != busy).ToArray();
                        wade = squad.Members.Any(id => world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { } c && Swims(c))
                            ? new Vector2(preyAt.X, preyAt.Z) : null;
                        if (attackers.Length > 0)
                        {
                            world.Defer(AiCompat.WithCause(new AttackOrder(attackers, prey) { Tick = world.Tick + 1 }, AttackCauses.Rival(speakerName)));
                            progress.Package = AssaultPackage;
                            issued = Steering.Attack;
                        }
                    }
                    else
                    {
                        NotHired(world, p, squad);
                        Assault(world, squad, prey, outside is not null, speakerName);
                    }
                    // the line is claimed only once someone able to speak says it; with no line, the members below are still steered. Only
                    // within earshot (seen in the by play test: a stalled crew said its line 243 m off, so the player never heard one)
                    if (bark is not null && d < 600f)
                    {
                        var told = barked.GetOrCreateValue(world);
                        if (!told.Contains(squad.Id) && Speaker(world, squad, speakerName) is { } who)
                        {
                            told.Add(squad.Id);
                            Speech.Say(world, who, bark);
                            if (rivalCue && d < 600f) StorySounds.Rival(world);
                            LwMod.Log($"barks: \"{bark}\"");
                        }
                    }
                    if (attack && rivalCue && d < 600f && wade is null) return issued;
                }
            }
            var table = world.Characters;
            var pace = paced ? LeadAt(world, squad, lead) : null;
            foreach (var m in squad.Members)
            {
                if (!table.TryResolveNext(m, out int s) || table.Cold(s) is not { } c || Captive(c) || c.InCombat || c.Medical is { Incapacitated: true }) continue;
                if (m == busy || hangsBack && m == lead || rivalCue && m != lead && c.Medical is { Maimed: true }) continue;
                if (wade is not null && !Swims(c)) continue;                                // told to attack
                var at = table.Next[s].Position;
                var goal = Nearest(players, at.X, at.Z);
                var point = outside ?? wade ?? new Vector2(goal.X, goal.Z);
                if (outside is not null && Vector2.Distance(new Vector2(at.X, at.Z), point) < 150f) continue;       // there: waits
                if (pace is { } leader && m != lead && PaceRules.Waits(Vector2.Distance(new(at.X, at.Z), point), Vector2.Distance(leader, point)))
                {
                    if (TaskStart.OnAiWalk(table, s) || c.Running is { Row: TaskType.TravelToTargetPackage }) TaskStart.Stand(table, s);
                    continue;
                }
                if (OnTheWay(table.Next[s], c, point, rivalCue)) continue;
                Walking?.Invoke(world, s, point);
                if (c.Running is { Row: TaskType.MoveCusOrdered } && Vector2.Distance(new(at.X, at.Z), point) >= 600f &&
                    AiCompat.OrderWalk(world, m, new Vector3(point.X, at.Y, point.Y))) { issued = Steering.Walk; continue; }     // a stalled party, ordered over
                TaskStart.Walk(world, s, point, 0, TaskType.TravelToTargetPackage, rivalCue ? TaskSource.Order : TaskSource.Goal);
                if (issued == Steering.None) issued = Steering.Walk;
            }
            return issued;
        }
        return Steering.None;
    }

    /// <summary>
    /// Whether someone walks there already, near enough: told again, the game works out the way anew, and on a long one the answer comes so late
    /// that it starts well behind them, so they turn back for it. Told every pass, a bounty crew paced the same 20 m for ten game hours, 1 km off
    /// (on the bench, 2026-12-27). A squad that moves is led after by a tenth of what's left, or a far one would have them asking again every pass.
    /// </summary>
    static bool OnTheWay(in CharacterHot hot, CharacterCold c, Vector2 point, bool ordered) =>
        c.Running is { Row: TaskType.TravelToTargetPackage or TaskType.MoveCusOrdered } running && (!ordered || running.Source == TaskSource.Order) &&
        Vector2.Distance(hot.Goal, point) < MathF.Max(100f, Vector2.Distance(new(hot.Position.X, hot.Position.Z), point) / 10f);

    static readonly MethodInfo? houseOf = typeof(Meitou.Simulation.Perception.SightMap).GetMethod("LocationBuildingOf", [typeof(int)]);

    /// <summary>Whether somebody is in a house with every door locked (Meitou 0.52's own test for who has to break in; false on a client that can't say).</summary>
    internal static Func<World, CharacterId, bool> ShutIn = static (world, who) =>
        world.Characters.TryResolveNext(who, out int slot) && houseOf?.Invoke(world.Sight, [slot]) is string house && world.Fixtures.IsShut(house);

    static readonly MethodInfo? aggression = typeof(World).Assembly.GetType("Meitou.Simulation.Locks.DoorPlan")?.GetMethod("AggressiveTowards",
        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

    /// <summary>
    /// Whether the game lets this party break down the door the squad is behind (Meitou 0.52: bandits, and factions hostile to the player; not Cuddy Pell's
    /// men, who are Mongrel's). Those it doesn't are never set on somebody behind one: on the bench they froze where the order found them, and stayed
    /// so with the door open.
    /// </summary>
    internal static Func<World, Squad, CharacterId, bool> BreaksIn = static (world, squad, prey) =>
    {
        if (!world.Characters.TryResolveNext(prey, out int at) || houseOf?.Invoke(world.Sight, [at]) is not string house) return false;
        foreach (var m in squad.Members)
        {
            if (!world.Characters.TryResolveNext(m, out int s) || world.Characters.Cold(s) is not { Medical.Incapacitated: false } c || Captive(c)) continue;
            if (aggression is null) return true;                                 // can't say: as before
            try { return aggression.Invoke(null, [world, world.Systems.OfType<CombatSystem>().FirstOrDefault(), c, house, world.Characters.Next[at].Position]) is > 0f; }
            catch (Exception) { return true; }
        }
        return false;
    };

    /// <summary>
    /// Where to walk to for somebody shut in at <paramref name="at"/>: open ground 30 to 60 m off, on the side they come from. A walk to the person
    /// ends at the locked door, so the engine drops it: on the real-world bench (2026-12-27) a party of Cuddy Pell's stood still 590 m off.
    /// </summary>
    static Vector2? Outside(World world, Vector2 from, Vector2 at)
    {
        if (Vector2.Distance(from, at) < 300f) return from;
        var way = Vector2.Normalize(from - at);
        for (float off = 300f; off <= 550f; off += 50f)
            if (at + way * off is var spot && Walkable(world, spot.X, spot.Y)) return spot;
        return at + way * 300f;
    }

    static bool ClearGroundStep(IWalkability walk, Vector2 from, Vector2 to)
    {
        for (int i = 1; i <= 4; i++)
        {
            var point = Vector2.Lerp(from, to, i / 4f);
            if (!GroundLevel(walk, point.X, point.Y)) return false;
        }
        return true;
    }

    /// <summary>Open, level ground a party can stand on.</summary>
    internal static bool Walkable(World world, float x, float z) => GroundLevel(world.Walkability, x, z);

    static bool GroundLevel(IWalkability walk, float x, float z) =>
        walk.IsWalkable(x, z) && walk.GroundHeight(x, z) - walk.TerrainHeight(x, z) < 5f;

    static readonly PropertyInfo? awaitsLeave = typeof(Platoon).GetProperty("AwaitsLeave");

    /// <summary>Whether the game holds this stand-in back until the squad leaves (Meitou 0.24+; false where the property is absent).</summary>
    internal static bool AwaitsLeave(Platoon p) => awaitsLeave?.GetValue(p) is true;

    /// <summary>Takes off the game's hold till the squad leaves (Meitou 0.24+), set only with a remake; false where there was none.</summary>
    internal static bool ClearAwaitsLeave(Platoon p)
    {
        if (awaitsLeave is not { CanWrite: true } || !AwaitsLeave(p)) return false;
        awaitsLeave.SetValue(p, false);
        return true;
    }

    /// <summary>Where the one whose hunt it is stands, if they're on their feet and loaded with the band.</summary>
    static Vector2? LeadAt(World world, Squad squad, CharacterId? lead) =>
        lead is { IsNone: false } id && squad.Members.Count > 1 && squad.Members.Contains(id) && world.Characters.TryResolveNext(id, out int s) && world.Characters.Next[s].Alive &&
        world.Characters.Cold(s) is { Medical.Incapacitated: false, InCombat: false } c && !Captive(c) && !Swims(c) ? new(world.Characters.Next[s].Position.X, world.Characters.Next[s].Position.Z) : null;

    /// <summary>How far they still have to go to somebody at <paramref name="prey"/>; 0 where there's nobody to wait for.</summary>
    static float LeadLeft(World world, Squad squad, CharacterId? lead, Vector3 prey) =>
        LeadAt(world, squad, lead) is { } at && !squad.Members.Any(m => world.Characters.TryResolveNext(m, out int s) && world.Characters.Cold(s) is { InCombat: true })
            ? Vector2.Distance(at, new(prey.X, prey.Z)) : 0;

    const int StallPasses = 12;                                    // two game minutes of passes without getting 10 m nearer

    /// <summary>Where a loaded squad is: its standing member nearest <paramref name="to"/> (any standing member without one); null when
    /// none stands.</summary>
    public static Vector2? MembersAt(World world, Squad squad, Vector2? to = null)
    {
        var table = world.Characters;
        Vector2? best = null;
        foreach (var m in squad.Members)
        {
            if (!table.TryResolveNext(m, out int s) || !table.Next[s].Alive || table.Cold(s) is not { } c || Captive(c) || c.Medical is { Incapacitated: true }) continue;
            var at = new Vector2(table.Next[s].Position.X, table.Next[s].Position.Z);
            if (to is null) return at;
            if (best is null || Vector2.Distance(at, to.Value) < Vector2.Distance(best.Value, to.Value)) best = at;
        }
        return best;
    }

    /// <summary>A loaded pursuer with nobody left standing (all dead, down, or taken) has lost: the squad won the fight. Seen in play: a crew
    /// beaten to the last man down still read "attacking" while one lay alive. Unloaded or still standing: not beaten.</summary>
    public static bool Beaten(World world, Platoon p, CharacterId? but = null)
    {
        if (p.State != PlatoonState.Loaded || world.Squads.Find(p.SquadId) is not { } squad) return false;
        var table = world.Characters;
        int seen = 0;
        foreach (var m in squad.Members)
        {
            if (!table.TryResolveNext(m, out int s) || table.Cold(s) is not { } c) continue;
            seen++;
            if (m != but && table.Next[s].Alive && c.Medical is { Dead: false, Incapacitated: false } && !Captive(c)) return false;
        }
        return seen > 0;
    }

    /// <summary>Who of a squad speaks: the member named <paramref name="name"/>, else the leader, else anyone standing.</summary>
    internal static CharacterId? Speaker(World world, Squad squad, string? name, CharacterId? not = null)
    {
        var table = world.Characters;
        CharacterId? first = null;
        foreach (var m in squad.Members)
        {
            if (!table.TryResolveNext(m, out int s) || table.Next[s] is not { Alive: true, Dormant: false } ||
                table.Cold(s) is not { SlaveState: not 1, IsImprisoned: false, CarriedBy.IsNone: true } c ||
                c.Medical is { Incapacitated: true } or { Dead: true } || m == not || Children.Is(world, m, c)) continue;
            if (name is not null && c.Name == name) return m;
            if (m == squad.Leader) first = m;
            first ??= m;
        }
        return name is null || first is null ? first : null;
    }

    /// <summary>Lets a pursuer go: no longer kept by the engine or steered.</summary>
    public static void Release(Platoon p) { p.Persistent = false; p.Point = null; }

    /// <summary>Game hours a pursuer's follow contract runs; given again before that is up.</summary>
    internal const float FollowHours = 24f;

    static readonly PropertyInfo? squadAi = typeof(Squad).GetProperty("Ai");

    /// <summary>
    /// Ends the "follow the squad" contract a loaded pursuer was given (Steer's Bodyguard contract, 24 game hours). Seen in the by play test: a
    /// beaten bounty crew's two survivors kept following the squad, still hostile. Meitou's squad AI `EndContract()` (read in 0.24.0), by
    /// reflection: absent on older clients, where the contract simply runs out. Its end talk is taken back: the game has a hired guard's leader
    /// say "Job's finished, time to go" to whoever hired them, here the squad they're after (on the bench, 2026-12-27).
    /// </summary>
    internal static void EndFollow(World world, Platoon p, bool quiet = false)
    {
        if (world.Squads.Find(p.SquadId) is not { } squad) return;
        if (squadProgress.TryGetValue(squad, out var progress)) progress.Package = null;
        try
        {
            if (squadAi?.GetValue(squad) is { } ai && ai.GetType().GetMethod("EndContract", Type.EmptyTypes) is { } end && end.Invoke(ai, null) is true)
            {
                ai.GetType().GetMethod("TakeEnded", Type.EmptyTypes)?.Invoke(ai, null);
                if (!quiet) LwMod.Log($"pursuit: party {p.Id} let go of the squad (contract ended)");
            }
        }
        catch (Exception e) { LwMod.Log($"pursuit: could not end party {p.Id}'s contract ({e.GetBaseException().Message})"); }
    }

    static void EndRivalFollow(World world, Platoon party, Squad squad)
    {
        if (squad.Ai is not { Contract.Id: FollowPackage } board ||
            !world.Characters.TryResolveNext(board.MissionTarget, out int slot) ||
            world.Characters.Cold(slot) is not { IsPlayer: true } target || OtherModsPeople.Runs(world, target)) return;
        EndFollow(world, party);
    }

    /// <summary>
    /// A party about to attack stops being the player's hired guard. The contract that walks it over ("Bodyguard") names one of the squad as the
    /// employer, and the game then has everyone in the party hold the squad for a friend: on the real-world bench (2026-12-27) five people stood and
    /// let a bounty crew beat them down one by one, because nobody defends themselves against a friend. So the contract ends (as a rival's does,
    /// EndRivalFollow), the fighting package takes its place, and what they held of the squad is taken back, unless a truce of ours put it there.
    /// </summary>
    static void NotHired(World world, Platoon party, Squad squad)
    {
        EndRivalFollow(world, party, squad);
        TakeOldJob(world, squad);
        squadProgress.GetOrCreateValue(squad).Package = AssaultPackage;
        Truces.NoFriends(world, squad.Id);
    }

    /// <summary>How long the hunt's own package runs before it's given again, in game hours.</summary>
    const float HuntJobHours = 12f;

    /// <summary>
    /// A hunting rival's squad stops doing what it did for a living: its own package's goals come back a second after every order of ours. On the
    /// real-world bench (2026-12-27) an exile who had been a travelling trader came up to the squad, struck once, and went shopping 900 m off, for
    /// a day. Vanilla's "assault target" package with nobody as its target has no goal but fighting enemies and following the leader; with no
    /// target there is no employer either, so nobody looks hired by the player (EndRivalFollow). A contract somebody else gave is left alone.
    /// </summary>
    static void TakeOldJob(World world, Squad squad)
    {
        if (squad.Ai is { Contract: null }) SquadRoles.Contract(world, squad.Id, AssaultPackage, HuntJobHours);
    }

    internal static void StopRival(World world, Platoon party)
    {
        if (world.Squads.Find(party.SquadId) is not { } squad) return;
        EndRivalFollow(world, party, squad);
        if (squad.Ai is { Contract.Id: AssaultPackage, MissionTarget.IsNone: true }) EndFollow(world, party);         // back to their own life
        squadProgress.Remove(squad);
        foreach (var id in squad.Members)
        {
            if (world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { InCombat: false, SlaveState: not 1, IsImprisoned: false, CarriedBy.IsNone: true,
                    Running: { Source: TaskSource.Order, Row: TaskType.TravelToTargetPackage } })
                TaskStart.Stand(world.Characters, slot);
        }
    }

    /// <summary>Holds a pursuer outside a town the squad is in. With <paramref name="approach"/> (a town wait, not a walk-off), one still far
    /// off comes on to the town's edge and waits there. Without it, seen in a player's log (Meitou #3077, cz): a bounty crew sent while the
    /// squad was in Fishing Village stood 7 km off for 13 game hours, and a rival 2.7 km off, because "outside" kept any party already
    /// beyond the town where it stood.</summary>
    internal static void WaitOutside(World world, Platoon party, Vector2 centre, float radius, bool approach = false, CharacterId? busy = null, bool hunting = false)
    {
        Vector2 Outside(Vector2 at)
        {
            var offset = at - centre;
            float distance = offset.Length();
            if (distance >= radius && (!approach || distance <= radius + EdgeBand)) return at;
            return centre + (distance > 0 ? offset / distance : Vector2.UnitX) * (radius + 100f);
        }

        if (HasCaptives(world, party)) { DropRoute(party); return; }
        var edge = Outside(party.Position);
        if (approach && party.State == PlatoonState.Unloaded && edge != party.Position)
        {
            // off screen and far off: walked to the edge like a hunt (the engine's own walk, with the hand-walked fallback), stopping short
            Steer(world, party, [(edge.X, edge.Y)], null, null, rivalCue: false);
            return;
        }
        party.Point = edge;
        party.Job = PlatoonJob.PatrolShortRange;
        party.WaitLeft = 0;
        roadProgress.Remove(party);
        if (party.State != PlatoonState.Loaded || world.Squads.Find(party.SquadId) is not { } squad) return;
        if (hunting)                                                                               // still on a hunt: their old job stays off
        {
            EndRivalFollow(world, party, squad);
            TakeOldJob(world, squad);
        }
        else EndFollow(world, party);
        squadProgress.Remove(squad);
        var table = world.Characters;
        foreach (var member in squad.Members)
        {
            if (!table.TryResolveNext(member, out int slot) ||
                table.Cold(slot) is not { InCombat: false, Medical: { Incapacitated: false } } cold) continue;
            if (cold.Ai is { } mind && !AiCompat.ForcedAssault(mind).IsNone) AiCompat.ClearForcedAssault(mind);
            if (member == busy) continue;                                                       // has something to finish here first (CrewMercy)
            var position = table.Next[slot].Position;
            var at = new Vector2(position.X, position.Z);
            var target = Outside(at);
            if (target != at)
                TaskStart.Walk(world, slot, target, 0, TaskType.TravelToTargetPackage, TaskSource.Goal);
            else if (TaskStart.OnAiWalk(table, slot))
                TaskStart.Stand(table, slot);
        }
    }

    /// <summary>How far beyond a town's edge a waiting pursuer may stand before it is brought nearer (the hand walk stops 300 m short).</summary>
    internal const float EdgeBand = 400f;

    /// <summary>How far from a besieged place's centre a pursuer waits, at least. Dustlife's besieging bands sit 1000 out (its
    /// `WarfareConfig.SiegeOffset`, read in its source 2026-12-20) and become real squads near the player. A town (radius 2500, Meitou's
    /// `TownData.Radius`) already has its wait spot far beyond them; a village's (937.5) was only about 340 past their ring, so a rival or
    /// crew waiting there stood among the besiegers. 600 more keeps it out of their ring and the siege's fights.</summary>
    internal const float SiegeRing = 1600f;

    /// <summary>The radius a pursuer waits outside: the town's own, or clear of the siege ring while Supply Lines or Dustlife has the town besieged.</summary>
    internal static float WaitRadius(float radius, string node, out bool siege)
    {
        siege = SupplyLinesLink.Besieged(node) || DustlifeLink.Besieged(node) == true;
        return siege ? Math.Max(radius, SiegeRing) : radius;
    }

    /// <summary>How much further off (150 m) a party waits whose people the town's own attack on sight.</summary>
    internal const float HostileTown = 1500f;

    /// <summary>The same, and well clear of the walls of a town at war with them. Bric3d (Discord, 2026-12-30): a paladin rival came to wait outside
    /// Sho-Battai with their Holy Chosen, and its samurai had them all down or jailed before anybody of the squad saw them.</summary>
    internal static float WaitRadius(World world, PopulationData data, Platoon party, float radius, string node, out bool siege)
    {
        float wait = WaitRadius(radius, node, out siege);
        int owner = Enumerable.Range(0, Math.Min(data.Sites.Count, data.SiteFactions.Count)).Where(i => NewsSystem.NodeOf(data.Sites[i]) == node)
            .Select(i => data.SiteFactions[i]).FirstOrDefault(-1);          // whoever holds it now
        return owner >= 0 && party.Faction >= 0 && owner != party.Faction && owner != world.Player.Faction
            && Math.Min(data.Relations.Get(owner, party.Faction), data.Relations.Get(party.Faction, owner)) <= WorldKinds.HostileRelation ? Math.Max(wait, radius + HostileTown) : wait;
    }

    internal static void ReleaseCrew(Platoon p, string tag)
    {
        if (modSpawned?.GetValue(p) is true && ReadTag(p) == tag)
            modSpawned.SetValue(p, false);
        Release(p);
    }

    public static (float X, float Z) Nearest(List<(float X, float Z)> players, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(players, "source");
        if (players.Count == 0) throw new InvalidOperationException("Sequence contains no elements");

        var nearest = players[0];
        float best = SquaredDistance(nearest, x, z);
        for (int i = 1; i < players.Count; i++)
        {
            var candidate = players[i];
            float distance = SquaredDistance(candidate, x, z);
            if (distance.CompareTo(best) >= 0) continue;
            nearest = candidate;
            best = distance;
        }
        return nearest;

        static float SquaredDistance((float X, float Z) at, float x, float z)
        {
            float dx = at.X - x, dz = at.Z - z;
            return dx * dx + dz * dz;
        }
    }

    public static List<(float X, float Z)> Players(World world)
    {
        var list = new List<(float X, float Z)>();
        var table = world.Characters;
        var hot = table.Previous;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } c || c.Medical is { Dead: true } ||
                OtherModsPeople.Runs(world, c)) continue;                // the squad, not another mod's people of the player's faction
            list.Add((hot[s].Position.X, hot[s].Position.Z));
        }
        return list;
    }

    /// <summary>A dry, unseen start point 2.5 to 3.5 km from (x, z), on level ground if there is any: a crew that starts on a ledge never comes down.</summary>
    public static (float X, float Z)? StartNear(World world, string seedText, (float X, float Z) near, List<(float X, float Z)> players)
    {
        var walk = world.Walkability;
        bool Open(float x, float z) => GroundLevel(walk, x, z) && CampRules.MayMove((x, z), (x, z), players);
        (float X, float Z)? On(Func<float, float, bool> ok) => HunterRules.Start(world.Seed, seedText, world.GameHours, near.X, near.Z, ok);
        return On((x, z) => Open(x, z) && CampRules.Level(walk.TerrainHeight, x, z)) ?? On(Open);
    }
}
