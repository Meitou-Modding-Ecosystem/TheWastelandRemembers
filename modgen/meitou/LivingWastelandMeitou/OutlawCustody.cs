using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Items;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    const double KnockoutCreditHours = 2;
    static readonly System.Reflection.PropertyInfo? lockedOn = typeof(ItemInstance).GetProperty("LockedOn");
    static readonly System.Reflection.PropertyInfo? slaveMaster = typeof(CharacterCold).GetProperty("SlaveMaster");
    static readonly System.Reflection.MethodInfo? cagingsOf = typeof(FixtureRegistry).GetMethod("CagingsOf", [typeof(long)]);
    static readonly System.Reflection.PropertyInfo? cagingCaptive = cagingsOf?.ReturnType.GenericTypeArguments.FirstOrDefault()?.GetProperty("Captive");
    static readonly System.Reflection.PropertyInfo? cagingCarrier = cagingCaptive?.DeclaringType?.GetProperty("Carrier");
    readonly SortedDictionary<string, (string Crew, int Faction, double Hours)> custodyKnockouts = new(StringComparer.Ordinal);
    /// <summary>The outlaws last seen as the squad's own slaves. Not saved: after a load the next look finds them again.</summary>
    readonly HashSet<string> squadsSlaves = new(StringComparer.Ordinal);
    /// <summary>Outlaws in a cage nobody is named for: when they were first seen there, and those the squad let go of into it. A player's order
    /// names no carrier (2.206), and the notice that they were let go of can come after the one that they are caged. Not saved: the
    /// game's own record says it from then on.</summary>
    readonly Dictionary<string, long> cagedUnseen = new(StringComparer.Ordinal);
    readonly HashSet<string> cagedBySquad = new(StringComparer.Ordinal);
    Dictionary<string, string>? custodyNames, custodyCrews;

    Dictionary<string, string> CustodyNames => custodyNames ??= outlaws
        .SelectMany(o => o.Successor is { } s ? new[] { (o.Character, o.Name), (s.Character, s.Name) } : [(o.Character, o.Name)])
        .ToDictionary(o => o.Character, o => o.Name, StringComparer.Ordinal);

    Dictionary<string, string> CustodyCrews => custodyCrews ??= outlaws
        .SelectMany(o => o.Successor is { } s ? new[] { (o.Squad, o.Name), (s.Squad, s.Name) } : [(o.Squad, o.Name)])
        .ToDictionary(o => o.Squad, o => o.Name, StringComparer.Ordinal);

    internal bool InChains(string record) => book.Custody.GetValueOrDefault(record) == OutlawHold.Enslaved;

    void NoteCustodyKnockout(World world, in CombatHit hit, CharacterCold attacker)
    {
        if (hit.VictimWasIncapacitated || world.Uniques.RecordOf(hit.Victim) is not { } record ||
            !CustodyNames.TryGetValue(record, out var name)) return;
        custodyKnockouts.Remove(record);
        if (attacker.IsPlayer || IsHiredBy(world, attacker) || ArenaLink.Sport(world, hit.Attacker, hit.Victim) ||
            !world.Characters.TryResolveNext(hit.Victim, out int slot) ||
            world.Characters.Cold(slot)?.Medical is not { Incapacitated: true, Dead: false }) return;
        if (CaptorCrew(world, attacker.SquadId, name) is { } crew)
            custodyKnockouts[record] = (crew, attacker.Faction, world.GameHours);
    }

    string? CaptorCrew(World world, int squad, string captive)
    {
        if (squad < 0 || world.Squads.Find(squad) is not { } captor || captor.Faction == world.Player.Faction) return null;
        if (CustodyCrews.TryGetValue(captor.TemplateId, out var crew) && crew != captive) return crew;
        return world.Uniques.RecordOf(captor.Leader) is { } record && CustodyNames.TryGetValue(record, out var name) && name != captive
            ? name : null;
    }

    internal void CageChanged(World world, CharacterId id, string record)
    {
        if (!CustodyNames.TryGetValue(record, out var name) || world.Uniques.Find(record)?.Handle != id) return;
        ObserveCustody(world, record, name, id);
    }

    /// <summary>One of the squad put this person in a cage (LifecycleWatch.Carry).</summary>
    internal void SquadCaged(World world, CharacterId who)
    {
        if (world.Uniques.RecordOf(who) is not { } record || !CustodyNames.ContainsKey(record)) return;
        cagedBySquad.Add(record);
        // the game notes the squad as captor only if its own look comes round while they're being carried: a short walk to the cage misses it
        // where it did, it knows which clan has them too, and a second notice from us would lose that
        if (world.Uniques.Find(record) is not { Player: true }) world.Uniques.Captured(record, true);
    }

    void ObserveCustody(World world)
    {
        if (NewsSystem.For(world) is null) return;
        foreach (var (record, name) in CustodyNames)
        {
            if (world.Uniques.StateOf(record) == UniqueState.Dead)
            {
                book.Custody.Remove(record);
                custodyKnockouts.Remove(record);
            }
            else if (world.Uniques.Find(record) is { Handle: var id } && !id.IsNone)
                ObserveCustody(world, record, name, id);
        }
    }

    void ObserveCustody(World world, string record, string name, CharacterId id)
    {
        if (NewsSystem.For(world) is not { } news || world.Uniques.RecordOf(id) != record ||
            !world.Characters.TryResolveNext(id, out int slot) ||
            world.Characters.Cold(slot) is not { } captive || captive.Medical is { Dead: true }) return;
        if (captive.IsPlayer || world.Uniques.Find(record)?.Player == true)
        {
            book.Custody.Remove(record);
            custodyKnockouts.Remove(record);
            return;
        }

        var at = world.Characters.Next[slot].Position;
        var old = book.Custody.GetValueOrDefault(record);
        if (captive.SlaveState == 1 && captive.SlaveOwner >= 0)
        {
            if (captive.SlaveOwner == world.Player.Faction)
            {
                squadsSlaves.Add(record);
                book.Custody.Remove(record);
                custodyKnockouts.Remove(record);
                return;
            }
            bool handedOn = squadsSlaves.Remove(record);
            if (!handedOn && LwDeeds.For(world)?.Record is { } deeds && deeds.SoldAlive(name)) NoteSoldOn(world, deeds, name, at);
            if (old == OutlawHold.Enslaved) return;
            if (handedOn)                                             // sold or taken over straight from the squad: nobody "took" them on the road
            {
                RecordCustody(world, news, record, name, at, OutlawHold.Enslaved, $"{name} has a new master");
                return;
            }
            string? crew = slaveMaster?.GetValue(captive) is int master && master >= 0
                ? CaptorCrew(world, master, name) : KnockoutCrew(record, captive.SlaveOwner, world.GameHours);
            string subject = crew is null ? "Slavers" : $"{crew}'s people";
            RecordCustody(world, news, record, name, at, OutlawHold.Enslaved, $"{subject} took {name} in chains");
            return;
        }

        squadsSlaves.Remove(record);
        if (!captive.IsImprisoned)
        {
            cagedUnseen.Remove(record);
            cagedBySquad.Remove(record);
        }
        else
        {
            if (captive.InWhat is not { } cageId || world.Fixtures.Find(cageId) is not { Kind: FixtureKind.Cage, Owner: >= 0 } cage)
                return;
            var carrier = CageCarrier(world, id);
            if (cage.Owner == world.Player.Faction || cagedBySquad.Contains(record) || carrier is { IsPlayer: true } || carrier is not null && IsHiredBy(world, carrier))
            {
                book.Custody.Remove(record);
                custodyKnockouts.Remove(record);
                return;
            }
            if (old == OutlawHold.Jailed) return;
            if (carrier is null && (cagedUnseen.TryAdd(record, world.Tick) || world.Tick - cagedUnseen[record] < 5)) return;     // the next look, once every notice is in
            string? crew = carrier is null ? KnockoutCrew(record, cage.Owner, world.GameHours) : CaptorCrew(world, carrier.SquadId, name);
            string line = crew is not null ? $"{crew}'s people put {name} in a cage" :
                TownJail(cage.Owner, at) ? $"The town guards jailed {name}" : $"{name} was put in a cage";
            RecordCustody(world, news, record, name, at, OutlawHold.Jailed, line);
            return;
        }

        if (!captive.CarriedBy.IsNone || old == OutlawHold.Enslaved && HasLockedShackles(captive)) return;
        // Out cold beside the cage is nobody's freedom yet. A player's save (Meitou #3465, 2026-12-23): "Orsa Quillon is free again" two and a
        // half hours before Orsa came round.
        if (captive.Medical is { Incapacitated: true }) return;
        custodyKnockouts.Remove(record);
        // The game keeps a freed prisoner down as imprisoned until they stand in a friendly town, and an outlaw has none: the same Orsa was
        // out, but jailed for the news, the contracts, the camp and the successor waiting for the ground.
        if (world.Uniques.StateOf(record) == UniqueState.Imprisoned)
        {
            world.Uniques.Freed(record);
            LwMod.Log($"outlaw custody: {name} walks free, so no longer counts as jailed");
        }
        if (old != OutlawHold.Free)
            RecordCustody(world, news, record, name, at, OutlawHold.Free, $"{name} is free again");
    }

    static readonly System.Reflection.PropertyInfo? masterPlatoon =
        typeof(Platoon).GetProperty("MasterPlatoon") is { CanRead: true, CanWrite: true } m && m.PropertyType == typeof(int) ? m : null;

    /// <summary>
    /// Keeps an outlaw the squad was paid for with whoever has them. The game marks a party as captive only if its prisoner is in a cage at the
    /// moment it leaves the world, and ties a slave to a master's party only when both were made together: one the slavers took out of the cage,
    /// or one still on a guard's shoulder, goes on as a free traveller. Bric3d turned Hask Morrow in at Sho-Battai, slavers led him off, and the
    /// Holy Nation killed him "on the road" the same day (Discord, 2026-12-30). A slave follows the master's party; anyone else stays put. Neither
    /// is fought. Loading asks the outlaw themselves again, so one who really got away is still seen to (<see cref="HeldTruth"/>).
    /// </summary>
    internal void KeepTurnedIn(World world)
    {
        if (LwDeeds.For(world)?.Record is not { } record) return;
        foreach (var o in outlaws)
        {
            if (world.Uniques.StateOf(o.Character) != UniqueState.Imprisoned || !record.SoldAlive(o.Name)) continue;
            foreach (var p in world.Platoons.All)
            {
                if (p is not { State: PlatoonState.Unloaded, Dead: false, Imprisoned: false } || !HasStored(p, o.Character)) continue;
                if (masterPlatoon?.GetValue(p) is >= 0) continue;                 // already led by somebody
                if (masterPlatoon is not null && MastersParty(world, p, o.Character) is { } master)
                {
                    masterPlatoon.SetValue(p, master.Id);
                    NoteSoldOn(world, record, o.Name, new Vector3(p.Position.X, 0, p.Position.Y));
                    LwMod.Log($"outlaw custody: {o.Name} was turned in and sold on as a slave; they go where that party goes (party {p.Id}, led by {master.Id})");
                    continue;
                }
                p.Imprisoned = true;
                LwMod.Log($"outlaw custody: {o.Name} was turned in and is out of sight but not in a cage; they stay where they are (party {p.Id})");
            }
        }
    }

    /// <summary>History says where somebody of note ended up after the squad handed them over: an outlaw it was paid for, or a rival (the user,
    /// 2026-12-30: only for a person "of any significance"). Once each.</summary>
    internal static void NoteSoldOn(World world, SquadRecord record, string name, Vector3 at)
    {
        string line = $"{name} was sold on as a slave.";
        if (record.History.Any(h => h.Text == line)) return;
        record.Note(line, world.GameHours, LwDeeds.For(world)?.TownAt(at) is ({ } town, _) ? town : "the road");
        LwMod.Log($"outlaw custody: {line}");
    }

    // newer than the Meitou we compile against, like MasterPlatoon
    static readonly System.Reflection.PropertyInfo? storedSquadId = typeof(StoredSquad).GetProperty("SquadId"), savedSquadId = typeof(Platoon).GetProperty("Saved")?.PropertyType.GetProperty("SquadId");

    static int StoredSquadId(Platoon p) =>
        p.Stored is { } stored ? storedSquadId?.GetValue(stored) as int? ?? -1 : p.Saved is { } saved ? savedSquadId?.GetValue(saved) as int? ?? -1 : -1;

    /// <summary>The travelling party whose slave this outlaw is, or null (free, or the master is gone or keeps to a town).</summary>
    static Platoon? MastersParty(World world, Platoon theirs, string outlaw)
    {
        if (theirs.Stored?.Members.FirstOrDefault(m => m.Cold?.RecordId == outlaw)?.Cold is not { SlaveState: 1 } slave ||
            slaveMaster?.GetValue(slave) is not (int squad and >= 0)) return null;
        return world.Platoons.All.FirstOrDefault(p => p is { Dead: false, Pinned: false } && p.Id != theirs.Id &&
            (p.State == PlatoonState.Loaded ? p.SquadId : StoredSquadId(p)) == squad);
    }

    static bool HasStored(Platoon p, string outlaw) =>
        p.Stored is { } stored ? stored.Members.Any(m => m.Cold is { DiedTick: < 0, Medical: not { Dead: true } } c && c.RecordId == outlaw)
            : p.Saved?.Members.Any(m => m is { Gone: false, Dead: false } && m.Source.RecordId == outlaw) == true;

    internal static bool HasLockedShackles(CharacterCold captive) =>
        lockedOn is not null && captive.Inventory?.Items.Any(item =>
            item.Type == FcsRecordType.Armour && lockedOn.GetValue(item) is true) == true;

    internal static CharacterCold? CageCarrier(World world, CharacterId captive)
    {
        if (cagingCarrier is null || cagingsOf?.Invoke(world.Fixtures, [world.Tick]) is not System.Collections.IEnumerable cagings)
            return null;
        foreach (var caging in cagings)
            if (cagingCaptive?.GetValue(caging) is CharacterId id && id == captive &&
                cagingCarrier.GetValue(caging) is CharacterId carrier && world.Characters.TryResolveNext(carrier, out int slot))
                return world.Characters.Cold(slot);
        return null;
    }

    bool TownJail(int owner, Vector3 at) =>
        data is not null && owner < data.Factions.Count && WorldKinds.KeepsLaw(data.Factions[owner].Name) &&
        data.TownAt(at) is >= 0 and var town && town < data.SiteFactions.Count && data.SiteFactions[town] == owner &&
        TownHeatSite.Inhabited(data.Sites[town]);

    string? KnockoutCrew(string record, int owner, double hours) =>
        custodyKnockouts.TryGetValue(record, out var source) && source.Faction == owner &&
        hours - source.Hours is >= 0 and <= KnockoutCreditHours ? source.Crew : null;

    void RecordCustody(World world, NewsSystem news, string record, string name, Vector3 at, OutlawHold hold, string text)
    {
        bool newEpisode = !book.Custody.ContainsKey(record);
        if (hold == OutlawHold.Free) book.Custody.Remove(record);
        else book.Custody[record] = hold;
        custodyKnockouts.Remove(record);
        if (newEpisode || hold == OutlawHold.Free) news.ReportOutlawCustody(world, record, at, hold, text);
        LwMod.Log($"outlaw custody: {name} is {(hold == OutlawHold.Enslaved ? "in chains" : hold == OutlawHold.Jailed ? "in a cage" : "free again")}");
    }

    string CustodySummary()
    {
        var names = book.Custody.Keys.Where(CustodyNames.ContainsKey).Select(record => CustodyNames[record]).ToArray();
        return names.Length == 0 ? "" : $", in chains: {string.Join(", ", names)}";
    }
}
