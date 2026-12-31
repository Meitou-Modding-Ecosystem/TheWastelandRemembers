// Where the squad has been. "You have been north, heretic? I can smell it" and "You've been in the red grass" were said to a squad that had never
// left The Hub (the test bench, 2026-12-23): twenty lines knew something about the player that nobody had checked. The lines ask now, and this
// keeps the hour one of the squad was last in each region they ask about, with the helper's other numbers in the save.
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static class Been
{
    internal sealed record Place(int Code, List<string> Regions);

    /// <summary>The regions (biome group ids) any line asks about.</summary>
    internal static HashSet<string> Regions = [];
    const string Prefix = "@been ";

    internal static void Look(World world, PopulationData data, LwCore core)
    {
        if (Regions.Count == 0 || data.Biomes is not { } biomes) return;
        var table = world.Characters;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true }) continue;
            var (x, z) = CampRules.CellOf(table.Next[i].Position.X, table.Next[i].Position.Z);
            if (x is < 0 or >= CampRules.Cells || z is < 0 or >= CampRules.Cells || biomes.GroupOf(x, z) is not (>= 0 and var g)) continue;
            string region = biomes.Groups[g].Id;
            int hour = Math.Max(1, (int)world.GameHours);
            if (Regions.Contains(region) && core.Get(Prefix + region) != hour) core.Set(Prefix + region, hour);
        }
    }

    /// <summary>Whole game days since one of the squad was in one of these regions (a very long time: never).</summary>
    internal static int DaysSince(LwCore core, IEnumerable<string> regions, double hours)
    {
        int last = 0;
        foreach (string region in regions) last = Math.Max(last, core.Get(Prefix + region));
        return last == 0 ? int.MaxValue : Math.Max(0, (int)(hours - last) / 24);
    }
}
