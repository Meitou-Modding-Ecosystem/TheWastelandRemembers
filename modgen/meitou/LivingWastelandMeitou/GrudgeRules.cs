namespace LivingWasteland.MeitouMod;

/// <summary>Which gangs remember the first beating between them and the squad, and under what name (the variables of x_grudges.json). Engine-free.</summary>
public static class GrudgeRules
{
    static readonly HashSet<string> Gangs = new(StringComparer.Ordinal)
    {
        "Shek Kingdom", "Dust Bandits", "Reavers", "Red Sabres", "Starving Bandits", "Band of Bones", "Grass Pirates", "Holy Nation Outlaws", "Cannibals", "Hounds",
        "Blackshifters", "Twinblades",
    };

    public static string? Key(string? faction) =>
        faction is null ? null : faction is "Slave Hunters" or "Slave Traders" ? "Grudge Slavers" : Gangs.Contains(faction) ? "Grudge " + faction : null;
}
