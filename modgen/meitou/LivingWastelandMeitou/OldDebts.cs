// People the squad freed or saved say so when they meet again (content/x_memory.json, mem_*_love). Meitou, like the game, passes over the
// "I see a stranger" event for someone the speaker's squad remembers kindly, and "I see an ally" needs an allied faction, so nothing was ever
// raised for them (SWEEP.md F13). This raises an event only these lines use.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

public sealed class OldDebts
{
    internal const int ThanksEvent = 74;           // EV_CROWD_TRIGGERED: vanilla's packages have nothing on it and Meitou never raises it on its own
    const float Near = 120;                         // world units (12 m)
    const double Rest = 24;                         // game hours before the same squad brings it up again
    readonly Dictionary<int, double> said = [];

    internal void Look(World world, DialogueSystem talk)
    {
        var table = world.Characters;
        var hot = table.Previous;
        List<(CharacterId Id, Vector3 At)>? squad = null;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || hot[s].Dormant || table.Cold(s) is not { IsPlayer: true, Animal: null } c || Pursuit.Captive(c) || OtherModsPeople.Runs(world, c)) continue;
            if (c.InCombat) return;
            if (c.Medical is { Incapacitated: true } || !c.CarriedBy.IsNone) continue;
            (squad ??= []).Add((table.IdOf(s), hot[s].Position));
        }
        if (squad is null) return;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || hot[s].Dormant || table.Cold(s) is not { IsPlayer: false, Animal: null, InCombat: false, IsImprisoned: false, SquadId: >= 0 } c) continue;
            if (c.SlaveState == 1 || !c.CarriedBy.IsNone || c.Medical is { Incapacitated: true }) continue;
            if (said.TryGetValue(c.SquadId, out double last) && world.GameHours - last is >= 0 and < Rest) continue;
            var at = hot[s].Position;
            foreach (var (id, p) in squad)
            {
                if (Vector3.DistanceSquared(p, at) > Near * Near) continue;
                if ((talk.Memory.Find(world, c.SquadId, id)?.Long & MemoryTag.LoveMask) is not > 0) break;   // one memory for the whole player side
                var npc = table.IdOf(s);
                if (Sleep.Is(world, npc) || !TalkPacer.Exempt(() => talk.FireEvent(world, npc, id, ThanksEvent))) break;
                said[c.SquadId] = world.GameHours;
                LogTally.Add("old debts remembered");
                return;
            }
        }
    }
}
