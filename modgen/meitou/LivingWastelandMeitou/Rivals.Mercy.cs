// What a beaten rival makes of being let live (roadmap 2.199 b; the user, 2026-12-28: a grateful rival really calls the hunt off, once).
// The squad had them down and walked away, or bandaged them. When they next set out it's settled which it is (RivalStoryRules.Choose):
// - bitter: the hunt goes on, as it always did;
// - grateful: they come up under a truce (Truces.cs), say why, and go. The rivalry is over, unless the squad strikes them: then the hunt is back
//   on, and there is no second time;
// - torn: they come to fight, but if they put the squad down they leave everybody be, once, and walk away under a truce.
// No truce to be had (Meitou before 0.24): nobody is grateful or torn.
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    const float PeaceFrom = 2500, PeaceWords = 250, PeaceOff = 3500;   // world units, ten to the metre; a truce ends at 3000 (Truces.Parted)

    const string LeftForDead = "was left for dead by your squad";       // not said of one the squad bandaged

    /// <summary>One of the squad used a first aid kit on <paramref name="patient"/>.</summary>
    internal void Bandaged(World world, CharacterId patient, string medic)
    {
        if (patient.IsNone || !LwMod.Settings.Rivals) return;
        if (hurt.TryGetValue(patient, out var h)) h.Bandaged = true;             // the fight isn't over yet, or no rival made of them yet
        foreach (var r in rivals)
        {
            if (r.Phase != Phase.Recovering || r.Id != patient || r.Let != LetBe.Left || !IsRival(world, r, r.Id)) continue;
            r.Let = LetBe.Bandaged;
            if (!r.Told && r.Grudge.StartsWith(LeftForDead, StringComparison.Ordinal)) r.Grudge = "barely survived your squad" + r.Grudge[LeftForDead.Length..];
            LwMod.Log($"rivals: {medic} bandaged {r.Name}");
        }
        PulledThrough(world, patient, medic);
    }

    /// <summary>The fight left them dying, so nobody was made a rival (TooFarGone). The squad's bandages saved them: it's them after all.
    /// (Bench, 2026-12-28: the medic was still at work when the fight was counted, and the very one whose life was saved was forgotten.)</summary>
    void PulledThrough(World world, CharacterId patient, string medic)
    {
        int at = bleedingOut.FindIndex(b => b.Id == patient);
        if (at < 0) return;
        if (world.GameHours - bleedingSince > RivalRules.SameFight || rivals.Count(r => r.Holds) >= Slots || rivals.Any(r => !r.Told)) { bleedingOut = []; return; }
        var table = world.Characters;
        if (!table.TryResolveNext(patient, out int s) || !table.Next[s].Alive || table.Cold(s) is not { } cold || TooFarGone(cold)) return;   // not out of danger yet
        var h = bleedingOut[at].H;
        bleedingOut = [];
        if (Pursuit.Captive(cold) || rivals.Any(r => r.Id == patient || r.Name == cold.Name)) return;
        h.Bandaged = true;
        backups = [];                                        // of an earlier fight
        LwMod.Log($"rivals: {medic} saved {cold.Name}'s life");
        Make(world, patient, s, cold, h);
    }

    static LetBe LetLive(Hurt? h) => h is not { } fight || !(fight.Downed || fight.Defeated) ? LetBe.None : fight.Bandaged ? LetBe.Bandaged : LetBe.Left;

    /// <summary>They set out: what they'll do when they find the squad.</summary>
    void MakeUpTheirMind(World world, Rival r)
    {
        if (r.Mind != Mind.Open) return;
        r.Mind = r.Let == LetBe.None || r.Joins ? Mind.Bitter
            : RivalStoryRules.Choose(r.Let == LetBe.Bandaged, r.Grudge.StartsWith("lost ", StringComparison.Ordinal) || r.Grudge.StartsWith("watched ", StringComparison.Ordinal),
                r.Limb is LimbStory.Looted or LimbStory.Said || r.Limb == LimbStory.Lying && SquadCarries(world, r), r.Spent || !Truces.Available, Spread(r.Name + ":mind", r.Returns, 100));
        LwMod.Log($"rivals: {r.Name} was {(r.Let switch { LetBe.Bandaged => "bandaged", LetBe.Left => "left alive", _ => "not at the squad's mercy" })}: {r.Mind.ToString().ToLowerInvariant()}");
    }

    /// <summary>A grateful rival near the squad: a truce, up to them, the words, and it's over. True: this pass has seen to them.</summary>
    bool MakePeace(World world, Rival r, CharacterCold? cold, Platoon? party)
    {
        var table = world.Characters;
        if (r.Mind != Mind.Grateful || cold is null || !table.TryResolveNext(r.Id, out int me)) return false;
        var at = table.Next[me].Position;
        // anybody of the squad will do for a truce, asleep or fighting somebody else too: with nobody free to talk they wait, and don't attack
        // (from a review of the code: they were sent at a squad that was asleep in its camp)
        if (NearestOfTheSquad(world, at, PeaceFrom) is not { } mate) { r.Peace = false; return false; }      // parted again: the truce ends by itself, and that's nobody's doing
        var (who, there, near) = mate;
        if (near > PeaceWords && data is not null && HuntersSystem.TownAround(data, [(there.X, there.Z)]) is not null) { r.Peace = false; return false; }
        if (Speech.Wordless(world, r.Id)) { ChangeMind(r, "can't say it"); return false; }
        if (!Truces.Holds(world, cold.SquadId))
        {
            if (r.Peace) { ChangeMind(r, "the truce was broken"); return false; }
            if (!Truces.Begin(world, r.Id, who, 24, $"{r.Name} means to call it square")) { ChangeMind(r, "no truce to be had"); return false; }
        }
        r.Peace = true;
        if (cold.InCombat || cold.Medical is not { Incapacitated: false }) return true;
        if (party is not null) Pursuit.WaitOutside(world, party, new Vector2(there.X, there.Z), PeaceWords, busy: r.Id);   // their people wait where they are
        if (near > PeaceWords)
        {
            if (Vector2.Distance(table.Next[me].Goal, new(there.X, there.Z)) > 100 || cold.Running?.Row != TaskType.TravelToTargetPackage)
                TaskStart.Walk(world, me, new Vector2(there.X, there.Z), 0, TaskType.TravelToTargetPackage, TaskSource.Order);
            return true;
        }
        if (Speech.Speaking(world, r.Id)) return true;                          // about their arm, say: one thing at a time
        if (!Enumerable.Range(0, table.HighWater).Any(s => Vector3.Distance(table.Next[s].Position, at) <= PeaceWords && Anniversaries.CanSpeak(world, s) is not null))
            return true;                                                        // nobody to tell it to just now
        ulong roll = (ulong)Spread(r.Name + ":square", r.Returns, 100);
        string line = r.Counting ? TallyRules.Square(r.Let == LetBe.Bandaged, roll) : RivalStoryRules.Square(r.Let == LetBe.Bandaged, roll);
        Speech.Say(world, r.Id, line);
        LwMod.Log($"rivals: {r.Name}: \"{line}\"");
        (r.X, r.Z) = (at.X, at.Z);
        BeginRecovery(r, world.GameHours);
        LetGo(world, r);
        (r.Phase, r.Spent, r.Escaping) = (Phase.Settled, true, true);
        LogTally.Add("rivals at peace");
        Tell(world, $"{r.Name} has called off the hunt.", $"{r.Name} found the squad, and called it square.", 65, at);
        wordsDirty = true;
        return true;
    }

    static void ChangeMind(Rival r, string why)
    {
        (r.Mind, r.Spent) = (Mind.Bitter, true);
        LwMod.Log($"rivals: {r.Name} hunts on after all ({why})");
    }

    /// <summary>A settled rival walks away, and once out of the way they live their own life.</summary>
    void SeeOff(World world, Rival r, List<(float X, float Z)> players)
    {
        if (!r.Escaping) return;
        Resolve(world, r);
        var cold = !r.Id.IsNone && world.Characters.TryResolveNext(r.Id, out int s) ? world.Characters.Cold(s) : null;
        if (cold is not null && Pursuit.Captive(cold)) { PartWith(world, r, TaggedPlatoon(world, r)); return; }      // whoever has them, it's not for us to walk that party off
        var party = CurrentParty(world, r, cold);
        if (party is { Dead: false, State: PlatoonState.Loaded } && cold is not null && world.Characters.TryResolveNext(r.Id, out int me))
        {
            var at = world.Characters.Next[me].Position;
            var near = Pursuit.Nearest(players, at.X, at.Z);
            if (Vector2.Distance(new(near.X, near.Z), new(at.X, at.Z)) < Truces.Parted)
            {
                Pursuit.WaitOutside(world, party, new Vector2(near.X, near.Z), PeaceOff);
                return;
            }
        }
        if (party is null && WalksOffAlone(world, r, cold, players, PeaceOff)) return;
        PartWith(world, r, party);
        LwMod.Log($"rivals: {r.Name} went their own way");
    }

    static void PartWith(World world, Rival r, Platoon? party)
    {
        r.Escaping = false;
        if (party is not null)
        {
            Pursuit.StopRival(world, party);
            PlatoonRetention.Release(world, party, TagOf(r));
            if (Pursuit.ReadTag(party) == TagOf(r)) Untag(party);
            Pursuit.Release(party);
        }
        r.PlatoonId = -1;
    }

    /// <summary>The party isn't its rival's any more. A drafted one keeps the tag: that's how <see cref="DropDrafted"/> knows it for ours, and the game never clears it.</summary>
    static void Untag(Platoon party) { if (!WildTake.Drafted(party)) Pursuit.Mark(party, ""); }

    /// <summary>A place for a new rival, and whoever stood there is forgotten: one who is done with the squad last, as striking them brings them back.</summary>
    int FreeSlot(World world)
    {
        int slot = Enumerable.Range(0, Slots).Where(k => rivals.All(r => !r.Holds || r.Slot != k)).OrderBy(k => rivals.Any(r => r.Slot == k && r.Phase == Phase.Settled)).First();
        foreach (var r in rivals.Where(r => r.Slot == slot && r.Escaping && r.Phase == Phase.Settled)) PartWith(world, r, TaggedPlatoon(world, r));
        rivals.RemoveAll(r => r.Slot == slot);
        return slot;
    }

    /// <summary>The nearest living one of the squad within <paramref name="within"/> of <paramref name="at"/>, whatever they're doing.</summary>
    static (CharacterId Id, Vector3 At, float Distance)? NearestOfTheSquad(World world, Vector3 at, float within)
    {
        var table = world.Characters;
        (CharacterId, Vector3, float)? best = null;
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { IsPlayer: true, Animal: null, Medical.Dead: false } mate && !OtherModsPeople.Runs(world, mate) &&
                Vector3.Distance(table.Next[s].Position, at) is var d && d < within) (best, within) = ((table.IdOf(s), table.Next[s].Position, d), d);
        return best;
    }

    /// <summary>A rival with no party of their own near the squad: walks straight away from it. True while they're still on their way.
    /// (Bench, 2026-12-28: one who had called it square stood beside the squad for hours.)</summary>
    static bool WalksOffAlone(World world, Rival r, CharacterCold? cold, List<(float X, float Z)> players, float radius)
    {
        if (cold is null || cold.Medical is not { Incapacitated: false } || cold.IsImprisoned || !cold.CarriedBy.IsNone || players.Count == 0
            || !world.Characters.TryResolveNext(r.Id, out int me)) return false;
        var at = world.Characters.Next[me].Position;
        var (x, z) = Pursuit.Nearest(players, at.X, at.Z);
        var away = new Vector2(at.X - x, at.Z - z);
        if (away.Length() >= Truces.Parted) return false;
        if (cold.InCombat) return true;
        away = away.Length() < 1 ? Vector2.UnitX : Vector2.Normalize(away);
        var goal = world.Characters.Next[me].Goal;
        bool going = cold.Running?.Row == TaskType.TravelToTargetPackage && Vector2.Distance(new(goal.X, goal.Y), new(x, z)) > Truces.Parted;
        if (!going) TaskStart.Walk(world, me, new Vector2(x, z) + away * radius, 0, TaskType.TravelToTargetPackage, TaskSource.Order);
        return true;
    }

    /// <summary>The squad strikes one who had called it square, or came to: that's the end of that.</summary>
    void PeaceBroken(World world, Rival r)
    {
        if (r.Phase == Phase.Hunting && r.Mind == Mind.Grateful) { ChangeMind(r, "the squad struck them"); return; }
        if (r.Phase != Phase.Settled || r.Turned || rivals.Any(o => o != r && o.Holds && o.Slot == r.Slot)) return;
        BeginRecovery(r, world.GameHours + HuntHours(0));
        bool quit = r.Quit == Quit.Gone;
        if (quit) TakeBack(world, r);
        (r.Phase, r.Mind, r.Spent, r.Spotted) = (Phase.Hunting, Mind.Bitter, true, true);
        (r.Prepared, r.Exposed, r.ExposedAt) = (true, true, world.GameHours);
        if (!Speech.Wordless(world, r.Id)) Speech.Say(world, r.Id, quit ? RivalStoryRules.Undone((ulong)Spread(r.Name + ":broken", r.Returns, 100)) : RivalStoryRules.Broken((ulong)Spread(r.Name + ":broken", r.Returns, 100)));
        if (quit) Tell(world, $"{r.Name} had given up. Not any more.", $"{r.Name} had given up on the squad, until the squad struck them.", 0);
        else Tell(world, $"{r.Name} had called it square. Not any more.", $"{r.Name} had called it square, until the squad struck them.", 0);
        wordsDirty = true;
    }

    /// <summary>A torn rival has beaten the squad: they leave everybody be, this once.</summary>
    bool SparesThem(World world, Rival r, CharacterCold? cold)
    {
        if (r.Phase != Phase.Hunting || r.Mind != Mind.Torn || cold is null || cold.Medical is not { Incapacitated: false } || Speech.Wordless(world, r.Id)) return false;
        // the nearest: with two players on a server a truce is with one of them, and it has to be the one they beat
        if (!world.Characters.TryResolveNext(r.Id, out int me) || NearestOfTheSquad(world, world.Characters.Next[me].Position, float.MaxValue) is not { } mate ||
            !Truces.Begin(world, r.Id, mate.Id, 6, $"{r.Name} pays the squad back for letting them live")) return false;
        string line = RivalStoryRules.Spared(r.Let == LetBe.Bandaged, (ulong)Spread(r.Name + ":spared", r.Returns, 100));
        Speech.Say(world, r.Id, line);
        LwMod.Log($"rivals: {r.Name}: \"{line}\"");
        LogTally.Add("rivals who spared the squad");
        return r.Spent = true;
    }
}
