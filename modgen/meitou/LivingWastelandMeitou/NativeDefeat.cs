using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

public sealed partial class LwDeedsSystem
{
    static readonly bool nativeDefeat = typeof(World).Assembly.GetType("Meitou.Simulation.Combat.SquadDefeat") is not null;
    const int RecentDefeatTicks = 61 * LookEvery;
    const int DefeatHistoryLimit = 32;
    Dictionary<CharacterId, long>? nativeDefeats;
    bool wipePending;

    // Meitou defers its melee dialogue to the following input phase. Keep evidence for the actual target,
    // including its generation, so a different opponent or a ranged finish still gets the fallback.
    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (!nativeDefeat || commands.Count == 0 || Talk is null) return;
        var table = world.Characters;
        for (int i = 0; i < commands.Count; i++)
        {
            if (commands[i] is not DialogueEvent { Event: DefeatedSquadEvent, Dialogue: null } line ||
                !table.TryResolveNext(line.Npc, out int a) || table.Cold(a) is not { } striker ||
                !table.TryResolveNext(line.Target, out int b) || table.Cold(b) is not { } victim ||
                striker.IsPlayer == victim.IsPlayer || OtherModsPeople.Runs(world, striker.IsPlayer ? striker : victim))
                continue;

            NoteGrudge(world, striker, victim);
            if (!(LwMod.Settings.VictoryLines || LwMod.Settings.EnemyVictoryLines)) continue;
            var seen = nativeDefeats ??= new();
            if (seen.Count >= DefeatHistoryLimit && !seen.ContainsKey(line.Target))
                seen.Remove(seen.MinBy(entry => entry.Value).Key);
            seen[line.Target] = world.Tick;
        }
    }

    /// <summary>
    /// The first beating between the squad and a gang is what its people remember when they meet again (x_grudges.json): 1 the squad beat them, 2 they
    /// beat the squad, until the remark is made. It was the effect of a dialogue without words, and the game draws those: an empty speech bubble over
    /// whoever won (jaxperzxcy's log, Meitou #4511).
    /// </summary>
    internal static void NoteGrudge(World world, CharacterCold victor, CharacterCold beaten)
    {
        if (victor.IsPlayer == beaten.IsPlayer || LwState.For(world) is not { Data: { } data } state) return;
        int gang = victor.IsPlayer ? beaten.Faction : victor.Faction;
        if (gang < 0 || gang >= data.Factions.Count || GrudgeRules.Key(EnglishNames.Faction(data.Factions[gang].Name)) is not { } key || state.Get(key) != 0) return;
        state.Set(world, key, victor.IsPlayer ? 1 : 2);
    }

    bool WasNativeDefeat(World world, CharacterId target) => nativeDefeats is not null &&
        nativeDefeats.TryGetValue(target, out long tick) && world.Tick - tick is >= 0 and <= RecentDefeatTicks;

    void ResetDefeatDialogue()
    {
        nativeDefeats?.Clear();
        wipeTold = wipePending = false;
    }
}
