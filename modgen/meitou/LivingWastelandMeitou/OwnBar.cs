using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// The squad's own bar (roadmap 2.111): a finished Building Variety Swamp Bar or Swamp Inn. Squadmates inside talk to each other now and then,
/// and one or two of a trading party visiting the outpost take a free seat for an hour (Meitou 0.23+). Flavour only: no money, no stats.
/// Nothing is saved: after a load, whoever was seated stands up and may go in again.
/// </summary>
public sealed class OwnBar(PopulationData data) : ITickSystem
{
    /// <summary>The task row of a visitor on a seat of ours. Meitou keeps it as the reason for the task, so only ours are ever stood up.</summary>
    internal const TaskType Row = (TaskType)19870;
    const int Pass = 90, Offset = 45;           // every 3 game seconds
    const int Remembered = 14;                  // lines not said again until this many others were
    const double Stay = 1;                      // hours
    const float ReplySeconds = 4;

    internal static OwnBarTable? Table;
    static OwnBar? latest;

    sealed record Guest(string Name, int Squad, string Seat, string Bar, double Until) { public bool Arrived; }

    readonly SortedDictionary<int, (CharacterId Who, Guest Visit)> guests = [];
    readonly HashSet<(int Squad, int Town)> asked = [];     // each party decides once per visit
    readonly BarPacer<CharacterId> pacer = new();
    readonly Queue<int> recent = new();
    readonly List<(CharacterId Who, string Bar, string Line, long At)> replies = [];
    readonly Dictionary<string, bool> seatRecords = new(StringComparer.Ordinal);
    readonly Published shown = new();
    ProductionSystem? production;
    bool looked;

    delegate object SeatCall(ProductionSystem system, World world, int slot, string seat);
    static readonly SeatCall? canSit, sitOn;

    static OwnBar()
    {
        if (typeof(ProductionSystem).GetMethod("CanSit", [typeof(World), typeof(int), typeof(string)]) is not { } can ||
            typeof(ProductionSystem).GetMethod("SitOn", [typeof(World), typeof(int), typeof(string), typeof(TaskType), typeof(TaskSource)]) is not { } sit) return;
        canSit = (system, world, slot, seat) => can.Invoke(system, [world, slot, seat])!;
        sitOn = (system, world, slot, seat) => sit.Invoke(system, [world, slot, seat, Row, TaskSource.Goal])!;
    }

    internal static bool SeatsAvailable => canSit is not null;
    static bool Seated(object answer) => answer.ToString() == "Seated";

    internal static void Register(ModContext context, OwnBarTable? table)
    {
        Table = table;
        if (table?.Bars is not { Count: > 0 }) return;
        context.AddSystem("lw-own-bar", c => new OwnBar(c.Data), SystemAnchor.End);
        context.AddDebugCommand(UiLanguage.Text("Wasteland Remembers: your bar"), _ => !LwMod.Settings.OwnBar ? "off" :
            Volatile.Read(ref latest)?.shown.Text ?? "no world yet", hasField: false);
        try { if (SeatsAvailable) NameTheGoal(); }
        catch (Exception e) { LwMod.Log($"own bar: a seated visitor's goal keeps its number ({e.GetBaseException().Message})"); }
    }

    /// <summary>The Goal line of someone on a mod's own task row shows its bare number otherwise.</summary>
    internal static void NameTheGoal()
    {
        if (typeof(TaskBehaviours).GetMethod("Text", [typeof(TaskType)]) is { } text)
            new HarmonyLib.Harmony("livingwasteland.ownbar").Patch(text, prefix: new HarmonyLib.HarmonyMethod(typeof(OwnBar), nameof(GoalText)));
    }

    static bool GoalText(TaskType type, ref string __result)
    {
        if (type != Row) return true;
        __result = UiLanguage.Text("Having a drink");
        return false;
    }

    public void SlowWorld(World world)
    {
        Volatile.Write(ref latest, this);
        if (replies.Count > 0) Reply(world);
        if (world.Tick % Pass != Offset || !LwMod.Settings.OwnBar && guests.Count == 0) return;
        try { Look(world); }
        catch (Exception e) { LwMod.Log($"own bar: skipped a pass ({e.GetBaseException().Message})"); }
    }

    void Look(World world)
    {
        var bars = !LwMod.Settings.OwnBar || Table?.Bars is not { } records || world.Player.Faction < 0 ? [] :
            world.Buildings.All.Where(s => records.Contains(s.Record) && Open(world, s)).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        Leave(world, bars);
        if (bars.Count == 0) { shown.Set(() => "no finished bar or inn of the squad's own"); replies.Clear(); return; }

        var inside = Inside(world, bars);
        string seats = Welcome(world, bars);
        foreach (var bar in bars) Talk(world, bar, inside[bar.Id]);
        if (world.Tick % (Pass * 100) == Offset) { pacer.Prune(world.Tick); asked.RemoveWhere(a => world.Squads.Find(a.Squad)?.Ai?.InTown.PlayerTown != a.Town); }
        shown.Set(() => $"{bars.Count} open, {inside.Values.Sum(l => l.Count)} of the squad inside, {guests.Count} visitors seated; {seats}");
    }

    static bool Open(World world, BuildSite s) => s.Owner == world.Player.Faction && s is { Complete: true, Destroyed: false, LevelPlacement: null };

    // ---- the squad ----

    /// <summary>Who of the squad is in each bar with time to talk: not one of them if anyone is fighting there.</summary>
    static Dictionary<string, List<(CharacterId Id, CharacterCold Cold)>> Inside(World world, List<BuildSite> bars)
    {
        var inside = bars.ToDictionary(b => b.Id, _ => new List<(CharacterId, CharacterCold)>(), StringComparer.Ordinal);
        var fighting = new HashSet<string>(StringComparer.Ordinal);
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Next[s].Dormant || table.Cold(s) is not { } cold ||
                !cold.IsPlayer && !cold.InCombat || world.Sight.BuildingOf(s) is not { } building || !inside.TryGetValue(building, out var here)) continue;
            if (cold.InCombat) fighting.Add(building);
            else if (Anniversaries.CanSpeak(world, s) is { } mate && AtEase(world, s, mate) && !CardTable.Busy(world, table.IdOf(s)) &&
                !Speech.Wordless(world, table.IdOf(s))) here.Add((table.IdOf(s), mate));
        }
        foreach (string building in fighting) inside[building].Clear();
        return inside;
    }

    /// <summary>Not at work: standing about, resting, or on a seat. Operating anything else is a job.</summary>
    static bool AtEase(World world, int slot, CharacterCold cold) => cold.Carrying.IsNone && (CharacterTask)world.Characters.Next[slot].Task switch
    {
        CharacterTask.Idle or CharacterTask.Rest or CharacterTask.Follow or CharacterTask.Wander => true,
        CharacterTask.Operate => cold.OperateSite is { } seat && latest?.IsSeat(world.Buildings.Find(seat)) == true,
        _ => false,
    };

    void Talk(World world, BuildSite bar, List<(CharacterId Id, CharacterCold Cold)> mates)
    {
        if (LwMod.Settings.Talk <= 0 || Table?.Talk is not { Count: > 0 } lines || mates.Count < 2 || !pacer.BuildingReady(bar.Id, world.Tick) ||
            LwDeeds.For(world) is not { } deeds || deeds.Record.InFight || replies.Any(r => r.Bar == bar.Id) ||
            mates.Any(m => Speech.Speaking(world, m.Id)) || guests.Values.Any(g => g.Visit.Bar == bar.Id && Speech.Speaking(world, g.Who)) ||
            OwnBarRules.Mourning(deeds.Record.FallenMembers.Select(f => f.Hours), world.GameHours)) return;
        long pause = (long)(LwMod.Settings.BarTalkPause / world.TickSeconds) * 4;     // a rumour's pause, four times over: these lines are fewer
        foreach (var (id, cold) in BarPacer<CharacterId>.Order(mates, world.Tick, bar.Id.Length))
        {
            if (!pacer.NpcReady(id, world.Tick)) continue;
            ulong roll = OwnBarRules.Roll(world.Tick, id.Slot, bar.Town);
            var others = mates.Where(m => m.Id != id).ToList();
            var (partner, partnerCold) = others[(int)(roll / 31 % (ulong)others.Count)];
            var now = Facts(world, deeds.Record, bar, cold, partnerCold, roll);
            int pick = OwnBarRules.Pick(lines, now, recent, roll);
            if (pick < 0) continue;
            var line = lines[pick];
            Speech.Say(world, id, OwnBarRules.Fill(line, line.Say, now));
            if (line.Reply is { } answer)
                replies.Add((partner, bar.Id, OwnBarRules.Fill(line, answer, now, reply: true), world.Tick + (long)(ReplySeconds / world.TickSeconds)));
            recent.Enqueue(pick);
            if (recent.Count > Remembered) recent.Dequeue();
            pacer.Said(bar.Id, id, world.Tick, pause, pause * 2);
            LogTally.Add("own bar lines");
            if (LwMod.Settings.LogChanges) LwMod.Log($"own bar: {cold.Name} said \"{OwnBarRules.Fill(line, line.Say, now)}\"");
            return;
        }
        pacer.Nothing(bar.Id, world.Tick, (long)(10 / world.TickSeconds));
    }

    void Reply(World world)
    {
        for (int i = replies.Count - 1; i >= 0; i--)
        {
            var (who, bar, line, at) = replies[i];
            if (world.Tick < at) continue;
            replies.RemoveAt(i);
            if (LwMod.Settings.OwnBar && LwMod.Settings.Talk > 0 && world.Characters.TryResolveNext(who, out int slot) &&
                Anniversaries.CanSpeak(world, slot) is not null && world.Sight.BuildingOf(slot) == bar && !Speech.Speaking(world, who))
                Speech.Say(world, who, line);
        }
    }

    BarFacts Facts(World world, SquadRecord record, BuildSite bar, CharacterCold speaker, CharacterCold partner, ulong roll)
    {
        double now = world.GameHours;
        var fallen = record.FallenMembers;
        var year = fallen.FirstOrDefault(f => OwnBarRules.AnniversaryNear(f.Hours, now));
        var rivals = RivalsSystem.For(world)?.Told().ToList() ?? [];
        var town = world.Buildings.FindTown(bar.Town);
        return new BarFacts(speaker.Name, partner.Name, town?.Name ?? "this place", Metal(speaker), Metal(partner),
            record.DaysServed(LwDeeds.Identity(speaker), speaker.Name, now), record.DaysServed(LwDeeds.Identity(partner), partner.Name, now),
            fallen.Count == 0 ? null : record.Display(fallen[(int)(roll / 7 % (ulong)fallen.Count)].Name), year is null ? null : record.Display(year.Name),
            rivals.Where(r => r.Phase is "hunting" or "recovering").Select(r => r.Name).FirstOrDefault(),
            rivals.Where(r => r.Phase is "dead" or "jailed").Select(r => r.Name).LastOrDefault(),
            town is null ? 0 : OutpostMemories.For(world)?.RaidsAt(town) ?? 0, guests.Values.Count(g => g.Visit.Bar == bar.Id && g.Visit.Arrived),
            WorldKinds.IsNight(now));
    }

    internal static bool Metal(CharacterCold cold) => EnglishNames.Race(cold.Race?.Name) is { } race &&
        (race.Contains("Skeleton") || race.Contains("P4") || race.Contains("Soldierbot") || race.Contains("Screamer"));

    // ---- visitors ----

    bool IsSeat(BuildSite? site)
    {
        if (site is null) return false;
        if (!seatRecords.TryGetValue(site.Record, out bool seat))
            seatRecords[site.Record] = seat = data.Db.Find(site.Record)?.GetReferences("functionality") is { Count: > 0 } uses &&
                data.Db.Find(uses[0].TargetStringId)?.GetInt("function") is TownBuildings.ChairFunction or TownBuildings.ThroneFunction;
        return seat;
    }

    static bool Ours(CharacterHot hot, CharacterCold cold, string seat) =>
        cold.Running is { } run && run.Row == Row && run.Runs(CharacterTask.Operate) && hot.Task == (byte)CharacterTask.Operate && cold.OperateSite == seat;

    /// <summary>Stands up everyone whose hour is over or whose party is done here, and forgets anyone something else took from the seat.</summary>
    void Leave(World world, List<BuildSite> bars)
    {
        foreach (var (key, (who, visit)) in guests.ToArray())
        {
            if (!world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot) is not { } cold || cold.Name != visit.Name ||
                !Ours(world.Characters.Next[slot], cold, visit.Seat)) { guests.Remove(key); continue; }
            var bar = bars.FirstOrDefault(b => b.Id == visit.Bar);
            if (bar is not null && !visit.Arrived && world.Sight.BuildingOf(slot) == bar.Id)
            {
                visit.Arrived = true;
                LogTally.Add("own bar visitors");
                LwMod.Log($"own bar: {cold.Name} came in for a drink");
            }
            if (world.GameHours < visit.Until && bar is not null && world.Buildings.FindTown(bar.Town) is { } town && Welcoming(world, bar, town) &&
                OutpostMemories.TraderIsVisiting(world, cold, town) && Friendly(world, cold) && !PartyFights(world, visit.Squad)) continue;
            TaskStart.End(world, slot, TaskEnd.Stopped);
            guests.Remove(key);
        }
    }

    static bool Welcoming(World world, BuildSite bar, PlayerTown town) => town.Owner == world.Player.Faction && town.Public && bar.Public;

    bool Friendly(World world, CharacterCold cold) => cold.Faction >= 0 && cold.Faction < data.Factions.Count &&
        data.Relations.Get(cold.Faction, world.Player.Faction) > WorldKinds.HostileRelation;

    static bool PartyFights(World world, int squad) => world.Squads.Find(squad)?.Members.Any(m =>
        world.Characters.TryResolveNext(m, out int s) && world.Characters.Cold(s)?.InCombat == true) == true;

    /// <summary>Seats one or two of each party that has just come to trade. Returns what an F10 row says about it.</summary>
    string Welcome(World world, List<BuildSite> bars)
    {
        if (!SeatsAvailable) return "visitors need Meitou 0.23 or later";
        if (!looked) { production = world.Systems.OfType<ProductionSystem>().FirstOrDefault(); looked = true; }
        if (production is null) return "no seats in this world";
        string status = "";
        foreach (var bar in bars)
        {
            if (world.Buildings.FindTown(bar.Town) is not { } town || !Welcoming(world, bar, town)) { status = "closed to the public"; continue; }
            var seats = world.Buildings.All.Where(s => s.Parent == bar.Id && s.Public && Open(world, s) && IsSeat(s) &&
                guests.Values.All(g => g.Visit.Seat != s.Id)).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
            int taken = seats.Count(s => Enumerable.Range(0, world.Characters.HighWater).Any(c =>
                world.Characters.Next[c].Alive && world.Characters.Cold(c)?.OperateSite == s.Id));
            status = seats.Count == 0 ? "no free seat inside" : $"{seats.Count - taken} of {seats.Count} seats free for visitors";
            if (seats.Count == 0) continue;
            foreach (var party in Parties(world, town))
            {
                if (!asked.Add((party.Key, town.Number))) continue;
                int wanted = OwnBarRules.Drinkers(world.Squads.Find(party.Key)?.Members.Count ?? 0, PlayTestShortcuts.CalledIn(world, party.Key) ? 1 : OwnBarRules.Roll(party.Key, town.Number, (long)world.GameHours));
                bool full = wanted > 0;
                foreach (int slot in party.Value.Take(wanted))
                    if (seats.FirstOrDefault(s => Seated(canSit!(production, world, slot, s.Id))) is { } seat)
                    {
                        seats.Remove(seat);
                        if (!Seated(sitOn!(production, world, slot, seat.Id))) continue;
                        full = false;
                        guests[slot] = (world.Characters.IdOf(slot), new Guest(world.Characters.Cold(slot)!.Name, party.Key, seat.Id, bar.Id, world.GameHours + Stay));
                    }
                if (full) asked.Remove((party.Key, town.Number));   // the squad has every stool: they look in again when one is free
            }
        }
        return status;
    }

    /// <summary>
    /// The members of each trading party in town who are free to go in: the AI's own to order about, on their feet, not indoors already. Its leader
    /// does the trading, so stays out of it unless alone. Slavers keep to their chains, and other mods' guests to their tables.
    /// </summary>
    SortedDictionary<int, List<int>> Parties(World world, PlayerTown town)
    {
        var parties = new SortedDictionary<int, List<int>>();
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Next[s].Dormant || table.Cold(s) is not
                { IsPlayer: false, Animal: null, InCombat: false, IsImprisoned: false, Medical: { Dead: false, Incapacitated: false } } cold ||
                asked.Contains((cold.SquadId, town.Number)) || !cold.CarriedBy.IsNone || !cold.Carrying.IsNone ||
                !OutpostMemories.TraderIsVisiting(world, cold, town) || world.Squads.Find(cold.SquadId) is not { } squad ||
                squad.Leader == table.IdOf(s) && squad.Members.Count > 1 || !Friendly(world, cold) || data.Factions[cold.Faction].BaseName == "Slave Traders" ||
                !AiSystem.Holds(table.Next[s], cold) || Sleep.Is(world, table.IdOf(s)) || world.Sight.BuildingOf(s) is not null ||
                GuestBeds.Booked(world, table.IdOf(s)) || BathhouseGuests.Contains(world, cold.SquadId) || OtherModsPeople.Runs(world, cold)) continue;
            if (parties.TryGetValue(cold.SquadId, out var list)) list.Add(s);
            else parties[cold.SquadId] = [s];
        }
        return parties;
    }
}
