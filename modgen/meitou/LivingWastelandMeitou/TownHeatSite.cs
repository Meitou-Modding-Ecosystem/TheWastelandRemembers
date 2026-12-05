using Meitou.Data.Gameplay;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

internal static class TownHeatSite
{
    internal static bool Inhabited(TownSite site) => site.Town.Type is
        TownType.Town or TownType.Village or TownType.Outpost or TownType.SlaveCamp or TownType.Military or TownType.Prison;

    internal static bool Closed(PopulationData? data, int site) =>
        data is not null && site >= 0 && site < data.Sites.Count && !Inhabited(data.Sites[site]);

    // Unknown names can come from other mods. Only reject names and nodes that we can positively identify.
    internal static bool Closed(PopulationData? data, string town, string node = "")
    {
        if (data is null) return false;
        bool found = false, inhabitedName = false;
        foreach (var site in data.Sites)
        {
            if (node.Length > 0 && NewsSystem.NodeOf(site) == node) return !Inhabited(site);
            if (site.Town.Name != town && site.Record.Name != town) continue;
            found = true;
            inhabitedName |= Inhabited(site);
        }
        return found && !inhabitedName;
    }
}
