using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static partial class PlayTestShortcuts
{
    sealed class Visit(int platoon, int town, double until)
    {
        public readonly int Platoon = platoon, Town = town;
        public readonly double Until = until;
        public int OrderedSquad = -1, OrderedTown;
        public double? Arrived;
    }

    /// <summary>Whether this party was called in with the F10 row: it never decides to stay out of the bar or keep quiet about a building.</summary>
    internal static bool CalledIn(World world, int squad) => PlayTest.On && timers.TryGetValue(world, out var state) &&
        world.Squads.Find(squad) is { PlatoonId: >= 0 } party && state.CalledIn.Contains(party.PlatoonId);

    // a real trading party of the faction, 90 to 160 metres off, sent to the nearest outpost as TWR sends its couriers
    static string CallTraders(World world, string name)
    {
        if (!Couriers.Available || LwState.RegisteredIn(world) is not { Data: { } data, Population: { } population }) return "This version of Meitou can't send a party.";
        var state = timers.GetOrCreateValue(world);
        if (state.Visit is not null) return "A party is on its way already.";
        var table = world.Characters;
        var squad = Enumerable.Range(0, table.HighWater).Where(s => table.Next[s].Alive && table.Cold(s)?.IsPlayer == true).Select(s => table.Next[s].Position).ToList();
        if (squad.Count == 0) return "Nobody of the squad is here.";
        var town = world.Buildings.Towns.Where(t => t.Owner == world.Player.Faction)
            .MinBy(t => squad.Min(at => System.Numerics.Vector3.DistanceSquared(at, t.Position)));
        if (town is null) return "The squad has no outpost.";
        if (!town.Public) return $"{town.Name} is closed to the public. Open it in the town panel first.";
        string wanted = name.Trim().Length > 0 ? name.Trim() : "Traders Guild";
        var (template, faction) = Couriers.SafeTraders(data, population).FirstOrDefault(t => (data.Factions[t.Faction].Name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || data.Factions[t.Faction].BaseName.Contains(wanted, StringComparison.OrdinalIgnoreCase)) &&
            data.Relations.Get(t.Faction, world.Player.Faction) > -30);
        if (template is null) return $"No trading party of \"{wanted}\" that gets on with you. Try Traders Guild, Western Hive, Tech Hunters or Nomads.";
        var at = Couriers.Flat(town.Position);
        int home = Enumerable.Range(0, data.Sites.Count).MinBy(i => System.Numerics.Vector2.DistanceSquared(Couriers.Flat(data.Sites[i].Position), at));
        if (Couriers.Dispatch(world, population, faction, template, home, at) is not { } party) return "Meitou wouldn't place the party.";
        state.Visit = new Visit(party.Id, town.Number, world.GameHours + 6);
        state.CalledIn.Add(party.Id);
        return $"Traders of {data.Factions[faction].Name} are on their way to {town.Name}.";
    }

    const double TradersStay = 2;    // hours

    /// <summary>Keeps the party walking to the outpost and trading there for two hours: a caravan with a home town counts as done a second after it
    /// arrives and goes home, before anybody could sit down in the squad's bar (the test bench, 2026-12-23). Once a tick, from the state system.</summary>
    internal static void GuideTraders(World world)
    {
        if (!PlayTest.On || world.Tick % 60 != 7 || !timers.TryGetValue(world, out var state) || state.Visit is not { } visit) return;
        var party = world.Platoons.Find(visit.Platoon);
        var town = world.Buildings.FindTown(visit.Town);
        bool there = party is not null && world.Squads.Find(party.SquadId)?.Ai is { TraderState: 1 or 2 } board && board.InTown.PlayerTown == visit.Town;
        if (there && visit.Arrived is null)
        {
            visit.Arrived = world.GameHours;
            LwMod.Log("play-test shortcut: the traders have arrived");
        }
        if (party is null || party.Dead || town is null || world.GameHours >= (visit.Arrived + TradersStay ?? visit.Until) ||
            !Couriers.Route(world, party, town, ref visit.OrderedSquad, ref visit.OrderedTown))
        {
            if (party is not null) Couriers.Release(world, party);
            state.Visit = null;
            LwMod.Log($"play-test shortcut: the traders {(visit.Arrived is null ? "never arrived" : "are leaving")}");
        }
    }
}
