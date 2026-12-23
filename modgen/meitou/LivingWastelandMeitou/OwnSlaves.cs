using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// The squad's own slaves: held by the player's faction, and other people still. Vanilla never makes one; Open Arms does (Workshop 3849771364) and
/// has an overseer let them out to work each morning and lock them in at night, so out of the cage isn't out of the squad's hands.
/// </summary>
internal static class OwnSlaves
{
    /// <summary>One who does as told (slave state 1). One who has broken loose (2) doesn't count.</summary>
    internal static bool Obeys(World world, CharacterCold c) =>
        c is { IsPlayer: false, SlaveState: 1, SlaveOwner: >= 0 } && c.SlaveOwner == world.Player.Faction;
}
