// A guide who sold the squad out may come back as a rival (the user, 2026-12-27). Excavation (CobbleDuels) sends people who offer to lead the way to a
// town under the rock; some lie, lead you into a trap and run. Read in its source at 1.15.0:
// - the guide's party carries Excavation's mark "town-guide/<faction>", and springing the trap makes them wanted for a theft from the squad's faction for
//   90 seconds and lets go of the party (it asks for a price of 400 on their head too, which never comes: the Drifters keep no bounties);
// - Excavation takes them out of the world as soon as nobody sees them, so whoever is to come back has to leave its hands first. Taking its mark
//   off is what it does itself with a guide somebody else has: it finds no guide, and thinks of the next one.
// Only one who got clear on their own feet: caught, beaten or carried off, they're the squad's business and the ordinary rules' (Rivals.cs).
// From there they're a rival like an exile (Rivals.Exile.cs), with men from the nearest gang, and one of that gang by the time they set out: they are
// of the Drifters, and fighting the squad as one would turn every drifter in every bar against it.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    void LyingGuides(World world)
    {
        if (data is null || !LastingActors.Available || !Pursuit.HasTags) return;
        string mark = GuideRules.Mark(world.Player.Faction);
        var table = world.Characters;
        List<(float X, float Z)>? players = null;
        foreach (var p in world.Platoons.All)
        {
            if (p is not { Dead: false, State: PlatoonState.Loaded } || Pursuit.MarkOf(p, GuideRules.Mod) != mark || Pursuit.AnotherModsParty(p) ||
                world.Squads.Find(p.SquadId) is not { Members: [var id] } || !table.TryResolveNext(id, out int s) || !table.Next[s].Alive ||
                table.Cold(s) is not { IsPlayer: false, Animal: null, Medical.Dead: false } cold || !Sprung(world, id, cold) ||
                cold.Medical.Incapacitated || Pursuit.Captive(cold)) continue;
            if (rivals.Any(r => r.Holds && r.Id == id)) { Pursuit.Unmark(p, GuideRules.Mod); continue; }     // a fight made them one already
            players ??= Pursuit.Players(world);
            var at = table.Next[s].Position;
            if (players.Count == 0) return;
            var (x, z) = Pursuit.Nearest(players, at.X, at.Z);
            if (Vector2.Distance(new(x, z), new(at.X, at.Z)) < GuideRules.Clear) continue;
            SoldOut(world, p, id, s, cold);
            return;                                                      // the parties may have changed
        }
    }

    /// <summary>Whether this guide has sprung a trap on the squad: seen while they're wanted for it, and remembered after.</summary>
    bool Sprung(World world, CharacterId id, CharacterCold cold)
    {
        if (cold.Pending is { Code: Meitou.Simulation.Crime.CrimeCode.Theft } crime && crime.VictimFaction == world.Player.Faction) sprung.Add(id);
        return sprung.Contains(id);
    }

    void SoldOut(World world, Platoon party, CharacterId id, int s, CharacterCold cold)
    {
        ulong actor = LastingActors.Grant(world, id);
        var at = world.Characters.Next[s].Position;
        string? gang = actor == 0 ? null : GangNear(world, actor, at.X, at.Z);
        string? no = actor == 0 ? "nothing to know them by" : gang is null ? "no gang to join"
            : rivals.Count(r => r.Holds) >= Slots ? "three rivals already"
            : !WorldKinds.HoldsGrudges(FactionOf(cold), FactionRecord(cold), cold.Race?.Name, cold.RecordId) ? "not the kind who holds one"
            : LeftAlone.Covers(cold.Name, FactionOf(cold)) || LeftAlone.CoversId(actor) ? "named by another mod" : null;
        if (no is not null)
        {
            if (guidesLetGo.Add(actor)) LwMod.Log($"rivals: {cold.Name}, a lying guide, got away; no rival ({no})");
            return;
        }
        int slot = Enumerable.Range(0, Slots).First(k => rivals.All(r => !r.Holds || r.Slot != k));
        rivals.RemoveAll(r => r.Slot == slot);
        string old = cold.Name, faction = FactionOf(cold), name = RivalName(world, cold, RivalRules.LiarName(made), plain: true);
        var r = new Rival
        {
            Slot = slot, Name = name, OldName = old, Nameless = !lastNamed, Faction = faction.Length > 0 ? faction : "no faction", Grudge = GuideRules.Grudge, Gang = gang!,
            Made = world.GameHours, Next = world.GameHours + ExileRules.Away + (int)(ExileRoll(world, actor, "away") % ExileRules.AwaySpread),
            Phase = Phase.Recovering, Id = id, ActorId = actor, Told = false, X = at.X, Z = at.Z, PlatoonId = party.Id,
        };
        BindRecruitment(r, cold);
        cold.Name = name;
        SaveCharacterTag(world, r);
        Pursuit.Unmark(party, GuideRules.Mod);
        party.Persistent = true;
        Tag(party, r);
        if (AtlasSystem.TrackPlaces && AtlasSystem.For(world) is { } atlas) atlas.Locate(world, LocationKey(r), LocationIdentity(r), at.X, at.Z);
        rivals.Add(r);
        made++;
        lastMade = world.GameHours;
        LwMod.Log($"rivals: {old}, the guide who led the squad into a trap, got away and is now {name}; slot {slot}, men from {GangName(r)}");
    }

    readonly HashSet<CharacterId> sprung = [];
    readonly HashSet<ulong> guidesLetGo = [];   // told in the log once each
}

/// <summary>Excavation's lying guides, as its source has them (1.15.0).</summary>
public static class GuideRules
{
    public const string Mod = "excavation";

    /// <summary>How far from everybody they have got away: 100 m, while the game still has them in the world.</summary>
    public const float Clear = 1000;

    public const string Grudge = "led your squad into a trap";

    public static string Mark(int faction) => FormattableString.Invariant($"town-guide/{faction}");
}
