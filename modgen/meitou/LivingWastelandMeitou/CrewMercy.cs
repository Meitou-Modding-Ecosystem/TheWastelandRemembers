// A bounty crew that has put the whole squad down bandages one of them before it goes, so that one can see to the others (the user, 2026-12-27: "make them
// only bandage one squad mate so that the one can help the others. Have them pick the one that's the best off so they get up sooner"). On the bench a
// squad with nobody standing bled to death to the last, from a crew this mod sent.
//
// Only a crew: an outlaw's men come for revenge. Only when nobody of that side within a kilometre is awake: anybody who is can use a bandage. One of the
// crew who carries a first aid kit does it, by the game's own first aid order, while the others start walking. Two hours at most.
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public static class CrewMercy
{
    const float Near = 800f, Help = 10000f;     // world units (a tenth of a metre)
    const int Hours = 2;                        // game hours

    sealed class Job { public CharacterId Medic, Patient; public string Name = ""; public bool Spoke; }

    static readonly ConditionalWeakTable<World, Dictionary<string, Job>> jobs = new();   // not saved: after a load somebody is picked again

    /// <summary>The hour a crew stops bandaging, whatever is left to do.</summary>
    internal static string Key(string tag) => "@leaving aid " + tag;
    internal static bool Tending(LwCore core, string tag) => core.Get(Key(tag)) != 0;

    static readonly ConditionalWeakTable<World, HashSet<string>> noKit = new();          // said once a party

    /// <summary>They have won: whether one of them stays to bandage somebody.</summary>
    internal static bool Begin(World world, LwCore core, Platoon platoon, string tag, int side)
    {
        if (Pick(world, platoon, tag, side) is not { } job) return false;
        core.Set(Key(tag), (int)world.GameHours + 1 + Hours);
        jobs.GetOrCreateValue(world)[tag] = job;
        return true;
    }

    /// <summary>A look at it each pass. True while one of them is still at it; the others are on their way.</summary>
    internal static bool Tend(World world, LwCore core, Platoon platoon, string tag, string who, int side, Vector2 from, float away)
    {
        int until = core.Get(Key(tag));
        if (until == 0) return false;
        var all = jobs.GetOrCreateValue(world);
        if (platoon.State != PlatoonState.Loaded || world.GameHours >= until || world.Squads.Find(platoon.SquadId) is not { } squad ||
            squad.Members.Any(m => Cold(world, m) is { InCombat: true })) return Stop(core, all, tag, "called off");
        if (!all.TryGetValue(tag, out var job))
        {
            if (Pick(world, platoon, tag, side) is not { } again) return Stop(core, all, tag, "nobody left to do");
            all[tag] = job = again;
        }
        if (Cold(world, job.Patient) is not { Medical: { Dead: false } } patient) return Stop(core, all, tag, "they died");
        if (Cold(world, job.Medic) is not { Medical: { Incapacitated: false } } medic || Pursuit.Captive(medic)) return Stop(core, all, tag, "the medic is down");
        if (!Needs(patient))
        {
            Speech.Say(world, job.Medic, BarkLines.Bandaged(platoon.Id));
            HumanSide.Post(world, side, $"{who} bandaged {job.Name} before they left.");
            return Stop(core, all, tag, $"{job.Name} is bandaged");
        }
        Pursuit.WaitOutside(world, platoon, from, away, busy: job.Medic);
        if (medic.Running?.Row != TaskType.FirstAidOrder)
            world.Defer(new TreatOrder([job.Medic], job.Patient) { Tick = world.Tick + 1 });
        else if (!job.Spoke)
        {
            job.Spoke = true;
            Speech.Say(world, job.Medic, BarkLines.Bandaging(platoon.Id));
        }
        return true;
    }

    static bool Stop(LwCore core, Dictionary<string, Job> all, string tag, string why)
    {
        core.Forget(Key(tag));
        all.Remove(tag);
        LwMod.Log($"pursuit: done bandaging ({why})");
        return false;
    }

    static CharacterCold? Cold(World world, CharacterId id) => world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Cold(slot) : null;

    static Job? Pick(World world, Platoon platoon, string tag, int side)
    {
        if (world.Squads.Find(platoon.SquadId) is not { } squad) return null;
        var table = world.Characters;
        Vector2 At(int slot) => new(table.Next[slot].Position.X, table.Next[slot].Position.Z);
        var theirs = new List<(CharacterId Id, Vector2 At, CharacterCold C)>();
        foreach (var id in squad.Members)
            if (table.TryResolveNext(id, out int s) && table.Next[s].Alive && table.Cold(s) is { Medical: { Incapacitated: false }, InCombat: false } c && !Pursuit.Captive(c))
                theirs.Add((id, At(s), c));
        if (theirs.Count == 0) return null;
        float Off(Vector2 at) => theirs.Min(t => Vector2.Distance(t.At, at));

        var down = new List<(CharacterId Id, Vector2 At, CharacterCold C)>();
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true, Animal: null, Medical: { Dead: false } med } c || c.Faction != side ||
                Pursuit.Captive(c) || Babies.Is(c) || OtherModsPeople.Runs(world, c)) continue;
            var at = At(i);
            if (!med.Incapacitated)
            {
                if (!Children.Is(world, table.IdOf(i), c) && Off(at) <= Help) return null;                     // somebody is awake (crawling will do) to see to the rest
            }
            else if (Off(at) <= Near) down.Add((table.IdOf(i), at, c));
        }
        if (down.Count == 0) return null;
        var best = down.OrderBy(d => Rank(d.C)).First();
        if (!Needs(best.C)) return null;                              // gets up without help
        var medics = theirs.Where(t => HasKit(t.C)).OrderBy(t => t.Id == squad.Leader).ThenBy(t => Vector2.Distance(t.At, best.At)).ToList();
        if (medics.Count == 0)
        {
            if (noKit.GetOrCreateValue(world).Add(tag)) LwMod.Log($"pursuit: nobody in {theirs[0].C.Name}'s party has a first aid kit to leave one of the squad bandaged");
            return null;
        }
        LwMod.Log($"pursuit: {medics[0].C.Name} stays to bandage {best.C.Name}, the best off of {down.Count} down (" +
            string.Join(", ", down.Select(d => FormattableString.Invariant($"{d.C.Name} {Wait(d.C.Medical!):0} s"))) + ")");
        return new Job { Medic = medics[0].Id, Patient = best.Id, Name = best.C.Name };
    }

    /// <summary>Lower is up sooner, and of use: a hand to bandage with, then the seconds until they wake once bandaged.</summary>
    internal static (bool NoHands, bool Robot, float Wait) Rank(CharacterCold c)
    {
        var med = c.Medical!;
        // a skeleton doesn't bleed out, and a first aid kit does nothing for one
        return (!med.ArmWorks(true) && !med.ArmWorks(false), c.Race is { IsRobot: true }, Wait(med));
    }

    /// <summary>
    /// About how many seconds until someone knocked out wakes, with their wounds bandaged. The knockout itself is only minutes (on the bench 138 to
    /// 233 seconds): what holds people for hours is a coma, which lasts until no vital part is under 0, and flesh heals a point in 80 seconds. Picked
    /// by the knockout alone, the one they bandaged lay there longer than two they had left.
    /// </summary>
    internal static float Wait(MedicalState med)
    {
        const float Point = 80f, Blood = 0.3f;                          // the game's: 0.05 x "heal rate mult" 0.25; "blood recovery rate"
        float wait = Math.Max(med.KoTimer, -med.Blood / Blood);
        if (!med.Coma) return wait;
        foreach (var part in med.Parts)
        {
            float under = part.Stun - part.Flesh - part.Rig;
            if (!part.IsVital || under <= 0) continue;
            float points = under / 2 <= part.Stun ? under / 2 : under - part.Stun;      // stun wears off as fast as flesh heals: twice as quick while both do
            wait = Math.Max(wait, points * Point * 100 / Math.Max(1, part.MaxHp));
        }
        return wait;
    }

    /// <summary>Whether a first aid kit still has anything to do on them (the engine's own measure, less the blood still to be made up).</summary>
    internal static bool Needs(CharacterCold c) =>
        c is { Race: { IsRobot: false } race, Medical: { Dead: false } med } && med.FirstAidNeed(race, false, 100, 1000) > MedicalState.AidNeedFloor;

    static bool HasKit(CharacterCold c) => c.Inventory is { } own && (Kit(own.Items) || Kit(own.Backpack?.Contents?.Items));
    static bool Kit(IEnumerable<ItemInstance>? items) => items?.Any(i => i.ItemFunction == ItemInfo.FirstAidKitFunction) == true;
}
