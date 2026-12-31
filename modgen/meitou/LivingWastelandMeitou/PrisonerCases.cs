using System.Numerics;
using System.Runtime.CompilerServices;
using System.Reflection;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>Notable captives verified in player-owned cages, with public news anchored at a nearby town.</summary>
public sealed partial class PrisonerCases(PopulationData? data, IReadOnlyList<CampCode> outlaws) : ICombatHitObserver, IModSaveData, IStateHashed
{
    const int Format = 3, Foreground = 3;
    const double OrdinaryWait = 6;

    // Vanilla NPC ids used by the Workshop Atlas and boss world states. Duplicate display names are not evidence.
    internal const string Esata = "43159-Dialogue.mod";
    internal const string WesternQueen = "96351-Dialogue.mod";
    static readonly HashSet<string> leaders = new(StringComparer.Ordinal)
    {
        Esata, "17225-Dialogue.mod", "51751-Dialogue.mod", WesternQueen, "57334-Newwworld.mod",
    };

    enum End : byte { Open, Left, Died, Executed, Ransomed, Recovered, CovertRecovered, Missing, SquadReleased, Released, Escaped, Bailed, Bought, Joined }

    sealed record Case(int Episode, string Record, string Name, string Faction, string Cage, string Node, string Place,
        double Since, string Warrant, bool Told = false, End Outcome = End.Open, Route Deal = Route.Open, string Claimant = "",
        End PendingDeparture = End.Open, bool Old = false)
    {
        // Keep the previous byte layout. Older clients can close an unknown outcome with the generic custody line.
        public End SavedOutcome => Outcome == End.Open ? PendingDeparture : Outcome;
    }

    static readonly ConditionalWeakTable<World, PrisonerCases> systems = new();
    internal static PrisonerCases? For(World world) => systems.TryGetValue(world, out var system) ? system : null;
    static string summary = "no world yet";
    static readonly HashSet<string> lawful = new(StringComparer.Ordinal)
        { "Shek Kingdom", "The Holy Nation", "United Cities", "Flotsam Ninjas" };

    static readonly Type? deathObserver = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.ICharacterDeathObserver");
    static readonly Type? deathPayload = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.CharacterDeath");
    static readonly PropertyInfo? deathSite = deathPayload?.GetProperty("Site");
    static readonly PropertyInfo? deathKiller = deathPayload?.GetProperty("Killer");
    static readonly PropertyInfo? deathVictim = deathPayload?.GetProperty("Victim");
    static readonly object? execution = deathSite?.PropertyType is { IsEnum: true } t &&
        Enum.TryParse(t, "Execution", out var value) ? value : null;

    readonly HashSet<string> named = outlaws.SelectMany(o => new[] { o.Character, o.Successor?.Character })
        .OfType<string>().ToHashSet(StringComparer.Ordinal);
    readonly SortedDictionary<string, Case> cases = new(StringComparer.Ordinal);
    List<Case> foreground = [];
    int nextEpisode = 1;

    internal static void Register(ModContext context, IReadOnlyList<CampCode> outlaws)
    {
        context.AddSystem("lw-prisoner-cases", ctx => new PrisonerCases(ctx.Data, outlaws), SystemAnchor.End);
        if (CustodyStatusPanel.Adapter is { } snapshot)
            context.AddSystem("lw-custody-status", _ => (ITickSystem)Activator.CreateInstance(snapshot)!, SystemAnchor.End);
        if (BuildDeathWatch() is { } watcher)
            context.AddSystem("lw-prisoner-deaths", _ => (ITickSystem)Activator.CreateInstance(watcher)!, SystemAnchor.End);
        context.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: prisoner cases"),
            _ => LwMod.Settings.PrisonerCases ? Volatile.Read(ref summary) : "prisoner cases are off", hasField: false);
    }

    internal static Type? BuildDeathWatch() => deathObserver is not null && execution is not null &&
        deathKiller?.PropertyType == typeof(CharacterId) && deathVictim?.PropertyType == typeof(CharacterId)
        ? ObserverEmit.Build(deathObserver, "Died", typeof(PrisonerCases).GetMethod(nameof(DeathObserved))!, "PrisonerDeathWatch")
        : null;

    public static void DeathObserved(World world, object death)
    {
        if (!LwMod.Settings.PrisonerCases || execution?.Equals(deathSite!.GetValue(death)) != true ||
            deathKiller?.GetValue(death) is not CharacterId killer || deathVictim?.GetValue(death) is not CharacterId victim) return;
        (For(world) ?? world.Systems.OfType<PrisonerCases>().FirstOrDefault())?.Executed(world, killer, victim);
    }

    internal static bool IsLeader(string record) => leaders.Contains(record);

    static readonly PropertyInfo? townTags = typeof(PlayerTown).GetProperty("ModTags");

    internal static bool FiefdomTown(World world, BuildSite site)
    {
        int town = site.Town > 0 ? site.Town
            : site.Parent is { } parent ? world.Buildings.Find(parent)?.Town ?? 0 : 0;
        return town > 0 && world.Buildings.FindTown(town) is { } place &&
            townTags?.GetValue(place) is IDictionary<string, string> tags && tags.TryGetValue("fiefdom", out var mark) &&
            (mark == "town" || mark?.StartsWith("town:", StringComparison.Ordinal) == true);
    }

    static BuildSite? SquadCageSite(World world, Fixture cage) =>
        world.Player.Faction >= 0 && cage.Kind == FixtureKind.Cage && cage.Owner == world.Player.Faction &&
        world.Buildings.Find(cage.Building) is { Complete: true, Destroyed: false } site &&
        site.Owner == world.Player.Faction && !FiefdomTown(world, site)
        ? site : null;

    static BuildSite? PlayerCage(World world, CharacterId id, CharacterCold captive, Fixture cage) =>
        captive.IsImprisoned && captive.InWhat == cage.Id && captive.CarriedBy.IsNone && cage.Occupant == id
        ? SquadCageSite(world, cage) : null;

    string Warrant(CharacterCold captive, LwDeeds deeds) => captive.Bounties?.Entries
        .Where(b => !b.Claimed && b.Amount > 0)
        .OrderByDescending(b => b.Amount).ThenBy(b => b.Faction)
        .Select(b => deeds.FactionName(b.Faction)).FirstOrDefault(lawful.Contains) ?? "";

    Case? Observe(World world, LwDeeds deeds, CharacterId id, CharacterCold captive, Fixture cage)
    {
        if (captive.IsPlayer || captive.Animal is not null || world.Uniques.RecordOf(id) is not { } record ||
            PlayerCage(world, id, captive, cage) is not { } site) return null;

        string warrant = Warrant(captive, deeds);
        if (cases.TryGetValue(record, out var existing))
        {
            // moved to another cage: the case says where they are now, not where they were first held
            var (movedNode, movedTo) = existing.Cage == cage.Id ? (existing.Node, existing.Place) : Whereabouts(world, site);
            return existing with { Cage = cage.Id, Node = movedNode, Place = movedTo, Warrant = warrant, PendingDeparture = End.Open };
        }
        if (!IsLeader(record) && !named.Contains(record) && warrant.Length == 0) return null;

        // Meitou keeps a paid bounty on the character for good. One paid the last time says nothing about this time.
        LwState.For(world).Core.Set(PaidBeforeKey(record), PaidClaims(captive));
        var (node, place) = Whereabouts(world, site);
        return new Case(nextEpisode++, record, data?.Db.Find(record)?.Name ?? captive.Name, deeds.FactionName(captive.Faction),
            cage.Id, node, place, world.GameHours, warrant, Told: LwState.For(world).Core.Get(BeforeKey(record)) == 1);
    }

    /// <summary>1: in a cell already when the squad's captives began to be kept track of (an update, or the setting turned on). That is no news.</summary>
    static string BeforeKey(string record) => "@held before " + record;
    const string Began = "@prisoner cases began";
    /// <summary>This game went on for a while without anyone keeping track: it was loaded, or the setting was off.</summary>
    bool unwatched;

    /// <summary>Once per game: whoever is held by now was not "taken alive" today (a ruler caged for a hundred days was announced as a fresh capture
    /// after an update).</summary>
    void Begin(World world)
    {
        var core = LwState.For(world).Core;
        if (core.Get(Began) != 0) return;
        core.Set(Began, 1);
        if (!unwatched || nextEpisode > 1 || cases.Count > 0) return;      // a new game, or a save that kept track already
        // also those at a base nobody is near: the game knows who the player's side took
        foreach (var (record, unique) in world.Uniques.All)
            if (unique is { State: UniqueState.Imprisoned, Player: true }) core.Set(BeforeKey(record), 1);
        foreach (var cage in world.Fixtures.All)
            if (cage.Kind == FixtureKind.Cage && cage.Owner == world.Player.Faction && !cage.Occupant.IsNone &&
                world.Uniques.RecordOf(cage.Occupant) is { } record) core.Set(BeforeKey(record), 1);
    }

    static string PaidBeforeKey(string record) => "@paid before " + record;

    static int PaidClaims(CharacterCold captive) => captive.Bounties?.Entries.Count(b => b.Claimed && b.Amount > 0) ?? 0;

    (string Node, string Place) Whereabouts(World world, BuildSite site)
    {
        var anchor = data?.Sites.Where(town => NewsSystem.NodeOf(town).Length > 0)
            .MinBy(town => Vector2.DistanceSquared(new(site.Position.X, site.Position.Z), new(town.Position.X, town.Position.Z)));
        // the place is the player's own outpost where the cage stands; the node (the nearest town on the news roads) only carries the news
        // (play test of bf: "News from Rebel Base" for a Queen caged at the squad's outpost)
        string place = world.Buildings.FindTown(site.Town)?.Name is { Length: > 0 } own ? own : anchor?.Town.Name ?? "the wastes";
        return (anchor is null ? "" : NewsSystem.NodeOf(anchor), place);
    }

    World? registeredWorld;

    public void SlowWorld(World world)
    {
        StartDealWorld(world);
        if (world.Tick % 150 != 115) return;
        bool casesOn = LwMod.Settings.PrisonerCases, leadersOn = LwMod.Settings.FallenLeaderStories;
        unwatched |= !casesOn;
        if (!casesOn && !leadersOn || LwDeeds.For(world) is not { } deeds) return;
        if (casesOn && !ReferenceEquals(registeredWorld, world))
        {
            systems.AddOrUpdate(world, this);
            registeredWorld = world;
        }
        if (casesOn) Begin(world);
        var held = new HashSet<string>(StringComparer.Ordinal);
        var table = world.Characters;
        foreach (var cage in world.Fixtures.All)
        {
            if (cage.Kind != FixtureKind.Cage || cage.Owner != world.Player.Faction || cage.Occupant.IsNone ||
                !table.TryResolveNext(cage.Occupant, out int slot) || table.Cold(slot) is not { Medical: { Dead: false } } captive) continue;
            var seen = casesOn ? Observe(world, deeds, cage.Occupant, captive, cage) : null;
            // the case writes the capture in History itself, so the story of it only goes round the leader's own towns; one held since before
            // anyone kept track is no news at all
            if (leadersOn && !(seen is not null && LwState.For(world).Core.Get(BeforeKey(seen.Record)) == 1) && !captive.IsPlayer && captive.Animal is null &&
                world.Uniques.RecordOf(cage.Occupant) is { } leader && LeaderStories.Tracks(leader) &&
                PlayerCage(world, cage.Occupant, captive, cage) is { } site)
                LeaderStories.Confirm(world, deeds, leader, captured: true, site.Position, history: seen is null, news: seen is not { Told: true });
            if (seen is not { } found) continue;
            cases[found.Record] = found;
            held.Add(found.Record);
        }

        if (!casesOn) return;
        ConfirmNativeClaims(world, deeds);
        LapseReservations(world);
        foreach (var entry in cases.Values.ToArray())
        {
            if (entry.Outcome == End.Open && held.Contains(entry.Record)) continue;
            var outcome = entry.Outcome == End.Open ? Recheck(world, entry) : entry.Outcome;
            if (outcome == End.Open)
            {
                if (AtWork(world, entry)) held.Add(entry.Record);     // still the squad's captive: kept in the Atlas and not told anew at night
                continue;
            }
            if (outcome is End.Left or End.Missing && entry.PendingDeparture != End.Open)
                outcome = entry.PendingDeparture;
            Finish(world, deeds, entry, outcome);
            LwState.For(world).Core.Forget(BeforeKey(entry.Record));
            cases.Remove(entry.Record);
            held.Remove(entry.Record);
        }

        foreground = held.Select(record => cases[record])
            .Where(c => IsLeader(c.Record) || world.GameHours - c.Since >= OrdinaryWait)
            .OrderByDescending(c => IsLeader(c.Record)).ThenByDescending(c => c.Warrant.Length > 0)
            .ThenBy(c => c.Since).ThenBy(c => c.Record, StringComparer.Ordinal).Take(Foreground)
            .Select(c => c with { Old = LwState.For(world).Core.Get(BeforeKey(c.Record)) == 1 }).ToList();
        // One who found no room among the three for a day is old news: no "taken alive" weeks later, when a place comes free.
        foreach (var c in cases.Values.Where(c => !c.Told && world.GameHours - c.Since >= OrdinaryWait + 24 && !foreground.Exists(f => f.Record == c.Record)).ToArray())
        {
            cases[c.Record] = c with { Told = true };
            if (LeaderStories.CapturedLine(c.Record) is { } line) deeds.Record.Note(line, world.GameHours, c.Place);
        }
        for (int i = 0; i < foreground.Count; i++)
        {
            var c = foreground[i];
            if (c.Told) continue;
            Announce(world, deeds, c);
            foreground[i] = cases[c.Record] = c with { Told = true };
        }

        PublishLawful(world);
        Volatile.Write(ref summary, $"{foreground.Count} foreground, {cases.Count} recorded"
            + string.Concat(foreground.Select(c => $"; {c.Name}{(c.Warrant.Length > 0 ? $" (warrant from {c.Warrant})" : "")}")));
    }

    static bool AtWork(World world, Case c) => world.Uniques.Find(c.Record) is { } unique &&
        world.Characters.TryResolveNext(unique.Handle, out int slot) && world.Characters.Cold(slot) is { IsImprisoned: false } actor &&
        OwnSlaves.Obeys(world, actor);

    /// <summary>A party that waits in a cage until it loads (<c>Platoon.Captive</c>; older Meitou has only <c>Imprisoned</c>, or neither).</summary>
    static readonly PropertyInfo? CagedP = typeof(Platoon).GetProperty("Captive") ?? typeof(Platoon).GetProperty("Imprisoned");
    static bool InCage(Platoon party) => CagedP?.GetValue(party) is true;

    static End Recheck(World world, Case c)
    {
        var unique = world.Uniques.Find(c.Record);
        if (unique?.State == UniqueState.Dead) return End.Died;
        var table = world.Characters;
        if (unique is null || !table.TryResolveNext(unique.Handle, out int slot) || table.Cold(slot) is not { } actor)
        {
            // An unresolved actor alone may just be unloaded. Require a squad member at the known, empty cage.
            if (world.Fixtures.Find(c.Cage) is not { Occupant.IsNone: true } empty ||
                SquadCageSite(world, empty) is null) return End.Open;
            var at = new Vector2(empty.Position.X, empty.Position.Z);
            // The squad can load before its captive. A server loads its save with nobody there, and every captive was "missing" as the first player
            // joined: the envoy already on the road was called off (seen on a real server, 2026-12-23).
            if (world.Platoons.All.Any(p => p is { State: not PlatoonState.Loaded } && InCage(p) &&
                    Vector2.DistanceSquared(p.Position, at) <= 250 * 250)) return End.Open;
            return Pursuit.Players(world).Any(p => Vector2.DistanceSquared(new(p.X, p.Z), at) <= 250 * 250)
                ? End.Missing : End.Open;
        }
        if (actor.Medical is { Dead: true }) return End.Died;
        if (actor.IsPlayer) return End.Joined;      // talked round in the cage (Recruitable Prisoners; roadmap 2.164)
        if (actor.IsImprisoned && (actor.InWhat is not { } cage || world.Fixtures.Find(cage) is null)) return End.Open;
        if (!actor.IsImprisoned && OwnSlaves.Obeys(world, actor)) return End.Open;    // let out to work or walked on a caravan (Open Arms)

        // Carrying between cells does not end the case. Unloaded actors are never announced as released.
        if (table.TryResolveNext(actor.CarriedBy, out int keeper) && table.Cold(keeper) is { IsPlayer: true } carrier &&
            !OtherModsPeople.Runs(world, carrier)) return End.Open;
        // Lifted out to be treated and laid down beside the cage: still the squad's. Closing the case here told of a new capture when they went
        // back in, and began the rescuers' wait afresh.
        if (actor.CarriedBy.IsNone && actor.Medical is { Incapacitated: true } && world.Fixtures.Find(c.Cage) is { } own &&
            SquadCageSite(world, own) is not null &&
            Vector3.DistanceSquared(world.Characters.Next[slot].Position, own.Position) <= 250 * 250) return End.Open;
        return End.Left;
    }

    public void HitResolved(World world, in CombatHit hit)
    {
        if (LwMod.Settings.PrisonerCases && hit.Source == CombatHitSource.Execution && hit.VictimWasAlive)
            Executed(world, hit.Attacker, hit.Victim);
    }

    void Executed(World world, CharacterId killer, CharacterId victim)
    {
        if (LwDeeds.For(world) is not { } deeds) return;
        var table = world.Characters;
        if (!table.TryResolveNext(killer, out int a) || table.Cold(a) is not { IsPlayer: true } ||
            !table.TryResolveNext(victim, out int v) || table.Cold(v) is not { Medical: { Dead: true }, InWhat: { } id } captive ||
            world.Fixtures.Find(id) is not { } cage || Observe(world, deeds, victim, captive, cage) is not { } witnessed) return;
        // The hit observer records evidence only. Announcements happen in the serial pass and survive a save in between.
        cases[witnessed.Record] = witnessed with { Outcome = End.Executed };
    }

    static void Announce(World world, LwDeeds deeds, Case c)
    {
        bool leader = IsLeader(c.Record);
        string line = $"The squad took {Inside(c)} alive.";
        string rumour = c.Record switch
        {
            Esata => "The Stone Golem's been taken alive. The Kingdom will feel that.",
            "17225-Dialogue.mod" => "The Phoenix was taken alive. What will the faithful do?",
            "51751-Dialogue.mod" => "Tengu's been taken alive. Word will reach the nobles.",
            WesternQueen or "57334-Newwworld.mod" => $"{c.Name} was taken alive. What will the hive do?",
            _ => $"{c.Name} has been taken alive.",
        };
        Record(world, deeds, c, line, leader ? 95 : 50);
        NewsSystem.For(world)?.ReportPrisoner(c.Node, c.Place, c.Episode, "held", rumour, leader ? 80 : 50);
        if (c.Warrant.Length > 0) world.PostShown($"There's still a warrant for {c.Name} from {KeepsakeText.Faction(c.Warrant)}.");
    }

    static void Finish(World world, LwDeeds deeds, Case c, End outcome)
    {
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "prisoner case", $"custody:{c.Episode}", outcome.ToString(),
                $"{c.Name} / {c.Record} at {c.Node}, cage {c.Cage}");
        if (outcome == End.CovertRecovered || (!c.Told && outcome is not (End.Executed or End.Joined))) return;
        string line = CustodyLine(c, outcome);
        Record(world, deeds, c, line, outcome is End.Executed or End.Recovered ? 80 : 45,   // the envoy tells of a ransom, with the price
            offerRecap: outcome is not (End.Ransomed or End.Recovered));
        if (outcome == End.Executed)
            NewsSystem.For(world)?.ReportPrisoner(c.Node, c.Place, c.Episode, "executed", $"{c.Name} was executed after being taken alive.", 75);
    }

    /// <summary>Their name in the middle of a sentence: "handed over the Queen", not "The Queen".</summary>
    static string Inside(Case c) => LwMod.FactionInSentence(c.Name);

    static string CustodyLine(Case c, End outcome) => outcome switch
    {
        End.Executed => $"The squad executed {Inside(c)} in custody.",
        End.Died => $"The custody case closed when {Inside(c)} died.",
        End.Missing => $"{c.Name} was missing when the squad checked the cage.",
        End.SquadReleased => $"The squad released {Inside(c)} from its cage.",
        End.Released => $"{c.Name} was freed from the squad's cage.",
        End.Escaped => $"{c.Name} escaped the squad's cage.",
        End.Bailed => $"{c.Name} left the squad's cage on bail.",
        End.Bought => $"{c.Name} was bought free from the squad's cage.",
        End.Joined => $"{c.Name} joined the squad.",
        End.Ransomed => $"The Western Hive paid a ransom and the squad handed over {Inside(c)}.",
        End.Recovered => $"{c.Name}'s gang freed them from the squad's cage.",
        _ => $"{c.Name} is no longer in the squad's custody.",
    };

    static void Record(World world, LwDeeds deeds, Case c, string line, int weight, bool offerRecap = true)
    {
        deeds.Record.Note(line, world.GameHours, c.Place);
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "prisoner case", $"custody:{c.Episode}", "recorded", line);
        if (weight >= 70)
        {
            world.PostShown(line);
            if (offerRecap)
            {
                bool accepted = RecapLink.Moment(line, c.Place, weight);
                if (PlaytestLog.Enabled)
                    PlaytestLog.Event(world, "Recap", $"custody:{c.Episode}", accepted ? "accepted moment" : "moment not accepted", line);
            }
        }
        LwMod.Log($"prisoner cases: {line}");
    }

    internal IEnumerable<(string Key, string Name, string Page)> AtlasRows() => LwMod.Settings.PrisonerCases
        ? foreground.Select(c => (c.Record, c.Name, $"{c.Name}\n{c.Faction}{(IsLeader(c.Record) ? " ruler" : "")}\nHeld since {(c.Old ? "before " : "")}day {GameDay.FromHours(c.Since)}."
            + (c.Warrant.Length > 0 ? $"\nWarrant from {KeepsakeText.Faction(c.Warrant)}." : "") + DealNote(c)))
        : [];

    internal int QueenEpisode => cases.TryGetValue(WesternQueen, out var queen) && queen.Outcome == End.Open ? queen.Episode : 0;

    internal bool QueenAt(World world, out int episode, out int town)
    {
        episode = town = 0;
        if (!TryHeld(world, WesternQueen, out var held) || held.Site.Town <= 0) return false;
        episode = held.Episode;
        town = held.Site.Town;
        return true;
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        Write(w);
    }

    void Write(BinaryWriter w)
    {
        w.Write(Format);
        w.Write(nextEpisode);
        w.Write(cases.Count);
        foreach (var c in cases.Values)
        {
            w.Write(c.Episode);
            w.Write(c.Record);
            w.Write(c.Name);
            w.Write(c.Faction);
            w.Write(c.Cage);
            w.Write(c.Node);
            w.Write(c.Place);
            w.Write(c.Since);
            w.Write(c.Warrant);
            w.Write(c.Told);
            w.Write((byte)c.SavedOutcome);
            w.Write((byte)c.Deal);
            w.Write(c.Claimant);
        }
        w.Write(settledPayments.Count);
        foreach (string record in settledPayments) w.Write(record);
    }

    public void Read(Stream stream)
    {
        cases.Clear();
        unwatched = true;
        settledPayments.Clear();
        foreground.Clear();
        nextEpisode = 1;
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        dealWorld = null;
        if (stream.Position == stream.Length) return;
        int format = r.ReadInt32();
        if (format is < 1 or > Format) return;
        nextEpisode = r.ReadInt32();
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var c = new Case(r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(),
                r.ReadDouble(), r.ReadString(), r.ReadBoolean(), (End)r.ReadByte());
            if (c.Outcome is >= End.SquadReleased and <= End.Bought)
                c = c with { Outcome = End.Open, PendingDeparture = c.Outcome };
            if (format >= 2) c = c with { Deal = (Route)r.ReadByte(), Claimant = r.ReadString() };
            cases[c.Record] = c;
        }
        if (format >= 3)
            for (int n = r.ReadInt32(); n > 0; n--) settledPayments.Add(r.ReadString());
    }

    public void Hash(ref StateHasher hash)
    {
        hash.Add(nextEpisode);
        hash.Add(settledPayments.Count);
        foreach (string record in settledPayments) hash.Add(SquadRecord.StableHash(record));
        hash.Add(cases.Count);
        foreach (var c in cases.Values)
        {
            hash.Add(c.Episode);
            hash.Add(SquadRecord.StableHash(c.Record));
            hash.Add(SquadRecord.StableHash(c.Name));
            hash.Add(SquadRecord.StableHash(c.Faction));
            hash.Add(SquadRecord.StableHash(c.Cage));
            hash.Add(SquadRecord.StableHash(c.Node));
            hash.Add(SquadRecord.StableHash(c.Place));
            hash.Add(c.Since);
            hash.Add(SquadRecord.StableHash(c.Warrant));
            hash.Add(c.Told ? 1 : 0);
            hash.Add((int)c.SavedOutcome);
            hash.Add((int)c.Deal);
            hash.Add(SquadRecord.StableHash(c.Claimant));
        }
    }
}
