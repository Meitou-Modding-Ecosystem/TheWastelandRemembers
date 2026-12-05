using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class ContractOffers
{
    const float PartyRange = 1000;

    internal static bool Allows(World world, CharacterId subject, int offer)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(subject, out int speaker) || table.Cold(speaker) is not { Carrying.IsNone: true })
            return false;
        if (offer == 1) return true;

        var centre = table.Next[speaker].Position;
        float first = 0, second = 0, third = 0;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            ref readonly var hot = ref table.Next[slot];
            if (!hot.Alive || hot.Dormant || Vector3.DistanceSquared(hot.Position, centre) > PartyRange * PartyRange ||
                table.Cold(slot) is not { IsPlayer: true, Animal: null, IsImprisoned: false, CarriedBy.IsNone: true,
                    Medical: { Dead: false, Incapacitated: false }, Stats: { } stats } actor || OtherModsPeople.Runs(world, actor)) continue;

            float attack = Math.Max(stats[StatsEnumerated.MeleeAttack], Math.Max(stats[StatsEnumerated.MartialArts], stats[StatsEnumerated.Crossbows]));
            float defence = Math.Max(stats[StatsEnumerated.MeleeDefence], stats[StatsEnumerated.Dodge]);
            float rating = 0.5f * attack + 0.25f * (defence + stats[StatsEnumerated.Toughness]);
            if (rating > first) (first, second, third) = (rating, first, second);
            else if (rating > second) (second, third) = (rating, second);
            else if (rating > third) third = rating;
        }

        float strength = first + 0.18f * second + 0.10f * third;
        // A small number of authored offers can sit at the upper edge of a party's ability.
        return offer switch { 2 => strength >= 23, 3 => strength >= 43, 6 => strength >= 19, 7 => strength >= 39, _ => false };
    }

    internal static bool CarryingTarget(World world, CharacterId subject, string record)
    {
        var table = world.Characters;
        return table.TryResolveNext(subject, out int speaker) && table.Cold(speaker) is { } player &&
            table.TryResolveNext(player.Carrying, out int captive) && table.Cold(captive)?.RecordId == record;
    }
}
