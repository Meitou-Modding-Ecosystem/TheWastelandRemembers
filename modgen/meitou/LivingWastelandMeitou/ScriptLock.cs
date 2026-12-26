using System.Collections;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Meitou loads our dialogue even when it refuses this DLL (a version past our cap), and passes every condition no mod answers. On 0.51.0 any
/// shopkeeper then paid for any errand, again and again (SMIDGE, Discord, 2026-12-26). So every dialogue of ours ships locked: they all share
/// one condition record that asks for a tech level nobody can have (meitou_target.py, lock_without_script). Only this code, once it runs,
/// turns that record into a condition of our own that always holds. No DLL, no talk, no pay.
/// </summary>
internal static class ScriptLock
{
    internal sealed record Table(string Record, int Code);

    const string Name = "condition name";

    internal static bool Opened { get; private set; }

    internal static void Register(ModContext c, Table? table, Action<string> log)
    {
        if (table is not { Code: > 0 }) return;
        c.AddDialogueCondition(table.Code, _ => true);
        Open(c.Data, c.Population?.Dialogue, table, log);
    }

    /// <summary>The tables read the record when they are first asked for a dialogue; those another mod had built before us are put right too.</summary>
    internal static bool Open(GameDatabase data, DialogueDatabase? dialogue, Table table, Action<string> log)
    {
        Opened = false;
        if (data.Find(table.Record) is not { } record || record.Ints is not IDictionary<string, int> { IsReadOnly: false } ints)
        {
            log("script lock: can't be opened on this Meitou, so nobody will say our lines or pay for our jobs");
            return false;
        }
        int locked = record.GetInt(Name);
        ints[Name] = table.Code;
        Opened = record.GetInt(Name) == table.Code;
        int early = dialogue is null || !Opened || locked == table.Code ? 0 : Built(dialogue).Count(node => Swap(node, locked, table.Code));
        log($"script lock: {(Opened ? "open" : "still shut, nobody will say our lines")}{(early > 0 ? $" ({early} dialogues built before us put right)" : "")}");
        return Opened;
    }

    static List<DialogueNode> Built(DialogueDatabase dialogue) =>
        typeof(DialogueDatabase).GetField("_nodes", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(dialogue) is IDictionary nodes
            ? [.. nodes.Values.OfType<DialogueNode>()] : [];

    static bool Swap(DialogueNode node, int locked, int code)
    {
        if (!node.Conditions.Any(Shut)) return false;
        var setter = typeof(DialogueNode).GetProperty(nameof(DialogueNode.Conditions))?.GetSetMethod(nonPublic: true);
        if (setter is null) return false;
        setter.Invoke(node, [node.Conditions.Select(c => Shut(c) ? new DialogueCondition(code, c.CompareBy, c.Who, c.Value) : c).ToList()]);
        return true;

        bool Shut(DialogueCondition c) => c.Condition == locked && c.Value == Impossible;
    }

    const int Impossible = 1_000_000;          // meitou_target.py LOCK_LEVEL
}
