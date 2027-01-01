using Meitou.Data.Gameplay;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Matches a loaded faction against the English people name TWR's rules and data know it by, following other mods' renames and aliases
/// (e.g. Kaizo/UWE's Painted Tribe and the cannibal tribes for "Cannibals"), and the vanilla record id as a last resort.
/// </summary>
internal static class FactionMatch
{
    public static bool Matches(FactionData faction, string people) =>
        FactionAliases.Matches(people, EnglishNames.Faction(faction.BaseName), faction.Id)
        || FactionAliases.Matches(people, EnglishNames.Faction(faction.Name), faction.Id);

    public static bool Matches(PopulationData? data, int faction, string people) =>
        data is not null && faction >= 0 && faction < data.Factions.Count && Matches(data.Factions[faction], people);
}
