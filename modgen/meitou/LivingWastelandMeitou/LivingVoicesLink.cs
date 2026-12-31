using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>Optional Living Voices v1 link. Only confirmed TWR deeds are handed over, keyed by lasting actor IDs.</summary>
internal static class LivingVoicesLink
{
    internal const string Loss = "LostMutualFriend";
    static readonly Type[] eventParameters =
        [typeof(World), typeof(ulong), typeof(ulong), typeof(int), typeof(int), typeof(int), typeof(string), typeof(string), typeof(int)];
    static MethodInfo? ready, covered, record, bond, topics;
    static int triedAssemblies = -1;
    static readonly ConditionalWeakTable<World, List<(string Key, string Name, double Hours, long Tick)>> losses = new();
    const string SharedLoss = "@living-voices loss ";

    static void Bind()
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        if (assemblies.Length != triedAssemblies)
        {
            triedAssemblies = assemblies.Length;
            var api = assemblies.FirstOrDefault(a => a.GetName().Name == "LivingVoices")?.GetType("LivingVoices.LivingVoicesApi");
            if (api?.GetField("ApiVersion")?.GetRawConstantValue() is int version && version >= 1)
            {
                ready = api.GetMethod("IsReady", [typeof(World)]);
                covered = api.GetMethod("IsMemoryKindCovered", [typeof(string)]);
                record = api.GetMethod("RecordEventByName", eventParameters);
                bond = api.GetMethod("GetBond", [typeof(World), typeof(ulong), typeof(ulong)]);
                topics = api.GetMethod("CoveredTopics", Type.EmptyTypes);
            }
        }
    }

    /// <summary>Living Voices is running in this world and voices <paramref name="topic"/> itself (its <c>CoveredTopics</c>, e.g.
    /// "AfterBattle", "PatchingUp"): TWR's own squad lines for that moment stand down (the <c>voices_cover</c> dialogue condition).</summary>
    internal static bool VoicesTopic(World world, string topic)
    {
        try
        {
            Bind();
            return ready?.Invoke(null, [world]) is true && topics?.Invoke(null, null) is IEnumerable<string> list && list.Contains(topic);
        }
        catch (Exception) { return false; }
    }

    static bool Covers(World world, string kind)
    {
        if (!LastingActors.Available) return false;
        Bind();
        return record is not null && ready?.Invoke(null, [world]) is true && covered?.Invoke(null, [kind]) is true;
    }

    internal static void Rescue(World world, CharacterId rescued, CharacterId helper, KindnessKind deed, string place)
    {
        if (rescued == helper || rescued.IsNone || helper.IsNone) return;
        string? kind = deed switch
        {
            KindnessKind.Freed => "FreedFromCage",
            KindnessKind.Saved => "SavedMyLife",
            _ => null,
        };
        if (kind is null) return;
        try
        {
            if (!Covers(world, kind)) return;
            var who = LastingActors.Grant(world, rescued);
            var by = LastingActors.Grant(world, helper);
            if (who != 0 && by != 0 && who != by)
                record!.Invoke(null, [world, who, by, 0, 0, 0, kind, place, 6]);
        }
        catch (Exception e) { LwMod.Log($"Living Voices: rescue memory unavailable ({e.GetBaseException().Message})"); }
    }

    internal static void QueueLoss(World world, string key, string name)
    {
        try
        {
            if (Covers(world, Loss)) losses.GetOrCreateValue(world).Add((key, name, world.GameHours, world.Tick));
        }
        catch (Exception e) { LwMod.Log($"Living Voices: fallen memory unavailable ({e.GetBaseException().Message})"); }
    }

    internal static void FlushLosses(World world, SquadRecord squad)
    {
        if (!losses.TryGetValue(world, out var pending) || pending.Count == 0) return;
        var table = world.Characters;
        int processed = 0;
        while (processed < pending.Count && pending[processed].Tick < world.Tick)
        {
            var loss = pending[processed++];
            for (int slot = 0; slot < table.HighWater; slot++)
            {
                if (!Survivor(world, slot)) continue;
                if (ShareLoss(world, table.IdOf(slot), loss.Name, loss.Hours))
                    _ = squad.SetCrewStat(SharedLoss + loss.Key, loss.Hours);
                break;
            }
        }
        pending.RemoveRange(0, processed);
    }

    internal static bool Shared(World world, SquadRecord squad, string key)
    {
        try { return squad.HasCrewStat(SharedLoss + key) && Covers(world, Loss); }
        catch (Exception e) { LwMod.Log($"Living Voices: failed to check a shared memory ({e.GetBaseException().Message})"); return false; }
    }

    static bool Survivor(World world, int slot)
    {
        var table = world.Characters;
        return table.Next[slot].Alive && !table.Next[slot].Dormant &&
            table.Cold(slot) is { IsPlayer: true, Animal: null, Medical.Dead: false } actor &&
            !OtherModsPeople.Runs(world, actor);
    }

    /// <summary>Uses a surviving pair, matching Living Voices' native grief model. Returns false so TWR can speak if it cannot hand off.</summary>
    internal static bool ShareLoss(World world, CharacterId speaker, string name, double deathHour)
    {
        try
        {
            if (!Covers(world, Loss) || bond is null) return false;
            var who = LastingActors.Grant(world, speaker);
            if (who == 0) return false;
            var table = world.Characters;
            for (int slot = 0; slot < table.HighWater; slot++)
            {
                if (!Survivor(world, slot)) continue;
                var listener = table.IdOf(slot);
                if (listener == speaker) continue;
                var other = LastingActors.Grant(world, listener);
                if (other == 0 || other == who) continue;
                return HasLoss(world, who, other, name, deathHour) ||
                    record!.Invoke(null, [world, who, other, 0, 0, 0, Loss, name, 7]) is true;
            }
        }
        catch (Exception e) { LwMod.Log($"Living Voices: fallen memory unavailable ({e.GetBaseException().Message})"); }
        return false;
    }

    static bool HasLoss(World world, ulong speaker, ulong listener, string name, double deathHour)
    {
        var relationship = bond!.Invoke(null, [world, speaker, listener]);
        if (relationship?.GetType().GetProperty("Memories")?.GetValue(relationship) is not IEnumerable memories) return false;
        foreach (var memory in memories)
        {
            if (memory is null) continue;
            var type = memory.GetType();
            if (type.GetProperty("Kind")?.GetValue(memory)?.ToString() == Loss &&
                type.GetProperty("Detail")?.GetValue(memory) as string == name &&
                type.GetProperty("GameHours")?.GetValue(memory) is double when && when >= deathHour - 0.01 && when <= world.GameHours)
                return true;
        }
        return false;
    }
}
