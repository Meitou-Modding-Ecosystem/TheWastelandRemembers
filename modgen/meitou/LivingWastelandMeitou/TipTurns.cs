using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Tips (a content dialogue's "tip": where to buy a sword, mend a limb, pay off a faction) take turns with ordinary bar talk. The game says the
/// best scoring line that passes, and tips ask for more than most talk does, so in a hall of people with no gossip of their own ten in a row
/// gave a tip in under two hours (#4042's log). Told one, the listener's people hear no other for a while. Kept in memory only.
/// </summary>
internal static class TipTurns
{
    internal const double Hours = 3;

    static readonly ConditionalWeakTable<World, Dictionary<int, double>> told = new();

    internal static bool Due(World world, CharacterId listener) =>
        Faction(world, listener) is not { } faction || !told.TryGetValue(world, out var last) || !last.TryGetValue(faction, out double when) ||
        world.GameHours - when >= Hours;

    internal static void Told(World world, CharacterId listener)
    {
        if (Faction(world, listener) is { } faction) told.GetOrCreateValue(world)[faction] = world.GameHours;
    }

    static int? Faction(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int slot) ? world.Characters.Cold(slot)?.Faction : null;
}
