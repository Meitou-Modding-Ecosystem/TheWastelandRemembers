// Someone exiled from the player's Fiefdom town may come back for it, with men in tow (Jame on Discord, 2026-12-25: "not a guarantee, but
// possibility", "with thugs, bandits, or whatever other group"). They are a rival like any other, under their own name, except:
// - Fiefdom dismisses them, and Meitou gives someone dismissed a squad of their own with no party, which nothing can send anywhere off
//   screen. They get a party at once (Party);
// - dismissed people join the Tech Hunters. One who fought the squad under that badge would set every Tech Hunter in the world against it, so
//   by the time they set out they have thrown in with the gang they hired (Turn);
// - the men are a party of their own (tag "lw:hired:"), out only while the hunt is on and only the first time.
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    internal const string HiredPrefix = "lw:hired:";
    const int ExileTag = 0x4C524558;   // "LREX"

    /// <summary>The person with this lasting id was exiled from the player's town <paramref name="town"/> (FiefdomLink).</summary>
    internal void Exiled(World world, ulong actor, string town)
    {
        if (failed || !LwMod.Settings.Rivals || !LastingActors.Available || town.Length == 0) return;
        var table = world.Characters;
        var id = LastingActors.Find(world, actor);
        // Fiefdom puts out only someone who is in the world: one who isn't stays on its rolls, and is nobody's enemy
        if (id.IsNone || !table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Cold(s) is not { IsPlayer: false, Animal: null } cold ||
            cold.SlaveState == 1 || cold.IsImprisoned || cold.Medical is { Dead: true }) return;
        string? no = rivals.Count(r => r.Holds) >= Slots ? "three rivals already"
            : rivals.Any(r => r.Holds && r.Name == cold.Name) ? "a rival has that name"
            : Children.Is(world, id, cold) || !WorldKinds.HoldsGrudges(FactionOf(cold), FactionRecord(cold), cold.Race?.Name, cold.RecordId) ? "not the kind who holds one"
            : LeftAlone.Covers(cold.Name, FactionOf(cold)) || LeftAlone.CoversId(actor) ? "named by another mod"
            : !ExileRules.HoldsIt(ExileRoll(world, actor, "grudge")) ? "they let it go" : null;
        if (no is not null) { LwMod.Log($"rivals: {cold.Name} was exiled from {town}; no grudge ({no})"); return; }

        int slot = FreeSlot(world);
        if (FirstWord(cold.Name) is { } first) usedFirstNames.Add(first);
        var at = table.Next[s].Position;
        string shown = FactionOf(cold);
        var made = new Rival
        {
            Slot = slot, Name = cold.Name, OldName = cold.Name, Faction = shown.Length > 0 ? shown : "no faction", Grudge = ExileRules.Grudge(town), Town = town,
            Made = world.GameHours, Next = world.GameHours + ExileRules.Away + (int)(ExileRoll(world, actor, "away") % ExileRules.AwaySpread),
            Phase = Phase.Recovering, Id = id, ActorId = actor, Told = false, X = at.X, Z = at.Z, Gang = GangNear(world, actor, at.X, at.Z) ?? "",
        };
        SaveCharacterTag(world, made);
        if (AtlasSystem.TrackPlaces && AtlasSystem.For(world) is { } atlas) atlas.Locate(world, LocationKey(made), LocationIdentity(made), at.X, at.Z);
        rivals.Add(made);
        this.made++;
        lastMade = world.GameHours;
        LwMod.Log($"rivals: {made.Name}, exiled from {town}, will be back for it; slot {slot}, men from {GangName(made) ?? "no gang"}");
    }

    static ulong ExileRoll(World world, ulong actor, string what) => (ulong)SquadRecord.StableHash($"{world.Seed}:exile:{actor}:{what}");

    /// <summary>The squad of the nearest gang for hire, by what roams the land round the town; Dust Bandits where nobody does.</summary>
    string? GangNear(World world, ulong actor, float x, float z)
    {
        if (data is null) return null;
        bool Known(string squad) => data.Db.Find(squad) is { } record && SquadTemplate.From(record).Faction is { } f &&
            ExileRules.ForHire(f) && data.FactionIndex(f) >= 0;
        if (data.Biomes is { } land)
        {
            var (cx, cz) = CampRules.CellOf(x, z);
            for (int reach = 0; reach <= ExileRules.GangReach; reach++)
            {
                var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var asked = new HashSet<int>();
                for (int dz = -reach; dz <= reach; dz++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != reach || cx + dx is < 0 or >= CampRules.Cells || cz + dz is < 0 or >= CampRules.Cells) continue;
                        int g = land.GroupOf(cx + dx, cz + dz);
                        if (g < 0 || g >= land.Groups.Count || !asked.Add(g)) continue;
                        foreach (var squad in land.Groups[g].HomelessSpawns)
                            if (squad.V0 > 0 && Known(squad.Id)) found[squad.Id] = found.GetValueOrDefault(squad.Id) + squad.V0;
                    }
                if (ExileRules.Pick([.. found.Select(f => (f.Key, f.Value))], ExileRoll(world, actor, "gang")) is { } gang) return gang;
            }
        }
        return Known(ExileRules.LastResort) ? ExileRules.LastResort : null;
    }

    int GangFaction(Rival r) => r.Gang.Length > 0 && data?.Db.Find(r.Gang) is { } record && SquadTemplate.From(record).Faction is { } f ? data.FactionIndex(f) : -1;

    string? GangName(Rival r) => GangFaction(r) is >= 0 and var f ? data!.Factions[f].Name : null;

    // ---- their own party ----

    /// <summary>An exile in the world with a squad and no party gets one, as the engine gives one to whoever splits off a squad.</summary>
    void PartiesForExiles(World world)
    {
        if (data is null) return;
        foreach (var r in rivals)
        {
            if (!r.Exile || !r.Holds || r.NoParty) continue;
            var id = LastingActors.Find(world, r.ActorId);
            if (!IsRival(world, r, id) || world.Characters.Cold(id.Slot) is not { SlaveState: not 1, IsImprisoned: false } cold) continue;
            // one who set out from a loaded save's party is still what they were until they are in the world: at once then, before the men
            // beside them take them for one of the other side
            if (r is { Told: true, Phase: Phase.Hunting } && Platoon(world, cold) is { } own) { r.Id = id; Turn(world, r, own); }
            if (world.Squads.Find(cold.SquadId) is not { Dead: false, PlatoonId: < 0, Town: < 0, Members: [var sole] } squad || sole != id) continue;
            try
            {
                var at = world.Characters.Next[id.Slot].Position;
                int origin = Pursuit.OriginFor(data, at.X, at.Z, squad.Faction);
                if (origin < 0) continue;
                var party = Pursuit.NewPlatoon(("Id", world.Platoons.NextId()), ("Origin", origin), ("TemplateId", squad.TemplateId), ("Faction", squad.Faction),
                    ("Key", Rng.StableHash($"lw:exile:{r.ActorId}")), ("Size", 1), ("Position", new Vector2(at.X, at.Z)), ("Persistent", true),
                    ("CanRegenerate", false), ("SquadId", squad.Id), ("State", PlatoonState.Loaded));
                world.Platoons.Add(party);
                squad.PlatoonId = party.Id;
                r.PlatoonId = party.Id;
                Tag(party, r);
                LwMod.Log($"rivals: {r.Name} (exiled) travels as party {party.Id} from here on");
            }
            catch (Exception e)
            {
                r.NoParty = true;
                LwMod.Log($"rivals: {r.Name} (exiled) could not be given a party ({e.GetBaseException().Message})");
            }
        }
    }

    // ---- throwing in with the gang ----

    static readonly MethodInfo? defectSquad = typeof(World).Assembly.GetType("Meitou.Simulation.Factions.Defection")?.GetMethod("DefectSquad",
        [typeof(World), typeof(PopulationData), typeof(int), typeof(int)]);
    static readonly MethodInfo? partyFaction = typeof(Platoon).GetMethod("SetFaction",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(int)]);

    /// <summary>An exile who has set out is one of the gang, in the world or off screen.</summary>
    void Turn(World world, Rival r, Platoon? party)
    {
        int gang = GangFaction(r);
        if (!r.Joins || gang < 0 || party is not { Dead: false } p || p.Faction == gang) return;
        CharacterCold? cold = null;
        if (p.State == PlatoonState.Loaded)
        {
            if (defectSquad?.Invoke(null, [world, data, p.SquadId, gang]) is not true) return;
            cold = world.Characters.TryResolveNext(r.Id, out int s) ? world.Characters.Cold(s) : null;
        }
        else if (p.State == PlatoonState.Unloaded && p.Stored is { } stored && partyFaction is not null)
        {
            int before = p.Faction;
            partyFaction.Invoke(p, [gang]);
            foreach (var m in stored.Members) if (m.Cold.Faction == before) m.Cold.Faction = gang;
            cold = stored.Members.Select(m => m.Cold).FirstOrDefault(c => MatchesRoster(r, c));
        }
        else return;      // only in a save so far: once they are in the world (PartiesForExiles)
        r.Faction = data!.Factions[gang].Name;
        if (cold is not null) BindRecruitment(r, cold);
        LwMod.Log($"rivals: {r.Name} has thrown in with the {FactionName(r.Faction)}");
    }

    // ---- the men they hired ----

    static string HiredTag(Rival r) => FormattableString.Invariant($"{HiredPrefix}{r.Slot}:{r.Made:R}");

    /// <summary>Sends for the men, out of the squad's sight. Once a grudge; tried again each pass until there is a spot for them.</summary>
    bool Hire(World world, Rival r, List<(float X, float Z)> players)
    {
        bool friends = r.Friends is not null;                      // one who can't fight any more has friends do it (Rivals.Limbs.cs)
        if (!friends && (!r.Joins || r.Returns + r.Wins > 0 || GangFaction(r) < 0) || r.Hired || r.Phase != Phase.Hunting || !Pursuit.HasTags ||
            Population is not { } pop || data is null || players.Count == 0) return false;
        // where the exile is now: the place noted when they left is days old, and the men set out from there came hours after them
        var here = world.Characters.TryResolveNext(r.Id, out int slot) && MatchesRoster(r, world.Characters.Cold(slot)!)
            ? new Vector2(world.Characters.Next[slot].Position.X, world.Characters.Next[slot].Position.Z)
            : TaggedPlatoon(world, r)?.Position ?? new Vector2(r.X, r.Z);
        var near = Pursuit.Nearest(players, here.X, here.Y);
        var at = ExileRules.Beside((here.X, here.Y), players, (x, z) => Pursuit.Walkable(world, x, z)) ?? Pursuit.StartNear(world, HiredTag(r), near, players);
        if (at is not { } spot || Pursuit.MakeCrew(world, pop, data, r.Friends ?? r.Gang, HiredTag(r), spot, near, friends ? ExileRules.Friends : ExileRules.Hands) is not { } men) return false;
        Pursuit.Mark(men, HiredTag(r));
        r.Hired = true;
        LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} {(friends ? $"called on {men.Size} friends ({SquadTemplate.From(data.Db.Find(r.Friends!)!).Name})" : $"hired {men.Size} of the {FactionName(GangName(r)!)}")}, party {men.Id}, from {spot.X:0} {spot.Z:0}"));
        return true;
    }

    /// <summary>Slots whose men have caught up with them, and when a wait for them began (not saved: worked out again after a load).</summary>
    readonly HashSet<int> together = [];
    readonly Dictionary<int, double> waitingForMen = [];

    /// <summary>
    /// Whether one with hired men behind them stands and waits: until the men are level, the squad is close by, or half a day has gone. On the bench
    /// (2026-12-27) an exile told as coming "with Starving Bandits in tow" walked up to the squad alone, hours ahead of them.
    /// </summary>
    bool WaitsForMen(World world, Rival r, Platoon party, List<(float X, float Z)> prey)
    {
        if (!r.Hired || r.Friends is null && r.Returns + r.Wins > 0 || together.Contains(r.Slot)) return false;
        string tag = HiredTag(r);
        var men = world.Platoons.All.FirstOrDefault(p => !p.Dead && Pursuit.ReadTag(p) == tag);
        if (!waitingForMen.TryGetValue(r.Slot, out double since) || since > world.GameHours) waitingForMen[r.Slot] = since = world.GameHours;
        Vector2 At(Platoon p) => p.State == PlatoonState.Loaded && world.Squads.Find(p.SquadId) is { } squad ? Pursuit.MembersAt(world, squad) ?? p.Position : p.Position;
        if (men is null || Pursuit.Beaten(world, men) || world.GameHours - since >= ExileRules.LongestWait || !ExileRules.Behind(At(party), At(men), prey))
        {
            waitingForMen.Remove(r.Slot);
            together.Add(r.Slot);
            return false;
        }
        if (since == world.GameHours) LwMod.Log($"rivals: {r.Name} waits for the hired men to catch up");
        Pursuit.WaitOutside(world, party, At(men), 0, hunting: true);       // nowhere to keep clear of: they stand where they are
        return true;
    }

    /// <summary>The men go where the exile's hunt goes, and home when it ends, whoever ended it.</summary>
    void HiredHands(World world, List<(float X, float Z)> players)
    {
        foreach (var r in rivals) if ((r.Joins || r.Friends is not null) && r.Active) Hire(world, r, players);
        foreach (var r in rivals.Where(r => r is { Friends: not null, Hired: true, Active: true, Phase: Phase.Hunting }).ToList())
            if (!world.Platoons.All.Any(p => !p.Dead && Pursuit.ReadTag(p) == HiredTag(r) && !Pursuit.Beaten(world, p, BearerOf(r)))) FriendsLost(world, r);
        foreach (var men in world.Platoons.All.Where(p => p is { Dead: false } && Pursuit.ReadTag(p)?.StartsWith(HiredPrefix, StringComparison.Ordinal) == true).ToList())
        {
            string tag = Pursuit.ReadTag(men)!;
            var r = rivals.FirstOrDefault(r => r.Active && r.Phase == Phase.Hunting && HiredTag(r) == tag);
            if (r is null || Pursuit.Beaten(world, men))
            {
                PlatoonRetention.Release(world, men, tag);
                Pursuit.StopRival(world, men);
                Pursuit.ReleaseCrew(men, tag);
                Pursuit.Mark(men, "");
                LwMod.Log($"rivals: hired men (party {men.Id}) {(r is null ? "go home, the hunt is over" : $"with {r.Name} are beaten")}");
                continue;
            }
            men.Persistent = true;
            PlatoonRetention.Track(world, men, tag, PlatoonRetention.Kind.Hired, double.NegativeInfinity, r.Next, r);
            Func<float, float, bool>? inTown = data is null ? null : (x, z) => HuntersSystem.TownAround(data, [(x, z)]) is not null;
            var prey = inTown is null ? players : players.Where(p => !inTown(p.X, p.Z)).ToList();
            if (prey.Count == 0 && HuntersSystem.TownAround(data!, players) is { } town)
                Pursuit.WaitOutside(world, men, town.Centre, Pursuit.WaitRadius(world, data!, men, town.Radius, town.Node, out _), approach: true);
            else Pursuit.Steer(world, men, prey, null, r.Name, rivalCue: true, inTown, busy: BearerOf(r));
        }
    }

    /// <summary>
    /// A rival who is one of the player's people now has nothing to come back for: an exile let back in, or anybody another mod took on. Seen by
    /// Jame (Discord, 2026-12-27): an outlaw talked round with Open Arms was then told as one who won't forget the squad, "which is funny because
    /// he's running with us now". Only a rival seen in a cage first used to be noticed.
    /// </summary>
    bool BackAmongYou(World world, Rival r)
    {
        if (!r.Exile)
        {
            if (!r.Holds || RecruitedPrisoner(world, r) is not { } slot || world.Characters.Cold(slot) is not { } mate) return false;
            // an old save has only the handle to go by, and handles are used again
            if ((r.ActorId == 0 || !LastingActors.Available) && mate.Name != r.Name) return false;
            if (!r.Told) return NeverMind(world, r);
            LwMod.Log($"rivals: {r.Name} runs with the squad now; the grudge is over");
            RecordRecruitment(world, r, slot, TaggedPlatoon(world, r));
            return true;
        }
        if (r.ActorId == 0 || !world.Characters.TryResolveNext(LastingActors.Find(world, r.ActorId), out int s) ||
            !world.Characters.Next[s].Alive || world.Characters.Cold(s) is not { IsPlayer: true }) return false;
        if (!r.Told) return NeverMind(world, r);
        if (TaggedPlatoon(world, r) is { } former) Untag(former);
        Tell(world, $"{r.Name} is one of your own again. The grudge is forgotten.", $"{r.Name}, once exiled from {r.Town}, was taken back.", 0);
        r.Phase = Phase.Recruited;
        r.PlatoonId = -1;
        r.OfferUntil = 0;
        return true;
    }

    /// <summary>Taken on before the squad ever heard of a grudge: there never was one. They keep the name they joined under.</summary>
    bool NeverMind(World world, Rival r)
    {
        LwMod.Log($"rivals: {r.Name} joined the squad before the grudge took");
        if (TaggedPlatoon(world, r) is { } former) Untag(former);
        rivals.Remove(r);
        made--;
        return true;
    }

    // ---- save ----

    void WriteExiles(BinaryWriter w)
    {
        if (!rivals.Any(r => r.Joins)) return;
        w.Write(ExileTag);
        foreach (var r in rivals) { w.Write(r.Town); w.Write(r.Gang); w.Write(r.Hired); }
    }

    void ReadExiles(BinaryReader rd)
    {
        if (!ReadTag(rd, ExileTag, rivals.Count * 3)) return;
        foreach (var r in rivals) { r.Town = rd.ReadString(); r.Gang = rd.ReadString(); r.Hired = rd.ReadBoolean(); }
    }
}
