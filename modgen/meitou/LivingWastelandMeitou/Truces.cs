// A truce between a band and the squad that ends. The engine's own "temporary ally" (what vanilla's "let them pass" lines set) never wears off
// for the player's side: a band that had let the squad pass once stayed its friend for good, and joined its fights (SWEEP.md F18). Two things
// use a truce: a beaten band that says it won't fight today, and hunters who have robbed the squad and walk away (PursuitWins).
//
// It ends when its hours are up, when the squad strikes one of them, or when they have parted (300 m from every squad member). What is kept in
// the save is who was in the band (Meitou's lasting character ids) and the hour it ends. A client that can't take the friendship back again,
// or can't tell people apart across a load, gets no truce at all: they say their line and fight, as before.
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

internal static class Truces
{
    /// <summary>How far apart they must be to have parted (world units, a tenth of a metre).</summary>
    internal const float Parted = 3000f;
    const string Prefix = "@truce ";

    static readonly MethodInfo? clear = typeof(SquadMemory).GetMethod("ClearTempAlly", [typeof(World), typeof(int), typeof(CharacterId)]);
    internal static bool Available => clear is not null && LastingActors.Available;

    sealed class Held { public ulong Speaker; public int Squad = -1, Ends; }
    sealed class Kept { public bool Read; public readonly List<Held> All = []; }
    static readonly ConditionalWeakTable<World, Kept> kept = new();

    static string Key(ulong speaker) => Prefix + speaker.ToString(CultureInfo.InvariantCulture);

    static Kept Of(World world)
    {
        var mine = kept.GetOrCreateValue(world);
        if (mine.Read || LwState.RegisteredIn(world)?.Core is not { } core) return mine;
        mine.Read = true;
        foreach (var (name, ends) in core.Ordered())
            if (ends > 0 && name.StartsWith(Prefix, StringComparison.Ordinal) &&
                ulong.TryParse(name.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out ulong speaker))
                mine.All.Add(new() { Speaker = speaker, Ends = ends });
        return mine;
    }

    static SquadMemory? Memory(World world) => world.Systems.OfType<DialogueSystem>().FirstOrDefault()?.Memory;

    static CharacterCold? Cold(World world, CharacterId id) => world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Cold(slot) : null;

    internal static bool Holds(World world, int squad) => squad >= 0 && Of(world).All.Exists(t => t.Squad == squad);

    /// <summary>The speaker's band leaves the side of <paramref name="toward"/> (one of the squad) alone for <paramref name="hours"/> at most.</summary>
    internal static bool Begin(World world, CharacterId speaker, CharacterId toward, double hours, string why)
    {
        if (!Available || LwState.RegisteredIn(world)?.Core is not { } core || Memory(world) is not { } memory ||
            Cold(world, speaker) is not { IsPlayer: false, SquadId: >= 0 } band || Cold(world, toward) is not { IsPlayer: true }) return false;
        // Everyone in the band who is alive is remembered, not only the one who spoke: that one may be dead or gone by the time it ends, and the
        // band would have stayed friends with the squad for good.
        var band0 = world.Squads.Find(band.SquadId)?.Members.Where(id => Cold(world, id) is { Medical: not { Dead: true } }).ToList() ?? [];
        if (!band0.Contains(speaker)) band0.Add(speaker);
        var ids = band0.Select(id => LastingActors.Grant(world, id)).Where(id => id != 0).Distinct().ToList();
        if (ids.Count == 0) return false;
        var mine = Of(world);
        mine.All.RemoveAll(t => (t.Squad == band.SquadId || ids.Contains(t.Speaker)) && Drop(core, t));
        int ends = (int)Math.Ceiling(world.GameHours + hours);
        memory.Flag(world, band.SquadId, toward, MemoryTag.TempAlly);
        foreach (ulong id in ids)
        {
            mine.All.Add(new Held { Speaker = id, Squad = band.SquadId, Ends = ends });
            core.Set(Key(id), ends);
        }
        LwMod.Log($"truce: {band.Name}'s band leaves the squad alone ({why})");
        return true;
    }

    static bool Drop(LwCore core, Held truce)
    {
        core.Forget(Key(truce.Speaker));
        return true;
    }

    /// <summary>The squad struck someone: if that was one of a band at truce with it, the truce is over.</summary>
    internal static void Struck(World world, CharacterCold victim)
    {
        if (victim.SquadId >= 0 && kept.TryGetValue(world, out var mine) && mine.All.Count > 0) End(world, victim.SquadId, "the squad struck one of them");
    }

    internal static void End(World world, int squad, string why)
    {
        if (squad >= 0 && Of(world).All.Find(t => t.Squad == squad) is { } truce) End(world, truce, why);
    }

    static void End(World world, Held truce, string why)
    {
        var core = LwState.RegisteredIn(world)?.Core;
        Of(world).All.RemoveAll(t => (ReferenceEquals(t, truce) || truce.Squad >= 0 && t.Squad == truce.Squad) && (core is null || Drop(core, t)));
        if (truce.Squad >= 0 && Memory(world) is { } memory)
        {
            var table = world.Characters;
            for (int i = 0; i < table.HighWater; i++)
                if (table.Cold(i) is { IsPlayer: true } && table.IdOf(i) is var id && memory.HasShort(world, truce.Squad, id, MemoryTag.TempAlly))
                    clear!.Invoke(memory, [world, truce.Squad, id]);
        }
        LwMod.Log($"truce: over ({why})");
    }

    /// <summary>A band about to attack holds nobody of the squad for a friend any more (Pursuit.NotHired). Meitou before 0.24 can't take that back, so
    /// there they are marked as enemies, which the game asks first. A band at truce with the squad is left as it is.</summary>
    internal static void NoFriends(World world, int squad)
    {
        if (squad < 0 || Holds(world, squad) || Memory(world) is not { } memory) return;
        var table = world.Characters;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (table.Cold(i) is not { IsPlayer: true } || table.IdOf(i) is var id && !memory.HasShort(world, squad, id, MemoryTag.TempAlly)) continue;
            if (clear is not null) clear.Invoke(memory, [world, squad, table.IdOf(i)]);
            else if (!memory.HasShort(world, squad, table.IdOf(i), MemoryTag.TempEnemy)) memory.Flag(world, squad, table.IdOf(i), MemoryTag.TempEnemy);
        }
    }

    /// <summary>Every couple of seconds: ends the truces that are due.</summary>
    internal static void Look(World world)
    {
        if (!Available || Of(world) is not { All.Count: > 0 } mine) return;
        // each one's band: loaded anew it has another number. Someone who left it (enslaved, say) doesn't take the truce along while it's still about.
        foreach (var one in mine.All)
            if ((one.Squad < 0 || world.Squads.Find(one.Squad) is null) && Cold(world, LastingActors.Find(world, one.Speaker)) is { SquadId: >= 0 } who)
            {
                int old = one.Squad;
                one.Squad = who.SquadId;
                if (old >= 0) foreach (var other in mine.All.Where(t => t.Squad == old)) other.Squad = who.SquadId;      // the dead of that band too
            }
        List<(float X, float Z)>? players = null;
        foreach (var band in mine.All.GroupBy(t => t.Squad).ToList())
        {
            // not in the world just now: the friendship is in the band's save, so it is taken back when they come back
            if (band.Key < 0 || world.Squads.Find(band.Key) is null)
            {
                foreach (var old in band.Where(t => world.GameHours > t.Ends + 24 * 10).ToList())
                {
                    mine.All.Remove(old);
                    if (LwState.RegisteredIn(world)?.Core is { } core) Drop(core, old);
                }
                continue;
            }
            var truce = band.First();
            if (world.GameHours >= band.Min(t => t.Ends)) { End(world, truce, "its time is up"); continue; }
            var at = band.Select(t => LastingActors.Find(world, t.Speaker))
                .Where(id => Cold(world, id) is { } who && who.SquadId == band.Key)
                .Select(id => world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Next[slot].Position : default).ToList();
            if (at.Count == 0) continue;
            players ??= Pursuit.Players(world);
            if (players.Count > 0 && at.All(p => Pursuit.Nearest(players, p.X, p.Z) is var near &&
                    Vector2.Distance(new(p.X, p.Z), new(near.X, near.Z)) >= Parted)) End(world, truce, "they went their ways");
        }
    }
}
