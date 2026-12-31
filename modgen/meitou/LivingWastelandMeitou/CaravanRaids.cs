// Named outlaws behind Supply Lines' caravan raids (roadmap 2.135 item 3). PZA's Supply Lines tells the world's news that a caravan was raided on
// the road between two towns. When that road runs through ground where a named outlaw is raiding just now, the news says whose lot people think it
// was, and the raid counts towards that outlaw's price like one more spell of raiding. Read only: nothing is asked of Supply Lines' caravans.
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    /// <summary>Whoever leads a named outlaw's gang, for the blame.</summary>
    internal sealed record Culprit(int Index, string Name, string Record);

    static string CaravansKey(string record) => "@caravans " + record;
    static string CaravanSpellKey(int index) => "@caravan spell " + index;

    /// <summary>The caravans people put down to the gang's leader, each counting as one more spell of raiding.</summary>
    internal static int CaravansOf(World world, string record) => LwState.For(world).Core.Get(CaravansKey(record));

    /// <summary>
    /// The raiding outlaw whose ground the road covers most of; null when there is none. Nobody is named twice in one spell of raiding, for a
    /// caravan of their own people, or while one of the squad is near enough to that road to have seen who it was.
    /// </summary>
    internal Culprit? CaravanCulprit(World world, (float X, float Z) from, (float X, float Z) to, string faction)
    {
        if (data is not { } d) return null;
        if (PlayerPositions(world).Any(p => CaravanRaidRules.Distance(p, from, to) < CampRules.MoveClearance)) return null;
        var road = CaravanRaidRules.Cells(from, to);
        var core = LwState.For(world).Core;
        (Culprit Who, int Covered, ulong Draw)? best = null;
        foreach (var o in outlaws)
        {
            if (LeaderAtLarge(world, o) is not { } who || core.Get(CaravanSpellKey(o.Index)) == (int)OutlawNews.Period(o.Index, world.GameHours) + 1) continue;
            var struck = who.Record == o.Character ? book.StruckOf(o.Index) : null;
            if (o.Cave || CampRules.Doing(world.Seed, o.Index, world.GameHours, struck) != OutlawNews.Raiding || OwnPeople(d, o, faction)) continue;
            if (d.Biomes is null && !cellsOf.ContainsKey(o.Index)) continue;
            int covered = CellsOf(d, o).Count(road.Contains);
            if (covered == 0) continue;
            // several share a region: the same raid always goes to the same one of them, and not always to the first in the list
            ulong draw = Rng.StableHash($"lw:caravan:{o.Name}:{OutlawNews.Period(o.Index, world.GameHours)}");
            if (best is not { } b || covered > b.Covered || covered == b.Covered && draw < b.Draw) best = (who, covered, draw);
        }
        return best?.Who;
    }

    Culprit? LeaderAtLarge(World world, CampCode o)
    {
        if (o.Successor is { } sc && SuccessorLeads(world, o.Index))
            return HeldTruth.AtLarge(world, sc.Character) && CanLead(world, sc) ? new(o.Index, sc.Name, sc.Character) : null;
        return world.Uniques.StateOf(o.Character) == UniqueState.Alive && !JoinedPlayer(world, o) && !InChains(o.Character)
            ? new(o.Index, o.Name, o.Character) : null;
    }

    static bool OwnPeople(PopulationData d, CampCode o, string faction)
    {
        if (faction.Length == 0 || d.Db.Find(o.Squad) is not { } squad) return false;
        string id = squad.GetReferences("faction").FirstOrDefault().TargetStringId ?? "";
        return id == faction || d.Db.Find(id) is { } theirs && (string.Equals(theirs.Name, faction, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(theirs.BaseName, faction, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Counts the raid towards the price of whoever was blamed for it.</summary>
    internal static void BlameCaravan(World world, Culprit who, string place)
    {
        var core = LwState.For(world).Core;
        core.Set(CaravanSpellKey(who.Index), (int)OutlawNews.Period(who.Index, world.GameHours) + 1);
        int count = core.Get(CaravansKey(who.Record)) + 1;
        core.Set(CaravansKey(who.Record), count);
        LwMod.Log($"caravan raid: near {place}, put down to {who.Name} ({count} so far); their price grows");
        if (PlaytestLog.Enabled) PlaytestLog.Event(world, "caravan raid", who.Record, "blamed", $"{who.Name} near {place}, {count} so far");
    }
}
