using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Remarks waiting for their moment: a squadmate is remembered in a town for a while, and when they are seen there, free and at ease, a
/// local of the town's own faction (or the squadmate, for their own line) says it once. Fed by the Meitou 0.26.3 crime endings (let out of
/// the cells) and bounty payments; behind "Witnesses remember faces". Saved with the state like <see cref="WitnessMemories"/>.
/// </summary>
internal sealed class TownRemarks
{
    const int Capacity = 24, Tag = 0x314D5254; // TRM1
    const float Sight = 150;

    readonly record struct Pending(int Site, CharacterId Who, bool Self, Func<string, string?> Line, double From, double Until, string Topic);
    readonly record struct Memory(int Site, ulong Who, bool Self, string Line, double From, double Until, string Topic);
    readonly List<Pending> pending = [];
    readonly List<Memory> memories = [];

    internal static bool Enabled => LwMod.Settings.WitnessesRememberFaces && LastingActors.Available;

    /// <summary>
    /// Queues a remark to <paramref name="who"/> in town <paramref name="site"/> between <paramref name="after"/> and <paramref name="until"/>
    /// game hours from now. <paramref name="line"/> gets the town faction's name (the speaker's, for a local) and may decline with null.
    /// Safe from an observer between ticks: lasting IDs are granted in <see cref="Look"/>.
    /// </summary>
    internal static void Add(World world, int site, CharacterId who, bool self, Func<string, string?> line, double after, double until, string topic)
    {
        if (!Enabled || site < 0 || LwState.For(world) is not { } state) return;
        var book = state.Remarks ??= new();
        if (book.pending.Count < Capacity) book.pending.Add(new(site, who, self, line, world.GameHours + after, world.GameHours + until, topic));
    }

    internal void Look(World world, PopulationData data)
    {
        if (!Enabled) { pending.Clear(); return; }
        foreach (var next in pending)
        {
            if (next.Site >= data.Sites.Count || !world.Characters.TryResolveNext(next.Who, out _)) continue;
            ulong who = LastingActors.Grant(world, next.Who);
            int f = next.Site < data.SiteFactions.Count ? data.SiteFactions[next.Site] : -1;
            if (who == 0 || next.Line(f >= 0 && f < data.Factions.Count ? data.Factions[f].Name : "") is not { Length: > 0 } line) continue;
            memories.RemoveAll(m => m.Who == who && m.Self == next.Self && m.Topic == next.Topic);
            if (memories.Count >= Capacity) memories.RemoveAt(0);
            memories.Add(new(next.Site, who, next.Self, line, next.From, next.Until, next.Topic));
        }
        pending.Clear();

        if (memories.Count == 0 || world.Tick % 150 != 113) return;
        memories.RemoveAll(m => m.Until <= world.GameHours);
        if (LwMod.Settings.Talk <= 0) return;
        var table = world.Characters;
        for (int i = 0; i < memories.Count; i++)
        {
            var m = memories[i];
            if (m.From > world.GameHours) continue;
            var id = LastingActors.Find(world, m.Who);
            if (!table.TryResolveNext(id, out int c) || table.Next[c] is not { Alive: true, Dormant: false } ||
                table.Cold(c) is not { IsPlayer: true, Animal: null, IsImprisoned: false, InCombat: false, CarriedBy.IsNone: true,
                    Medical.Incapacitated: false } member || OtherModsPeople.Runs(world, member)) continue;
            var at = table.Next[c].Position;
            if (data.TownAt(at) != m.Site) continue;
            string tier = HeatMap.Tier(LwDeeds.For(world)?.Heat.Here(data.Sites[m.Site].Town.Name) ?? 0);
            if (!TownRemarkRules.Fits(m.Topic, tier))
            {
                memories.RemoveAt(i);
                LwMod.Log($"town remarks ({m.Topic}): not said to {member.Name} in {data.Sites[m.Site].Town.Name} (the town has the squad {tier})");
                break;
            }
            CharacterId speaker;
            if (m.Self) { if (Sleep.Is(world, id)) continue; speaker = id; }
            else if (Witness(world, data, m.Site, at) is { } local) speaker = local;
            else continue;
            Speech.Say(world, speaker, m.Line);
            memories.RemoveAt(i);
            string by = table.Cold(speaker.Slot)?.Name ?? "someone";
            LwMod.Log($"town remarks ({m.Topic}): {by}{(m.Self ? "" : $" to {member.Name}")}: \"{m.Line}\"");
            if (PlaytestLog.Enabled) PlaytestLog.Event(world, "town remarks", data.Sites[m.Site].InstanceId, m.Topic, m.Line);
            break;
        }
    }

    // the nearest awake local of the town's own faction who can see the squadmate
    internal static CharacterId? Witness(World world, PopulationData data, int town, Vector3 at, float sight = Sight)
    {
        var table = world.Characters;
        CharacterId? best = null;
        float bestD = sight * sight;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s] is not { Alive: true, Dormant: false } next) continue;
            float d = Vector3.DistanceSquared(at, next.Position);
            if (d >= bestD || table.Cold(s) is not { IsPlayer: false, Animal: null, InCombat: false, CarriedBy.IsNone: true, IsImprisoned: false,
                    Medical.Incapacitated: false } npc || !WitnessMemories.Local(data, town, npc) || data.TownAt(next.Position) != town) continue;
            var id = table.IdOf(s);
            if (Sleep.Is(world, id) || !PrisonerHandover.ClearSight(world, at, next.Position)) continue;
            best = id;
            bestD = d;
        }
        return best;
    }

    internal void Write(BinaryWriter writer)
    {
        if (memories.Count == 0) return;
        writer.Write(Tag);
        writer.Write(memories.Count);
        foreach (var m in memories)
        {
            writer.Write(m.Site); writer.Write(m.Who); writer.Write(m.Self); writer.Write(m.Line); writer.Write(m.From); writer.Write(m.Until);
            writer.Write(m.Topic);
        }
    }

    internal static TownRemarks? Read(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 2 * sizeof(int)) return null;
        long start = reader.BaseStream.Position;
        if (reader.ReadInt32() != Tag) { reader.BaseStream.Position = start; return null; }
        if (reader.ReadInt32() is not (>= 1 and <= Capacity and var count)) return null;
        var book = new TownRemarks();
        try
        {
            for (int i = 0; i < count; i++)
                book.memories.Add(new(reader.ReadInt32(), reader.ReadUInt64(), reader.ReadBoolean(), reader.ReadString(), reader.ReadDouble(),
                    reader.ReadDouble(), reader.ReadString()));
        }
        catch (Exception e) when (e is IOException or FormatException) { return null; }
        return book;
    }

    internal void Hash(ref StateHasher hash)
    {
        if (memories.Count == 0 && pending.Count == 0) return;
        hash.Add(Tag);
        hash.Add(memories.Count);
        foreach (var m in memories)
        {
            hash.Add(m.Site); hash.Add(m.Who); hash.Add(m.Self ? 1 : 0); hash.Add(Rng.StableHash(m.Line)); hash.Add(m.From); hash.Add(m.Until);
        }
        hash.Add(pending.Count);
    }
}
