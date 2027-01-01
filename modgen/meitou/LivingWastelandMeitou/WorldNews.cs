// News the helper answers for the rumour lines (Meitou only): what each living named outlaw is up to, and which factions are at war.
//
// Outlaws: every outlaw is always doing one thing (1 raiding, 2 lying low, 3 gathering men, 4 licking wounds), picked from the world's seed,
// the outlaw and the current stretch of days, so it changes every few game days, the same in every run of the same world, and needs no save.
// The rumour lines check it with a condition code (value = the activity) and also need the outlaw's "killed by player" world state false.
// Wars: Meitou's faction campaigns (PopulationSystem.Wars, phase 0 marching, 1 assault, 2 ended): a condition per faction is true while that
// faction runs a campaign against a town (an NPC town or one of the player's), so townsfolk can talk about it. Meitou itself only marches on
// the player's towns. Marches on anyone else's come from mods: Kenshi Ultimate Overhaul and Dynamic Wasteland use the game's campaigns, while
// Dustlife and Supply Lines run their own wars and report the sieges (WastelandApi, "siege-began" with the besieger's name), which count too.
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>The engine part: answers the war conditions from the world's population system.</summary>
public static class WarNews
{
    internal static bool SameFaction(string a, string b)
    {
        string left = Bare(a), right = Bare(b);
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            || FactionAliases.Matches(left, right) || FactionAliases.Matches(right, left);
    }

    static string Bare(string faction) => faction.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? faction[4..] : faction;

    /// <summary>Whether a siege report's town name is the listed town (following translations, renames and base record ids when the world's data is known).</summary>
    static bool TownIs(World world, string where, string town)
    {
        if (string.Equals(TownNames.Clean(EnglishNames.Town(where)), TownNames.Clean(town), StringComparison.OrdinalIgnoreCase)) return true;
        var data = LwState.For(world).Data;
        if (data is null) return false;
        int a = OutlawCampsSystem.NewsTownIndexByName(data, where);
        return a >= 0 && a == OutlawCampsSystem.NewsTownIndexByName(data, town);
    }

    /// <summary>Whether <paramref name="faction"/> is besieging a town, any town or <paramref name="town"/>, in the reports of other mods.</summary>
    public static bool Besieging(World world, string faction, string? town = null)
    {
        foreach (var (who, where) in NewsSystem.For(world)?.Sieges ?? [])
            // reported by the names the game shows, asked for by the English ones (a translated game, #3465)
            if (SameFaction(EnglishNames.Faction(who), faction) &&
                (town is null || TownIs(world, where, town))) return true;
        return false;
    }

    /// <summary>Whether <paramref name="faction"/> (by name) runs a campaign that is not over, against an NPC town (player: false), or a
    /// hostile one against one of the player's towns (player: true).</summary>
    public static bool AtWar(PopulationSystem? population, PopulationData? data, string faction, bool player)
    {
        if (population is null || data is null) return false;
        foreach (var war in population.Wars)
        {
            if (war.Faction < 0 || war.Faction >= data.Factions.Count || !FactionMatch.Matches(data.Factions[war.Faction], faction)) continue;
            foreach (var c in war.Actives)
            {
                if (c.Phase >= 2) continue;
                // Prayer Day, the tax man, Shek tribute and the hive's traders are campaigns against the squad's town too, only not hostile
                // ones, and people warned of an attack (SWEEP.md F3)
                if (player ? c.Target.PlayerTown > 0 && population.CampaignOf(c.CampaignId) is not { IsHostile: false } : c.Target.Site >= 0) return true;
            }
        }
        return false;
    }

    /// <summary>Whether <paramref name="faction"/> runs a campaign that is not over against the NPC town named <paramref name="town"/>.</summary>
    public static bool AttackedBy(PopulationSystem? population, PopulationData? data, string faction, string town)
    {
        if (population is null || data is null) return false;
        foreach (var war in population.Wars)
        {
            if (war.Faction < 0 || war.Faction >= data.Factions.Count || !FactionMatch.Matches(data.Factions[war.Faction], faction)) continue;
            foreach (var c in war.Actives)
            {
                int site = c.Target.Site;
                if (c.Phase < 2 && site >= 0 && site < data.Sites.Count
                    && TownHeatSite.Named(data.Sites[site], town, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }
}
