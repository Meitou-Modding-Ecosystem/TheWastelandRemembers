// The squad talks about its last stands and its bails (roadmap 2.200 and 2.201). Deeds.cs notes a last stand with who was down, CrimeEndings.cs a bail
// with its price; a day or more later two of those it is about, close together with nothing going on, say a line each.
using System.Numerics;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal sealed class SquadTales(LwDeeds deeds)
{
    const float Close = 200;                 // world units: twenty metres
    internal const float ReplySeconds = 4;
    (CharacterId Who, string Line, long At)? reply { get => deeds.Reply; set => deeds.Reply = value; }
    double lastTold = double.MinValue;       // not saved: a reload may bring the next one sooner

    internal void Clear() => (reply, lastTold) = (null, double.MinValue);

    internal void Look(World world)
    {
        if (reply is { } answer && world.Tick >= answer.At)
        {
            reply = null;
            if (world.Characters.TryResolveNext(answer.Who, out int slot) && Anniversaries.CanSpeak(world, slot) is not null) Speech.Say(world, answer.Who, answer.Line);
        }
        if (deeds.Record.Tales.Count == 0 || reply is not null) return;
        double now = world.GameHours;
        foreach (var old in deeds.Record.Tales.Where(t => now - t.Hours > SquadTaleRules.Until || now < t.Hours - 0.01 || Mourned(t)).ToList()) deeds.Record.DropTale(old);
        if (LwMod.Settings.Talk <= 0 || deeds.Record.InFight || now - lastTold is >= 0 and < SquadTaleRules.Between ||
            !deeds.Record.Tales.Any(t => now - t.Hours >= SquadTaleRules.From)) return;

        var here = new Dictionary<string, (CharacterId Id, Vector3 At)>(StringComparer.Ordinal);
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
            if (Anniversaries.CanSpeak(world, s) is { } mate && table.IdOf(s) is var id && !Speech.Wordless(world, id) && !Speech.Speaking(world, id))
                here[deeds.Who(world, id, mate)] = (id, table.Next[s].Position);
        foreach (var tale in deeds.Record.Tales)
        {
            if (now - tale.Hours < SquadTaleRules.From || !here.TryGetValue(tale.Who, out var one)) continue;
            string? with = here.Where(m => m.Key != tale.Who && Vector3.Distance(m.Value.At, one.At) <= Close && (!tale.Stand || tale.Others.Contains(m.Key)))
                .OrderBy(m => Vector3.Distance(m.Value.At, one.At)).ThenBy(m => m.Key, StringComparer.Ordinal).Select(m => m.Key).FirstOrDefault();
            if (with is null) continue;
            var other = here[with];
            var (first, say, back) = SquadTaleRules.Lines(tale, (ulong)SquadRecord.StableHash(tale.Who) + (ulong)tale.Hours);
            Speech.Say(world, first ? one.Id : other.Id, say);
            reply = (first ? other.Id : one.Id, back, world.Tick + (long)(ReplySeconds / world.TickSeconds));
            lastTold = now;
            deeds.Record.DropTale(tale);
            LogTally.Add("squad tales");
            LwMod.Log($"squad tale ({(tale.Rival ? "a rival who gave up" : tale.Stand ? "a last stand" : "a bail")}): {deeds.Record.Display(tale.Who)} and {deeds.Record.Display(with)}: \"{say}\" \"{back}\"");
            return;
        }
    }

    // nobody jokes about a stand somebody in it didn't live long after
    bool Mourned(SquadTale tale) => deeds.Record.FallenMembers.Any(f => f.Hours >= tale.Hours - 1 && (f.Name == tale.Who || tale.Others.Contains(f.Name)));
}
