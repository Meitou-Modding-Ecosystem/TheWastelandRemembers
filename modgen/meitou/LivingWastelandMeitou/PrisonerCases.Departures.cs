using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public sealed partial class PrisonerCases
{
    internal static bool NativeDeparturesEnabled => LifecycleWatch.HasHeldCause && LwMod.Settings.PrisonerCases;

    internal void CageDeparted(World world, CharacterId id, CharacterCold captive, string fixture, object change)
    {
        if (captive.Medical is not { Dead: false } || captive.IsPlayer ||
            world.Uniques.RecordOf(id) is not { } record || cases.GetValueOrDefault(record) is not { Outcome: End.Open } c ||
            c.Cage != fixture || world.Fixtures.Find(fixture) is not { } cage || SquadCageSite(world, cage) is null) return;

        var cause = LifecycleWatch.HeldCauseName(change) switch
        {
            "Released" => ReleasedBySquad(world, id, change) ? End.SquadReleased : End.Released,
            "GotOut" => End.Escaped,
            "Bailed" => End.Bailed,
            "Bought" => End.Bought,
            _ => End.Open,
        };
        if (cause != End.Open) cases[record] = c with { PendingDeparture = cause };
    }

    static bool ReleasedBySquad(World world, CharacterId captive, object change) =>
        LifecycleWatch.HeldActor(change) is { IsNone: false } releaser && releaser != captive &&
        world.Characters.TryResolveNext(releaser, out int slot) &&
        world.Characters.Cold(slot) is { IsPlayer: true, Animal: null } actor && !OtherModsPeople.Runs(world, actor);
}
