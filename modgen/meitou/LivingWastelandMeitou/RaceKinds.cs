// The engine's side of RaceKindRules.cs: the races of a character and of the squad about them.
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public sealed partial record RaceKind
{
    internal bool Fits(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) && world.Characters.Cold(s) is { } cold &&
        Fits(EnglishNames.Race(cold.Race?.Name), world.Squads.Find(cold.SquadId)?.Members.Select(m => RaceOf(world, m)) ?? []);

    static string? RaceOf(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int s) ? EnglishNames.Race(world.Characters.Cold(s)?.Race?.Name) : null;
}
