using System.Runtime.CompilerServices;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

// One person in a squad offers work (roadmap 2.154, Jame: "every single NPC in a squad can be spoken with to offer jobs"): whoever carries the most of
// our offers, their leader first, among those who are there and may offer at all. Work only someone else in the squad carries (another race, a named
// character) stays with that person. This check comes first on every offer, so everyone else drops out before its dearer ones: Meitou asks everyone
// the squad can see whether they'd talk.
internal static class OfferGivers
{
    static readonly ConditionalWeakTable<World, Round> rounds = new();
    static readonly ConditionalWeakTable<PopulationData, Dictionary<(string Record, string Template, bool Leads), IReadOnlyList<Offer>>> carried = new();

    // The offers a character's own dialogue holds: the offer's number, and the races it is written for.
    readonly record struct Offer(int Number, DialogueNode Root);

    // What one tick worked out, by squad.
    sealed class Round
    {
        public long Tick = -1;
        public readonly Dictionary<int, Dictionary<int, CharacterId>> Squads = [];
    }

    /// <summary>Whether <paramref name="speaker"/> is the one in their squad who makes offer <paramref name="number"/> (1 is the first of
    /// <paramref name="offers"/>, the offers' dialogue ids).</summary>
    internal static bool Makes(World world, CharacterId speaker, int number, IReadOnlyDictionary<string, int> offers, LwMod.BusinessSpeakers? business)
    {
        if (!world.Characters.TryResolveNext(speaker, out int slot) || world.Characters.Cold(slot) is not { } cold) return false;
        if (cold.SquadId < 0 || world.Squads.Find(cold.SquadId) is not { } squad || LwState.For(world).Data is not { } data)
            return LwMod.MayOfferWork(world, speaker);

        var round = rounds.GetOrCreateValue(world);
        lock (round)
        {
            if (round.Tick != world.Tick)
            {
                round.Tick = world.Tick;
                round.Squads.Clear();
            }
            if (!round.Squads.TryGetValue(squad.Id, out var givers))
            {
                // a squad sent after the player has no work for them (Bric3d, dn: a rival they had patched up kept refusing them a job)
                if (Pursuit.HuntsPlayer(world, squad.Id))
                {
                    round.Squads[squad.Id] = [];
                    return false;
                }
                // the leader first, then the others in squad order
                var members = squad.Members.Where(m => m != squad.Leader).Prepend(squad.Leader)
                    .Select(m => (m, Carries(world, m, squad.TemplateId, m == squad.Leader, data, offers, business)))
                    .Where(m => m.Item2.Count > 0).ToList();
                round.Squads[squad.Id] = givers = GiverRules.Share(members);
            }
            return givers.TryGetValue(number, out var giver) && giver == speaker;
        }
    }

    static IReadOnlyCollection<int> Carries(World world, CharacterId who, string template, bool leads, PopulationData data,
        IReadOnlyDictionary<string, int> offers, LwMod.BusinessSpeakers? business)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(who, out int slot) || !table.Next[slot].Alive || table.Next[slot].Dormant || CarrySystem.Asleep(table, slot) ||
            table.Cold(slot) is not { Animal: null, IsPlayer: false, IsImprisoned: false, CarriedBy.IsNone: true } cold ||
            cold.Medical is { Dead: true } or { Incapacitated: true } || !LwMod.MayOfferWork(world, who) ||
            business is not null && LwMod.DoesBusiness(world, who, business)) return [];

        var known = carried.GetOrCreateValue(data);
        IReadOnlyList<Offer>? found;
        lock (known)
        {
            if (!known.TryGetValue((cold.RecordId, template, leads), out found))
                known[(cold.RecordId, template, leads)] = found =
                    [.. data.Dialogue.SetFor(cold.RecordId, template, leads, player: false, animal: false).For(DialogueEvents.PlayerTalkToMe)
                        .Where(n => offers.ContainsKey(n.StringId) && (n.IsCharacter.Count == 0 || n.IsCharacter.Contains(cold.RecordId)))
                        .Select(n => new Offer(offers[n.StringId], n))];
        }
        return [.. found.Where(o => o.Root.MyRace.Count == 0 || cold.Race is { } race && data.Dialogue.RaceMatches(race.StringId, o.Root.MyRace))
            .Select(o => o.Number)];
    }
}
