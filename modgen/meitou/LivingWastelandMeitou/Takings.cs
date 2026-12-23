// Squadmates carried off, and how they came back, for the History. Meitou #3428 (2026-12-22): Fogmen picked Crumblejon and Wingwang up and
// ran with them over and over in one night, the others won them back each time, and the History had nothing of it.
// Read from the world's state once a second, so it works on every Meitou and whoever the takers are. A hand laid on someone in the middle
// of a fight and let go again is not a taking: they have to be carried some way, or locked up. One who is still gone after an hour is
// written down as carried off, and saved so; the rest is told once they've been out of the takers' hands for a while. Left out: arrests
// (a bounty with the carrier's faction), friends and hired blades who carry the fallen, and people who were slaves before they were lifted.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Locks;

namespace LivingWasteland.MeitouMod;

internal sealed class Takings(LwDeeds deeds)
{
    sealed class Taking
    {
        public required string Takers;
        public Vector3 From;
        public double Since;
        public string Place = "the wilds";
        public bool Far;
        public CharacterId Carrier = CharacterId.None;
        /// <summary>The squadmate (record key) who got them back so far. Sure: they carried them off or opened the lock, so no later blow changes it.</summary>
        public string? By;
        public bool Sure;
        public double? Free;
    }

    readonly SortedDictionary<string, Taking> open = new(StringComparer.Ordinal);

    internal void Clear() => open.Clear();

    internal void Look(World world)
    {
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } cold) continue;
            bool known = open.Count > 0 || deeds.Record.AnyTaken;
            if (!known && cold.CarriedBy.IsNone || OtherModsPeople.Runs(world, cold)) continue;
            Look(world, table.IdOf(s), cold, table.Next[s].Position);
        }
    }

    void Look(World world, CharacterId id, CharacterCold cold, Vector3 at)
    {
        string key = deeds.Who(world, id, cold);
        var told = deeds.Record.TakenBy(key);
        open.TryGetValue(key, out var taking);
        if (cold.Medical is { Dead: true })                          // the Fallen page tells that
        {
            open.Remove(key);
            deeds.Record.SetTaken(key, null);
            return;
        }
        var table = world.Characters;
        CharacterCold? carrier = table.TryResolveNext(cold.CarriedBy, out int c) ? table.Cold(c) : null;
        double now = world.GameHours;
        if (carrier is not null && Takes(world, carrier, cold, taking is not null || told is not null))
        {
            taking ??= open[key] = new Taking { Takers = told ?? deeds.FactionName(carrier.Faction), From = at, Since = now, Place = Here(at), Far = told is not null };
            taking.Carrier = cold.CarriedBy;
            (taking.By, taking.Sure, taking.Free) = (null, false, null);
            taking.Far |= Vector3.DistanceSquared(taking.From, at) >= TakingRules.FarEnough * TakingRules.FarEnough;
            if (taking.Far && now - taking.Since >= TakingRules.GoneHours) Tell(world, key, taking);
            return;
        }
        if (taking is null)
        {
            if (told is null) return;
            taking = open[key] = new Taking { Takers = told, Since = now, Place = Here(at), Far = true };     // carried on after a load
        }
        if (carrier is not null)
        {
            if (carrier.IsPlayer && !OtherModsPeople.Runs(world, carrier))
                (taking.By, taking.Sure) = (deeds.Who(world, cold.CarriedBy, carrier), true);
            return;
        }
        if (cold.IsImprisoned || cold.SlaveState == 1)
        {
            (taking.Far, taking.Free) = (true, null);
            Tell(world, key, taking);
            return;
        }
        taking.Free ??= now;
        if (now - taking.Free < TakingRules.OverHours) return;
        open.Remove(key);
        bool wasTold = deeds.Record.TakenBy(key) is not null;
        deeds.Record.SetTaken(key, null);
        // set down in a bed by whoever carried them: a kindness, or nothing of the squad's doing to tell
        if (!taking.Far || !wasTold && taking.By is null && cold.InSomething == HeldState.Bed) return;
        string who = deeds.Record.Display(key);
        string line = TakingRules.Ended(who, taking.Takers, taking.By is { } by ? deeds.Record.Display(by) : null, wasTold);
        Note(world, line, wasTold ? Here(at) : taking.Place, taking.By is { } hero ? [key, hero] : [key]);
    }

    /// <summary>A blow landed on someone: the last one on a carrier says who won the squadmate back, or that it wasn't the squad.</summary>
    internal void Struck(CharacterId victim, string? striker)
    {
        foreach (var taking in open.Values)
            if (!taking.Sure && taking.Carrier == victim) taking.By = striker;
    }

    /// <summary>A squadmate is out of a cage: opened by one of the squad, or by themselves.</summary>
    internal void Freed(World world, CharacterId prisoner, CharacterId by)
    {
        var table = world.Characters;
        if (open.Count == 0 || by.IsNone || !table.TryResolveNext(prisoner, out int p) || table.Cold(p) is not { IsPlayer: true } cold ||
            !table.TryResolveNext(by, out int b) || table.Cold(b) is not { IsPlayer: true } hand || OtherModsPeople.Runs(world, hand)) return;
        if (open.TryGetValue(deeds.Who(world, prisoner, cold), out var taking)) (taking.By, taking.Sure) = (deeds.Who(world, by, hand), true);
    }

    void Tell(World world, string key, Taking taking)
    {
        if (deeds.Record.TakenBy(key) is not null) return;
        deeds.Record.SetTaken(key, taking.Takers);
        Note(world, TakingRules.Taken(deeds.Record.Display(key), taking.Takers), taking.Place, [key]);
    }

    void Note(World world, string line, string place, string[] about)
    {
        if (deeds.Record.SaidLately(line, world.GameHours, 24)) return;         // the same again the same night (Wingwang, five times)
        deeds.Record.Note(line, world.GameHours, place, about);
        RecapLink.Moment(line, place, 50);
        LwMod.Log($"takings: {line}");
        LogTally.Add("squadmates carried off or won back");
    }

    string Here(Vector3 at) => deeds.TownAt(at).Town ?? "the wilds";

    bool Takes(World world, CharacterCold carrier, CharacterCold member, bool already)
    {
        if (carrier.IsPlayer || carrier.Faction < 0 || carrier.Faction == member.Faction || LwDeedsSystem.IsHired(world, carrier)) return false;
        if (deeds.Data is { } data && carrier.Faction < data.Factions.Count && data.Relations.Get(carrier.Faction, world.Player.Faction) >= 50) return false;
        return already || member.SlaveState != 1 && member.Bounties?.Entries.Any(b => b.Faction == carrier.Faction) != true;
    }
}
