// Town criers (Living Wasteland only; the "Town criers" setting; lines: content/criers.json and the crier copies of every news line,
// content.py). While the squad is in a town that is not hostile to it, about every six minutes of play (per town) the helper picks a
// local of the town's own faction 8 to 60 m from the nearest squad member (on foot, not fighting, not a slave or prisoner, not one of the
// squad) and fires EV_I_SEE_PLAYER_NICE_BUILDING on them: the crier calls out real news ("Hear the news! ... the Holy Nation marches on
// Stack"), else the faction's own proclamation. Nobody new is spawned: the crier is a townsperson already walking the streets.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public static class Criers
{
    public const int CrierEvent = 72;               // EV_I_SEE_PLAYER_NICE_BUILDING: neither vanilla data nor Meitou uses it
    const float Near = 80, Far = 600;               // world units (8 to 60 m)
    const long Every = 30 * 360;                    // ticks (6 minutes) between two calls in one town
    internal static readonly Dictionary<int, long> lastCall = [];
    static World? seen;

    public static void Look(World world, Meitou.Simulation.Dialogue.DialogueSystem? talk, PopulationData? data)
    {
        if (talk is null || data is null || world.Player.Faction < 0) return;
        if (!ReferenceEquals(seen, world)) { seen = world; lastCall.Clear(); silentDay.Clear(); }
        var table = world.Characters;
        var hot = table.Previous;

        // the squad: where it stands, and which town that is
        var squad = new List<(CharacterId Id, Vector3 At)>();
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } c ||
                c.Medical is { Incapacitated: true } || Pursuit.Captive(c) ||       // in Rebirth the guards cried the news at a slave of theirs
                OtherModsPeople.Runs(world, c)) continue;
            if (c.InCombat) return;
            squad.Add((table.IdOf(s), hot[s].Position));
        }
        if (squad.Count == 0) return;
        int town = -1;
        foreach (var (_, at) in squad)
            if (data.TownAt(at) is >= 0 and var t && !TownHeatSite.Closed(data, t)) { town = t; break; }
        if (town < 0 || town >= data.SiteFactions.Count) return;
        int owner = data.SiteFactions[town];
        if (owner < 0 || owner == world.Player.Faction || data.Relations.Get(world.Player.Faction, owner) <= -30) return;
        if (lastCall.TryGetValue(town, out long last) && world.Tick - last < Every) return;

        if (FindCrier(world, owner, squad) is not { } b) return;
        lastCall[town] = world.Tick;
        bool said = TalkPacer.Exempt(() => talk.FireEvent(world, b.Crier, b.Listener, CrierEvent));
        // a silent crier is logged once per town per game day (Meitou #3077: 14 lines); the daily summary counts the calls
        if (LwMod.Settings.LogChanges && (said || SilentFirstToday(town, (int)(world.GameHours / 24))))
            LwMod.Log($"crier: {(said ? "called out" : "had nothing to say")} in {data.Sites[town].Town.Name}");
    }

    static readonly Dictionary<int, int> silentDay = [];

    /// <summary>True the first time a town's crier is silent on a game day.</summary>
    internal static bool SilentFirstToday(int town, int day)
    {
        if (silentDay.TryGetValue(town, out int was) && was == day) return false;
        silentDay[town] = day;
        return true;
    }

    // The nearest local in reach. Resolve sleep only when a local could be picked.
    internal static (CharacterId Crier, CharacterId Listener, float D)? FindCrier(World world, int owner,
        List<(CharacterId Id, Vector3 At)> squad)
    {
        var table = world.Characters;
        var hot = table.Previous;
        (CharacterId Crier, CharacterId Listener, float D)? best = null;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || table.Cold(s) is not { IsPlayer: false, Animal: null } c || c.Faction != owner) continue;
            if (!WorldKinds.CanCryNews(c.InCombat, c.IsImprisoned, c.SlaveState == 1, !c.CarriedBy.IsNone,
                c.Medical is { Incapacitated: true })) continue;
            if (WorldKinds.Runaway(c.RecordId)) continue;
            var at = hot[s].Position;
            var listener = CharacterId.None;
            float distance = best?.D ?? float.PositiveInfinity;
            foreach (var (id, p) in squad)
            {
                float d = Vector3.Distance(p, at);
                if (d >= Near && d <= Far && d < distance)
                {
                    listener = id;
                    distance = d;
                }
            }
            if (listener.IsNone) continue;
            var candidate = table.IdOf(s);
            if (!Sleep.Is(world, candidate)) best = (candidate, listener, distance);
        }
        return best;
    }
}
