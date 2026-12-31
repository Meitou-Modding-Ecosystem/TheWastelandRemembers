using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

/// <summary>Recent TWR openings, kept in memory for the Squad Record.</summary>
internal static class HeardLately
{
    // The compiler's effect for the opening of a TWR Talk To root.
    const int Said = 27922;
    const int Limit = 20;
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    sealed record Opening(long Tick, int Index, CharacterId Speaker, CharacterId Viewer, string Text);

    sealed class Session
    {
        internal Opening? Opening;
        internal Queue<string> Entries { get; } = new(Limit);
    }

    static readonly ConditionalWeakTable<World, Session> sessions = new();
    static bool attempted;

    internal static void Install(Harmony harmony)
    {
        if (attempted) return;
        attempted = true;
        var dialogue = typeof(DialogueSystem);
        var conversation = dialogue.GetNestedType("Conversation", BindingFlags.NonPublic);
        var line = conversation is null ? null : dialogue.GetMethod("Line", PrivateInstance, null,
            [typeof(World), conversation, typeof(DialogueNode), typeof(CharacterId), typeof(CharacterId), typeof(CharacterId)], null);
        if (line?.ReturnType != typeof((string, string)))
        {
            LwMod.Log("heard lately: this Meitou does not provide the rendered opening");
            return;
        }

        try { harmony.Patch(line, postfix: new HarmonyMethod(typeof(HeardLately), nameof(Rendered))); }
        catch (Exception error) { LwMod.Log($"heard lately: could not read rendered dialogue ({error.GetBaseException().Message})"); }
    }

    // Rendering alone is insufficient. The matching effect must run before we publish the line.
    static void Rendered(World __0, DialogueNode __2, CharacterId __3, CharacterId __5, ref (string Said, string Shown) __result)
    {
        if (LwMod.Settings.HeardLately)
        {
            foreach (var effect in __2.Effects)
            {
                if (effect.Action != Said) continue;
                sessions.GetOrCreateValue(__0).Opening = new(__0.Tick, effect.Value, __3, __5, __result.Shown);
                break;
            }
        }
        if (LwMod.Settings.MarkTwrLines && __result.Shown.Length != 0 &&
            __2.StringId.EndsWith("-LivingWasteland.mod", StringComparison.OrdinalIgnoreCase))
            __result.Shown += " · TWR";
    }

    internal static void Record(DialogueAct act)
    {
        var world = act.World;
        if (!LwMod.Settings.HeardLately || !sessions.TryGetValue(world, out var session) ||
            session.Opening is not { } line || line.Tick != world.Tick || line.Index != act.Effect.Value || line.Viewer != act.Target) return;

        session.Opening = null;
        var table = world.Characters;
        if (!table.TryResolveNext(act.Target, out int viewer) || table.Cold(viewer) is not { IsPlayer: true } listener || listener.Faction != world.Player.Faction ||
            !table.TryResolveNext(line.Speaker, out int speaker) || table.Cold(speaker) is not { } cold ||
            string.IsNullOrWhiteSpace(line.Text)) return;

        string place = AtlasSystem.HeardAt(LwDeeds.For(world)?.Data, table.Next[speaker].Position) ?? PlaceWords.Wilds;
        string text = line.Text.ReplaceLineEndings(" ").Trim();
        if (session.Entries.Count == Limit) session.Entries.Dequeue();
        session.Entries.Enqueue($"Day {GameDay.FromHours(world.GameHours)}, {place} · {cold.Name}: {text}");
    }

    internal static string Append(World world, string panel)
    {
        if (!attempted && (LwMod.Settings.HeardLately || LwMod.Settings.MarkTwrLines))
            Install(new Harmony($"{LwMod.ModId}.heardlately"));
        return LwMod.Settings.HeardLately && sessions.TryGetValue(world, out var session) && session.Entries.Count != 0
            ? panel + "\n\n-- Heard lately --\n" + string.Join("\n", session.Entries.Reverse())
            : panel;
    }
}
