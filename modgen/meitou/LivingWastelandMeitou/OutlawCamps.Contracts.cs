// Contract targets (Meitou only, behind the "Find contract targets" setting, on by default; Geotanasy's report, 2026-12-13).
//
// Named outlaws reach the world only through the zone spawn lists, where each is about 2 to 4 per cent of new wild squads in their regions,
// so a player who takes a bounty contract may roam for days without meeting the target. While a contract on a named outlaw is open and
// moving camps are off, each pass looks for the outlaw's squad. If it is out in the world, word says where; if it isn't, one stand-in of the
// outlaw's squad is placed in their regions, on the side nearest where the job was taken (the camps' spot finder, a raiding spot near a town, never within 1.4 km of a player character)
// and held there, and word says which town it is near. Word comes once per contract. A placed squad seen this session and then lost waits a
// day (as camps do); one a loaded save dropped is placed again at the same spot. When the contract closes, the stand-in is let go.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    readonly Dictionary<int, double> targetLostAt = [];   // outlaw index -> game hour its placed squad was found gone (not saved)
    readonly HashSet<int> targetPresent = [];             // outlaws whose contract squad this session has found in the world
    readonly HashSet<int> targetWaiting = [];             // outlaws whose spot had a player character near it (logged once)
    string targetSummary = "";

    /// <summary>Whether contract targets are placed: the setting is on and moving camps (which place every outlaw) are off.</summary>
    internal static bool PlacesContractTargets => LwMod.Settings.ContractTargets && !LwMod.Settings.OutlawCamps;

    static string WordKey(string contract) => "@contract word " + contract;

    /// <summary>The open jobs that need a named outlaw now, by outlaw: a contract while it's open, and a longer job from its last step before
    /// the outlaw on. Those jobs had no word of their outlaw at all, and the outlaw may not have been in the world (SWEEP.md F32).</summary>
    internal List<(string Contract, CampCode Outlaw)> OpenTargets(World world)
    {
        var open = new List<(string, CampCode)>();
        var state = LwState.For(world);
        foreach (var (id, job) in JobsPage.Details)
        {
            int steps = job.Steps?.Length ?? 0, at = state.Get(id);
            if (job.TargetRecord is not { } record || at < Math.Max(1, steps) || at > steps + 1) continue;
            if (outlaws.FirstOrDefault(o => o.Character == record) is { } o) open.Add((id, o));
        }
        return open;
    }

    void ContractTargets(World world, PopulationSystem pop, PopulationData d)
    {
        towns ??= d.Sites.Select(s => (s.Position.X, s.Position.Z)).ToList();
        var open = OpenTargets(world);
        var wanted = open.Select(t => t.Outlaw.Index).ToHashSet();
        LetGo(world, wanted);
        if (open.Count == 0) { targetSummary = ""; return; }
        var players = PlayerPositions(world);
        var core = LwState.For(world).Core;
        int placed = 0, out_ = 0;
        foreach (var group in open.GroupBy(t => t.Outlaw.Index))
        {
            var o = group.First().Outlaw;
            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive || JoinedPlayer(world, o) || InChains(o.Character) || o.Cave) continue;   // (a cave outlaw stays home: OutlawCamps.Caves.cs)
            var platoon = Find(world, o, null);
            if (platoon is not null && Remade(world, o, platoon, players))
            {
                platoon = null;
                targetPresent.Remove(o.Index);
            }
            if (platoon is null && LoadedElsewhere(world, o)) continue;   // the outlaw stands somewhere outside their own squad: leave them be
            if (platoon is not null)
            {
                targetPresent.Add(o.Index);
                out_++;
                if (platoon.Key == KeyOf(o) && !OutWithARival(world, platoon)) Hold(world, platoon);
                Word(world, core, group.Select(t => t.Contract), o, platoon.Position.X, platoon.Position.Y, placed: false);
                continue;
            }
            if (!CampRules.MayRemake(targetLostAt, targetPresent.Remove(o.Index), o.Index, world.GameHours))
            {
                LwMod.Log($"contract targets: {o.Name}'s squad is gone; placed again after a day if they still live");
                continue;
            }
            long period = (long)(Rng.StableHash("lw:contract target:" + o.Name) & 0x3fff_ffff);
            // a longer job ends far from where it began, and one taken in an earlier build has no cell: anywhere on their ground, as before
            int? near = group.Where(t => JobsPage.Details[t.Contract].Steps is not { Length: > 0 }).Select(t => JobsPage.Giver(core, t.Contract)?.Cell)
                .FirstOrDefault(c => c is not null);
            if (SpotFor(world, d, o, period, OutlawNews.Raiding, nearCell: near) is not { } spot)
            {
                if (targetWaiting.Add(-1 - o.Index)) LwMod.Log($"contract targets: no spot in {o.Name}'s regions; not placed");
                continue;
            }
            if (!CampRules.MayMove(spot, spot, players))
            {
                if (targetWaiting.Add(o.Index)) LwMod.Log($"contract targets: {o.Name}'s spot at {spot.X:0} {spot.Z:0} is near the squad; placed once it's clear");
                continue;
            }
            targetWaiting.Remove(o.Index);
            if (Make(world, pop, d, o, spot, OutlawNews.Raiding) is not { } made) continue;
            placed++;
            LwMod.Log($"contract targets: {o.Name} placed at {spot.X:0} {spot.Z:0} for {string.Join(", ", group.Select(t => t.Contract))} (day {world.GameHours / 24:0.0})");
            Word(world, core, group.Select(t => t.Contract), o, spot.X, spot.Z, placed: true);
        }
        targetSummary = $"; {open.Count} open outlaw contracts, {out_} targets out" + (placed > 0 ? $", {placed} placed this pass" : "");
    }

    /// <summary>
    /// With moving camps on the camps are the targets, but nobody said where: the Jobs page kept "whereabouts unknown" until a rumour happened to
    /// name the camp or the squad walked into it (mayamuya and Artichs, Discord, 2026-12-29). Word goes out as it does without them, and
    /// again when the camp moves. What was told is kept as the camp's cell, not its place, which a rumour rewrites with the middle of the cell.
    /// </summary>
    void CampWord(World world)
    {
        var core = LwState.For(world).Core;
        foreach (var group in OpenTargets(world).GroupBy(t => t.Outlaw.Index))
        {
            var o = group.First().Outlaw;
            if (o.Cave || world.Uniques.StateOf(o.Character) != UniqueState.Alive || JoinedPlayer(world, o) || InChains(o.Character) ||
                HeldTruth.Unsettled(world, o.Character) || book.Get(o.Index) is not { } camp || Find(world, o, camp) is not { } platoon ||
                OutWithARival(world, platoon)) continue;
            Word(world, core, group.Select(t => t.Contract), o, camp.X, camp.Z, placed: false, told: 2 + CampRules.CellIndex(camp.X, camp.Z));
        }
    }

    /// <summary>Whether anyone would still put a price on them: not dead, not one of the squad, and not already in someone's cell or chains
    /// (SWEEP.md F1).</summary>
    internal bool StillWanted(World world, string record) =>
        LwMod.StillAbout(world, record) && !outlaws.Any(o => o.Character == record && Unsettled(o)) && !book.Custody.ContainsKey(record)
        && !(world.Uniques.Find(record) is { } entry && !entry.Handle.IsNone && world.Characters.TryResolveNext(entry.Handle, out int slot)
            && world.Characters.Cold(slot) is { IsPlayer: true });

    /// <summary>Whether the outlaw's own character is loaded and standing in the world (in someone else's squad, or alone).</summary>
    bool LoadedElsewhere(World world, CampCode o)
    {
        if (world.Uniques.Find(o.Character) is not { } entry || entry.Handle.IsNone) return false;
        var table = world.Characters;
        return table.TryResolveNext(entry.Handle, out int slot) && table.Next[slot].Alive;
    }

    /// <summary>Keeps a placed stand-in where it was put: held still while unloaded, kept near the spot once loaded.</summary>
    void Hold(World world, Platoon platoon)
    {
        platoon.Persistent = true;
        if (platoon.State == PlatoonState.Loaded) Pin(world, platoon, new CampEntry(platoon.Position.X, platoon.Position.Y, 0, OutlawNews.Raiding));
        else if (platoon.State == PlatoonState.Unloaded) { platoon.Job = PlatoonJob.None; platoon.WaitLeft = HoldStill; }
    }

    /// <summary>A place told from the nearest town ("north-east of Bast"), as the word on the road and the Jobs tab say it; null without towns.</summary>
    internal static string? WhereFrom(PopulationData? data, float x, float z)
    {
        if (data is null || data.Sites.Count == 0) return null;
        var site = data.Sites.MinBy(s => (s.Position.X - x) * (s.Position.X - x) + (s.Position.Z - z) * (s.Position.Z - z))!;
        return CampRules.TargetWhere(TownNames.Clean(site.Town.Name), site.Position.X, site.Position.Z, x, z);
    }

    /// <summary>
    /// World map marks for the outlaws the squad has an open job on, where word last had them (Rake - Draconus on Steam, 2026-12-28: "near" a town
    /// can be two kilometres off). Its own setting, on by default; the other marks have theirs.
    /// </summary>
    internal IEnumerable<MapMark> JobMarks(World world, AtlasBook locations)
    {
        foreach (var group in OpenTargets(world).GroupBy(t => t.Outlaw.Index))
        {
            var o = group.First().Outlaw;
            if (world.Uniques.StateOf(o.Character) != UniqueState.Alive || JoinedPlayer(world, o) || InChains(o.Character) ||
                locations.Position("camp:" + o.Name, o.Name) is not { } place) continue;
            yield return new MapMark(MarkKind.Job, place.X, place.Z, o.Name,
                $"\tYour job: {string.Join(", ", group.Select(t => JobsPage.TitleOf(t.Contract)))}\n\t{place.Line(world.GameHours, WhereFrom(data, place.X, place.Z))}", 0);
        }
    }

    /// <summary>The names of the lands an outlaw keeps to ("The Great Desert, Border Zone"), as the game shows them; null for a cave, which nobody knows of.</summary>
    internal string? LandOf(string record) =>
        data is null || outlaws.FirstOrDefault(o => o.Character == record || o.Successor?.Character == record) is not { Cave: false } outlaw ? null
            : string.Join(", ", outlaw.Biomes.Select(id => data.Db.Find(id)?.Name).OfType<string>());

    /// <summary>Whether the outlaw is in somebody's cage or chains, so that no word of them goes out.</summary>
    internal bool HeldNow(World world, string record) =>
        book.Custody.ContainsKey(record) || world.Uniques.StateOf(record) == UniqueState.Imprisoned;

    /// <summary>A stand-in whose contract has closed (paid, dismissed) goes back to the world's own rules.</summary>
    void LetGo(World world, HashSet<int> wanted)
    {
        foreach (var o in outlaws)
        {
            if (o.Cave || wanted.Contains(o.Index)) continue;
            targetPresent.Remove(o.Index);
            if (Find(world, o, null) is not { } p || p.Key != KeyOf(o) || !p.Persistent) continue;
            p.Persistent = false;
            if (p.State == PlatoonState.Unloaded) p.WaitLeft = 0;
            LwMod.Log($"contract targets: no open contract on {o.Name} now; their squad goes its own way");
        }
    }

    /// <summary>Word of where the target is, once per contract (for a camp that moves, once per place: <paramref name="told"/>): the nearest
    /// town and which side of it.</summary>
    void Word(World world, LwCore core, IEnumerable<string> contracts, CampCode o, float x, float z, bool placed, int told = 1)
    {
        var fresh = contracts.Where(c => core.Get(WordKey(c)) is var was && (was == 0 || told > 1 && was != told)).ToList();
        if (fresh.Count == 0) return;
        foreach (var c in fresh) core.Set(WordKey(c), told);
        if (WhereFrom(data, x, z) is not { } where) return;
        world.PostRoadAlert($"Word on the road: {o.Name} {(o.Cave ? "is holed up in a cave" : "was seen")} {where}.");
        AtlasSystem.For(world)?.Locate(world, "camp:" + o.Name, o.Name, x, z);
        LwMod.Log($"contract targets: word on {o.Name} ({(placed ? "placed" : "already out")}): {where}");
    }
}
