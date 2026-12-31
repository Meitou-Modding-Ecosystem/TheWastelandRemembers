// Rivals (Living Wasteland only): someone the squad beat and left alive can come back for it.
//
// Every fight, the enemies the squad hurt are noted (damage, a limb cut off, knocked down, a squad leader). When a won fight ends, the most
// notable one still alive and free may become a rival: the actual character, known by what happened ("Hollin, who lost an arm to your
// squad", or for one in ten "Hollin One-Arm"), with a grudge and
// a squad that the world keeps (its platoon is made persistent). The first won fight with such a survivor always makes one, so the feature
// shows itself early; later ones come now and then, at most three at a time.
// A rival recovers for two to four days, then hunts the squad (its squad walks after the nearest player character, as the bounty crews do),
// a little stronger each time. If it beats the squad it boasts and goes away to recover; if it loses and lives it gets away again; if it dies
// or is jailed, it is over. Townsfolk near a rival talk about it (word swaps LWRIVAL_k carry the live name), and the Atlas lists rivals.
// Lasting IDs identify known actors across loads where available. Older saves use name and faction until there is firmer evidence.
using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public sealed record RivalTable(List<int> Codes, List<string> Tokens);

public sealed partial class RivalsSystem(PopulationData? data) : ITickSystem, IModSaveData, IStateHashed
{
    public const int Slots = 3;
    const int PassEvery = 300;
    const int Format = 3;
    const float TalkKm = 7;
    const string SettledGrudges = "rivals_settled";
    internal static readonly TitleRule GrudgeTitle =
        new("lw_grudge_enders", "the Grudge-Enders", "squad", SettledGrudges, null, null, 3);

    public enum Phase { Recovering = 0, Hunting = 1, Dead = 2, Jailed = 3, Lost = 4, Recruited = 5, Settled = 6 }

    public sealed class Rival
    {
        public int Slot;
        public string Name = "", OldName = "", Faction = "", Grudge = "", By = "";
        public double Made, Next;
        internal double? MissingSince; // session only, like the old party timeout
        internal ulong ActorId, TaggedActorId;
        internal bool CheckedCharacterTag;
        internal bool SettlementCounted;
        internal bool Prepared, Stabilized;
        // getting away after a lost fight (Rivals.Escape.cs; not saved: a reload while they lie there drops the shield and the held line)
        internal bool Escaping, Exposed, Away;
        internal double ExposedAt;                  // game hours: the squad's last blow at a rival who was getting away
        internal bool RoadShielded;   // down on the way to the squad (Rivals.Road.cs; not saved, logged once per fall)
        // Rebuilt from the current roster each pass. Never saved as a hunt phase.
        internal string? Condition;
        internal bool PursuitPaused; // Recomputed each pass, including after load.
        internal string? HeldLine, HeldHistory;
        internal Pursuit.Steering? ReportedSteering;
        internal string RecruitPortrait = "";
        internal int Defeats, LastOfferDefeats;
        internal double LastDefeat = double.MinValue, OfferUntil;
        public double LastStruck = double.MinValue;    // game hour the squad last hurt them, in a hunt or not (not saved)
        public double LastCounted = double.MinValue;   // game hour of the last fight end that counted (not saved: a reload starts a new fight)
        public int Returns, Wins, Boosted, PlatoonId = -1;
        // someone exiled from the player's Fiefdom town (Rivals.Exile.cs): the town, the squad of the gang they hire from, whether they have
        internal string Town = "", Gang = "";
        internal bool Hired, NoParty;
        // what lost limbs cost them (Rivals.Limbs.cs): the slots replaced already, a bit each; what's left of their arms' and legs' use that they've
        // got used to; what they're fit for; the squad they call on when they can't fight, how often that failed, and whether they've cursed the squad this hunt
        internal byte LimbsHad;
        internal float Arms = 1, Stride = 1;
        internal ProstheticRules.Able Able;
        internal string? Friends;
        internal int FriendsBeaten;
        internal bool Cursed;
        internal int Shouted;                   // from a friend's shoulder, this hunt (not saved)
        internal double ShoutAt;
        // what passes from one meeting to the next (Rivals.Story.cs)
        internal LimbStory Limb;
        internal string LimbRecord = "", LimbTag = "";
        internal readonly List<string> Faced = [];     // who of the squad has fought them (record keys)
        internal double LaidUp;                        // game hours this hunt has waited while they lay out cold (not saved, nor since when)
        internal double? DownAt;
        internal bool Spotted, LastWon;                // somebody said they're coming, this hunt; they won the last fight
        // what the squad cost them, and whether they're the one who keeps count (Rivals.Tally.cs); what they've still to say about the last fight (not saved)
        internal int ArmsLost, LegsLost, FriendsLost;
        internal bool Counting;
        internal Reckoning Reckon;
        // being let live (Rivals.Mercy.cs)
        internal LetBe Let;
        internal Mind Mind;
        internal bool Turned;                           // done with the squad, and their people struck it since (not saved)
        internal bool Spent, Peace;                    // they've had their one change of heart; came up under a truce (not saved)
        // having had enough (Rivals.Ending.cs): put down by the squad this often in a row, and what they make of it
        internal int Beaten;
        internal Quit Quit;
        internal bool Exile => Town.Length > 0;
        /// <summary>A guide who led the squad into a trap (Rivals.Guides.cs): men of a gang like an exile, and no town.</summary>
        internal bool Guide => Town.Length == 0 && Gang.Length > 0;
        internal bool Joins => Exile || Guide;     // sets out with a gang, as one of it
        public bool Nameless;          // the old name was only a type ("Dust Bandit"): "Once a Dust Bandit."
        public Phase Phase;
        public float X, Z;
        public CharacterId Id = CharacterId.None;
        public bool Told = true;       // announced; until then the squad has not walked away yet (a rival made quietly at the fight's end)
        public bool Active => Told && Phase is Phase.Recovering or Phase.Hunting;
        public bool Holds => Phase is Phase.Recovering or Phase.Hunting;   // takes a slot (told or not)
    }

    readonly List<Rival> rivals = [];
    internal IReadOnlyList<Rival> All => rivals;
    readonly HashSet<string> usedFirstNames = new(StringComparer.Ordinal);

    /// <summary>The rivals the squad has been told about (WastelandApi).</summary>
    internal IEnumerable<(string Name, string Faction, string Phase, float X, float Z, int Returns, int Wins, string Grudge, bool PursuitPaused)> Told() =>
        rivals.Where(r => r.Told && r.Phase != Phase.Recruited).Select(r => (r.Name, r.Faction, r.Phase.ToString().ToLowerInvariant(), r.X, r.Z, r.Returns, r.Wins, r.Grudge, r.Active && r.PursuitPaused));
    int made;                       // rivals ever made in this game (the first is guaranteed)
    double lastMade = -1e9;
    bool failed, wordsDirty;

    // this fight: enemies the squad hurt, and rivals that took part
    sealed class Hurt { public double Damage; public bool Limb, Arm, Leg, Downed, Defeated, Leader, Rescued, Bandaged; public string By = "", LimbBy = ""; }
    readonly Dictionary<CharacterId, Hurt> hurt = [];
    readonly Dictionary<CharacterId, SortedSet<int>> felled = [];     // who of the squad (by slot) each of them beat down in it (Rivals.Fear.cs)
    readonly HashSet<int> inFight = [];
    readonly HashSet<int> waitingOutside = [];     // rival slots waiting outside the town the squad is in (logged once each way)
    readonly HashSet<int> headingFor = [];         // rival slots told (in the log) they are on their way to wait outside a town

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, RivalsSystem> byWorld = new();
    public static RivalsSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;
    internal static RivalsSystem? Latest;
    World? seen;

    // ---- seeing fights (called by Notoriety's hit observer and fight end) ----

    /// <summary>A blow in a fight: an enemy the squad struck (who struck, how hard, a limb, a fall), or a rival taking part either way.</summary>
    public void Hit(World world, in CombatHit hit, CharacterCold victim, CharacterCold? attacker, string? striker, bool leader)
    {
        if (!LwMod.Settings.Rivals) return;
        // an unloaded rival has no handle (None), and some blows have no attacker (None): never let None match None
        // the handle alone is not enough: an unloaded rival's slot is reused by whoever loads next (seen in play: a bounty crew killed over and
        // over counted as the rival "getting away again"), so the character on that handle must also carry the rival's name
        // only blows between the rival and the squad put the rival in the squad's fight: a town's guards beating the rival are not the squad
        // (Bric3d's log, Meitou #2380: guards knocked Wick the Unbowed out, the squad's own scuffle ended unwon, and Wick "beat your squad")
        bool withSquad = victim.IsPlayer || attacker is { IsPlayer: true };
        if (victim.IsPlayer && attacker is { IsPlayer: false }) TurnedOnUs(world, attacker);
        if (victim.IsPlayer && attacker is { IsPlayer: false, Animal: null }) Felled(hit, victim);
        if (striker is not null || attacker is { IsPlayer: true }) Struck(world, hit.Victim);
        foreach (var r in rivals)
            if (withSquad && r.Active && !r.Id.IsNone && (r.Id == hit.Victim || (!hit.Attacker.IsNone && r.Id == hit.Attacker)) && IsRival(world, r, r.Id))
            {
                r.LastStruck = world.GameHours;
                if (inFight.Add(r.Slot)) FightBegins(world, r, hit.Victim, r.Id == hit.Victim ? victim : attacker!, hit.Part);
            }
        if (striker is null || victim.IsPlayer || victim.Animal is not null || victim.Medical is not { } med) return;
        if (!hurt.TryGetValue(hit.Victim, out var h)) hurt[hit.Victim] = h = new Hurt();
        h.Damage += (hit.Damage.Cut + hit.Damage.Blunt + hit.Damage.Pierce) * hit.Damage.Scale;
        h.By = striker;
        h.Leader |= leader;
        if (med.Incapacitated) h.Downed = true;
        if (med.Incapacitated && !med.Dead && !hit.VictimWasIncapacitated) h.Defeated = true;
        if (hit.Part >= 0 && hit.Part < med.Parts.Count && med.Parts[hit.Part].Limb == LimbState.Stump)
        {
            if (!h.Limb) h.LimbBy = striker;
            h.Limb = true;
            var type = med.Parts[hit.Part].Template.Type;
            h.Arm |= type == BodyPartType.Arm;
            h.Leg |= type == BodyPartType.Leg;
        }
    }

    /// <summary>A fight the squad was in has ended (won: someone of the squad still standing; squadDown: someone of the squad went down in it).</summary>
    public void FightEnded(World world, bool won, bool squadDown = true)
    {
        if (!LwMod.Settings.Rivals) { hurt.Clear(); felled.Clear(); inFight.Clear(); return; }
        try
        {
            var table = world.Characters;
            // rivals who were in it: beat the squad, got away again, or are done
            foreach (var r in rivals.Where(r => inFight.Contains(r.Slot) && r.Active))
            {
                Resolve(world, r);
                if (!IsRival(world, r, r.Id)) continue;          // not loaded or not them: they were not in this fight
                if (!Alive(world, r, out var me) || me is not null && Pursuit.Captive(me)) continue;
                bool rivalUp = me is null || me.Medical is not { Incapacitated: true };
                var outcome = RivalRules.OnFightEnd(r.Phase == Phase.Hunting, won, world.GameHours, r.LastCounted, squadDown, rivalUp);
                if (outcome == RivalRules.Outcome.None) { LwMod.Log($"rivals: {r.Name} was in a fight ({(won ? "squad won" : squadDown ? "squad lost" : "nobody of the squad went down")}{(rivalUp ? "" : ", the rival was down")}, {r.Phase.ToString().ToLowerInvariant()}): not counted"); continue; }
                r.LastCounted = world.GameHours;
                Face(world, r);
                r.LastWon = outcome == RivalRules.Outcome.BeatSquad;
                bool spares = r.LastWon && SparesThem(world, r, me), limb = CountLimbs(r, me);
                r.Reckon = spares ? Reckoning.None : r.LastWon ? Reckoning.Won : limb ? Reckoning.Limb : Reckoning.Beaten;
                if (r.Phase == Phase.Hunting) (r.Let, r.Mind) = (r.LastWon ? LetBe.None : LetLive(hurt.GetValueOrDefault(r.Id)), Mind.Open);
                if (me is not null && hurt.TryGetValue(r.Id, out var cut)) MarkLimb(world, r, r.Id, me, cut);
                if (outcome == RivalRules.Outcome.BeatSquad)
                {
                    r.Wins++;
                    r.Beaten = 0;
                    if (r.Quit == Quit.Due) r.Quit = Quit.No;      // hadn't said so yet: one who beats the squad never retires on it
                    if (r.Phase == Phase.Hunting) { BeginRecovery(r, world.GameHours + 72); LetGo(world, r); }
                    if (spares)
                    {
                        r.Escaping = true;                       // walks off (GetAway)
                        Tell(world, $"{r.Name} beat your squad, and let you live.", $"{r.Name} beat the squad and let them live, for the time the squad did the same.", 70, new Vector3(r.X, 0, r.Z));
                    }
                    else Tell(world, $"{r.Name} beat your squad and walked away laughing.", $"{r.Name} beat the squad and left them in the dirt.", 70, new Vector3(r.X, 0, r.Z));
                }
                else
                {
                    if (hurt.TryGetValue(r.Id, out var injury) && injury.Defeated) RecordDefeat(world, r);
                    r.Returns++;
                    HadEnough(r, hurt.GetValueOrDefault(r.Id));
                    Anniversaries.WonAgainstARival(world);
                    BeginRecovery(r, world.GameHours + 48 + Spread(r.Name, r.Returns, 48));
                    LetGo(world, r);
                    // NopeGuy072 (2026-12-14): "got away" was said while the rival lay where they fell, and wildlife or passers-by finished
                    // them. Now they really get away (Rivals.Escape.cs), and one still down is told of only once they're gone
                    r.Escaping = true;
                    if (r.Quit == Quit.Due) LwMod.Log($"rivals: {r.Name} lost and has had enough: the news waits till they've said so or gone");
                    else if (rivalUp) Tell(world, $"{r.Name} got away again.", $"{r.Name} lost again and got away again.", 55, new Vector3(r.X, 0, r.Z));
                    else
                    {
                        (r.HeldLine, r.HeldHistory) = ($"{r.Name} got away again.", $"{r.Name} lost again and got away again.");
                        LwMod.Log($"rivals: {r.Name} lost and lies where they fell: shielded until they get away; the news waits till then");
                    }
                }
            }
            if (won) MaybeMake(world);
        }
        catch (Exception e) { LwMod.Log($"rivals: skipped a fight's end after an error: {Trouble.Of(e, stack: false)}"); }
        hurt.Clear();
        felledBefore = true;                 // kept for whoever takes the grudge over later (Handover, Rivals.Mercy.cs)
        inFight.Clear();
    }

    void MaybeMake(World world)
    {
        bleedingOut = [];
        int active = rivals.Count(r => r.Holds);
        if (active >= Slots || rivals.Any(r => !r.Told)) { if (hurt.Count > 0) LwMod.Log($"rivals: no new rival ({(active >= Slots ? "three already" : "one is still being made")})"); return; }
        bool first = !rivals.Any(r => r.Holds);    // with no rival about (none yet, or the last one is dead or jailed), the next one is sure
        if (!first && (world.GameHours - lastMade < 48 || Spread("make", (long)world.GameHours, 100) >= 30))   // later: 30%, two days apart
        {
            if (hurt.Count > 0) LwMod.Log($"rivals: no new rival this fight ({(world.GameHours - lastMade < 48 ? "the last was made under two days ago" : "the 30% chance said no")})");
            return;
        }
        var table = world.Characters;
        (CharacterId Id, int Slot, int Score, Hurt H)? best = null;
        var others = new List<(CharacterId Id, int Score, Hurt H)>();
        var doomed = new List<(CharacterId Id, Hurt H)>();
        foreach (var (id, h) in hurt)
        {
            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Cold(s) is not { } c || c.IsPlayer || c.Animal is not null
                || c.SlaveState == 1 || c.IsImprisoned || c.Medical is { Dead: true } || world.Uniques.RecordOf(id) is not null || rivals.Any(r => r.Id == id || r.Name == c.Name)) continue;
            if (Children.Is(world, id, c) || !WorldKinds.HoldsGrudges(FactionOf(c), FactionRecord(c), c.Race?.Name, c.RecordId)) continue;
            if (WorldKinds.AnotherModsCrew(FactionOf(c), FactionRecord(c)))
            {
                LwMod.Log($"rivals: {c.Name} ({FactionOf(c)}) belongs to another mod's story and is left alone");
                continue;
            }
            if (LeftAlone.Covers(c.Name, FactionOf(c)) || LeftAlone.CoversId(LastingActors.Of(c)) || ArenaLink.IsTownFighter(c.Name))
            {
                LwMod.Log($"rivals: {c.Name} was named by another mod and is left alone");
                continue;
            }
            if (TooFarGone(c)) { doomed.Add((id, h)); continue; }
            int score = (h.Limb ? 3 : 0) + (h.Leader ? 2 : 0) + (h.Downed ? 1 : 0) + (h.Damage >= 60 ? 1 : 0)
                + (h.Rescued ? 1 : 0);
            others.Add((id, score, h));
            if (score < (first ? 1 : 2)) continue;
            if (best is null || score > best.Value.Score) best = (id, s, score, h);
        }
        if (best is not { } b || table.Cold(b.Slot) is not { } cold)
        {
            if (hurt.Count > 0) LwMod.Log($"rivals: no new rival: of {hurt.Count} enemies the squad hurt, {others.Count} lived, none notable enough (a lost limb, a leader, knocked down or hurt badly){(doomed.Count > 0 ? $"; {doomed.Count} bleeding out" : "")}");
            (bleedingOut, bleedingSince) = (doomed, world.GameHours);
            return;
        }
        // the rest of the fight's survivors, best first: seen in play (build ae), the one picked was often killed a moment later (the fight
        // "ends" while the beaten lie down; they get up and fight on), so another survivor of the same fight takes the grudge (Announce)
        backups = others.Where(o => o.Id != b.Id).OrderByDescending(o => o.Score).Select(o => (o.Id, o.H)).ToList();
        // made now, while the survivor is loaded (seen in play, build ae: four survivors in a row were dropped as "gone": the squad ran far
        // enough that they unloaded, and an unloaded character cannot be renamed). Announced once the squad has walked away (Announce).
        Make(world, b.Id, b.Slot, cold, b.H);
    }

    List<(CharacterId Id, Hurt H)> backups = [];

    /// <summary>Those the last fight left dying, when nobody else of it became a rival: one the squad's bandages pull through does (Rivals.Mercy.cs).</summary>
    List<(CharacterId Id, Hurt H)> bleedingOut = [];
    double bleedingSince;

    /// <summary>Characters other mods named and asked us to leave alone (WastelandApi.LeaveAlone, MeitouMods #25).</summary>
    public readonly LeftAlone LeftAlone = new();
    readonly HashSet<string> askedAlone = new(StringComparer.Ordinal);

    /// <summary>Another mod had one more character left alone. The first is named in the log, the rest counted in the day's line: Proving Grounds
    /// asks for each of its fighters, 190 lines in a two-hour session (#4042's log).</summary>
    internal void AskedAlone(string source, string who)
    {
        if (askedAlone.Add(source)) LwMod.Log($"api: {source} asked to leave {who} alone (any more are counted in the day's summary)");
        LogTally.Add($"left alone for {source}");
    }

    string FactionOf(CharacterCold c) => data is not null && c.Faction >= 0 && c.Faction < data.Factions.Count ? data.Factions[c.Faction].Name : "";
    string? FactionRecord(CharacterCold c) => data is not null && c.Faction >= 0 && c.Faction < data.Factions.Count
        ? data.Factions[c.Faction].Id : null;

    static bool TooFarGone(CharacterCold c) =>
        c.Medical is not { Dead: false } med || med.Parts.Any(p => p.Template.Vital && p.Flesh + p.Bandage < 0);

    readonly HashSet<string> killedBySquad = new(StringComparer.Ordinal);

    /// <summary>The squad killed someone (Notoriety's kill record): a rival of that name died at the squad's hands.
    /// A plain name can be somebody else's too, so then it has to be this very person, where the kill says who it was.</summary>
    public void SquadKilled(string name, CharacterId? victim = null)
    {
        if (rivals.Any(r => r.Name == name && (RivalRules.HasEpithet(name) || victim is not { } id || r.Id == id))) killedBySquad.Add(name);
    }

    /// <summary>Credit a kill observed by the squad record while the known rival is still verifiable.</summary>
    internal void RecordSettlement(World world, CharacterId id, LwDeeds deeds)
    {
        if (!LwMod.Settings.Rivals || !LwMod.Settings.RivalMilestones || id.IsNone) return;
        double count = deeds.Record.CrewStat(SettledGrudges);
        if (count >= GrudgeTitle.At) return;
        var rival = rivals.Find(r => r.Active && !r.SettlementCounted && r.Id == id && IsRival(world, r, id));
        if (rival is null) return;
        rival.SettlementCounted = true;
        deeds.Pending.AddRange(deeds.Record.SetCrewStat(SettledGrudges, count + 1));
        PlaytestLog.Event(world, "rival", TagOf(rival), "grudge settled", rival.Name);
    }

    /// <summary>The rival-to-be died before they were told: the next survivor of the same fight still alive takes the grudge.</summary>
    bool Handover(World world, Rival r, CharacterCold dead)
    {
        var table = world.Characters;
        while (backups.Count > 0)
        {
            var (id, h) = backups[0];
            backups.RemoveAt(0);
            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Cold(s) is not { } c || c.IsPlayer || Pursuit.Captive(c)
                || TooFarGone(c) || rivals.Any(x => x.Id == id || x.Name == c.Name)) continue;
            dead.Name = r.OldName;                       // the body keeps its own name
            rivals.Remove(r);
            made--;
            LwMod.Log($"rivals: {r.Name} died after the fight; another survivor takes the grudge");
            Make(world, id, s, c, h);
            return true;
        }
        return false;
    }

    // The fight can unload before the first notice. Check the candidate, not their
    // squadmates. Leaving a pending entry indefinitely would block every new grudge.
    bool TakenOffscreen(World world, Rival r)
    {
        var party = CurrentParty(world, r, null);
        if (party is null || party.State == PlatoonState.Loaded) return false;
        var cold = party.Stored?.Members.Select(m => m.Cold).FirstOrDefault(c => MatchesRoster(r, c));
        if (cold is null && party.Saved?.Members.FirstOrDefault(m => MatchesSaved(world, r, m)) is { } member)
        {
            cold = LastingActors.SavedCold(member);
            if (cold is null)
            {
                var state = member.Source.GameState;
                if (state is null || state.Ints.GetValueOrDefault("slavestate") != 1) return false;
                if (member.Source.Name == r.Name) state.Strings["name"] = r.OldName;
                return true;
            }
        }
        if (cold is not { SlaveState: 1 }) return false;
        if (cold.Name == r.Name) cold.Name = r.OldName;
        return true;
    }

    void CancelPending(World world, Rival r, bool taken)
    {
        LwMod.Log($"rivals: {r.Name} did not make it ({(taken ? "taken" : "dead")}); no rival this time");
        if (TaggedPlatoon(world, r) is { } abandoned) Untag(abandoned);
        rivals.Remove(r);
        made--;
    }

    /// <summary>
    /// A rival made at a fight's end is announced ("crawled away from the fight") once two game hours have passed with the squad 250 m away
    /// (eight hours at most; an unloaded one counts as away). Until then they are kept from bleeding out (they are the one who lives), and
    /// one who is killed, enslaved, jailed or carried off by the squad first is let go quietly.
    /// </summary>
    void Announce(World world, List<(float X, float Z)> players)
    {
        foreach (var r in rivals.Where(r => !r.Told).ToList())
        {
            var table = world.Characters;
            if (BackAmongYou(world, r)) continue;
            Resolve(world, r);
            double since = world.GameHours - r.Made;
            bool loaded = table.TryResolveNext(r.Id, out int s) && table.Cold(s) is not null;
            if (!loaded && TakenOffscreen(world, r))
            {
                CancelPending(world, r, true);
                continue;
            }
            if (loaded)
            {
                var cold = table.Cold(s)!;
                bool taken = cold.SlaveState == 1 || (!cold.CarriedBy.IsNone &&
                    table.TryResolveNext(cold.CarriedBy, out int cs) && table.Cold(cs) is { IsPlayer: true } carrier &&
                    !OtherModsPeople.Runs(world, carrier));
                if (!table.Next[s].Alive || cold.Medical is not { } med || med.Dead || cold.IsImprisoned || taken)
                {
                    if (!taken && !cold.IsImprisoned)
                    {
                        LogDeath(r, cold, "before announcement");
                        if (since < 4 && !r.Joins && Handover(world, r, cold)) continue;
                    }
                    if (cold.Medical is { Dead: false } && cold.Name == r.Name) cold.Name = r.OldName;
                    CancelPending(world, r, cold.IsImprisoned || taken);
                    continue;
                }
                var at = table.Next[s].Position;
                (r.X, r.Z) = (at.X, at.Z);
                if (OfTheWilds(CurrentParty(world, r, cold))) FromTheWilds(world, r, cold);
            }
            var near = Pursuit.Nearest(players, r.X, r.Z);
            bool away = !loaded || players.Count == 0 || (near.X - r.X) * (near.X - r.X) + (near.Z - r.Z) * (near.Z - r.Z) > 2500f * 2500f;
            if (!(away && since >= 2) && since < 8) continue;
            r.Told = true;
            FetchLimb(world, r);
            r.Next = Math.Max(r.Next, world.GameHours + 12);
            if (r.Exile)
            {
                Tell(world, $"{r.Name} was exiled from {r.Town}, and left swearing you'd be sorry.",
                    $"{r.Name} was exiled from {r.Town} and swore to come back for it.", 72, new Vector3(r.X, 0, r.Z));
                LwMod.Log($"rivals: {r.Name} (exiled) is told (after {since:0.0} h)");
                Words(world);
                continue;
            }
            if (r.Guide)
            {
                Tell(world, $"{r.Name}, the guide who led you into a trap, got away. You know their face now, and they don't like that.",
                    $"{r.Name} led the squad into a trap and got away.", 72, new Vector3(r.X, 0, r.Z));
                LwMod.Log($"rivals: {r.Name} (a guide) is told (after {since:0.0} h)");
                Words(world);
                continue;
            }
            string survived = r.Grudge.EndsWith(RescuedGrudge, StringComparison.Ordinal)
                ? "was carried to safety by their own" : "crawled away from the fight";
            // Jame (Discord, 2026-12-19): "rivals that I have never seen nor heard of before". The rival is renamed at once, so the notice
            // says who the squad fought as well
            string who = r.Name == r.OldName ? FactionName(r.Faction) : $"{Who(r)}, {FactionName(r.Faction)}";
            Tell(world, RivalRules.HasEpithet(r.Name) ? $"{r.Name} ({who}) {survived}. They won't forget your squad."
                : $"{RivalRules.InTheNews($"{r.Name} ({who})", Reason(r))} {survived}. They won't forget it.",
                $"{r.Name} ({r.Faction}) {r.Grudge}{(r.By.Length > 0 ? $" ({r.By})" : "")} and swore to come back for it.", 72, new Vector3(r.X, 0, r.Z));
            LwMod.Log($"rivals: {r.Name} is told (after {since:0.0} h)");
            Words(world);
        }
    }

    void Make(World world, CharacterId id, int s, CharacterCold cold, Hurt h)
    {
        var table = world.Characters;
        var b = (Id: id, Slot: s, H: h);
        int slot = FreeSlot(world);
        ulong actor = LastingActors.Grant(world, b.Id);
        string epithet = RivalRules.Epithet(b.H.Arm, b.H.Leg, b.H.Leader, b.H.Downed, b.H.Damage >= 60, rivals.Select(r => r.Name), made);
        string name = RivalName(world, cold, epithet, plain: actor != 0 && LastingActors.Available);
        string grudge = b.H.Arm ? "lost an arm to your squad" : b.H.Leg ? "lost a leg to your squad" : b.H.Leader ? "watched your squad break their crew"
            : b.H.Downed && !b.H.Bandaged ? LeftForDead : "barely survived your squad";
        if (h.Rescued) grudge += RescuedGrudge;
        var by = LwDeeds.For(world) is { } deeds ? deeds.Record.Display(b.H.By) : b.H.By;
        var r = new Rival
        {
            Slot = slot, OldName = cold.Name, Name = name, Faction = data is not null && cold.Faction >= 0 && cold.Faction < data.Factions.Count
                ? data.Factions[cold.Faction].Name : "no faction", Grudge = grudge, By = by, Made = world.GameHours,
            Next = world.GameHours + 24 + Spread(cold.Name, 0, 24), Phase = Phase.Recovering, Id = b.Id, Nameless = !lastNamed,
            ActorId = actor, Let = LetLive(h), Beaten = LetLive(h) == LetBe.None ? 0 : 1,
        };
        BindRecruitment(r, cold);
        if (h.Defeated) RecordDefeat(world, r);
        var at = table.Next[b.Slot].Position;
        (r.X, r.Z) = (at.X, at.Z);
        cold.Name = r.Name;
        SaveCharacterTag(world, r);
        if (Platoon(world, cold) is { } pl && pl.Faction == cold.Faction && !Pursuit.HasCaptives(world, pl) && !Pursuit.AnotherModsParty(pl))
        {
            pl.Persistent = true;
            r.PlatoonId = pl.Id;
            Tag(pl, r);
        }
        else if (OfTheWilds(Platoon(world, cold))) FromTheWilds(world, r, cold);
        r.Told = false;
        // the fight that made them is a sighting (seen in the bx play test: a rival who crawled off before the next rival pass was never
        // within sight at a pass, so with "Last known whereabouts" on they had no map mark and no place on their Atlas page)
        if (AtlasSystem.TrackPlaces && AtlasSystem.For(world) is { } seenAt)
            seenAt.Locate(world, LocationKey(r), LocationIdentity(r), r.X, r.Z);
        Face(world, r);
        MarkLimb(world, r, b.Id, cold, b.H);
        (r.ArmsLost, r.LegsLost) = (b.H.Arm ? 1 : 0, b.H.Leg ? 1 : 0);
        rivals.Add(r);
        TellOfTheFelled(world, r);
        Mourn(world, r);
        made++;
        lastMade = world.GameHours;
        LwMod.Log($"rivals: {r.OldName} is now {(r.Name == r.OldName ? "a rival, name kept" : r.Name)} ({r.Faction}): {grudge}; slot {slot} (told once the squad has walked away)");
    }

    // ---- the slow tick: recovering, hunting, done ----

    void KeepRecoveryBlood(World world)
    {
        if (failed || !LwMod.Settings.Rivals) return;
        // Stabilize known survivors before the body's update. A fresh fatal injury still counts.
        var table = world.Characters;
        foreach (var rival in rivals)
        {
            if (rival.Phase == Phase.Hunting && table.TryResolveNext(rival.Id, out int hunter) && table.Next[hunter].Alive &&
                table.Cold(hunter) is { Medical: { Dead: false } hm } hc && IsRival(world, rival, rival.Id))
            {
                if (!hm.Incapacitated) rival.RoadShielded = false;
                else ShieldOnTheRoad(world, rival, hm, RivalRules.BloodFloor(hc.Race?.MinBlood ?? 100));
                continue;
            }
            if (rival.Phase != Phase.Recovering || !table.TryResolveNext(rival.Id, out int slot) || !table.Next[slot].Alive ||
                table.Cold(slot) is not { SlaveState: not 1, IsImprisoned: false, CarriedBy.IsNone: true, Medical: { Dead: false } med } cold) continue;
            float floor = RivalRules.BloodFloor(cold.Race?.MinBlood ?? 100);
            if (rival.Escaping && !rival.Exposed && !rival.Away && med.Incapacitated && IsRival(world, rival, rival.Id)) Shield(med);
            if ((rival.Stabilized && med.Blood >= floor) || !IsRival(world, rival, rival.Id) || TooFarGone(cold)) continue;
            if (!rival.Stabilized && !cold.InCombat) rival.Stabilized = Treat(cold, 0.01f);
            if (med.Blood < floor) med.Blood = floor;
        }
    }

    public void SlowWorld(World world)
    {
        Latest = this;
        FearLink.Find();
        if (!ReferenceEquals(seen, world))
        {
            seen = world;
            byWorld.AddOrUpdate(world, this);
            offerWorld = new object();
            RivalOffers.Publish([], 0);
            Words(world);
        }
        if (!limbsNamed && !failed && LwMod.Settings.Rivals) NameLimbs(world);
        if (Published.Due(world.Tick, 12)) Shown.Set(Summary);
        if (failed || world.Tick % TagsEvery != 0) return;
        bool on = LwMod.Settings.Rivals;
        try
        {
            if (on) { FiefdomLink.Attach(); PartiesForExiles(world); LyingGuides(world); }
            if (on && world.Tick % PassEvery == 120) Pass(world);
            else if (on) KeepBack(world);
            RivalNameTags.Publish(on ? NameTags(world) : []);       // whether to draw them is each player's own setting
        }
        catch (Exception e)
        {
            failed = true;
            RivalNameTags.Clear();
            LwMod.Log($"rivals: stopped after an error: {Trouble.Of(e)}");
        }
    }

    const int TagsEvery = 60;    // more often than the pass (which falls on one of these): a rival who runs into view is named within 2 seconds

    /// <summary>The rivals in the world the squad has been told about, for the names over their heads. Changes nothing.</summary>
    Dictionary<CharacterId, string> NameTags(World world)
    {
        var tags = new Dictionary<CharacterId, string>();
        foreach (var r in rivals)
        {
            if (!r.Told || r.Phase is Phase.Dead or Phase.Recruited or Phase.Settled) continue;
            var id = r.ActorId != 0 && LastingActors.Available ? LastingActors.Find(world, r.ActorId) : r.Id;
            if (!id.IsNone && IsRival(world, r, id)) tags[id] = r.Name;
        }
        return tags;
    }

    // Bric3d, #2815: five of eight City Heroes, including the leader, belonged to two
    // Manhunter groups. Never take a mixed party over for a hunt, retreat or town patrol.
    void PauseHunt(World world, Rival r, string? why = null)
    {
        r.PursuitPaused = true;
        // Jame (Discord, 2026-12-19): rivals said to be coming were never heard of again. Once per hold-up, the squad hears why
        // (and not again after each load: three times in a day in Meitou #3592)
        if (r.Told && heldUpTold.Add(r.Slot) &&
            LwDeeds.For(world)?.Record.Says(h => h.StartsWith($"{r.Name} was held up on the way", StringComparison.Ordinal), world.GameHours, 48) != true)
            Tell(world, $"Word on the road: {News(r)} won't be coming for a while{(r.Condition is { } c ? $" ({c})" : "")}.",
                $"{r.Name} was held up on the way{(r.Condition is { } h ? $" ({h})" : "")}.", 0, road: true);
        // the reason, so a player's log says which hold-up it was (Meitou #3077: Fitch Crutch was held from the first pass, cause unknown)
        Note(r, $"hunt on hold: {why ?? r.Condition ?? "captivity or a different party"}");
        // A hunt deadline is not a recovery date. Keep a later recovery already earned.
        if (r.Phase == Phase.Hunting || r.Escaping) BeginRecovery(r, r.Phase == Phase.Hunting ? world.GameHours : r.Next);
        r.Next = Math.Max(r.Next, world.GameHours + 1);
        if (r.PlatoonId >= 0 && world.Platoons.Find(r.PlatoonId) is { } previous)
            Pursuit.DropRoute(previous);
        r.PlatoonId = -1; // stop retaining the former party and never steer it by a stale ID
        r.OfferUntil = 0;
        waitingOutside.Remove(r.Slot);
        headingFor.Remove(r.Slot);
        r.MissingSince = null;
    }

    // Resolve once, before treatment, news or orders. The party can change while the actor
    // is away. A cached number or tag alone cannot overrule a different living roster.
    Platoon? CurrentParty(World world, Rival r, CharacterCold? cold)
    {
        var party = AnyParty(world, r, cold);
        if (party is null || !Pursuit.AnotherModsParty(party)) return party;
        // A party another mod runs (a Supply Lines caravan) is never steered or kept: the rival counts as having no party of their own
        // until they leave it (sent at the squad in person while in the world).
        if (Pursuit.ReadTag(party) == TagOf(r)) Pursuit.Mark(party, "");
        Note(r, $"in party {party.Id}, which another mod runs: not steered or kept while they travel with it");
        return null;
    }

    Platoon? AnyParty(World world, Rival r, CharacterCold? cold)
    {
        var own = cold is null ? null : Platoon(world, cold);
        var p = own ?? (r.PlatoonId >= 0 ? world.Platoons.Find(r.PlatoonId) : null) ?? TaggedPlatoon(world, r);
        if (p is null) return Spared(world, r, FindHolding(world, r));
        Spare(world, p, r);
        // During unload the live character can still identify its party before the roster is stored.
        if (p == own && !p.Regenerate && p.State == PlatoonState.Unloaded && p.Stored is null && p.Saved is null) return p;
        if (Holding(world, p, r) is not { } wrong) return p;
        var right = Spared(world, r, FindHolding(world, r));
        Note(r, $"party {p.Id} {wrong}; {(right is null ? "no party holds them" : $"found them in party {right.Id}")}");
        if (right is not null && Pursuit.ReadTag(p) == TagOf(r)) Pursuit.Mark(p, "");
        return right;
    }

    static Platoon? Spared(World world, Rival r, Platoon? p)
    {
        if (p is not null) Spare(world, p, r);
        return p;
    }

    /// <summary>Why a rival's hunt is held, for the log: carried, the party holds captives, or the party is another faction's.</summary>
    internal static string HoldReason(bool carried, bool captives, int partyFaction, int ownFaction, Func<int, string> factionName) =>
        carried ? "being carried" : captives ? "the party holds captives"
            : $"in a party of another faction ({factionName(partyFaction)}, not {factionName(ownFaction)})";

    string? Condition(World world, Rival r, CharacterCold? cold, Platoon? party, bool captives)
    {
        int slave = 0;
        bool jailed = false;
        if (cold is null && party is not null && party.State != PlatoonState.Loaded)
        {
            cold = party.Stored?.Members.Select(m => m.Cold).FirstOrDefault(c => MatchesRoster(r, c));
            if (cold is null && party.Saved?.Members.FirstOrDefault(m => MatchesSaved(world, r, m)) is { } member)
            {
                cold = LastingActors.SavedCold(member);
                if (cold is null && member.Source.GameState is { } state)
                {
                    slave = state.Ints.GetValueOrDefault("slavestate");
                    jailed = state.Ints.GetValueOrDefault("in something") == (int)Meitou.Simulation.Locks.HeldState.Imprisoned;
                }
            }
        }
        if (cold is not null) (slave, jailed) = (cold.SlaveState, cold.IsImprisoned);
        if (slave == 1) return "enslaved";
        if (jailed) return "in chains";
        if (cold is { CarriedBy.IsNone: false } && !(r.Able == ProstheticRules.Able.Carried && HeldBy(world, r) is not null)) return "being carried";
        if (captives) return "some of their crew were taken";
        return slave == 2 ? "on the run" : null;
    }

    readonly HashSet<int> heldUpTold = [], waitTold = [];

    /// <summary>Game hours past the recovery date that a rival whose squad an unloaded sector keeps is waited for.</summary>
    internal const double WildWait = 240;

    bool KeptInTheWilds(World world, Rival r) => WildTake.Keeps(Population, c =>
        r.ActorId != 0 && LastingActors.Of(c) == r.ActorId || c.Name == r.Name);

    /// <summary>
    /// Whether <paramref name="cold"/>, someone in a squad of the wilds Meitou is about to drop, is a rival whose grudge still runs, announced
    /// or not. Only as long as one kept by an unloaded sector is waited for (<see cref="WildWait"/>): each takes a place in its sector.
    /// </summary>
    internal bool StillNeeds(World world, CharacterId actor, CharacterCold cold)
    {
        if (cold is not { IsPlayer: false, Animal: null, DiedTick: < 0, Medical: not { Dead: true } }) return false;
        ulong identity = LastingActors.Of(cold);
        foreach (var r in rivals)
            if (r.Holds && world.GameHours < r.Next + WildWait &&
                (r.ActorId != 0 ? r.ActorId == identity : !actor.IsNone && r.Id == actor && LegacyMatch(r, cold))) return true;
        return false;
    }

    /// <summary>Whether this is one of the squad's rivals, their grudge running or settled: they aren't the one to ask for work.</summary>
    internal bool Knows(CharacterId actor, CharacterCold cold)
    {
        if (cold is { IsPlayer: true } or { Animal: not null }) return false;
        ulong identity = LastingActors.Of(cold);
        foreach (var r in rivals)
            if (r.ActorId != 0 ? r.ActorId == identity : !actor.IsNone && r.Id == actor && LegacyMatch(r, cold)) return true;
        return false;
    }

    // Allow half a day for a missing party to reappear, including when recovery ends off screen.
    bool MissingExpired(World world, Rival r)
    {
        r.MissingSince ??= world.GameHours;
        double elapsed = world.GameHours - r.MissingSince.Value;
        if (elapsed < 12 || (r.ActorId != 0 && LastingActors.Available && !LastingActors.Find(world, r.ActorId).IsNone))
            return false;
        // still on a party's roster off screen (by id, or by name where the id is not found): not lost, only not yet found as a party
        if (HeldSomewhere(world, r)) return false;
        // Meitou #3428 and #3408 (2026-12-22): three of six rivals were written off as "never seen again" half a day after recovering, while
        // an unloaded sector of the wilds still kept their squad. They come back with the sector, or as a party after a save and load.
        // Not for ever: one the squad never goes back to would hold a slot, so after WildWait they are let go.
        if (world.GameHours < r.Next + WildWait && KeptInTheWilds(world, r)) return false;
        r.Phase = Phase.Lost;
        LetGo(world, r);
        LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} has no party and the game no longer knows them: lost ({elapsed:0.0} h with no one to send)"));
        if (r.Told) Tell(world, $"Word on the road: nobody has seen {News(r)} in days.", $"{r.Name} was never seen again.", 0, road: true);
        return true;
    }

    // No party, or the one a save gives every wild squad: Meitou can still clear that one, and one saved on its way starts over (drafting mends both).
    static bool OfTheWilds(Platoon? party) => party is null || party.Saved?.Wild == WildKind.Sector && !WildTake.Drafted(party);

    /// <summary>
    /// A rival in a squad of the wilds has no party (or, after a load, only the one <see cref="OfTheWilds"/> tells of): on a Meitou with DraftSquad (<see cref="WildTake"/>) that squad becomes their own party,
    /// kept and sent like any other. Done as soon as they are a rival, told or not: once their sector unloads there is nobody to ask for (on the
    /// bench the squad was gone two game hours before the player was told). Null when they have no wild squad, or Meitou can't or won't.
    /// </summary>
    Platoon? FromTheWilds(World world, Rival r, CharacterCold? cold)
    {
        if (cold is null || !WildTake.Available || Population is not { } population || data is null) return null;
        if (Platoon(world, cold) is { } own && (!OfTheWilds(own) || Pursuit.AnotherModsParty(own))) return null;
        // a rival from an older save may have no lasting id yet: granted while they're in the world, as for a jailed one
        if (r.ActorId == 0) r.ActorId = LastingActors.Grant(world, r.Id);
        if (WildTake.Take(world, population, r.Id, r.ActorId) is not { } taken) return null;
        r.PlatoonId = taken.Id;
        taken.Persistent = true;
        Tag(taken, r);
        Note(r, $"taken out of the wilds into party {taken.Id} (Meitou DraftSquad)");
        return taken;
    }

    // Meitou never clears a party a mod drafted: one whose rival is dead or gone would walk the land for good, one more with every grudge. It
    // goes once nobody can see it, as its sector would have dropped it. One that holds captives stays.
    void DropDrafted(World world)
    {
        if (!WildTake.Available || Population is not { } population) return;
        foreach (var p in world.Platoons.All.Where(p => p is { Dead: false, State: PlatoonState.Unloaded } && WildTake.Drafted(p)).ToList())
        {
            if (Pursuit.ReadTag(p) is not { } tag || !tag.StartsWith(RivalTagPrefix, StringComparison.Ordinal) || Pursuit.HasCaptives(world, p) ||
                rivals.Any(r => TagOf(r) == tag && (r.Holds || r.Phase == Phase.Jailed || r.Escaping))) continue;
            if (WildTake.LetGo(world, population, p.Id)) LwMod.Log($"rivals: party {p.Id}, drafted for {tag[RivalTagPrefix.Length..]}, is let go off screen");
        }
    }

    void Pass(World world)
    {
        DropDrafted(world);
        var players = Pursuit.Players(world);
        // none in view (the first ticks after a load): Announce's distance check needs one, and its throw stopped rivals for the session
        // (from a review of the code); the whole pass waits for the next
        if (players.Count == 0) { RivalOffers.Publish([], 0); return; }
        Announce(world, players);
        NameLimbs(world);
        bool changed = wordsDirty;
        wordsDirty = false;
        foreach (var r in rivals.Where(r => r.Phase == Phase.Jailed))
        {
            Resolve(world, r);
            if (world.Characters.TryResolveNext(r.Id, out int s) && IsRival(world, r, r.Id) && world.Characters.Cold(s) is { SlaveState: 1, IsPlayer: false, Medical.Dead: false } sold &&
                !OwnSlaves.Obeys(world, sold) && LwDeeds.For(world)?.Record is { } record)
                OutlawCampsSystem.NoteSoldOn(world, record, r.Name, world.Characters.Next[s].Position);
        }
        foreach (var r in rivals)
        {
            if (r.Phase != Phase.Jailed || RecruitedPrisoner(world, r) is not { } slot) continue;
            RecordRecruitment(world, r, slot, TaggedPlatoon(world, r));
            changed = true;
        }
        foreach (var r in rivals.Where(r => r.Active))
        {
            if (BackAmongYou(world, r)) { changed = true; continue; }
            Resolve(world, r);
            bool alive = Alive(world, r, out var cold);
            r.PursuitPaused = false;
            // Slavery can overlap a cage. Keep an established grudge through that temporary
            // custody, without treating a dead slave as a survivor or tagging the captors.
            if (cold is { SlaveState: 1, Medical.Dead: false } && world.Characters.Next[r.Id.Slot].Alive)
            {
                r.Condition = "enslaved";
                if (OwnSlaves.Obeys(world, cold)) HandedOver(world, r.Id, "the squad's own slave");
                PauseHunt(world, r);
                continue;
            }
            if (!alive)
            {
                if (cold is { IsImprisoned: true, Medical.Dead: false } && world.Characters.Next[r.Id.Slot].Alive)
                {
                    if (r.ActorId == 0) r.ActorId = LastingActors.Grant(world, r.Id);
                    if (r.RecruitPortrait.Length == 0) r.RecruitPortrait = PortraitKey(cold);
                    SaveCharacterTag(world, r);
                    r.Phase = Phase.Jailed;
                    Tell(world, $"{r.Name} is in chains now.", $"{r.Name} ended up in chains.", 60);
                }
                else if (cold is null && r.Id.IsNone) { r.Phase = Phase.Lost; }
                else if (killedBySquad.Contains(r.Name))
                {
                    bool setOut = r.Phase == Phase.Hunting;
                    r.Phase = Phase.Dead;
                    Tell(world, $"{r.Name} is dead. The grudge died with them.", r.Joins && !setOut && r.Returns + r.Wins == 0
                        ? $"{r.Name} never got to come back{(r.Exile ? $" for {r.Town}" : "")}. Your squad settled the grudge." : r.Counting ? $"{r.Name} came back once too often. The count ends at {TallyRules.Items(TallyOf(r))}."
                            : $"{r.Name} came back once too often. Your squad settled the grudge.", 75, new Vector3(r.X, 0, r.Z));
                }
                else
                {
                    // died out in the world, not at the squad's hands: a quiet line, no Recap moment (seen in play: a rival dead hours after
                    // being made, by someone else, read as the squad's own deed)
                    r.Phase = Phase.Dead;
                    Tell(world, $"Word on the road: {News(r)} is dead, and not by your hand.", $"{r.Name} died out in the wastes before they could come back for the squad.", 0, road: true);
                }
                if (r.Phase == Phase.Dead) LogDeath(r, cold, "between encounters");
                changed = true;
                continue;
            }
            var party = CurrentParty(world, r, cold);
            if (r.Phase == Phase.Hunting) Turn(world, r, party);
            bool shoulder = r.Able == ProstheticRules.Able.Carried && Held(world, r) is not null;           // a friend's, not somebody's prisoner
            bool captives = party is not null && Pursuit.HasCaptives(world, party, shoulder ? r.Id : null);
            r.Condition = Condition(world, r, cold, party, captives);
            if (cold is { CarriedBy.IsNone: false } && !shoulder || captives ||
                party is not null && cold is not null && party.Faction != cold.Faction)
            {
                PauseHunt(world, r, HoldReason(cold is { CarriedBy.IsNone: false } && !shoulder, captives, party?.Faction ?? -1, cold?.Faction ?? -1,
                    f => data is not null && f >= 0 && f < data.Factions.Count ? data.Factions[f].Name : "no faction"));
                continue;
            }
            var table = world.Characters;
            if (table.TryResolveNext(r.Id, out int s))
            {
                var at = table.Next[s].Position;
                (r.X, r.Z) = (at.X, at.Z);
                if (r.Phase != Phase.Recovering && AtlasSystem.TrackPlaces && AtlasSystem.For(world) is { } atlas)
                {
                    var near = Pursuit.Nearest(players, at.X, at.Z);
                    float dx = near.X - at.X, dz = near.Z - at.Z;
                    if (dx * dx + dz * dz <= 900 * 900)
                        atlas.Locate(world, LocationKey(r), LocationIdentity(r), at.X, at.Z);
                }
            }
            if (cold is not null)
            {
                if (party is { } own) { own.Persistent = true; r.PlatoonId = own.Id; Tag(own, r); }
                // stronger for each return, applied once the character is in the world
                int before = r.Boosted;
                if (r.Phase == Phase.Hunting && world.GameHours < r.Next)
                {
                    bool late = !r.Prepared;                        // set out unseen: what they're fit for is only known now
                    PrepareForHunt(world, r, cold);
                    if (late && r.Prepared && !SetsOutFit(world, r, cold, party)) { BeginRecovery(r, world.GameHours); LetGo(world, r); changed = true; continue; }
                }
                for (; r.Boosted < r.Returns + (r.Phase == Phase.Hunting ? 1 : 0); r.Boosted++) Stronger(cold, r.Boosted, r.Arms);
                if (r.Phase == Phase.Hunting && r.Boosted > before) StoryStatuses.Returned(world, r.Id);
            }
            if (cold is not null) { Lead(world, r, cold, party); Story(world, r, cold); Reckon(world, r, cold); }
            if (r.Phase == Phase.Hunting && world.GameHours < r.Next && MakePeace(world, r, cold, party)) { changed = true; continue; }
            if (OfTheWilds(party)) party = FromTheWilds(world, r, cold) ?? party;
            // seen in play (2026-12-04, Pike Twice-Born): a rival who crawled off kept their own wandering party for the two days of recovery,
            // the squad teleported away, the engine cleared the unloaded party, and the hunt began with nobody to send. The party is kept
            // through recovery and the hunt that follows, found by the rival's tag once it is off screen.
            if (r.Phase == Phase.Recovering && party is { Dead: false } resting)
            {
                r.PlatoonId = resting.Id;
                PlatoonRetention.Track(world, resting, TagOf(r), PlatoonRetention.Kind.Rival, double.NegativeInfinity, r.Next + 96, r);
            }
            if (r.Phase == Phase.Recovering && r.Escaping && !r.Away) GetAway(world, r, cold, party, players);
            if (r.Told) Reported(world, r, fresh: false);
            if (cold is not null || party is not null) r.MissingSince = null;
            // a rival from an older save may have no lasting id yet. In a squad of the wilds they get one while they are in the world: out of it
            // nothing else tells them apart when Meitou asks whether that squad may go (PlatoonRetention.KeepWild) or a sector keeps it
            if (r.ActorId == 0 && cold is not null && party is null && PlatoonRetention.AsksForWildSquads) r.ActorId = LastingActors.Grant(world, r.Id);
            if (HoldOffer(world, r, cold)) continue;
            if (GivesUp(world, r, cold)) { changed = true; continue; }
            // grizz (Discord, 2026-12-18): an escaped slave lies low (the engine makes one an ex-slave after 12 hours) rather than setting
            // out across the wastes in irons; the hunt waits until they are no longer on the run
            if (r.Phase == Phase.Recovering && world.GameHours >= r.Next && r.Condition == "on the run")
            {
                r.Next = world.GameHours + 1;
                Note(r, "lying low: an escaped slave on the run");
                continue;
            }
            // #2842: the recovery deadline alone is no evidence anyone has set out.
            if (r.Phase == Phase.Recovering && world.GameHours >= r.Next && cold is null && party is null)
            {
                r.PlatoonId = -1; // a stale ID may now belong to another party
                // seen in play (2026-12-20): the deadline passed with no line in the log and the F10 row still "back in 0.0 days"
                Note(r, $"recovered, but off screen with no party to send: sets out once they are in the world again ({(KeptInTheWilds(world, r)
                    ? "their squad is kept by an unloaded sector of the wilds" : RosterCensus(world, r))})");
                changed |= MissingExpired(world, r);
                continue;
            }
            if (r.Phase == Phase.Recovering && r.Quit != Quit.Due && world.GameHours >= r.Next && ComposerLink.MaySend(world, PartyClaims.Rival(r.Name),
                new("rival", "rival:" + r.Name, BeatRules.Rival(r.Returns, r.Wins, r.Counting), 96)))
            {
                lost.Remove(r.Slot);
                together.Remove(r.Slot);
                waitingForMen.Remove(r.Slot);
                onScreen.Remove(r.Slot);
                waitTold.Remove(r.Slot);
                heldUpTold.Remove(r.Slot);
                // after a load a party that hasn't come up yet is still as the save has it (review 2026-12-31)
                if ((cold ?? party?.Stored?.Members.Select(m => m.Cold).FirstOrDefault(c => MatchesRoster(r, c)) ??
                    (party?.Saved?.Members.FirstOrDefault(m => MatchesSaved(world, r, m)) is { } kept ? LastingActors.SavedCold(kept) : null)) is not { Medical: not null } fit)
                    SetsOutUnseen(world, r);
                else if (!SetsOutFit(world, r, fit, party))
                {
                    changed = true;
                    continue;
                }
                (r.LaidUp, r.DownAt) = (0, null);
                r.Exposed = r.RoadShielded = false;            // a new hunt: shielded on the road until the squad strikes (Rivals.Road.cs)
                r.Phase = Phase.Hunting;
                r.Spotted = false;
                MakeUpTheirMind(world, r);
                FetchLimb(world, r);
                // gives up the trail after four days, or the walk to the squad and two days more: at walking pace (2.5 m/s, 275 m a game
                // hour) four days reach only 26 km, and a rival who set out from across the map gave up on the road
                var near = Pursuit.Nearest(players, r.X, r.Z);
                r.Next = world.GameHours + HuntHours(MathF.Sqrt((near.X - r.X) * (near.X - r.X) + (near.Z - r.Z) * (near.Z - r.Z)) / 10);
                string origin = "unresolved";
                // one who lost a leg comes back on a prosthetic, never crawling after the squad for days; what kind, and whether a lost
                // arm is restored too, depends on what their people can afford (ProstheticRules)
                (bool Leg, bool Arm, ProstheticRules.Tier Tier) mended = default;
                if (cold is not null) { origin = "loaded"; mended = PrepareForHunt(world, r, cold); }
                else if (party?.Stored is { } stored &&
                    stored.Members.Select(m => m.Cold).FirstOrDefault(c => MatchesRoster(r, c)) is { } offscreen)
                {
                    origin = "stored";
                    mended = PrepareForHunt(world, r, offscreen, origin);
                }
                Turn(world, r, party);
                if (party is not null) LeaveTheMaimed(r, party);
                string men = !Hire(world, r, players) && r.Friends is null ? "" : r.Able == ProstheticRules.Able.Carried ? ", carried by friends who'll do the fighting" : r.Friends is not null ? ", with friends to do the fighting" : $", with {GangName(r)} in tow";
                if (men.Length == 0 && r.Returns > 0) men = ", and tougher than last time";
                Reported(world, r, fresh: true);   // word on the road says where they set out from
                string arrives = ProstheticRules.Arrival(mended.Tier, mended.Leg, mended.Arm);
                if (r.Able == ProstheticRules.Able.NoLegs)
                    Tell(world, $"Word on the road: {News(r)} can't walk any more, and has sent friends after {(RivalRules.HasEpithet(r.Name) ? "your squad" : "you")}.",
                        $"{r.Name} sent friends after the squad.", 0, road: true);
                else Tell(world, (r.Mind == Mind.Grateful, RivalRules.HasEpithet(r.Name)) switch      // one who has let it go isn't hunting anybody: true, and it keeps what they come to say
                    {
                        (true, true) => $"Word on the road: {News(r)} is looking for your squad{arrives}{men}.", (true, false) => $"Word on the road: {News(r)} is looking for you{arrives}{men}.",
                        (_, true) => $"Word on the road: {News(r)} is hunting your squad{arrives}{men}.", _ => $"Word on the road: {News(r)} is hunting you{arrives}{men}.",
                    },
                    r.Returns > 0 ? $"{r.Name} came looking for the squad again." : $"{r.Name} came looking for the squad.", 0, road: true);
                LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} is hunting the squad (return {r.Returns + 1}); actor {origin}, recovery {(r.Prepared ? "complete" : "pending")}, pursuit pending, gives up in {r.Next - world.GameHours:0} h, tick {world.Tick}"));
            }
            else if (r.Phase == Phase.Hunting)
            {
                LieLow(world, r);
                if (world.GameHours >= r.Next)
                {
                    BeginRecovery(r, world.GameHours + 48);
                    LetGo(world, r);
                    LwMod.Log($"rivals: {r.Name} lost the squad's trail");
                    Tell(world, $"Word on the road: {News(r)} lost your {(RivalRules.HasEpithet(r.Name) ? "squad's " : "")}trail. They'll try again.", $"{r.Name} lost the squad's trail.", 0, road: true);
                    continue;
                }
                var p = party;
                string tag = TagOf(r);
                r.PlatoonId = p?.Id ?? -1;
                lost[r.Slot] = p is null && !table.TryResolveNext(r.Id, out _);
                if (!lost[r.Slot] || cold is not null) r.MissingSince = null;
                else if (MissingExpired(world, r)) { changed = true; continue; }
                var steering = Pursuit.Steering.None;
                keptBack.Remove(r.Slot);
                if (r.Able == ProstheticRules.Able.NoLegs)            // the friends go, not they
                {
                    if (p is { Dead: false }) { p.Persistent = true; Tag(p, r, tag); PlatoonRetention.Track(world, p, tag, PlatoonRetention.Kind.Rival, double.NegativeInfinity, r.Next, r); }
                    continue;
                }
                if (players.Count > 0 && p is { Dead: false })
                {
                    p.Persistent = true;
                    Tag(p, r, tag);
                    PlatoonRetention.Track(world, p, tag, PlatoonRetention.Kind.Rival, double.NegativeInfinity, r.Next, r);
                    var (faction, tier, arm, leg) = Fitted(cold);
                    // Bric3d (Discord, 2026-12-14): rivals marched into the city after the squad and the gate guards cut them down, going for
                    // the one member in town while others worked the mines outside. A hunting rival goes for squad members outside any town;
                    // with all of them in a town it waits outside it, like bounty crews, and comes on once someone leaves
                    Func<float, float, bool>? inTown = data is null ? null : (x, z) => HuntersSystem.TownAround(data, [(x, z)]) is not null;
                    var prey = inTown is null ? players : players.Where(pl => !inTown(pl.X, pl.Z)).ToList();
                    if (prey.Count == 0 && HuntersSystem.TownAround(data!, players) is { } town)
                    {
                        float waitAt = Pursuit.WaitRadius(world, data!, p, town.Radius, town.Node, out bool siege);
                        Pursuit.WaitOutside(world, p, town.Centre, waitAt, approach: true);
                        // Meitou #3210's log (de): "waiting outside The Hub" was told on the tick the hunt began, with the rival 11 km off on the
                        // road. Waiting starts, and is told, once they are at the town's edge; on the way the log says where they are headed.
                        if (Vector2.Distance(town.Centre, new Vector2(p.Position.X, p.Position.Y)) <= waitAt + Pursuit.EdgeBand)
                        {
                            if (waitingOutside.Add(r.Slot))
                                LwMod.Log($"rivals: {r.Name} is waiting outside {town.Name} for the squad{(siege ? ", clear of the siege" : "")}");
                            if (waitTold.Add(r.Slot)) Tell(world, $"Word on the road: {News(r)} is waiting outside {town.Name} for {(RivalRules.HasEpithet(r.Name) ? "your squad" : "you")}.", null, 0, road: true);
                        }
                        else if (headingFor.Add(r.Slot))
                            LwMod.Log($"rivals: {r.Name} is heading for {town.Name}, where the squad is, to wait outside");
                    }
                    else
                    {
                        if (waitingOutside.Remove(r.Slot)) LwMod.Log($"rivals: {r.Name} comes on again: the squad is out of town");
                        headingFor.Remove(r.Slot);
                        steering = WaitsForMen(world, r, p, prey) ? Pursuit.Steering.Road : Pursuit.Steer(world, p, prey, ProstheticRules.Watches(r.Able) ? null : CountGreeting(r) ?? BarkLines.Rival(r.Grudge, r.Returns, r.Wins, r.Slot + r.Returns, faction, tier, arm, leg, r.Defeats > 0 || r.Let != LetBe.None), r.Name, rivalCue: true, inTown, r.Id, ProstheticRules.Watches(r.Able));
                        if (ProstheticRules.Watches(r.Able) && cold is not null && p.State == PlatoonState.Loaded) HangBack(world, r);
                    }
                    if (!table.TryResolveNext(r.Id, out _)) (r.X, r.Z) = (p.Position.X, p.Position.Y);   // off screen: where the stand-in is
                    onScreen[r.Slot] = p.State == PlatoonState.Loaded;
                }
                // seen in play (2026-12-20, Merrow the Unbowed): a rival from a squad of the wilds has no party of their own (Meitou keeps
                // those squads in the sector's list, not as a party), so nothing steered them: they stood with their crew, fought a passing
                // Tech Hunter, and the F10 row said "off screen" two metres from the squad. In the world, they are sent at the nearest squad
                // member outside a town; off screen they can only wait for the squad to come near.
                else if (players.Count > 0 && p is null && cold is not null && table.TryResolveNext(r.Id, out int here))
                {
                    onScreen[r.Slot] = true;
                    Func<float, float, bool>? inTown = data is null ? null : (x, z) => HuntersSystem.TownAround(data, [(x, z)]) is not null;
                    if (ProstheticRules.Watches(r.Able)) HangBack(world, r);
                    else steering = SendAtSquad(world, r, here, inTown);
                }
                if (r.ReportedSteering is null || r.ReportedSteering == Pursuit.Steering.None && steering != Pursuit.Steering.None)
                {
                    r.ReportedSteering = steering;
                    string order = steering != Pursuit.Steering.None ? steering.ToString()
                        : p is null ? cold is not null ? "none yet: no party of their own" : "waiting for a verified party" : "no order issued";
                    LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} return {r.Returns + 1}; pursuit {order}, party {p?.Id ?? -1}, tick {world.Tick}"));
                }
            }
        }
        foreach (var r in rivals.Where(r => r.Phase == Phase.Settled).ToList()) SeeOff(world, r, players);
        HiredHands(world, players);
        if (changed) Words(world);
        if (rivals.Any(r => r.Active && r.Phase == Phase.Hunting) && (int)world.GameHours != loggedHour)   // once a game hour, for play logs
        {
            loggedHour = (int)world.GameHours;
            LwMod.Log($"rivals: {Summary()}");
        }
        RivalryLink.Keep(world, "rival:", rivals.Where(r => r.Active && r.Phase == Phase.Hunting).Select(r => PartyClaims.Rival(r.Name)).ToList());
        PublishOffers(world);
    }

    // ---- helpers ----

    /// <summary>A hunt's time doesn't run while they lie out cold: one beaten down on the road woke to find they had "lost the squad's trail" with the
    /// squad in sight. Two days of it at most, so nobody holds the hunt for good.</summary>
    void LieLow(World world, Rival r)
    {
        double now = world.GameHours;
        bool down = world.Characters.TryResolveNext(r.Id, out int s) && world.Characters.Cold(s) is { Medical: { Dead: false, Incapacitated: true } };
        if (down && r.DownAt is { } since && now > since && r.LaidUp < LaidUpMost)
        {
            double more = Math.Min(now - since, LaidUpMost - r.LaidUp);
            if (r.LaidUp == 0) LwMod.Log($"rivals: {r.Name} is out cold on the hunt: its time waits for them");
            (r.LaidUp, r.Next) = (r.LaidUp + more, r.Next + more);
        }
        r.DownAt = down ? now : null;
    }

    internal const double LaidUpMost = 48;

    /// <summary>What the speaker is to the squad (the dialogue condition, meitou_target.py RIVAL_SELF_CODE): 0 nobody, 1 a rival who has called it
    /// square, 2 one who has given up, 3 one with the grudge still on, 4 one of a party sent after the squad. Only reads.</summary>
    internal static int StandingOf(World world, CharacterId who)
    {
        if (!world.Characters.TryResolveNext(who, out int s) || world.Characters.Cold(s) is not { IsPlayer: false, Animal: null } cold) return 0;
        ulong identity = LastingActors.Of(cold);
        var system = For(world);
        foreach (var r in system?.rivals ?? [])
        {
            if (!(r.ActorId != 0 ? r.ActorId == identity : r.Id == who && system!.LegacyMatch(r, cold))) continue;
            if (r.OfferUntil > world.GameHours || cold.SlaveState == 1) return 0;     // in irons there's no "when I come for you"; asking to join: their own words stand
            if (r.Phase == Phase.Settled) return r.Turned ? 0 : r.Quit == Quit.Gone ? 2 : 1;
            if (r.Holds) return r.Mind == Mind.Grateful && r.Phase == Phase.Hunting ? 1 : r.Quit == Quit.Due ? 2 : 3;
        }
        return cold.SquadId >= 0 && Pursuit.HuntsPlayer(world, cold.SquadId) ? 4 : 0;
    }

    static readonly string[] Firsts = ["Hollin", "Varro", "Tesk", "Mara", "Joss", "Brenn", "Kesh", "Orla", "Dace", "Rook", "Sabine", "Tamsin", "Corrick",
        "Ivo", "Wren", "Garra", "Nell", "Fitch", "Holt", "Senna", "Arlo", "Bex", "Callum", "Dunn", "Esk", "Faro", "Grist", "Hask", "Jory", "Kell",
        "Lorne", "Mabb", "Nyla", "Oswin", "Pell", "Quill", "Rusk", "Sorrel", "Tobin", "Ulla", "Vance", "Wick", "Yara", "Zeb", "Brack", "Cass",
        "Doyle", "Edda", "Flint", "Gage", "Hettie", "Iver", "Jessop", "Kirra", "Lusk", "Merrow", "Nash", "Odo", "Pike", "Rhea"];

    bool lastNamed;

    /// <summary>
    /// What a new rival goes by: a plain name (their own if they have one, else one from the pool), or now and then the name people gave them.
    /// <paramref name="plain"/> is false where the game has no lasting ids: a rival is then found again by name alone, so it has to be theirs only.
    /// </summary>
    string RivalName(World world, CharacterCold c, string epithet, bool plain)
    {
        var others = OthersNames(world, c);
        string first = FirstName(world, c, others);
        bool own = lastNamed && FirstWord(c.Name) == first;
        bool unique = !usedFirstNames.Contains(first) && !others.Contains(first);
        usedFirstNames.Add(first);
        bool big = (ulong)SquadRecord.StableHash($"{world.Seed}:{c.Name}:{c.RecordId}:{made}:big name") % 100 < RivalRules.BigNames;
        return plain && unique && !big ? own ? c.Name : first : $"{first} {epithet}";
    }

    HashSet<string>? uniqueNames;

    /// <summary>Every word in the name of someone unique (Hask Morrow, Mara Tull) or of the squad's own: a rival called just that would be
    /// taken for them, in the Atlas and in History as well as by the player.</summary>
    HashSet<string> OthersNames(World world, CharacterCold rival)
    {
        uniqueNames ??= data is null ? [] : data.Db.OfType(FcsRecordType.Character).Where(x => x.GetBool("unique")).SelectMany(x => Parts(x.Name))
            .ToHashSet(StringComparer.Ordinal);
        var all = new HashSet<string>(uniqueNames, StringComparer.Ordinal);
        var table = world.Characters;
        for (int s = 0; s < table.Next.Length; s++)
            if (table.Next[s].Alive && table.Cold(s) is { IsPlayer: true } mate && !ReferenceEquals(mate, rival)) all.UnionWith(Parts(mate.Name));
        if (LwDeeds.For(world) is { } deeds) foreach (string mate in deeds.Record.Members.Keys) all.UnionWith(Parts(mate));
        return all;

        static string[] Parts(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    string FirstName(World world, CharacterCold c, HashSet<string> others)
    {
        // Prefer the character's own name, then the seeded pool. A name stays reserved when its rival leaves the slot.
        bool named = data?.Db.Find(c.RecordId) is { } rec && rec.GetBool("named") && c.Name != rec.Name;   // one the game drew no name for is still "Traveller"
        lastNamed = named;
        string? ownName = named ? FirstWord(c.Name) : null;
        if (ownName is not null && !usedFirstNames.Contains(ownName)) return ownName;
        int start = (int)((ulong)SquadRecord.StableHash($"{world.Seed}:{c.Name}:{c.RecordId}:{made}") % (ulong)Firsts.Length);
        foreach (bool strict in new[] { true, false })
            for (int i = 0; i < Firsts.Length; i++)
            {
                string f = Firsts[(start + i) % Firsts.Length];
                if (!usedFirstNames.Contains(f) && !(strict && others.Contains(f))) return f;
            }
        return ownName ?? Firsts[start];
    }

    static string? FirstWord(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    /// <summary>
    /// A rival who lost limbs comes back with what their people can afford (ProstheticRules: a shoddy Economy Leg for the poor, once each; a standard
    /// leg and arm for the middling; a high-grade Skeleton leg and arm for the wealthy), fitted as Meitou fits the prosthetics an NPC spawns
    /// with: the item in the limb's section and on the part. A limb already replaced is left alone. Says what was fitted.
    /// </summary>
    (bool Leg, bool Arm, ProstheticRules.Tier Tier) Mend(CharacterCold c, Rival r)
    {
        var tier = ProstheticRules.Of(data is not null && c.Faction >= 0 && c.Faction < data.Factions.Count ? data.Factions[c.Faction].Name : null);
        if (data is null || c.Medical is not { } med || c.Inventory is not { } inv) return (false, false, tier);
        bool leg = false, arm = false;
        try
        {
            string? faction = FactionOf(c);
            foreach (var part in med.Parts.ToList())
            {
                if (part.Limb != LimbState.Stump || part.Replacement is not null) continue;
                if (part.Template.Type is not (BodyPartType.Leg or BodyPartType.Arm)) continue;
                int slot = part.Template.LimbSlot;
                if (ProstheticRules.Limb(tier, slot, faction, r.LimbsHad) is not { } pick || data.Items.Limb(pick.Record) is not { } limb
                    || data.Items.Create(pick.Record) is not { } item) continue;
                item.Level = pick.Level;
                if (!med.FitReplacement(limb, item)) continue;
                (item.Section, item.X, item.Y) = (Meitou.Data.Gameplay.Bodies.LimbReplacement.SlotOf(slot), 0, 0);
                inv.Items.Add(item);
                r.LimbsHad |= (byte)(1 << slot);
                if (part.Template.Type == BodyPartType.Leg) leg = true; else arm = true;
            }
        }
        catch (Exception e) { LwMod.Log($"rivals: could not fit a limb ({e.GetBaseException().Message})"); }
        return (leg, arm, tier);
    }

    /// <summary>The rival's faction, what it can afford, and whether an arm and a leg have been replaced (for what they say).</summary>
    (string? Faction, ProstheticRules.Tier Tier, bool Arm, bool Leg) Fitted(CharacterCold? c)
    {
        string? faction = c is not null && data is not null && c.Faction >= 0 && c.Faction < data.Factions.Count ? data.Factions[c.Faction].Name : null;
        bool arm = false, leg = false;
        if (c?.Medical is { } med)
            foreach (var part in med.Parts)
            {
                if (part.Replacement is null) continue;
                if (part.Template.Type == BodyPartType.Arm) arm = true;
                else if (part.Template.Type == BodyPartType.Leg) leg = true;
            }
        return (faction, ProstheticRules.Of(faction), arm, leg);
    }

    static int Spread(string key, long n, int range) => (int)((ulong)SquadRecord.StableHash(key + "#" + n) % (ulong)Math.Max(1, range));

    /// <summary>A little stronger each time they come back: the fighting stats, up to 95.</summary>
    static void Stronger(CharacterCold c, int returns, float arms = 1)
    {
        if (c.Stats is not { } st) return;
        float add = 5 + 3 * returns;
        // the skill with what they fight with, and dexterity, stayed where they were: Jame never noticed them getting stronger (Discord, 2026-12-30)
        var skill = c.Medical is { } med && !med.ArmWorks(left: false) ? StatsEnumerated.MartialArts : Skilled(c);
        foreach (var k in new[] { StatsEnumerated.Strength, StatsEnumerated.Toughness, StatsEnumerated.MeleeAttack, StatsEnumerated.MeleeDefence, StatsEnumerated.Dodge, StatsEnumerated.Dexterity, skill })
            st[k] = Math.Max(st[k], Math.Min(95, st[k] + (k is StatsEnumerated.Toughness or StatsEnumerated.Dodge || k == skill && skill != StatsEnumerated.MartialArts ? add : add / arms)));   // so that what counts of it, an arm short, is as much
    }

    const string RivalTagPrefix = "lw:rival:";

    /// <summary>Whether <paramref name="party"/> is marked as some rival's.</summary>
    internal static bool IsARivals(Platoon party) => Pursuit.ReadTag(party)?.StartsWith(RivalTagPrefix, StringComparison.Ordinal) == true;

    /// <summary>Whether a rival is out hunting the squad with <paramref name="party"/>.</summary>
    internal bool HuntsWith(Platoon party) => Pursuit.ReadTag(party) is { } tag && rivals.Any(r => r.Phase == Phase.Hunting && TagOf(r) == tag);
    static string TagOf(Rival r) => RivalTagPrefix + r.Name;

    internal void LimbObserved(World world, CharacterId id, string kind)
    {
        if (!PlaytestLog.Enabled) return;
        foreach (var rival in rivals)
        {
            if (!rival.Active || !IsRival(world, rival, id) || rival.ActorId == 0 && rival.Id != id) continue;
            PlaytestLog.Event(world, "rival", TagOf(rival), "limb lost", kind);
            return;
        }
    }

    internal void ForgetCharacter(CharacterId id)
    {
        hurt.Remove(id);
        unkeyedKillers.Remove(id);
        foreach (var rival in rivals)
            if (rival.Id == id) rival.Id = CharacterId.None;

        RivalOffers.Forget(id, offerWorld);
    }

    internal void OutsideDeath(World world, CharacterId victim, CharacterCold cold, Vector3 at, int killerFaction)
    {
        ulong identity = LastingActors.Of(cold);
        var rival = rivals.FirstOrDefault(r => r.Active &&
            (r.ActorId != 0 ? r.ActorId == identity : r.Id == victim && LegacyMatch(r, cold)));
        if (rival is null || LwDeeds.For(world) is not { } deeds) return;

        LogDeath(rival, cold, "another party");
        rival.Phase = Phase.Dead;
        (rival.X, rival.Z) = (at.X, at.Z);
        string faction = deeds.FactionName(killerFaction);
        string? town = deeds.TownAt(at).Town;
        string description = $"{rival.Name} was killed{(faction.Length > 0 ? $" by {faction}" : " in a fight")}{(town is not null ? $" near {town}" : "")}.";
        deeds.Record.Note(description, world.GameHours, town ?? "the wastes");
        if (LwMod.Settings.RoadAlerts) deeds.Pending.Add("Word on the road: " + description);
        PlaytestLog.Event(world, "rival", TagOf(rival), "killed by another party", faction);
        wordsDirty = true;
    }

    internal bool PartyRemoved(World world, Platoon party, string tag, string reason, int winner)
    {
        var r = rivals.FirstOrDefault(r => r.Active && TagOf(r) == tag);
        if (r is null) return false;
        if (r.PlatoonId == party.Id)
        {
            r.PlatoonId = -1;
            onScreen.Remove(r.Slot);
        }
        if (!PlatoonFates.KilledByOthers(reason) || r.ActorId == 0 || party.State != PlatoonState.Unloaded ||
            !LastingActors.Find(world, r.ActorId).IsNone) return true;

        // A tag identifies a party, which the rival could have left. Require the lasting ID in the party's roster.
        bool present = party.Stored is { } stored
            ? stored.Members.Any(m => LastingActors.Of(m.Cold) == r.ActorId)
            : party.Saved?.Members.Any(m => !m.Gone && LastingActors.OfSaved(world, m) == r.ActorId) == true;
        if (!present) return true;

        LogDeath(r, null, $"off screen, {reason}");
        r.Phase = Phase.Dead;
        (r.X, r.Z) = (party.Position.X, party.Position.Y);
        var at = new Vector3(r.X, 0, r.Z);
        string? town = data?.TownAt(at) is >= 0 and var site && site < data.Sites.Count ? data.Sites[site].Town.Name : null;
        string? faction = winner >= 0 && world.Platoons.Find(winner) is { Faction: >= 0 and var by } && data is not null && by < data.Factions.Count
            ? data.Factions[by].Name : null;
        string description = $"{r.Name} was killed{(string.IsNullOrEmpty(faction) ? " in a fight" : $" by {faction}")}{(town is null ? " on the road" : $" near {town}")}.";
        world.PostRoadAlert($"Word on the road: {description} The road finished them first.");
        LwDeeds.For(world)?.Record.Note(description, world.GameHours, town ?? "the road");
        PlaytestLog.Event(world, "rival", tag, "killed off screen", faction ?? "");
        Words(world);
        return true;
    }

    /// <summary>Marks the known actor's platoon, preserving other TWR roles and foreign marks.</summary>
    static void Tag(Platoon p, Rival r, string? tag = null)
    {
        string? old = Pursuit.ReadTag(p);
        if (Pursuit.IsTwrTag(old) && !old!.StartsWith(RivalTagPrefix, StringComparison.Ordinal)) return;
        Pursuit.Mark(p, tag ?? TagOf(r));
    }

    /// <summary>The rival's platoon found by its saved tag, or null if absent or ambiguous.</summary>
    static Platoon? TaggedPlatoon(World world, Rival r)
    {
        if (!Pursuit.HasTags) return null;
        string tag = TagOf(r);
        Platoon? found = null;
        foreach (var p in world.Platoons.All)
        {
            if (p is not { Dead: false } || Pursuit.ReadTag(p) != tag) continue;
            if (found is not null) return null;
            found = p;
        }
        return found;
    }

    static Platoon? Platoon(World world, CharacterCold c)
    {
        if (c.SquadId < 0) return null;
        foreach (var p in world.Platoons.All)
            if (p is not null && !p.Dead && p.SquadId == c.SquadId) return p;
        return null;
    }

    /// <summary>A known actor uses its engine identity, even when another character has the same name.</summary>
    void Resolve(World world, Rival r)
    {
        var table = world.Characters;
        if (r.ActorId == 0 && !r.CheckedCharacterTag && OwnedCharacterTags.Preview)
        {
            r.CheckedCharacterTag = true;
            r.ActorId = OwnedCharacterTags.FindRole(world, OwnedCharacterTags.Rival, CharacterTag(r));
            r.TaggedActorId = r.ActorId;
        }
        if (r.ActorId != 0 && LastingActors.Available)
        {
            r.Id = LastingActors.Find(world, r.ActorId);
            if (!IsRival(world, r, r.Id)) r.Id = CharacterId.None;
            else SaveCharacterTag(world, r);
            return;
        }
        if (IsRival(world, r, r.Id)) return;

        CharacterId found = CharacterId.None;
        bool ambiguous = false;
        var party = TaggedPlatoon(world, r);
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { } cold || !LegacyMatch(r, cold)) continue;
            var candidate = table.IdOf(slot);
            if (party is { State: PlatoonState.Loaded, SquadId: >= 0 } && cold.SquadId == party.SquadId &&
                world.Squads.Find(party.SquadId) is { Leader: var leader } && leader == candidate)
            {
                r.Id = candidate;
                r.ActorId = LastingActors.Grant(world, candidate);
                SaveCharacterTag(world, r);
                BindRecruitment(r, cold);
                return;
            }
            if (!found.IsNone) ambiguous = true;
            found = candidate;
        }
        r.Id = ambiguous ? CharacterId.None : found;
    }

    static string CharacterTag(Rival rival) => FormattableString.Invariant($"{rival.Slot}:{rival.Made:R}:{rival.Name}");

    static void SaveCharacterTag(World world, Rival rival)
    {
        if (rival.ActorId != 0 && rival.TaggedActorId != rival.ActorId && OwnedCharacterTags.Preview &&
            OwnedCharacterTags.MarkRole(world, rival.Id, OwnedCharacterTags.Rival, CharacterTag(rival)))
            rival.TaggedActorId = rival.ActorId;
    }

    bool IsRival(World world, Rival r, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: false } cold &&
        (r.ActorId != 0 && LastingActors.Available ? LastingActors.Of(cold) == r.ActorId : LegacyMatch(r, cold));

    bool LegacyMatch(Rival r, CharacterCold cold) => !cold.IsPlayer && cold.Animal is null && cold.Name == r.Name &&
        (data is null || r.Faction == FactionOf(cold) || (r.Faction == "no faction" && FactionOf(cold).Length == 0)) &&
        (r.RecruitPortrait.Length == 0 || r.RecruitPortrait == PortraitKey(cold));

    static bool Alive(World world, Rival r, out CharacterCold? cold)
    {
        cold = null;
        var table = world.Characters;
        if (r.Id.IsNone || !table.TryResolveNext(r.Id, out int s)) return r.Id.IsNone;   // not loaded: assume alive (off screen)
        cold = table.Cold(s);
        return cold is { Medical.Dead: false, IsImprisoned: false } && table.Next[s].Alive;
    }

    static void Tell(World world, string post, string? history, int recap, Vector3? at = null, bool road = false)
    {
        if (road) world.PostRoadAlert(post, keep: history is null);
        else if (LwMod.Settings.RivalAlerts) world.PostShown(post);
        LwMod.Log("rivals: " + post);
        if (history is not null && LwDeeds.For(world) is { } deeds) deeds.Record.Note(history);
        if (recap > 0) RecapLink.Moment(history ?? post, Place(world, at), recap, at);   // with a place, Recap can take a picture of it
    }

    static string Place(World world, Vector3? at) =>
        at is { } p && LwDeeds.For(world)?.TownAt(p) is ({ } town, _) ? town : "the wastes";

    // ---- talk and the Atlas ----

    /// <summary>What a town speaker's rival condition sees: 0 no rival in that slot (or too far), 1 a rival about, 2 one that has beaten the squad,
    /// 3 one the squad fought within the day, which nobody has heard of yet: "Did Iver find you yet?" (Bric3d and the owner, 2026-12-30).</summary>
    public int SlotValue(World world, int slot, CharacterId speaker)
    {
        var r = rivals.FirstOrDefault(x => x.Slot == slot && x.Active);
        if (r is null || !world.Characters.TryResolveNext(speaker, out int s)) return 0;
        var at = world.Characters.Next[s].Position;
        float dx = at.X - r.X, dz = at.Z - r.Z;
        if (!CampRules.InReach(MathF.Sqrt(dx * dx + dz * dz), (int)TalkKm)) return 0;
        if (StandingOf(world, speaker) != 0) return 0;                     // nobody asks whether they've found you themselves
        if (world.GameHours - Math.Max(r.LastCounted, r.LastStruck) < 24) return 3;
        return r.Wins > 0 ? 2 : 1;
    }

    public static List<string> Tokens = [];

    /// <summary>Puts each slot's rival name into its word swap (LWRIVAL_k), so the town lines name them.</summary>
    void Words(World world)
    {
        if (data is null) return;
        for (int k = 0; k < Tokens.Count; k++)
        {
            var r = rivals.FirstOrDefault(x => x.Slot == k && x.Active);
            WordSwap.Set(data, Tokens[k], r?.Name ?? "someone");
        }
    }

    internal CharacterId? AtlasPortrait(World world, string name)
    {
        ulong actor = 0;
        foreach (var rival in rivals)
        {
            if (!rival.Told || rival.Name != name) continue;
            if (actor != 0 || rival.Phase == Phase.Dead || rival.ActorId == 0) return null;
            actor = rival.ActorId;
        }
        return actor == 0 ? null : AtlasLiveFaces.Living(world, LastingActors.Find(world, actor));
    }

    const int StoryLines = 10;

    /// <summary>The Atlas's rivals: (name, the list line, the page).</summary>
    public IEnumerable<(string Name, string Row, List<string> Page)> AtlasRows() => AtlasRows(null, 0);

    internal IEnumerable<(string Name, string Row, List<string> Page)> AtlasRows(AtlasBook? locations, double now, SquadRecord? record = null)
    {
        foreach (var r in rivals.Where(x => x.Told).OrderBy(x => x.Made))
        {
            string state = r.Phase switch
            {
                Phase.Hunting => "out looking for your squad", Phase.Recovering => "licking their wounds", Phase.Dead => "dead",
                Phase.Jailed => "in chains", Phase.Recruited => "joined your squad", Phase.Settled => r.Quit == Quit.Gone ? "had enough of your squad" : "square with your squad", _ => "not seen in a long while",
            };
            if (r.Phase == Phase.Recovering && r.Condition is not null) state = r.Condition;
            bool unknown = locations is not null && WhereaboutsUnknown(r);
            var page = new List<string>
            {
                $"-- {r.Name}, a rival --",
                $"{Once(r)} {char.ToUpperInvariant(r.Grudge[0])}{r.Grudge[1..]}{(r.By.Length > 0 ? $" ({r.By})" : "")}, day {GameDay.FromHours(r.Made)}.",
                $"{char.ToUpperInvariant(state[0])}{state[1..]}.",
            };
            if (r.Phase == Phase.Hunting && r.Condition == "on the run")
            {
                page.Add("On the run.");
                state += ", on the run";
            }
            if (unknown)
            {
                state += ", " + UiLanguage.Text("whereabouts unknown");
                page.Add("Whereabouts unknown.");
            }
            if (locations?.Position(LocationKey(r), LocationIdentity(r)) is { } place)
                page.Add(place.Line(now));
            if (r.Returns > 0) page.Add(r.Returns == 1 ? "Has come back for your squad once and got away." : $"Has come back for your squad {r.Returns} times and got away each time.");
            if (r.Wins > 0) page.Add(r.Wins == 1 ? "Has beaten your squad once, and tells everyone." : $"Has beaten your squad {r.Wins} times, and tells everyone.");
            if (r.Active) page.Add("Stronger each time they come back.");
            if (record?.StoryOf(r.Name, r.Made, StoryLines) is { Count: > 0 } story)
            {
                page.Add("");
                page.Add("-- The story so far --");
                page.AddRange(story);
            }
            yield return (r.Name, $"{r.Name} ({state})", page);
        }
    }

    // a recovering rival has gone to ground: the map and Atlas keep only where the fight was, so the squad can't walk straight over and
    // finish them (the player's request, 2026-12-04); the F10 row still gives the real distance
    bool WhereaboutsUnknown(Rival r) => r.Phase is Phase.Lost or Phase.Recovering ||
        (r.Phase == Phase.Hunting && lost.GetValueOrDefault(r.Slot));

    /// <summary>
    /// A told rival the squad hasn't seen since gets a reported place (seen in the by play test: Orla, made before the map fix, hunted the squad
    /// for game hours with no mark). Only when there is none yet, or <paramref name="fresh"/> news (the hunt starting) replaces a report;
    /// a real sighting is never overwritten by a report.
    /// </summary>
    static void Reported(World world, Rival r, bool fresh)
    {
        if (!AtlasSystem.TrackPlaces || AtlasSystem.For(world) is not { } atlas) return;
        var known = atlas.Locations.Position(LocationKey(r), LocationIdentity(r));
        if (known is not null && (!fresh || !known.Reported)) return;
        atlas.Locate(world, LocationKey(r), LocationIdentity(r), r.X, r.Z, reportedTown: "");
    }

    /// <summary>A rival who stops hunting stops following the squad (the hunt's follow contract would otherwise run its 24 hours).</summary>
    static void LetGo(World world, Rival r)
    {
        if (r.PlatoonId >= 0 && world.Platoons.Find(r.PlatoonId) is { Dead: false } p) Pursuit.StopRival(world, p);
    }

    static string LocationKey(Rival r) => $"rival:{r.Slot}";
    static string LocationIdentity(Rival r) => FormattableString.Invariant($"{r.Name}|{r.Made:R}");

    internal string? MapCondition(string name) => rivals.FirstOrDefault(r => r.Active && r.Name == name)?.Condition;

    internal IEnumerable<MapMark> ObservedMarks(AtlasBook locations, double now)
    {
        foreach (var r in rivals)
        {
            if (!r.Told || r.Phase is not (Phase.Hunting or Phase.Recovering or Phase.Lost) ||
                locations.Position(LocationKey(r), LocationIdentity(r)) is not { } place) continue;
            bool unknown = WhereaboutsUnknown(r);
            yield return new MapMark(MarkKind.Rival, place.X, place.Z,
                unknown ? UiLanguage.Format("{0} (whereabouts unknown)", r.Name) : r.Name,
                (unknown ? "\tWhereabouts unknown.\n" : "") +
                (r.Phase == Phase.Hunting ? "\tHunting your squad\n" : "") +
                (r.Active && r.Condition is { } c ? $"\t{char.ToUpperInvariant(c[0])}{c[1..]}.\n" : "") + $"\t{place.Line(now)}", 0)
                { Hostile = r.Phase == Phase.Hunting };
        }
    }

    /// <summary>"Once a Dust Bandit." for a nameless type, "Once Mora Vell, of the Dust Bandits." for someone with a name.</summary>
    static string Once(Rival r) => r.Exile ? "Once one of your own." : r.Guide ? "Once a guide." : r.Name == r.OldName ? $"One of the {FactionName(r.Faction)}." : r.Nameless ? $"Once {Who(r)}." : $"Once {r.OldName}, of the {FactionName(r.Faction)}.";

    /// <summary>What lies between them and the squad, without how they got away.</summary>
    static string Reason(Rival r) => r.Grudge.EndsWith(RescuedGrudge, StringComparison.Ordinal) ? r.Grudge[..^RescuedGrudge.Length] : r.Grudge;

    static string News(Rival r) => RivalRules.InTheNews(r.Name, Reason(r));

    /// <summary>"a Dust Bandit" for a nameless type, the old name for someone with a name.</summary>
    static string Who(Rival r) => !r.Nameless || r.OldName.Length == 0 ? r.OldName
        : $"{("aeiouAEIOU".Contains(r.OldName[0]) ? "an" : "a")} {r.OldName}";

    /// <summary>A faction's name without its article ("The Holy Nation" reads "Holy Nation"), so "of the" never doubles it.</summary>
    internal static string FactionName(string faction) => faction.StartsWith("The ", StringComparison.Ordinal) ? faction[4..] : faction;

    public string Summary() => rivals.Count == 0 ? (made == 0 ? "no rival yet: the first won fight that leaves someone notable alive makes one" : "no rivals")
        : string.Join("; ", rivals.Select(r => !r.Told ? $"{r.Name}: not told yet (the squad must walk away)"
            : $"{r.Name}: {r.Phase.ToString().ToLowerInvariant()}{(r.Phase == Phase.Recovering ? RecoveryLeft(r.Next - (seen?.GameHours ?? 0), RivalryLink.Waits(PartyClaims.Rival(r.Name)) || ComposerLink.Waits(seen, PartyClaims.Rival(r.Name))) : "")}{Far(r)}"));

    int loggedHour = -1;
    public readonly Published Shown = new();                // the F10 row's line
    readonly Dictionary<int, bool> onScreen = [];

    /// <summary>", about 1240 m from you, on the road (off screen)" for a rival still about; "" otherwise.</summary>
    string Far(Rival r)
    {
        if (r.Phase is not (Phase.Hunting or Phase.Recovering) || seen is not { } w || Pursuit.Players(w) is not { Count: > 0 } players) return "";
        var n = Pursuit.Nearest(players, r.X, r.Z);
        float m = MathF.Sqrt((n.X - r.X) * (n.X - r.X) + (n.Z - r.Z) * (n.Z - r.Z)) / 10;
        if (r.Phase == Phase.Hunting && lost.TryGetValue(r.Slot, out bool gone) && gone)
            return UiLanguage.Format(", whereabouts unknown (last about {0:0} m from you)", m);
        bool inWorld = onScreen.TryGetValue(r.Slot, out bool on) && on || !r.Id.IsNone && w.Characters.TryResolveNext(r.Id, out _);
        string where = r.Phase != Phase.Hunting ? "" : inWorld ? ", in the world" : ", on the road (off screen)";
        return $", about {m:0} m from you{where}";
    }

    readonly Dictionary<int, bool> lost = [];
    readonly Dictionary<int, string> noted = [];
    readonly Dictionary<int, double> sentAt = [];

    /// <summary>
    /// For the log when no party is found for a rival off screen (the owner's play test, 2026-12-20: a wild squad's rival sat 9 hours past
    /// the date though Meitou stores such a squad as a party on unload): every party whose stored or saved roster holds them, by lasting id
    /// and by name, with its state.
    /// </summary>
    static bool HeldSomewhere(World world, Rival r) => world.Platoons.All.Any(p => p is { Dead: false } &&
        (p.Stored?.Members.Any(m => m.Cold is { DiedTick: < 0, Medical: not { Dead: true } } c &&
            (r.ActorId != 0 && LastingActors.Of(c) == r.ActorId || ByName(r) && c.Name == r.Name)) == true ||
         p.Saved?.Members.Any(m => !m.Gone && !m.Dead && (r.ActorId != 0 && LastingActors.OfSaved(world, m) == r.ActorId || ByName(r) && m.Source.Name == r.Name)) == true));

    // a plain name can be a stranger's too
    static bool ByName(Rival r) => r.ActorId == 0 || RivalRules.HasEpithet(r.Name);

    static string RosterCensus(World world, Rival r)
    {
        var byId = new List<string>();
        var byName = new List<string>();
        foreach (var p in world.Platoons.All)
        {
            if (p is null) continue;
            string what = FormattableString.Invariant($"{p.Id}{(p.Dead ? " dead" : "")}{(p.Regenerate ? " remade" : "")} {p.State.ToString().ToLowerInvariant()}");
            if (p.Stored is { } st)
                foreach (var m in st.Members)
                {
                    if (r.ActorId != 0 && LastingActors.Of(m.Cold) == r.ActorId) byId.Add(what + " stored");
                    else if (m.Cold.Name == r.Name) byName.Add(what + " stored");
                }
            if (p.Saved is { } sv)
                foreach (var m in sv.Members)
                {
                    if (r.ActorId != 0 && LastingActors.OfSaved(world, m) == r.ActorId) byId.Add(what + (m.Gone ? " saved, gone" : " saved"));
                    else if (m.Source.Name == r.Name) byName.Add(what + (m.Gone ? " saved, gone" : " saved"));
                }
        }
        return $"rosters with their id: {(byId.Count == 0 ? "none" : string.Join(", ", byId))}; by name only: {(byName.Count == 0 ? "none" : string.Join(", ", byName))}";
    }

    /// <summary>Game hours a hunt lasts: four days, or the walk (275 m a game hour, Meitou's 2.5 m/s at 109 seconds a game hour) and two
    /// days more, whichever is longer.</summary>
    internal static double HuntHours(float metres) => Math.Max(96, metres / 275.0 + 48);

    /// <summary>The F10 row's ", back in 1.5 days", or once that is past what they wait for: their turn, or to be in the world again.</summary>
    internal static string RecoveryLeft(double hours, bool turn = false) =>
        hours <= 0 && turn ? ", due back (waits its turn: another party is after the squad or was till lately, or the Composer wants a quiet spell)" :
        hours > 0 ? FormattableString.Invariant($", back in {hours / 24:0.0} days") : ", due back (sets out once seen in the world)";

    /// <summary>Within this of a squad member (game units; 10 to a metre), a hunting rival with no party of their own is sent at them.</summary>
    internal const float SendReach = 4000;

    /// <summary>Within this they attack, as a party does (Hunters.cs); from farther they walk up first.</summary>
    internal const float AttackReach = 600;

    /// <summary>Game hours between two orders to walk up to the squad, which may have moved on.</summary>
    const double WalkEvery = 0.25;

    readonly Dictionary<int, double> walkedAt = [];

    /// <summary>
    /// Sends a loaded rival with no party to the nearest player character outside a town and within <see cref="SendReach"/>: on foot, and to
    /// attack at most once a game hour once close. Never while they are already fighting or down. An attack order on somebody they can't see
    /// yet is a chase the engine gives up within seconds (seen on the bench, 2026-12-27: Vance, 340 m off, said "Screw it, let them run. I'm
    /// done chasin' chickens" and walked home, every game hour). What was ordered, if anything.
    /// </summary>
    Pursuit.Steering SendAtSquad(World world, Rival r, int slot, Func<float, float, bool>? inTown)
    {
        var table = world.Characters;
        if (table.Cold(slot) is not { } self || self.InCombat || self.Medical is { Incapacitated: true } || !AiCompat.CanOrderAttack) return Pursuit.Steering.None;
        var from = table.Next[slot].Position;
        CharacterId target = CharacterId.None;
        Vector3 there = default;
        float best = SendReach * SendReach;
        var hot = table.Previous;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } c || c.Medical is { Dead: true } || OtherModsPeople.Runs(world, c)) continue;
            var pos = hot[s].Position;
            if (inTown is not null && inTown(pos.X, pos.Z)) continue;
            float dx = pos.X - from.X, dz = pos.Z - from.Z, d = dx * dx + dz * dz;
            if (d < best) { best = d; target = table.IdOf(s); there = pos; }
        }
        if (target.IsNone) return Pursuit.Steering.None;
        bool close = best < AttackReach * AttackReach;
        var last = close ? sentAt : walkedAt;
        if (last.TryGetValue(r.Slot, out double at) && world.GameHours >= at && world.GameHours - at < (close ? 1 : WalkEvery)) return Pursuit.Steering.None;
        bool walks = !close && AiCompat.OrderWalk(world, r.Id, there);      // a client with no walk order: the attack from afar, as before
        if (!walks && !AiCompat.OrderAttack(world.Systems.OfType<Meitou.Simulation.Ai.AiSystem>().FirstOrDefault(), world, r.Id, target)) return Pursuit.Steering.None;
        last[r.Slot] = world.GameHours;
        if (walks) Note(r, "no party of their own: walks up to the squad");
        else LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} has no party of their own; sent at the squad ({MathF.Sqrt(best) / 10:0} m), tick {world.Tick}"));
        return walks ? Pursuit.Steering.Walk : Pursuit.Steering.Attack;
    }

    /// <summary>Logs a line about a rival's party once until it changes (play logs, without one line a pass).</summary>
    void Note(Rival r, string line)
    {
        if (noted.TryGetValue(r.Slot, out var was) && was == line) return;
        noted[r.Slot] = line;
        LwMod.Log($"rivals: {r.Name}: {line}");
    }

    /// <summary>Null when the roster verifies a living rival, or an older unrostered save still has the exact rival tag.</summary>
    internal static string? Holding(World world, Platoon p, Rival r)
    {
        if (p.Dead) return "is gone";
        if (p.Regenerate) return "is to be made afresh by the game (its people are gone)";
        return RosterHolding(world, p, r);
    }

    /// <summary>As <see cref="Holding"/>, by the roster alone: a party the game means to make afresh can still hold the rival.</summary>
    static string? RosterHolding(World world, Platoon p, Rival r)
    {
        if (p.State == PlatoonState.Loaded)
            return world.Squads.Find(p.SquadId) is { } squad &&
                squad.Members.Any(m => world.Characters.TryResolveNext(m, out int s) && world.Characters.Next[s].Alive &&
                    world.Characters.Cold(s) is { } cold && MatchesRoster(r, cold))
                ? null : "is in the world without them";
        if (p.Stored is { } stored)
            return stored.Members.Any(m => MatchesRoster(r, m.Cold)) ? null : "is off screen without them";
        if (p.Saved is { } saved)
            return saved.Members.Any(m => MatchesSaved(world, r, m))
                ? null : "has no matching living rival in its saved party";
        // Preserve tagged legacy saves which cannot give us an actor ID or a roster yet.
        return r.ActorId == 0 && p.State == PlatoonState.Unloaded && Pursuit.ReadTag(p) == TagOf(r)
            ? null : "has no known roster";
    }

    static bool MatchesSaved(World world, Rival r, Meitou.Simulation.Saving.SavedMember m) =>
        !m.Gone && !m.Dead && (r.ActorId != 0 && LastingActors.Available
            ? LastingActors.OfSaved(world, m) == r.ActorId : m.Source.Name == r.Name);

    static bool MatchesRoster(Rival r, CharacterCold cold) =>
        cold is { IsPlayer: false, Animal: null, DiedTick: < 0, Medical: not { Dead: true } } &&
        (r.ActorId != 0 && LastingActors.Available ? LastingActors.Of(cold) == r.ActorId : cold.Name == r.Name);

    /// <summary>
    /// #3031 (Sabine Crutch): the rival's camp squad lost so many in the fight that the game marked it to be made afresh, which makes new people
    /// and drops the survivors; the hunt was announced with no one left to send. While the roster still holds the rival, the mark is taken off
    /// and the squad comes back as it is. The game may mark it again once the rival is gone from it.
    /// </summary>
    internal static bool Spare(World world, Platoon p, Rival r)
    {
        if (p is not { Dead: false, Regenerate: true } || RosterHolding(world, p, r) is not null) return false;
        p.Regenerate = false;
        // Meitou 0.24+ sets "wait till the squad leaves" with the remake (PopulationSystem.HoldsDead/HoldsAwaited) and clears it only once
        // the squad has gone: left on, the spared party never loaded near the squad and was not walked on (seen in play, bv: a rival 25 m
        // off, nobody there). Kept as it is, it may load as it is.
        bool held = Pursuit.ClearAwaitsLeave(p);
        LwMod.Log($"rivals: {r.Name}: party {p.Id} was to be made afresh by the game; kept as it is (they are still in it){(held ? ", and no longer held till the squad leaves" : "")}");
        return true;
    }

    /// <summary>The living party that holds the rival, loaded or off screen (one to be made afresh too); null if none (or two: never guess).</summary>
    internal static Platoon? FindHolding(World world, Rival r)
    {
        Platoon? found = null;
        foreach (var p in world.Platoons.All)
        {
            if (p.Dead) continue;
            if (p.State != PlatoonState.Loaded && p.Stored is null && p.Saved is null) continue;
            if ((p.Regenerate ? RosterHolding(world, p, r) : Holding(world, p, r)) is not null) continue;
            if (found is not null) return null;
            found = p;
        }
        return found;
    }

    // ---- save ----

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Format);
        w.Write(made);
        w.Write(lastMade);
        w.Write(rivals.Count);
        foreach (var r in rivals)
        {
            w.Write(r.Slot); w.Write(r.Name); w.Write(r.OldName); w.Write(r.Faction); w.Write(r.Grudge); w.Write(r.By);
            w.Write(r.Made); w.Write(r.Next); w.Write(r.Returns); w.Write(r.Wins); w.Write((int)r.Phase); w.Write(r.X); w.Write(r.Z);
            w.Write(r.Boosted); w.Write(r.PlatoonId); w.Write(r.Nameless); w.Write(r.Told);
        }
        // after the rivals, so builds before 20261116ap still read this save (they stop after the last rival)
        w.Write(LeftAloneTag);
        w.Write(LeftAlone.All.Count);
        foreach (var (name, faction) in LeftAlone.All) { w.Write(name); w.Write(faction); }
        var identified = rivals.Where(r => r.ActorId != 0).ToList();
        bool hunt = rivals.Any(r => r.Phase == Phase.Hunting);
        if (identified.Count > 0 || HasRecruitmentState || hunt)
        {
            w.Write(ActorTag);
            w.Write(identified.Count);
            foreach (var r in identified) { w.Write(r.Slot); w.Write(r.ActorId); }
        }
        WriteOffers(w, force: hunt);
        if (hunt)
        {
            w.Write(PreparationTag);
            foreach (var r in rivals) w.Write(r.Prepared);
        }
        if (usedFirstNames.Count > 0)
        {
            w.Write(UsedNamesTag);
            w.Write(usedFirstNames.Count);
            foreach (string name in usedFirstNames.Order(StringComparer.Ordinal)) w.Write(name);
        }
        // last, so every build before it still reads the rest: a recovering rival already given its one treatment is hashed as such, and a
        // load that forgot it treated them again
        if (rivals.Any(r => r.Stabilized))
        {
            w.Write(StabilizedTag);
            foreach (var r in rivals) w.Write(r.Stabilized);
        }
        WriteExiles(w);
        WriteStory(w);
        WriteLimbs(w);
        WriteTally(w);
    }

    const int UsedNamesTag = 0x4C524E4D;   // "LRNM"
    const int StabilizedTag = 0x4C525354;   // "LRST"
    const int PreparationTag = 0x4C525044;
    const int ActorTag = 0x4C524944;   // "LRID"
    const int LeftAloneTag = 0x4C414C4E;   // "LALN"

    public void Read(Stream stream)
    {
        rivals.Clear();
        usedFirstNames.Clear();
        sprung.Clear();
        LeftAlone.Clear();
        made = 0;
        lastMade = -1e9;
        using var rd = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int format = stream.Position >= stream.Length ? 0 : rd.ReadInt32();
        if (format is not (1 or 2 or 3)) return;
        made = rd.ReadInt32();
        lastMade = rd.ReadDouble();
        for (int n = rd.ReadInt32(); n > 0; n--)
        {
            rivals.Add(new Rival
            {
                Slot = rd.ReadInt32(), Name = rd.ReadString(), OldName = rd.ReadString(), Faction = rd.ReadString(), Grudge = rd.ReadString(), By = rd.ReadString(),
                Made = rd.ReadDouble(), Next = rd.ReadDouble(), Returns = rd.ReadInt32(), Wins = rd.ReadInt32(), Phase = (Phase)rd.ReadInt32(),
                X = rd.ReadSingle(), Z = rd.ReadSingle(), Boosted = rd.ReadInt32(),
            });
            // platoon ids are given anew at every load (Meitou docs): the saved one may now be another squad's, which the hunt would then
            // steer (from a review of the code). Read and dropped; the rival's own platoon is found again from its character once loaded.
            rd.ReadInt32();
            rivals[^1].Nameless = format >= 2 ? rd.ReadBoolean() : true;
            rivals[^1].Told = format < 3 || rd.ReadBoolean();
            if (FirstWord(rivals[^1].Name) is { } firstName) usedFirstNames.Add(firstName);
        }
        if (ReadTag(rd, LeftAloneTag, sizeof(int)))
            for (int n = rd.ReadInt32(); n > 0; n--) LeftAlone.Add(rd.ReadString(), rd.ReadString());
        if (ReadTag(rd, ActorTag, sizeof(int)))
        {
            for (int n = rd.ReadInt32(); n > 0; n--)
            {
                int slot = rd.ReadInt32();
                ulong actor = rd.ReadUInt64();
                if (rivals.Find(r => r.Slot == slot) is { } rival) rival.ActorId = actor;
            }
        }
        ReadOffers(rd);
        if (ReadTag(rd, PreparationTag, rivals.Count))
            foreach (var rival in rivals) rival.Prepared = rd.ReadBoolean();
        else
            foreach (var rival in rivals) rival.Prepared = rival.Phase == Phase.Hunting && rival.Boosted > rival.Returns;
        if (ReadTag(rd, UsedNamesTag, sizeof(int)))
            for (int n = rd.ReadInt32(); n > 0; n--) usedFirstNames.Add(rd.ReadString());
        if (ReadTag(rd, StabilizedTag, rivals.Count))
            foreach (var rival in rivals) rival.Stabilized = rd.ReadBoolean();
        ReadExiles(rd);
        ReadStory(rd);
        ReadLimbs(rd);
        ReadTally(rd);
        seen = null;
    }

    // An optional trailer must leave the next trailer's tag available when it is absent.
    static bool ReadTag(BinaryReader reader, int tag, int minimumPayload)
    {
        Stream stream = reader.BaseStream;
        if (stream.Length - stream.Position < sizeof(int) + minimumPayload) return false;
        if (reader.ReadInt32() == tag) return true;
        stream.Position -= sizeof(int);
        return false;
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(made);
        h.Add(rivals.Count);
        foreach (var r in rivals) { h.Add(SquadRecord.StableHash(r.Name)); h.Add((int)r.Phase); h.Add(r.Returns); h.Add(r.Wins); h.Add(r.Prepared ? 1 : 0); h.Add(r.Stabilized ? 1 : 0); if (r.ActorId != 0) h.Add(r.ActorId); if (r.Exile) { h.Add(SquadRecord.StableHash(r.Town + "|" + r.Gang)); h.Add(r.Hired ? 1 : 0); } }
        HashOffers(ref h);
        HashStory(ref h);
        HashLimbs(ref h);
        HashTally(ref h);
        if (usedFirstNames.Count > 0)
        {
            h.Add(usedFirstNames.Count);
            foreach (string name in usedFirstNames.Order(StringComparer.Ordinal)) h.Add(SquadRecord.StableHash(name));
        }
    }
}

/// <summary>Sets a word swap's text at runtime (the line the game substitutes for /TOKEN/), as FallenName does for the fallen's name.</summary>
public static class WordSwap
{
    static readonly HashSet<string> broken = new(StringComparer.Ordinal);

    public static void Set(PopulationData data, string token, string text)
    {
        if (broken.Contains(token)) return;
        try
        {
            if (data.Dialogue.WordSwap(token) is not { } swap || swap.Children.Count == 0) throw new InvalidOperationException($"no {token} word swap");
            var line = swap.Children[0];
            var texts = line.GetType().GetProperty("Texts", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMemberException("DialogueNode", "Texts");
            texts.SetValue(line, (IReadOnlyList<string>)[text]);
        }
        catch (Exception e)
        {
            broken.Add(token);
            LwMod.Log($"word swap {token}: could not set it ({e.GetBaseException().Message})");
        }
    }
}
