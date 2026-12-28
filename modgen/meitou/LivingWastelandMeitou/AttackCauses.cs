namespace LivingWasteland.MeitouMod;

/// <summary>
/// Why TWR's people attack, as the cause of their attack orders: Meitou writes it in the event log's fight line ("attacks Leaf: ...") and
/// other mods show it (Charge Sheet's "The game's note"). Lower case, as the engine's own causes ("a crime alarm"), and naming the mod, so a
/// player reading a log or a charge sheet knows where the fight came from. No engine types: unit tested.
/// </summary>
public static class AttackCauses
{
    public const string Mod = "The Wasteland Remembers";

    /// <summary>A rival's party closing on the squad.</summary>
    public static string Rival(string? name) =>
        string.IsNullOrWhiteSpace(name) ? $"a rival's grudge against the squad ({Mod})" : $"{name.Trim()}'s grudge against the squad ({Mod})";

    /// <summary>A bounty crew, or an outlaw's men, once the usual order has got them nowhere.</summary>
    public static string Sent(string? name) =>
        string.IsNullOrWhiteSpace(name) ? $"sent after the squad ({Mod})" : $"{name.Trim()} was sent after the squad ({Mod})";
}
