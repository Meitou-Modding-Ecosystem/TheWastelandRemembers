// Armies on the march (Living Wasteland only): Meitou's own faction campaigns (PopulationSystem.Wars, one CampaignInstance per march: phase 0
// marching, 1 at the town, 2 over), which is also what Kenshi Ultimate Overhaul's called assaults run on. Only the engine's public data is
// read; nothing is changed, and no other mod is read.
//
// * Lookout lines: a squad marching in a campaign that is not over answers the MARCH condition, so the lookout's army lines win over the
//   faction's usual call ("That's not a patrol. That's an army.").
// * Broken marches: the engine marks a campaign whose leading platoon fought within 300 of the player's people (FoughtPlayer), which watching
//   or helping the marchers does too (SWEEP.md F10), so the squad must also have put marchers down itself (BrokenBy of them). When such a
//   march on someone's town ends and the town is not the marcher's, the squad broke it: History, Recap and the squad's "marches_broken".
//   A march that took its town, or one that never met the squad, is not ours to tell. Each is noted once (its key in the record).
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public static class Marches
{
    sealed class CampaignMemory
    {
        public long Tick = long.MinValue;
        public readonly HashSet<int> Marching = [];
        public readonly Dictionary<string, (int Faction, int Site, bool Reached)> Watched = new(StringComparer.Ordinal);
        /// <summary>Marches that are over and judged. The game keeps one for three hours after its end.</summary>
        public readonly HashSet<string> Judged = new(StringComparer.Ordinal);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, CampaignMemory> memories = new();

    /// <summary>Whether <paramref name="who"/> is in a squad marching in a campaign that is not over (the lookout's army lines).</summary>
    public static bool IsMarching(World world, PopulationSystem? population, CharacterId who)
    {
        if (population is null || !world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot) is not { } c) return false;
        var memory = memories.GetOrCreateValue(world);
        if (memory.Tick != world.Tick)
        {
            memory.Tick = world.Tick;
            memory.Marching.Clear();
            foreach (var war in population.Wars)
                foreach (var inst in war.Actives)
                {
                    if (inst.Phase >= 2 || inst.Target.Site < 0) continue;
                    foreach (int id in inst.Platoons)
                        if (world.Platoons.Find(id) is { } p) memory.Marching.Add(p.SquadId);
                }
        }
        return memory.Marching.Contains(c.SquadId);
    }

    /// <summary>How many of the marchers the squad must have put down for a march to count as broken by it.</summary>
    internal const int BrokenBy = 3;

    static string Key(CampaignInstance inst) => $"march:{inst.Faction}:{inst.Id}:{inst.CampaignId}";
    /// <summary>Set once marchers put down are counted in this game: a march the squad had already fought when it was first seen keeps its credit,
    /// earned the way earlier builds gave it (they noted only that the squad fought near it).</summary>
    internal const string Counting = "@marches counted";
    static string DownKey(string march) => "@downed " + march;

    /// <summary>One of the squad's blows put someone down: counted if they were marching on someone's town (kept with the squad's variables).</summary>
    internal static void Downed(World world, PopulationSystem? population, CharacterCold victim)
    {
        if (population is null || victim.SquadId < 0) return;
        foreach (var war in population.Wars)
            foreach (var inst in war.Actives)
            {
                if (inst.Phase >= 2 || inst.Target.Site < 0 || inst.Target.PlayerTown > 0) continue;
                foreach (int id in inst.Platoons)
                    if (world.Platoons.Find(id) is { } p && p.SquadId == victim.SquadId)
                    {
                        LwState.For(world).Core.Add(DownKey(Key(inst)), 1);
                        return;
                    }
            }
    }

    /// <summary>Looks over the campaigns (every few seconds) and notes a march the squad broke.</summary>
    public static void Watch(World world, PopulationSystem? population, PopulationData? data)
    {
        if (population is null || data is null || LwDeeds.For(world) is not { } deeds) return;
        var memory = memories.GetOrCreateValue(world);
        var (watched, judged) = (memory.Watched, memory.Judged);
        var live = new HashSet<string>(StringComparer.Ordinal);
        var core = LwState.For(world).Core;
        bool before = core.Get(Counting) == 0;
        if (before) core.Set(Counting, 1);
        foreach (var war in population.Wars)
            foreach (var inst in war.Actives)
            {
                int site = inst.Target.Site;
                if (site < 0 || inst.Target.PlayerTown > 0) continue;               // a raid on the player's own base is another story
                string key = Key(inst);
                live.Add(key);
                if (before && inst.FoughtPlayer && core.Get(DownKey(key)) < BrokenBy)
                {
                    core.Set(DownKey(key), BrokenBy);
                    LwMod.Log($"marches: one the squad had fought before this build counts as before ({data.Factions[inst.Faction].Name})");
                }
                if (inst.Phase < 2)
                {
                    judged.Remove(key);
                    if (inst.FoughtPlayer) watched[key] = (inst.Faction, site, inst.Reached);
                    continue;
                }
                if (!judged.Add(key)) continue;
                if (inst.FoughtPlayer) Ended(world, data, deeds, key, inst.Faction, site, inst.Reached);
                else core.Forget(DownKey(key));
                watched.Remove(key);
            }
        judged.RemoveWhere(key => !live.Contains(key));                                       // the game numbers its marches again later
        foreach (var key in watched.Keys.Where(k => !live.Contains(k)).ToList())
        {
            var (f, s, r) = watched[key];                                         // gone before we saw it end: the town tells how it went
            Ended(world, data, deeds, key, f, s, r);
            watched.Remove(key);
        }
    }

    static void Ended(World world, PopulationData data, LwDeeds deeds, string key, int faction, int site, bool reached)
    {
        var core = LwState.For(world).Core;
        int downs = core.Get(DownKey(key));
        core.Forget(DownKey(key));                                                             // the game numbers its marches again later
        if (site >= data.Sites.Count || faction < 0 || faction >= data.Factions.Count) return;
        if (site < data.SiteFactions.Count && data.SiteFactions[site] == faction) return;      // it took the town
        var record = deeds.Record;
        if (downs < BrokenBy)
        {
            if (LwMod.Settings.LogChanges) LwMod.Log($"marches: {data.Factions[faction].Name}'s march on {data.Sites[site].Town.Name} ended with the squad near; the squad put down {downs} of them, so it isn't the squad's doing");
            return;
        }
        if (!record.NewEvent(key)) return;
        string nation = data.Factions[faction].Name;
        if (nation.StartsWith("The ", StringComparison.Ordinal)) nation = "the " + nation[4..];
        string town = data.Sites[site].Town.Name;
        string text = reached ? $"The squad threw {nation} back from the walls of {town}." : $"The squad broke {nation}'s march on {town}.";
        record.Note(text);
        record.OnMoment?.Invoke(text, 75);
        foreach (var said in record.SetCrewStat("marches_broken", record.CrewStat("marches_broken") + 1)) world.PostShown(said);
        if (LwMod.Settings.LogChanges) LwMod.Log($"marches: {text}");
    }
}
