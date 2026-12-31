// Our parties saved on the road (bounty crews, rivals, reprisals, couriers and the rest). Meitou loads such a party where it had got to, but
// its people where they last stood in the world: the original game does that to everyone's travellers, and Meitou keeps it so. For a party sent
// after the squad it breaks the story: the crew closes in, its people come into the world where the squad last saw them, far off, and the party
// goes back out of the world there.
// SavedPlatoon.Anchor is the place its people's places belong to, and a party made in the world takes them along from there; after a load it is
// the party's own place. So this points it at where the people do stand. It runs on the first call of a loaded world, and on Meitou without
// the world-ready signal (before 0.21) on its first tick.
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

public static class RoadParties
{
    /// <summary>People this far (in game units, ten to a metre) from the place they belong to were left behind: a camp or a fight spreads over less.</summary>
    internal const float LeftBehind = 1000;

    static readonly ConditionalWeakTable<World, object> gathered = new();

    internal static void Register(ModContext c) => c.AddSystem("lw-road-parties", _ => new RoadPartiesSystem(), SystemAnchor.End);

    /// <summary>The same once for each world, where nothing did it before the first tick.</summary>
    internal static void GatherOnce(World world)
    {
        if (!gathered.TryGetValue(world, out _)) Gather(world);
    }

    /// <summary>Our parties out of the world that a save brought back without their people: how many got them back.</summary>
    public static int Gather(World world)
    {
        gathered.AddOrUpdate(world, world);
        int count = 0;
        foreach (var party in world.Platoons.All)
        {
            // Stored: made and unloaded since the load, so the engine has kept its people with it.
            if (party is not { Dead: false, State: not PlatoonState.Loaded, Stored: null, Saved: { } saved } || !Pursuit.IsTwrTag(Pursuit.ReadTag(party)))
                continue;

            Vector2? near = null;
            foreach (var member in saved.Members)
            {
                if (!EscortStandIns.AliveInSave(member)) continue;
                var at = member.Position ?? member.Source.Position;
                var place = new Vector2(at.X, at.Z);
                if (near is not { } best || Vector2.DistanceSquared(place, saved.Anchor) < Vector2.DistanceSquared(best, saved.Anchor)) near = place;
            }
            if (near is not { } stands || Vector2.Distance(stands, saved.Anchor) <= LeftBehind) continue;

            LwMod.Log($"road: {Pursuit.ReadTag(party)} was saved on its way; its people come along ({Vector2.Distance(stands, party.Position) / 10:0} m)");
            saved.Anchor = stands;
            count++;
        }
        return count;
    }
}

/// <summary><see cref="RoadParties"/> on a world's first tick, for a Meitou that doesn't say when a save has loaded.</summary>
public sealed class RoadPartiesSystem : ITickSystem
{
    public void SlowWorld(World world) => RoadParties.GatherOnce(world);
}
