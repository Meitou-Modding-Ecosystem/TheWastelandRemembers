// Harassment raids (Meitou only, behind "Harassment raids (test)", off by default). Data: content/x_raids.json (gen_raids.py).
//
// A small faction (the Flotsam Ninjas, the Anti-Slavers, the rebel farmers, the Cannibal Hunters) now and then sends a party to lurk for two
// days a kilometre or so outside a town of the big one it fights. The party is a persistent stand-in made 2.5 to 3.5 km from the town where
// no squad member can see it, walked by the population system to its lurking point (Pursuit.Make), and fights whatever comes by. If it is
// gone before the two days are up it was caught; otherwise it got away and is let go. The gossip codes read that (RaidRules.State) and the
// town (1 + its place in campNews.towns, the word swap /LWRAID_x/). No towns change hands.
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed record RaidCode(string Name, string Squad, string Target, int State, int Town, string Raider = "");

public sealed class RaidsSystem(IReadOnlyList<RaidCode> raids, PopulationSystem? population, PopulationData? data) : ICombatHitObserver, IModSaveData, IStateHashed
{
    const int PassEvery = 300, SaveFormat = 3;
    readonly RaidRecord?[] last = new RaidRecord?[raids.Count];
    readonly Presence<(int Raid, double Sent)> parties = new();
    bool failed;

    /// <summary>
    /// Kenshi Ultimate Overhaul 1.1+ (its code part, KuoCode) runs the same thing in its war layer: the Flotsam, the Anti-Slavers and the
    /// rebel farmers raid and ambush instead of storming towns. With it loaded our raids stand aside (once, with a log line). KUO
    /// Standalone (3852999173, the base-game edition, 1.0.0) runs the same wars from assemblies named KuoStandalone and KuoLivingWorld.
    /// </summary>
    static bool KuoWars => kuo ??= Detect();
    static bool? kuo;

    /// <summary>Whether an assembly of that name is a Kenshi Ultimate Overhaul edition's code part (either edition).</summary>
    public static bool IsKuoWarLayer(string? assembly) => assembly is { } n &&
        (n.StartsWith("KuoCode", StringComparison.Ordinal) || n.StartsWith("KuoStandalone", StringComparison.Ordinal) || n == "KuoLivingWorld");

    static bool Detect()
    {
        bool found = AppDomain.CurrentDomain.GetAssemblies().Any(a => IsKuoWarLayer(a.GetName().Name));
        if (found) LwMod.Log("raids: Kenshi Ultimate Overhaul's war layer is loaded and raids and ambushes there; ours stand aside");
        return found;
    }

    // ---- the squad's part: a blow on a raider breaks the raid; a blow on the target's people near a raid party helps it ----

    readonly Dictionary<int, int> partySquads = [];     // squad id of a loaded raid party -> raid (rebuilt every pass)

    public void HitResolved(World world, in CombatHit hit)
    {
        if (failed || !LwMod.Settings.HarassmentRaids || data is null) return;
        var table = world.Characters;
        if (!table.TryResolveNext(hit.Attacker, out int a) || table.Cold(a) is not { IsPlayer: true } attacker ||
            OtherModsPeople.Runs(world, attacker)
            || !table.TryResolveNext(hit.Victim, out int v) || table.Cold(v) is not { } victim) return;
        if (ArenaLink.Sport(world, hit.Attacker, hit.Victim)) return;          // arena sport (Proving Grounds) breaks no party
        if (partySquads.TryGetValue(victim.SquadId, out int broken) && last[broken] is { Out: true } rb)
        {
            if (!rb.Broke) LwMod.Log($"raids: the squad struck the {raids[broken].Name} party");
            last[broken] = rb with { Broke = true };
            return;
        }
        string faction = victim.Faction >= 0 && victim.Faction < data.Factions.Count ? data.Factions[victim.Faction].BaseName : "";
        var at = table.Next[v].Position;
        for (int i = 0; i < raids.Count; i++)
        {
            if (!FactionMatch.Matches(data, victim.Faction, raids[i].Target) || last[i] is not { Out: true, Helped: false } r) continue;
            if ((r.X - at.X) * (r.X - at.X) + (r.Z - at.Z) * (r.Z - at.Z) > RaidRules.Beside * RaidRules.Beside) continue;
            last[i] = r with { Helped = true };
            LwMod.Log($"raids: the squad fought {faction} beside the {raids[i].Name} party");
        }
    }

    /// <summary>Thanks the factions for the squad's part in a raid that just ended (once), with a history line.</summary>
    void Settle(World world, PopulationData d, int i, RaidRecord r)
    {
        var (raider, target) = RaidRules.Settle(r);
        string town = TownName(r.Town), who = raids[i].Raider.Length > 0 ? raids[i].Raider : raids[i].Name;
        if (raider > 0) ThankAt(world, d, raids[i].Raider, raider, r.Town);
        if (target > 0) ThankAt(world, d, raids[i].Target, target, r.Town);
        string? note = r.Broke ? r.Caught ? $"Your squad broke a {who} raid near {town}." : $"Your squad fought {who} raiders near {town}. They got away." : r.Helped ? $"Your squad fought beside {who} raiders near {town}." : null;
        if (note is not null && LwDeeds.For(world) is { } deeds) deeds.Record.Note(note);
        if (note is not null) RecapLink.Moment(note, town, 65);
    }

    static void Thank(World world, PopulationData d, string faction, int amount) => ThankAt(world, d, faction, amount, -1);

    static void ThankAt(World world, PopulationData d, string people, int amount, int town)
    {
        int player = world.Player.Faction;
        if (player < 0 || player >= d.Factions.Count) return;
        if (FindFaction(d, people, town) is not { } receiver || d.FactionIndex(receiver.Id) is not (>= 0 and var f) || f == player) return;
        var (before, after) = d.Relations.Add(f, player, amount);
        if (Meitou.Simulation.Factions.PlayerRelations.Notice(receiver.Name, before, after) is { } text) world.PostShown(text);
        LwMod.Log($"raids: {people} {before:0} -> {after:0}");
    }

    /// <summary>The faction to thank for a raid: an exact name match first, else an alias/record-id match that holds the raided town, else the first match.</summary>
    static FactionData? FindFaction(PopulationData d, string people, int town)
    {
        FactionData? first = null;
        foreach (var f in d.Factions)
        {
            if (!FactionMatch.Matches(f, people)) continue;
            if (string.Equals(f.BaseName, people, StringComparison.OrdinalIgnoreCase) || string.Equals(f.Name, people, StringComparison.OrdinalIgnoreCase))
                return f;
            first ??= f;
        }
        if (first is null) return null;
        if (town >= 0)
        {
            for (int s = 0; s < d.Sites.Count && s < d.SiteFactions.Count; s++)
            {
                if (OutlawCampsSystem.NewsTownIndex(d, d.Sites[s]) != town) continue;
                int f = d.SiteFactions[s];
                if (f >= 0 && f < d.Factions.Count && FactionMatch.Matches(d.Factions[f], people)) return d.Factions[f];
            }
        }
        else if (town < 0)
        {
            int s = -town - 1;
            if (s >= 0 && s < d.SiteFactions.Count && d.SiteFactions[s] is var f && f >= 0 && f < d.Factions.Count
                && FactionMatch.Matches(d.Factions[f], people)) return d.Factions[f];
        }
        return first;
    }

    public readonly Published Shown = new();

    World? registeredWorld;

    public void SlowWorld(World world)
    {
        Latest = this;
        if (Published.Due(world.Tick, 16)) Shown.Set(() => Summary(null));
        if (!ReferenceEquals(registeredWorld, world))
        {
            byWorld.AddOrUpdate(world, this);
            registeredWorld = world;
        }
        if (failed || !LwMod.Settings.HarassmentRaids || world.Tick % PassEvery != 280 || population is null || data is null || KuoWars) return;
        try
        {
            Pass(world, population, data);
        }
        catch (Exception e)
        {
            failed = true;
            LwMod.Log($"raids: stopped after an error: {Trouble.Of(e)}");
        }
    }

    void Pass(World world, PopulationSystem pop, PopulationData d)
    {
        double now = world.GameHours;
        var players = Pursuit.Players(world);
        var claimed = new HashSet<int>();
        var squads = new Dictionary<int, int>();
        for (int i = 0; i < raids.Count; i++)
        {
            var r = raids[i];
            var rec = last[i];
            if (rec is { Out: true })
            {
                string tag = Tag(r, rec);
                var (p, ambiguous, legacyDead) = Pursuit.MatchParty(world, r.Squad, tag, rec.X, rec.Z, rec.Tagged, claimed);
                if (ambiguous) continue;
                bool tagged = rec.Tagged;
                if (p is { Dead: false }) tagged = Pursuit.Mark(p, tag) || tagged;
                bool over = now - rec.SentHours >= RaidRules.Lurk || now < rec.SentHours;
                var key = (i, rec.SentHours);
                var verdict = parties.Check(world, key, p is not null, waitForNotice: tagged && !over && PlatoonFates.Available);
                string? gone = p is null && tagged ? PlatoonFates.Take(world, tag) : null;
                if (gone is null && verdict == Presence<(int, double)>.Verdict.AwaitNotice) continue;

                if (gone is not null && PlatoonFates.KilledByOthers(gone))
                {
                    FinishWipe(world, i, rec, tag);
                    continue;
                }
                bool replace = gone is not null ? PlatoonFates.NotBeaten(gone) : verdict == Presence<(int, double)>.Verdict.PlaceAgain && !legacyDead;
                if (p is null && replace && !over)
                {
                    p = RestoreParty(world, pop, d, r, rec, players);
                    if (p is null)
                    {
                        if (gone is not null) PlatoonFates.Tell(world, tag, gone);
                        else parties.Forget(key);
                        continue;
                    }
                    tagged = Pursuit.Mark(p, tag) || tagged;
                    parties.Check(world, key, found: true);
                    if (gone is null) LwMod.Log($"raids: the {r.Name} party missing from the save was placed again near {TownName(rec.Town)}");
                    else PlaytestLog.Event(world, "raid", tag, "restored after removal", gone);
                }
                bool caught = p is { Dead: true } || p is null && !replace;
                if (caught || over)
                {
                    if (p is { Dead: false }) Pursuit.Release(p);
                    last[i] = rec with { EndedHours = now, Caught = caught, Tagged = tagged };
                    parties.Forget(key);
                    Settle(world, d, i, last[i]!);
                    LwMod.Log($"raids: the {r.Name} party near {TownName(rec.Town)} {(caught ? "was caught" : "got away")}");
                }
                else
                {
                    claimed.Add(p!.Id);
                    last[i] = rec with { X = p.Position.X, Z = p.Position.Y, Tagged = tagged };
                    if (p.State == PlatoonState.Loaded && p.SquadId >= 0) squads[p.SquadId] = i;
                }
                continue;
            }
            if (now < RaidRules.NextStart(world.Seed, i, rec?.EndedHours ?? 0)) continue;

            var towns = TargetTowns(d, r.Target);
            int pick = RaidRules.PickTown(world.Seed, i, Math.Floor(now), towns.Count);
            if (pick < 0) continue;
            var (townIndex, site) = towns[pick];
            if (Pursuit.StartNear(world, $"raid:{r.Name}", (site.X, site.Z), players) is not { } at) continue;
            var lurk = (X: site.X + (at.X - site.X) * 0.4f, Z: site.Z + (at.Z - site.Z) * 0.4f);    // about 1.2 km out, on the side it came from
            var next = new RaidRecord(townIndex, now, at.X, at.Z);
            string tagAtSend = Tag(r, next);
            var spawned = Pursuit.Make(world, pop, d, r.Squad, tagAtSend, at, lurk);
            if (spawned is null) continue;
            last[i] = next with { Tagged = Pursuit.Mark(spawned, tagAtSend) };
            parties.Check(world, (i, now), found: true);
            LwMod.Log($"raids: a {r.Name} party sets out for {TownName(townIndex)}, day {now / 24:0.0}");
        }
        partySquads.Clear();
        foreach (var (k, v) in squads) partySquads[k] = v;
    }

    // A save can be taken as soon as Meitou broadcasts a wipe, before the next raid pass.
    internal bool PartyWipedOut(World world, Platoon platoon, string tag)
    {
        for (int i = 0; i < last.Length; i++)
        {
            if (last[i] is not { Out: true } raid || raids[i].Squad != platoon.TemplateId || Tag(raids[i], raid) != tag) continue;
            FinishWipe(world, i, raid, tag);
            return true;
        }
        return false;
    }

    void FinishWipe(World world, int index, RaidRecord raid, string tag)
    {
        last[index] = raid with { EndedHours = world.GameHours, Caught = true, Tagged = true, Broke = false };    // someone else finished them
        parties.Forget((index, raid.SentHours));
        string town = TownName(raid.Town);
        world.PostRoadAlert($"Word from {town}: the {raids[index].Name} raiders are gone. The road finished them first.", keep: true);
        PlaytestLog.Event(world, "raid", tag, "wiped out off screen", town);
    }

    static string Tag(RaidCode raid, RaidRecord record) =>
        FormattableString.Invariant($"lw:raid:{raid.Name}:{record.SentHours:R}");

    static Platoon? RestoreParty(World world, PopulationSystem pop, PopulationData data, RaidCode raid, RaidRecord record,
        List<(float X, float Z)> players)
    {
        var at = (record.X, record.Z);
        if (players.Count == 0 || !CampRules.MayMove(at, at, players) ||
            !world.Walkability.IsWalkable(record.X, record.Z) ||
            world.Walkability.GroundHeight(record.X, record.Z) - world.Walkability.TerrainHeight(record.X, record.Z) >= 5f)
            return null;

        foreach (var (town, site) in TargetTowns(data, raid.Target))
        {
            if (town != record.Town) continue;
            var delta = new Vector2(record.X - site.X, record.Z - site.Z);
            float distance = delta.Length();
            var toward = distance <= 12000 ? at : (site.X + delta.X * (12000 / distance), site.Z + delta.Y * (12000 / distance));
            return Pursuit.Make(world, pop, data, raid.Squad, Tag(raid, record), at, toward);
        }
        return null;
    }

    /// <summary>
    /// The news towns held by a faction, with a position: (place in campNews.towns, its site's position). Towns the list does not know
    /// (renamed with no base record id, or added by another mod) are kept as -1 - site index; they are only used when the list knows none of
    /// the faction's towns, so the raid still sets out and its lines fall back to the border.
    /// </summary>
    static List<(int Town, Vector3 At)> TargetTowns(PopulationData d, string faction)
    {
        var known = new List<(int, Vector3)>();
        var extra = new List<(int, Vector3)>();
        for (int s = 0; s < d.Sites.Count && s < d.SiteFactions.Count; s++)
        {
            int f = d.SiteFactions[s];
            if (f < 0 || f >= d.Factions.Count || !FactionMatch.Matches(d.Factions[f], faction)) continue;
            int t = OutlawCampsSystem.NewsTownIndex(d, d.Sites[s]);
            var list = t >= 0 ? known : extra;
            if (t < 0) t = -s - 1;
            if (!list.Any(x => x.Item1 == t)) list.Add((t, d.Sites[s].Position));
        }
        return known.Count > 0 ? known : extra;
    }

    string TownName(int t)
    {
        if (t >= 0 && t < OutlawCampsSystem.NewsTowns.Count)
            return OutlawCampsSystem.NewsTowns[t].TrimEnd(' ', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');      // "Cannibal Village 2" is a record's name, not a place's
        if (t < 0 && data is not null)
        {
            int site = -t - 1;
            if (site >= 0 && site < data.Sites.Count) return TownNames.Clean(TownNames.English(data.Sites[site].Town.Name));
        }
        return "?";
    }

    /// <summary>The gossip's state code for raid <paramref name="raid"/>.</summary>
    public int StateOf(World world, int raid) => raid < last.Length ? RaidRules.State(last[raid], world.GameHours) : 0;

    /// <summary>1 + the place in campNews.towns of the raid's town while it is talked about, else 0 (a town not in the list falls back to its own name and the border line).</summary>
    public int TownOf(World world, int raid) => StateOf(world, raid) > 0 && last[raid] is { } r && r.Town >= 0 ? r.Town + 1 : 0;

    public string Summary(World? world) => KuoWars ? "raids stand aside: Kenshi Ultimate Overhaul runs raids and ambushes" : string.Join("; ", raids.Select((r, i) => last[i] is not { } x ? $"{r.Name}: none yet"
        : x.Out ? $"{r.Name}: out near {TownName(x.Town)}" : $"{r.Name}: last {(x.Caught ? "caught" : "got away")} near {TownName(x.Town)}"));

    static readonly ConditionalWeakTable<World, RaidsSystem> byWorld = new();
    public static RaidsSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;
    internal static RaidsSystem? Latest;

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(SaveFormat);
        w.Write(raids.Count);
        for (int i = 0; i < raids.Count; i++)
        {
            w.Write(raids[i].Name);
            w.Write(last[i] is not null);
            if (last[i] is { } r) { w.Write(r.Town); w.Write(r.SentHours); w.Write(r.X); w.Write(r.Z); w.Write(r.EndedHours); w.Write(r.Caught); w.Write(r.Helped); w.Write(r.Broke); w.Write(r.Tagged); }
        }
    }

    public void Read(Stream stream)
    {
        Array.Clear(last);
        using var rd = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int format = stream.Position >= stream.Length ? 0 : rd.ReadInt32();
        if (format is < 1 or > SaveFormat) return;
        for (int n = rd.ReadInt32(); n > 0; n--)
        {
            string name = rd.ReadString();
            RaidRecord? r = rd.ReadBoolean() ? new RaidRecord(rd.ReadInt32(), rd.ReadDouble(), rd.ReadSingle(), rd.ReadSingle(), rd.ReadDouble(), rd.ReadBoolean()) : null;
            if (r is not null && format >= 2) r = r with { Helped = rd.ReadBoolean(), Broke = rd.ReadBoolean() };
            if (r is not null && format >= 3) r = r with { Tagged = rd.ReadBoolean() };
            int i = raids.ToList().FindIndex(x => x.Name == name);
            if (i >= 0) last[i] = r;
        }
    }

    public void Hash(ref StateHasher h)
    {
        foreach (var r in last)
        {
            h.Add(r?.Town ?? -1);
            if (r is null) continue;
            h.Add(r.SentHours);
            h.Add(r.X);
            h.Add(r.Z);
            h.Add(r.EndedHours);
            h.Add(r.Caught ? 1 : 0);
            h.Add(r.Helped ? 1 : 0);
            h.Add(r.Broke ? 1 : 0);
            h.Add(r.Tagged ? 1 : 0);
        }
    }
}
