// Lookout calls (Living Wasteland only; the "Lookout calls" setting; lines: content/lookout.json, said on EV_SOUND_THE_ALARM, an event
// nothing else uses and Meitou never fires itself).
//
// Every 3 seconds: a hostile person (a faction at -30 or worse with the player's, or bandits who attack anyone, standing, loaded) within 150 m of a squad member who is
// not fighting makes the nearest free squad member call it out; the line is chosen by the target's faction ("Dust Bandits on the ridge!"),
// and a squadmate may answer. Each enemy squad is called once per 6 game hours, never while the squad fights, and at most one call every
// 2 minutes of play, so it stays a warning and never chatter.
//
// Some enemies are called only once they are close (WorldKinds.LookoutRange): Fogmen live in the fog, where no one sees them at 150 m, so they are
// called at 30 m. The range has to be here, not in a line's condition: the first call marks the squad for 6 hours even when no line
// fits, so a line that waits for 30 m would almost never be said.
//
// A few (WorldKinds.CallsAgainClose: cannibals, Skin Bandits) get one more call when the squad already called closes to 30 m and no one
// is fighting yet ("They're on us!", roadmap 2.51). Once per squad per 6 hours, like the first; it needs only 10 seconds since the last
// call, not 2 minutes (a running pack covers 150 m in less). The close lines pick themselves with target_near < 40 (content/lookout.json).
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed class Lookout
{
    public const int AlarmEvent = 6;                // EV_SOUND_THE_ALARM
    internal static float RangeFor(string faction, string? record = null) => WorldKinds.LookoutRange(faction, record);
    const double SquadAgain = 6;                     // game hours before the same enemy squad is called again
    const long Quiet = 30 * 120;                     // ticks (2 minutes) between two calls
    const long CloseQuiet = 30 * 10;                 // ticks (10 seconds) before a close call

    readonly Dictionary<int, double> called = [];    // enemy squad id -> game hours it was called
    readonly Dictionary<int, double> calledClose = [];  // enemy squad id -> game hours it was called again up close
    long? lastCall;

    public void Look(World world, Meitou.Simulation.Dialogue.DialogueSystem? talk, PopulationData? data)
    {
        long since = lastCall is long last && world.Tick >= last ? world.Tick - last : long.MaxValue;
        if (talk is null || data is null || world.Player.Faction < 0 || since < CloseQuiet) return;
        bool onlyClose = since < Quiet;
        var table = world.Characters;
        var hot = table.Previous;
        var squad = new List<(CharacterId Id, Vector3 At)>();
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } c ||
                c.Medical is { Dead: true } or { Incapacitated: true } ||
                Pursuit.Captive(c) ||                                 // at work in Rebirth, every guard was "Holy Nation, and they've seen us" (Pengo1)
                OtherModsPeople.Runs(world, c)) continue;
            if (c.InCombat) return;                                   // a fight is on: no calls
            var caller = table.IdOf(s);
            if (!Sleep.Is(world, caller) && !CardTable.Busy(world, caller)) squad.Add((caller, hot[s].Position));   // 2.88: not from the card table
        }
        if (squad.Count == 0) return;

        double now = world.GameHours;
        (CharacterId Enemy, int Squad, CharacterId Caller, float D, bool Again)? best = null;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: false } c || c.Medical is { Dead: true }) continue;
            if (c.Medical is { Incapacitated: true } || !WorldKinds.FreeToMove(c.IsImprisoned, !c.CarriedBy.IsNone))
            {
                // down, caged or carried right beside the squad: it knows about them, so no shout when they come round or are let out of
                // the cage (Meitou #3772 and #3643: "Samurai. Don't expect a trial." of a prisoner let out for a spar, 3 m away)
                var lies = hot[s].Position;
                if (squad.Any(m => Vector3.Distance(m.At, lies) <= WorldKinds.CloseCallRange)) called[c.SquadId] = calledClose[c.SquadId] = now;
                continue;
            }
            if (c.Medical is { Crawling: true }) continue;            // dragging himself along with no legs: "That's a Cities patrol. Close up." (bench)
            if (c.SlaveState == 1) continue;                          // somebody's slave at work, the squad's own included (Open Arms), is no threat
            if (c.Faction < 0 || c.Faction == world.Player.Faction) continue;
            string factionName = c.Faction < data.Factions.Count ? data.Factions[c.Faction].Name : "";
            if (!WorldKinds.ComesForYou(factionName, data.Relations.Get(world.Player.Faction, c.Faction))) continue;
            bool closeKind = WorldKinds.CallsAgainClose(factionName);
            bool again = Recent(called, c.SquadId, now);
            if (again && (!closeKind || Recent(calledClose, c.SquadId, now))) continue;
            if (!again && onlyClose) continue;
            var at = hot[s].Position;
            float range = again ? WorldKinds.CloseCallRange
                : c.Faction < data.Factions.Count ? RangeFor(factionName, data.Factions[c.Faction].Id) : RangeFor("");
            foreach (var (id, p) in squad)
            {
                float d = Vector3.Distance(p, at);
                if (!(d <= range && (best is null || d < best.Value.D))) continue;
                if (BathhouseGuests.Contains(world, c.SquadId)) break;
                best = (table.IdOf(s), c.SquadId, id, d, again);
            }
        }
        if (best is not { } b) return;
        if (!b.Again) called[b.Squad] = now;
        // the close call: once; a first call already made up close counts as it
        if (b.Again || b.D <= WorldKinds.CloseCallRange) calledClose[b.Squad] = now;
        lastCall = world.Tick;
        bool said = TalkPacer.Exempt(() => talk.FireEvent(world, b.Caller, b.Enemy, AlarmEvent));
        if (said) StorySounds.Lookout(world);
        if (LwMod.Settings.LogChanges)
            LwMod.Log($"lookout: {(said ? "called out" : "saw, said nothing about")} squad {b.Squad}{(b.Again ? " again, up close," : "")} at {b.D / 10:0} m");
        foreach (var map in new[] { called, calledClose })
            if (map.Count > 200)
                foreach (var k in map.Where(p => now - p.Value > SquadAgain).Select(p => p.Key).ToList()) map.Remove(k);
    }

    static bool Recent(Dictionary<int, double> map, int squad, double now) =>
        map.TryGetValue(squad, out double when) && now - when < SquadAgain && now >= when;
}
