// Meitou Transport (mattresspad's framework: a squad member rides an owned Garru or Pack Beast, or sails a one-seat skiff), when it is
// installed. A rider's or helmsman's position is moved with the animal or boat, so the squad record would count a ride as walking. We ask
// the framework's TransportSystem (one of world.Systems) whom it has seated: its private `riders` (animals) and `helms` (boats), read by
// reflection so this mod loads the same with Transport or without it; a missing field means "not seated" with one log line. Read only.
// Meitou 0.25+ also lets a mod hold a character in place (CharacterCold.ModHold, a CharacterHold whose By names the mod's carrier).
// Cage Beast - Roaming Fortress holds its deck riders that way and moves them with the beast: a ride. Another mod's hold moves someone
// too, but not on foot: not counted at all (Held). Read by reflection, so older Meitou (no ModHold) loads the same.
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class TransportLink
{
    public const int None = 0, Riding = 1, Sailing = 2, Held = 3;

    /// <summary>Cage Beast - Roaming Fortress's mod id: its holds are deck riders.</summary>
    public const string CageBeast = "project.cagebeast.mobile";
    static PropertyInfo? modHold, holdBy, carrierOwner;
    static uint cageBeastOwner;
    static bool holdLooked;

    sealed class Found(object? system) { public readonly object? System = system; }
    static readonly ConditionalWeakTable<World, Found> systems = new();
    static FieldInfo? riders, helms;
    static bool looked, off;

    /// <summary>Whether the character is riding an animal, sailing, held by another mod, or none of these (also when neither is
    /// installed).</summary>
    public static int Mode(World world, CharacterId who)
    {
        int held = HoldMode(world, who);
        if (held != None) return held;
        if (off) return None;
        try
        {
            var system = systems.GetValue(world, static w =>
                new Found(w.Systems.FirstOrDefault(s => s.GetType().FullName == "Meitou.Transport.TransportSystem"))).System;
            if (system is null) return None;
            if (!looked)
            {
                looked = true;
                var t = system.GetType();
                riders = t.GetField("riders", BindingFlags.NonPublic | BindingFlags.Instance);
                helms = t.GetField("helms", BindingFlags.NonPublic | BindingFlags.Instance);
                RecordHost.Log(riders is null && helms is null
                    ? "Meitou Transport: found, but its seat lists changed; rides count as walking"
                    : "Meitou Transport: found; rides and voyages are counted on their own");
            }
            if (riders?.GetValue(system) is IDictionary r && r.Contains(who)) return Riding;
            if (helms?.GetValue(system) is IDictionary h && h.Contains(who)) return Sailing;
            return None;
        }
        catch (Exception e)
        {
            off = true;
            RecordHost.Log($"Meitou Transport: reading its seats failed ({e.GetBaseException().Message}); rides count as walking");
            return None;
        }
    }

    /// <summary>Riding when Cage Beast holds the character on a deck, Held when another mod holds them, None otherwise (or on a
    /// Meitou without ModHold).</summary>
    public static int HoldMode(World world, CharacterId who)
    {
        try
        {
            if (!holdLooked)
            {
                holdLooked = true;
                modHold = typeof(Meitou.Simulation.CharacterCold).GetProperty("ModHold");
                holdBy = modHold?.PropertyType.GetProperty("By");
                carrierOwner = holdBy?.PropertyType.GetProperty("Owner");
                if (holdBy?.PropertyType.GetMethod("OwnerOf", BindingFlags.Public | BindingFlags.Static, [typeof(string)]) is { } ownerOf)
                    cageBeastOwner = (uint)ownerOf.Invoke(null, [CageBeast])!;
            }
            if (modHold is null || !world.Characters.TryResolveNext(who, out int slot) ||
                world.Characters.Cold(slot) is not { } cold || modHold.GetValue(cold) is not { } hold) return None;
            return carrierOwner?.GetValue(holdBy!.GetValue(hold)) is uint owner && owner != 0 && owner == cageBeastOwner ? Riding : Held;
        }
        catch (Exception e)
        {
            modHold = null;
            RecordHost.Log($"mod holds: reading them failed ({e.GetBaseException().Message}); held riders count as walking");
            return None;
        }
    }
}
