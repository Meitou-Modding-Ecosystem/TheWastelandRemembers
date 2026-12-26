using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal sealed record GuestBedChoice(object Session, string Building, bool Offer) : SimCommand;

public sealed class GuestBeds(PopulationData data) : ITickSystem, IModSaveData, IStateHashed
{
    internal const int Fee = 100;
    internal const string StockBed = "3460-otto.mod";

    internal static string FirstGuestEvent(int town) => FormattableString.Invariant($"@first guest bed {town}");
    const float Range = 3950;
    const double BookingHours = 1;
    const int Format = 1;

    static readonly ConditionalWeakTable<World, GuestBeds> worlds = new();
    static readonly Type? hook = typeof(World).Assembly.GetType("Meitou.Simulation.Locks.IBedFilter");
    static readonly Lazy<Type?> adapter = new(() => hook is null ? null :
        ObserverEmit.BuildBedFilter(hook, typeof(GuestBeds).GetMethod(nameof(Allows))!));
    static readonly System.Reflection.PropertyInfo? capacity = typeof(Fixture).GetProperty("Capacity");
    static readonly System.Reflection.PropertyInfo? squadTags = typeof(Squad).GetProperty("ModTags");
    static readonly System.Reflection.PropertyInfo? platoonTag = typeof(Platoon).GetProperty("ModTag");

    sealed class Room
    {
        internal bool Offered;
        internal ulong Booked, Paid;
        internal double Until;
    }

    readonly SortedDictionary<string, Room> rooms = new(StringComparer.Ordinal);
    Dictionary<string, CharacterId> admissions = new(StringComparer.Ordinal);
    World? seen;
    object session = new();
    bool refresh = true;
    bool? previouslyEnabled;

    internal static Type? Adapter => adapter.Value;
    // Earlier filters could veto NPC beds, but their search never offered a foreign bed to a filter for admission.
    internal static bool Available => typeof(World).Assembly.GetName().Version >= new Version(0, 26) &&
        LastingActors.Available && GuestBedPanel.Available && Adapter is not null;

    internal static void Register(ModContext context)
    {
        if (!Available || Adapter is not { } filter) return;
        context.AddSystem("lw-guest-beds", c => new GuestBeds(c.Data), SystemAnchor.End);
        context.AddSystem("lw-guest-bed-filter", _ => (ITickSystem)Activator.CreateInstance(filter)!, SystemAnchor.End);
    }

    public static bool Allows(World world, CharacterId guest, string bed, bool allowed) =>
        allowed || LwMod.Settings.GuestBeds && worlds.TryGetValue(world, out var system) &&
        Volatile.Read(ref system.admissions).TryGetValue(bed, out var booked) && booked == guest;

    internal static bool Booked(World world, CharacterId guest) =>
        LwMod.Settings.GuestBeds && worlds.TryGetValue(world, out var system) && Volatile.Read(ref system.admissions).ContainsValue(guest);

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (!LwMod.Settings.GuestBeds) return;
        foreach (var command in commands.OfType<GuestBedChoice>())
        {
            if (!ReferenceEquals(command.Session, session) || !ReferenceEquals(world, seen) ||
                world.Fixtures.All.FirstOrDefault(f => f.Building == command.Building && f.Kind == FixtureKind.Bed) is not { } bed ||
                TownFor(world, bed) is null) continue;
            var room = rooms.GetValueOrDefault(bed.Id);
            if (room?.Offered == command.Offer) continue;
            room ??= rooms[bed.Id] = new Room();
            room.Offered = command.Offer;
            room.Booked = 0;
            Revoke(bed.Id);
            refresh = true;
        }
    }

    public void SlowWorld(World world)
    {
        if (!ReferenceEquals(seen, world))
        {
            worlds.AddOrUpdate(world, this);
            seen = world;
            previouslyEnabled = null;
        }

        bool enabled = LwMod.Settings.GuestBeds;
        if (previouslyEnabled != enabled)
        {
            previouslyEnabled = enabled;
            refresh = true;
            if (!enabled)
                foreach (var room in rooms.Values) room.Booked = 0;
        }

        if (enabled)
            foreach (var (bedId, room) in rooms)
                if (world.Fixtures.Find(bedId) is { } bed) CheckStay(world, bed, room);

        if (!refresh && world.Tick % 60 != 0) return;
        refresh = false;
        RefreshOffers(world);
    }

    void CheckStay(World world, Fixture bed, Room room)
    {
        if (!world.Characters.TryResolveNext(bed.Occupant, out int slot) ||
            world.Characters.Cold(slot) is not { InSomething: HeldState.Bed } guest || guest.InWhat != bed.Id)
        {
            room.Paid = 0;
            return;
        }

        if (room.Offered && room.Booked != 0 && LastingActors.Of(guest) == room.Booked && room.Booked != room.Paid)
        {
            var town = TownFor(world, bed);
            if (town is not null && Payer(world, guest, town) is { } squad && world.Player.Money <= long.MaxValue - Fee)
            {
                squad.Money -= Fee;
                world.Player.Money += Fee;
                room.Paid = room.Booked;
                if (LwDeeds.For(world) is { } deeds && deeds.Record.NewEvent(FirstGuestEvent(town.Number)))
                    deeds.Record.Note($"{guest.Name} paid for a bed at {town.Name}.", world.GameHours, town.Name);
                world.PostShown(UiLanguage.Format("A guest paid {0} cats for a bed.", Fee));
                LwMod.Log($"guest beds: {guest.Name} paid {Fee} cats at {town.Name}");
            }
            else if (town is not null)
                world.Fixtures.LeaveBed(world, bed.Occupant);
        }

        // A paid or occupied bed cannot be offered to another guest while this occupant is in it.
        if (room.Booked != 0)
        {
            room.Booked = 0;
            Revoke(bed.Id);
        }
    }

    void Revoke(string bed)
    {
        var current = Volatile.Read(ref admissions);
        if (!current.ContainsKey(bed)) return;
        var next = new Dictionary<string, CharacterId>(current, StringComparer.Ordinal);
        next.Remove(bed);
        Volatile.Write(ref admissions, next);
    }

    void RefreshOffers(World world)
    {
        var next = new Dictionary<string, CharacterId>(StringComparer.Ordinal);
        var rows = new Dictionary<string, GuestBedPanel.Row>(StringComparer.Ordinal);
        if (LwMod.Settings.GuestBeds)
        {
            var bookedSquads = new HashSet<int>();
            var beds = world.Fixtures.All.Where(f => f.Kind == FixtureKind.Bed).OrderBy(f => f.Id, StringComparer.Ordinal);
            foreach (var bed in beds)
            {
                if (TownFor(world, bed) is not { } town) continue;
                var room = rooms.GetValueOrDefault(bed.Id);
                rows[bed.Building] = new GuestBedPanel.Row(session, room?.Offered == true);
                if (room is not { Offered: true } || !bed.Occupant.IsNone) continue;

                var candidate = FindGuest(world, bed, town, room, bookedSquads);
                if (candidate.Actor.IsNone)
                {
                    room.Booked = 0;
                    continue;
                }
                ulong actor = LastingActors.Grant(world, candidate.Actor);
                if (actor == 0) continue;
                if (room.Booked != actor || world.GameHours >= room.Until)
                    room.Until = world.GameHours + BookingHours;
                room.Booked = actor;
                bookedSquads.Add(candidate.Squad);
                next[bed.Id] = candidate.Actor;
            }
        }
        Volatile.Write(ref admissions, next);
        GuestBedPanel.Publish(rows);
    }

    (CharacterId Actor, int Squad) FindGuest(World world, Fixture bed, PlayerTown town, Room room, HashSet<int> bookedSquads)
    {
        var table = world.Characters;
        var closest = (Actor: CharacterId.None, Squad: -1);
        var previous = closest;
        float distance = Range * Range;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (!table.Next[slot].Alive || table.Next[slot].Dormant ||
                table.Cold(slot) is not { InSomething: HeldState.None, CarriedBy.IsNone: true, Carrying.IsNone: true } guest ||
                bookedSquads.Contains(guest.SquadId) || Payer(world, guest, town) is null) continue;
            float at = Vector3.DistanceSquared(table.Next[slot].Position, bed.Position);
            if (at > Range * Range) continue;

            var candidate = (table.IdOf(slot), guest.SquadId);
            if (room.Booked != 0 && LastingActors.Of(guest) == room.Booked)
            {
                if (world.GameHours < room.Until) return candidate;
                previous = candidate;
                continue;
            }
            if (at >= distance) continue;
            (closest, distance) = (candidate, at);
        }
        return closest.Actor.IsNone ? previous : closest;
    }

    static PlayerTown? TownFor(World world, Fixture bed)
    {
        if (world.Player.Faction < 0 || bed.Kind != FixtureKind.Bed || bed.Owner != world.Player.Faction ||
            capacity?.GetValue(bed) is not 1 || world.Buildings.Find(bed.Building) is not
                { Complete: true, Destroyed: false, Record: StockBed, Parent: { } parent } site ||
            site.Owner != world.Player.Faction || world.Buildings.Find(parent) is not
                { Complete: true, Destroyed: false } house || house.Owner != world.Player.Faction ||
            PrisonerCases.FiefdomTown(world, site)) return null;
        return world.Buildings.FindTown(site.Town > 0 ? site.Town : house.Town) is { Public: true } town &&
            town.Owner == world.Player.Faction ? town : null;
    }

    Squad? Payer(World world, CharacterCold guest, PlayerTown town)
    {
        if (guest is not { IsPlayer: false, Animal: null, InCombat: false, SlaveState: 0,
                Medical: { Dead: false, Incapacitated: false } } ||
            guest.Faction < 0 || guest.Faction >= data.Factions.Count || guest.Faction == world.Player.Faction ||
            data.Relations.Get(world.Player.Faction, guest.Faction) <= -30 ||
            world.Squads.Find(guest.SquadId) is not { Money: >= Fee } squad || squad.Faction != guest.Faction ||
            squadTags?.GetValue(squad) is IDictionary<string, string> { Count: > 0 } ||
            squad.PlatoonId >= 0 && world.Platoons.Find(squad.PlatoonId) is { } platoon &&
                platoonTag?.GetValue(platoon) is string { Length: > 0 } ||
            !OutpostMemories.TraderIsVisiting(world, guest, town)) return null;
        return squad;
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Format);
        writer.Write(rooms.Count);
        foreach (var (id, room) in rooms)
        {
            writer.Write(id);
            writer.Write(room.Offered);
            writer.Write(room.Booked);
            writer.Write(room.Paid);
            writer.Write(room.Until);
        }
    }

    public void Read(Stream stream)
    {
        rooms.Clear();
        Volatile.Write(ref admissions, new Dictionary<string, CharacterId>(StringComparer.Ordinal));
        session = new object();
        previouslyEnabled = null;
        if (stream.Position == stream.Length) return;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadInt32() != Format) return;
        for (int left = reader.ReadInt32(); left > 0; left--)
            rooms.Add(reader.ReadString(), new Room
            {
                Offered = reader.ReadBoolean(), Booked = reader.ReadUInt64(), Paid = reader.ReadUInt64(), Until = reader.ReadDouble(),
            });
    }

    public void Hash(ref StateHasher hash)
    {
        hash.Add(rooms.Count);
        foreach (var (id, room) in rooms)
        {
            hash.Add(SquadRecord.StableHash(id));
            hash.Add(room.Offered ? 1 : 0);
            hash.Add(unchecked((long)room.Booked));
            hash.Add(unchecked((long)room.Paid));
            hash.Add(room.Until);
        }
    }
}
