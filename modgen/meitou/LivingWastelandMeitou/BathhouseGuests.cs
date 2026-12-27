// Bathhouse and Tin-Fist's House of Pancakes mark visiting parties in the shared tag (Platoon.ModTag) before they hold or seat them:
// "bathhouse.customers.<n>" and "house.of.pancakes.guests.<n>" (roadmap 2.97). TWR leaves their orders and tags alone, keeps them out of
// Ask for news, lookout calls and guest beds, and keeps its barks and bar talk off them. Other mods ask for the same with
// WastelandApi.HostGuests, and may leave the bar talk on (GuestHosts.cs).
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingWasteland.MeitouMod;

sealed class BathhouseGuests
{
    Dictionary<int, Platoon>? visitors;
    List<int>? expired;
    HashSet<CharacterId>? members;

    static bool Marked(Platoon party) => GuestHosts.Hosted(Pursuit.SharedTag(party));

    /// <summary>True when <paramref name="id"/> belongs to a visiting party another mod is hosting (a bath or a table at the player's base).</summary>
    internal static bool Visiting(World world, CharacterId id) =>
        !id.IsNone && world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: false } cold &&
        Contains(world, cold.SquadId);

    internal static bool Contains(World world, int squadId) => PartyOf(world, squadId) is { } party && Marked(party);

    static Platoon? PartyOf(World world, int squadId) => squadId >= 0 &&
        world.Squads.Find(squadId) is { PlatoonId: >= 0 } squad &&
        world.Platoons.Find(squad.PlatoonId) is { State: PlatoonState.Loaded, Dead: false } party &&
        party.SquadId == squadId ? party : null;

    /// <summary>A hosted guest whose mod wants them kept out of bar talk too.</summary>
    internal static bool QuietInBars(World world, int squadId) =>
        PartyOf(world, squadId) is { } party && Marked(party) && !GuestHosts.TalksInBars(Pursuit.SharedTag(party));

    [ThreadStatic] static bool barTalk;

    /// <summary>Runs <paramref name="fire"/> (the bar talk driver's own event) with the guests who may join in let through <see cref="KeptQuiet"/>.</summary>
    internal static bool InBarTalk(Func<bool> fire)
    {
        barTalk = true;
        try { return fire(); }
        finally { barTalk = false; }
    }

    /// <summary>Whether a line of ours is off for this speaker because another mod is hosting them.</summary>
    internal static bool KeptQuiet(World world, CharacterId speaker) =>
        Visiting(world, speaker) && !(barTalk && world.Characters.TryResolveNext(speaker, out int slot) &&
            world.Characters.Cold(slot) is { } cold && !QuietInBars(world, cold.SquadId));

    internal void Reset(World world, NightlyHooks.AskSession session)
    {
        visitors?.Clear();
        foreach (var (prefix, talks, source) in GuestHosts.Asked)
            LwMod.Log($"guests: {source} hosts parties marked \"{prefix}\" ({(talks ? "they may join bar talk" : "no bar talk")})");
        if (session.Towns.Length == 0 || !PlatoonFates.Available) return;
        // Saves supply starting platoons without an Added notice. Later arrivals are tracked by notice.
        foreach (var party in world.Platoons.All)
            if (party is { State: PlatoonState.Loaded } && Marked(party))
                (visitors ??= [])[party.Id] = party;
        Publish(world, session);
    }

    internal void Observe(Platoon party, string change)
    {
        if (change is "Removed" or "Unloaded") visitors?.Remove(party.Id);
        else if (change is "Added" or "Loaded" && party.State == PlatoonState.Loaded && Marked(party))
            (visitors ??= [])[party.Id] = party;
    }

    internal void Publish(World world, NightlyHooks.AskSession session)
    {
        // a mod may ask, or mark a party, at any time: notices alone would miss a party that was here first
        if (GuestHosts.Asked.Count > 0 && session.Towns.Length > 0)
            foreach (var party in world.Platoons.All)
                if (party is { State: PlatoonState.Loaded, Dead: false } && GuestHosts.AskedFor(Pursuit.SharedTag(party)))
                    (visitors ??= [])[party.Id] = party;
        if (visitors is not { Count: > 0 })
        {
            session.Guests = null;
            return;
        }
        var ids = members ??= [];
        var remove = expired ??= [];
        ids.Clear();
        remove.Clear();
        foreach (var (id, party) in visitors)
        {
            if (party.Dead || !Marked(party) || !ReferenceEquals(party, world.Platoons.Find(id)))
            {
                remove.Add(id);
                continue;
            }
            if (party.State != PlatoonState.Loaded || world.Squads.Find(party.SquadId) is not { } squad || squad.PlatoonId != id) continue;
            foreach (var character in squad.Members) ids.Add(character);
        }
        foreach (int id in remove) visitors.Remove(id);
        if (ids.Count == 0) session.Guests = null;
        else if (session.Guests is not HashSet<CharacterId> old || !old.SetEquals(ids))
            session.Guests = new HashSet<CharacterId>(ids);
    }
}
