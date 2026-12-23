using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal sealed class Couriers(PopulationData data, PopulationSystem population) : ITickSystem, IModSaveData, IStateHashed
{
    const string Prefix = "lw:courier:";
    const double DispatchInterval = 24;

    /// <summary>Game hours a party on foot gets to do its business: three days, or the walk and two days more. Three days whatever the distance
    /// turned back anyone sent from across the map, after the player had been told they were coming (the test bench, 2026-12-23).</summary>
    internal static double JourneyHours(Vector2 from, Vector2 to) => Math.Max(72, Vector2.Distance(from, to) / Unit / 275 + 48);
    const float Unit = 10;   // world units in a metre
    static readonly Type[] spawnParameters =
        [typeof(World), typeof(int), typeof(string), typeof(int), typeof(Vector2), typeof(float), typeof(float), typeof(long)];
    static readonly MethodInfo? spawnWithPopulation = typeof(PopulationSystem).GetMethod("SpawnPlatoon", [.. spawnParameters, typeof(int)])
        is { ReturnType: var result } expanded && result == typeof(int) &&
        expanded.GetParameters()[^1] is { HasDefaultValue: true, DefaultValue: int } ? expanded : null;
    static readonly MethodInfo? spawn = spawnWithPopulation ?? typeof(PopulationSystem).GetMethod("SpawnPlatoon", spawnParameters);
    static readonly object? populationDefault = spawnWithPopulation?.GetParameters()[^1].DefaultValue;
    static readonly MethodInfo? hold = typeof(PopulationSystem).GetMethod("HoldPlatoon", [typeof(World), typeof(int), typeof(bool)]);
    static readonly MethodInfo? send = typeof(PopulationSystem).GetMethod("SendPlatoon", [typeof(World), typeof(int), typeof(Vector2?)]);
    static readonly ConstructorInfo? visit = typeof(PopulationSystem).Assembly.GetType("Meitou.Simulation.Ai.VisitTown")
        ?.GetConstructor([typeof(int), typeof(int), typeof(float)]);
    static readonly PropertyInfo? traderLeft = typeof(Meitou.Simulation.Ai.Blackboard).GetProperty("TraderLeft") is
        { CanWrite: true, PropertyType: var left } p && left == typeof(CampaignTown) ? p : null;
    static readonly PropertyInfo? modSpawned = typeof(Platoon).GetProperty("ModSpawned");

    sealed record Trip(int Report, string Town, double Until)
    {
        public string Tag => FormattableString.Invariant($"{Prefix}{Report}");
    }

    Trip? trip;
    double next;
    int orderedSquad = -1, orderedTown;

    internal static bool Available => spawn?.ReturnType == typeof(int) && hold is not null && send is not null && visit is not null &&
        Pursuit.HasTags &&
        modSpawned is { CanWrite: true, PropertyType: var m } && m == typeof(bool);

    internal static void Register(ModContext c)
    {
        if (!Available) return;
        c.AddSystem("lw-couriers", ctx => ctx.Find<PopulationSystem>() is { } pop ? new Couriers(ctx.Data, pop) : null!, SystemAnchor.End);
    }

    public void SlowWorld(World world)
    {
        if (!Available || world.Tick % 60 != 49) return;
        if (trip is { } active)
        {
            var party = world.Platoons.All.FirstOrDefault(p => p is not null && Pursuit.ReadTag(p) == active.Tag);
            var town = OutpostMemories.For(world)?.CourierTowns(world).FirstOrDefault(x => x.Key == active.Town).Town;
            var news = NewsSystem.For(world);
            var report = news?.CourierReport(world.GameHours, active.Report);
            if (!LwMod.Settings.OutpostCouriers || party is null || party.Dead || town is null || report is null ||
                data.Relations.Get(party.Faction, town.Owner) <= -30 || world.GameHours >= active.Until)
            {
                End(world, party, town is null ? "the outpost is closed or gone" : "the journey ended before delivery");
                return;
            }
            if (Deliver(world, party, town, news!, report))
            {
                End(world, party, "report delivered");
                return;
            }
            if (!Route(world, party, town)) End(world, party, "the route was refused");
            return;
        }

        if (!LwMod.Settings.OutpostCouriers || !LwMod.Settings.RememberOutposts || world.GameHours < next ||
            NewsSystem.For(world) is not { } board || board.CourierReport(world.GameHours) is not { } candidate ||
            OutpostMemories.For(world) is not { } outposts) return;

        int home = board.CourierOrigin(candidate);
        if (home < 0) return;
        var source = Flat(data.Sites[home].Position);
        var target = outposts.CourierTowns(world).OrderBy(t => Vector2.DistanceSquared(source, Flat(t.Town.Position)))
            .ThenBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault();
        if (target.Town is not { } destination || world.Platoons.All.Any(p => p is not null && !p.Dead &&
            Pursuit.ReadTag(p) is { } owner && owner.StartsWith(Prefix, StringComparison.Ordinal))) return;

        next = world.GameHours + DispatchInterval;
        var (template, faction) = SafeTraders(data, population).FirstOrDefault(t => data.Factions[t.Faction].BaseName is "Nomads" or "Traders Guild" && data.Relations.Get(t.Faction, world.Player.Faction) > -30);
        if (template is null) return;

        if (Dispatch(world, population, faction, template, home, source) is not { } spawned) return;
        trip = new(candidate.Id, target.Key, world.GameHours + JourneyHours(source, Flat(destination.Position)));
        if (!Pursuit.Mark(spawned, trip.Tag)) { End(world, spawned, "the party could not be marked"); return; }
        if (!Route(world, spawned, destination)) { End(world, spawned, "the route was refused"); return; }
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "courier", trip.Tag, "dispatched", $"report {trip.Report}, {candidate.Place} to {trip.Town} ({destination.Name})");
        LwMod.Log($"couriers: a trader is taking news from {candidate.Place} to {destination.Name}");
    }

    internal static Platoon? Dispatch(World world, PopulationSystem population, int faction, string template, int home, Vector2 source, long money = 0)
    {
        if (!Available) return null;
        object?[] args = spawnWithPopulation is null
            ? [world, faction, template, home, source, 900f, 1600f, money]
            : [world, faction, template, home, source, 900f, 1600f, money, populationDefault];
        int id = (int)spawn!.Invoke(population, args)!;
        return id >= 0 ? world.Platoons.Find(id) : null;
    }

    // A caravan's plans are "wander from town to town" and, for the start and between trips, "hang out in a bar". Asking which one it starts with
    // gave the bar for every caravan in the game but two, so no trader was ever fit to send (the test bench, 2026-12-23).
    static bool Travels(PopulationData data, GameRecord record) =>
        record.GetReferences("AI packages").Any(p => data.Db.Find(p.TargetStringId)?.GetInt("signal func") == 16);

    internal static IEnumerable<(string Template, int Faction)> SafeTraders(PopulationData data, PopulationSystem population)
    {
        foreach (var record in data.Db.OfType(FcsRecordType.SquadTemplate).OrderBy(x => x.StringId, StringComparer.Ordinal))
        {
            var squad = SquadTemplate.From(record);
            if (squad.Faction is not { } owner || data.FactionIndex(owner) is not (>= 0 and var index) ||
                squad.Slaves.Count > 0 || squad.Prisoners.Count > 0 || squad.Housemates.Count > 0 ||
                !Travels(data, record) ||
                record.BaseName.Contains("not in use", StringComparison.OrdinalIgnoreCase) ||           // vanilla's own label on a caravan it dropped
                record.GetReferences("world state").Any(state => !IWorldStates.Passes(population.States, data.Db, state.TargetStringId, state.Values.Value0))) continue;
            var members = squad.Squad.Concat(squad.Squad2).Concat(squad.ChooseFrom).Concat(squad.Animals).Concat(squad.Animals2);
            if (squad.Leader is { } leader) members = members.Append(leader);
            if (members.Any(member => UniqueCharacters.IsUnique(data.Db.Find(member.Id)))) continue;
            yield return (record.StringId, index);
        }
    }

    bool Route(World world, Platoon party, PlayerTown town) => Route(world, party, town, ref orderedSquad, ref orderedTown);

    internal static bool Route(World world, Platoon party, PlayerTown town, ref int orderedSquad, ref int orderedTown)
    {
        if (party.State != PlatoonState.Loaded || world.Squads.Find(party.SquadId) is not { } squad)
        {
            orderedSquad = -1;
            return SendHeld(world, party, Flat(town.Position));
        }

        if (hold!.Invoke(null, [world, party.Id, false]) is not true) return false;
        if (squad.Ai is { } board && board.InTown.PlayerTown == town.Number)
        {
            Stay(world, squad, board, town);
            return true;
        }
        if (orderedSquad == squad.Id && orderedTown == town.Number ||
            squad.Ai is not { CurrentClass: PackageClass.WanderingTrader }) return true;

        var command = (SimCommand)visit!.Invoke([squad.Id, town.Number, 6f]);
        world.Defer(command with { Tick = world.Tick + 1 });
        orderedSquad = squad.Id;
        orderedTown = town.Number;
        return true;
    }

    /// <summary>
    /// Keeps a party that has come into the outpost there, and walks its trader up to someone of the squad. Left to itself a caravan counts as done
    /// about a second after it crosses the town's edge and goes off to find a bar, long before anybody could hear it: a courier and an envoy both
    /// walked a day, touched the edge and turned round (the test bench, 2026-12-23). A trader stays where it is while its town is the one it last left.
    /// </summary>
    static void Stay(World world, Squad squad, Meitou.Simulation.Ai.Blackboard board, PlayerTown town)
    {
        Keep(board);
        var table = world.Characters;
        foreach (var member in squad.Members)
        {
            if (!table.TryResolveNext(member, out int slot) || !OutpostMemories.CanSpeakIn(world, town, member)) continue;
            var at = table.Next[slot].Position;
            if (!OutpostMemories.CanHearCourier(world, town, member) && OutpostMemories.NearestListener(world, town, at) is { } listener)
                PrisonerHandover.OrderTo(world, slot, listener + Vector3.Normalize(at - listener) * 300);  // in earshot, but not into the house they may be in
            return;
        }
    }

    static void Keep(Meitou.Simulation.Ai.Blackboard board)
    {
        board.Destination = board.InTown;
        traderLeft?.SetValue(board, board.InTown);
        board.TraderState = 1;
    }

    /// <summary>Keeps a party that has said its piece waiting for the answer, wherever in the outpost it stands. A save doesn't keep where a caravan
    /// was going: an envoy waiting with a ransom walked off home with it once the game was loaded (the test bench, 2026-12-23).</summary>
    internal static bool Wait(World world, Platoon party, PlayerTown town, ref int orderedSquad, ref int orderedTown)
    {
        if (party.State != PlatoonState.Loaded || world.Squads.Find(party.SquadId) is not { Ai: { } board } ||
            board.InTown.PlayerTown != town.Number) return Route(world, party, town, ref orderedSquad, ref orderedTown);
        Keep(board);
        return true;
    }

    static bool Deliver(World world, Platoon party, PlayerTown town, NewsSystem news, NewsItem report)
    {
        var trader = MetTrader(world, party, town);
        if (trader.IsNone) return false;
        Speech.Say(world, trader, report.Text);
        return news.DeliverCourierReport(world, report);
    }

    internal static CharacterId MetTrader(World world, Platoon party, PlayerTown town)
    {
        if (party.State != PlatoonState.Loaded || world.Squads.Find(party.SquadId) is not { Ai: { } board } squad ||
            board.TraderState is not (1 or 2) || board.InTown.PlayerTown != town.Number || board.Destination != board.InTown)
            return CharacterId.None;
        foreach (var trader in squad.Members)
            if (OutpostMemories.CanHearCourier(world, town, trader)) return trader;
        return CharacterId.None;
    }

    void End(World world, Platoon? party, string why)
    {
        if (PlaytestLog.Enabled && trip is { } active)
            PlaytestLog.Event(world, "courier", active.Tag, "ended", why);
        if (party is not null) Release(world, party);
        trip = null;
        orderedSquad = -1;
        next = Math.Max(next, world.GameHours + DispatchInterval);
        LwMod.Log($"couriers: {why}");
    }

    internal static bool SendHeld(World world, Platoon party, Vector2 point) =>
        hold!.Invoke(null, [world, party.Id, true]) is true && send!.Invoke(null, [world, party.Id, point]) is true;

    internal static void LeaveVisit(World world, Platoon party, bool clearTraderVisit = true)
    {
        hold!.Invoke(null, [world, party.Id, false]);
        if (clearTraderVisit && party.SquadId >= 0 && world.Squads.Find(party.SquadId)?.Ai is { } board &&
            board.Destination.PlayerTown > 0)
        {
            board.Destination = CampaignTown.None;
            board.TraderState = 0;
        }
    }

    internal static void Release(World world, Platoon party, bool clearTraderVisit = true)
    {
        LeaveVisit(world, party, clearTraderVisit);
        Pursuit.Mark(party, "");
        modSpawned!.SetValue(party, false);
    }

    internal static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(1);
        w.Write(next);
        w.Write(trip is not null);
        if (trip is not { } active) return;
        w.Write(active.Report); w.Write(active.Town); w.Write(active.Until);
    }

    public void Read(Stream stream)
    {
        next = 0;
        trip = null;
        orderedSquad = -1;
        orderedTown = 0;
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Position == stream.Length || r.ReadInt32() != 1) return;
        next = r.ReadDouble();
        trip = r.ReadBoolean() ? new Trip(r.ReadInt32(), r.ReadString(), r.ReadDouble()) : null;
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(next);
        h.Add(trip is null ? 0 : 1);
        if (trip is not { } active) return;
        h.Add(active.Report); h.Add(SquadRecord.StableHash(active.Town)); h.Add(active.Until);
    }
}
