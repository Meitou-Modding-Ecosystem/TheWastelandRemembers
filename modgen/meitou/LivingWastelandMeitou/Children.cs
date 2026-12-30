// Who is a child, whichever mod they come from: by race (Children of Kenshi's children) or because Repopulate The Wasteland says so. Nothing this mod
// writes for grown-ups is said by a child or to one, a child earns no nickname and offers no work, holds no grudge, and nobody hunting the squad goes
// for one. Babies on the arm are Babies.
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

public static class Children
{
    static readonly ConditionalWeakTable<World, HashSet<CharacterId>> growing = new();

    /// <summary>Whether this character is a child. Only reads, so talk conditions may ask it (the interface runs those too).</summary>
    public static bool Is(World world, CharacterId who, CharacterCold? cold) =>
        cold is not null && (WorldKinds.IsChild(cold.Race?.Name) || growing.TryGetValue(world, out var set) && set.Contains(who));

    public static bool Is(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int slot) && Is(world, world.Characters.IdOf(slot), world.Characters.Cold(slot));

    /// <summary>Asks Repopulate The Wasteland about everybody loaded and swaps in the new list whole. Serial step only.</summary>
    internal static void Refresh(World world)
    {
        if (!RepopulateLink.Loaded) { growing.Remove(world); return; }
        var table = world.Characters;
        var now = new HashSet<CharacterId>();
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { Animal: null } && table.IdOf(s) is var id && RepopulateLink.IsChild(world, id)) now.Add(id);
        int before = growing.TryGetValue(world, out var old) ? old.Count : 0;
        growing.AddOrUpdate(world, now);
        if (now.Count != before && LwMod.Settings.LogChanges) LwMod.Log($"children: {now.Count} growing up (Repopulate The Wasteland)");
    }
}

/// <summary>Keeps <see cref="Children"/> up to date, once a second and on a world's first tick. Nothing to save: that mod keeps who is a child.</summary>
public sealed class ChildrenSystem : ITickSystem
{
    const long Every = 30;
    World? seen;
    long next;

    public void SlowWorld(World world)
    {
        if (ReferenceEquals(seen, world) && world.Tick < next && next - world.Tick <= Every) return;
        (seen, next) = (world, world.Tick + Every);
        Children.Refresh(world);
    }
}
