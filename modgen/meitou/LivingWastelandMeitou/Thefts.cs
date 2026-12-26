// Towns miss stolen goods (Meitou 0.21+, setting "Towns miss stolen goods"): the engine reports every take of goods that are not the
// player's characters' own (IGoodsTakenObserver, Meitou.Simulation.Crime). This mod can't name that interface at build time (it builds
// against Meitou 0.17.3), so ObserverEmit makes a small system implementing it at load, forwarding each take to Thefts.Taken. Seen takes add
// heat now; unseen ones wait in TheftsSystem (saved) until the town misses them, and count only against a squad it already knows for trouble. The pure part: TheftRules.cs.
using System.Runtime.CompilerServices;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class Thefts
{
    /// <summary>Registers the goods-taken observer where the engine has it. Never throws; logs what happened.</summary>
    public static void Register(ModContext c)
    {
        try
        {
            var observer = typeof(World).Assembly.GetType("Meitou.Simulation.Crime.IGoodsTakenObserver");
            if (observer is null) { c.Log("thefts: this Meitou does not report goods taken (0.21 and later do)"); return; }
            if (ObserverEmit.Build(observer, "GoodsTaken", typeof(Thefts).GetMethod(nameof(Taken))!, "TheftWatchSystem") is not { } type)
            {
                c.Log("thefts: the engine's goods-taken observer changed; not added");
                return;
            }
            c.AddSystem("lw-theft-watch", _ => (ITickSystem)Activator.CreateInstance(type)!, SystemAnchor.End);
        }
        catch (Exception e) { c.Log($"thefts: not added ({e.GetBaseException().Message})"); }
    }

    /// <summary>One take (the engine's GoodsTaken, boxed, or anything with the same property names). Serial, once the goods have moved.</summary>
    public static void Taken(World world, object take)
    {
        try
        {
            if (TheftsSystem.For(world) is not { } system || LwDeeds.For(world) is not { Data: { } data } deeds) return;
            var t = take.GetType();
            int owner = (int)(t.GetProperty("OwnerFaction")?.GetValue(take) ?? -1);
            if (!TheftRules.Counts(owner, world.Player.Faction)) return;
            var taker = (CharacterId)(t.GetProperty("Taker")?.GetValue(take) ?? CharacterId.None);
            var from = (CharacterId)(t.GetProperty("Owner")?.GetValue(take) ?? CharacterId.None);
            string record = t.GetProperty("Record")?.GetValue(take) as string ?? "";
            int units = Math.Max(1, (int)(t.GetProperty("Units")?.GetValue(take) ?? 1));
            bool caught = t.GetProperty("Caught")?.GetValue(take) is true;
            string site = t.GetProperty("Site")?.GetValue(take) as string ?? "";
            var rec = data.Db.Find(record);
            double value = (rec is not null && rec.Ints.TryGetValue("value", out int v) ? v : 0) * (double)units;

            var (town, node, siteIndex) = TownOfTake(world, deeds, data, site, taker);
            if (town is null) return;                                     // out in the wilds: no town to miss it
            int townFaction = siteIndex >= 0 && siteIndex < data.SiteFactions.Count ? data.SiteFactions[siteIndex] : -1;
            bool body = FromBody(world, from);
            // For economy mods (roadmap 2.71): a town's stock gone, whatever it was worth and whether the theft setting is on. Containers
            // only: a character's gear is not the town's stock.
            if (from.IsNone)
                TownImpactLog.Shared.Add(deeds, world.GameHours, TownImpactLog.GoodsTaken, node, town, deeds.FactionName(owner), record, units,
                    value, caught);
            if (!LwMod.Settings.TheftHeat || value < TheftRules.MinValue) return;
            bool townsKill = body && townFaction >= 0 && LastHitFaction(world, from) == townFaction;
            var kind = TheftRules.Kind(owner, world.Player.Faction, townFaction, body, WantedBy(world, from, townFaction), townsKill);
            if (kind == TakeKind.None)
            {
                if (townsKill) LwMod.Log($"thefts: picked over a body near {town} ({rec?.Name ?? record} x{units}) that the town's own people put down: no heat");
                return;                                                   // a wanted body's gear (the hunter's due), or the town's own kill
            }
            if (kind == TakeKind.Scavenging)
            {
                // Meitou #3428 (2026-12-22): Mongrel "took against the squad" for stripping the Fogmen its own guards fight at the gates
                if (WorldKinds.Fogman(deeds.FactionName(owner), owner < data.Factions.Count ? data.Factions[owner].Id : null)) return;
                // Bric3d (Discord, 2026-12-08, roadmap 2.72): what nobody saw costs nothing. Meitou calls no body's loot a crime, so the
                // witness is looked for here: one of the town's own, awake, near and with a clear view
                if (!caught && !Seen(world, data, siteIndex, taker))
                {
                    LogTally.Add("scavenging unseen");
                    return;
                }
                Scavenged(world, deeds, town, townFaction, node, rec?.Name ?? record, units, value);
                return;
            }
            string faction = deeds.FactionName(owner);
            string item = rec?.Name ?? record;
            if (caught)
            {
                double h = TheftRules.Heat(value, seen: true);
                deeds.Heat.AddCrime(town, faction, h, node);
                LwMod.Log($"thefts: seen taking {item} x{units} ({value:0} cats) in {town}: heat +{h:0.0}");
            }
            else
            {
                system.Pending(town, faction, item, units, value, world.GameHours, node);
                if (system.TakeLine(town, item, units, value, world.GameHours) is { } line) LwMod.Log(line);
            }
            LogTally.Add(caught ? "thefts seen" : "thefts unseen");
        }
        catch (Exception e) { LwMod.Log($"thefts: skipped a take ({e.GetBaseException().Message})"); }
    }

    /// <summary>Whether the goods came off a body: any character (or animal) at all. Another faction's inventory opens only while its owner is
    /// dead, down, held or carried (Meitou counts a carried owner as down, nightly 20261208), and a looting window stays open when the
    /// owner comes round: Discord 2026-12-08, a Sand Ninja the town's guards knocked out woke while Takao stripped him, and the rest of
    /// his gear went down as theft from Sho-Battai's stores, taking the town from noticed to wanted. False for a container, a machine, or
    /// nobody found.</summary>
    static bool FromBody(World world, CharacterId from) => !from.IsNone && world.Characters.TryResolveNext(from, out _);

    static readonly System.Reflection.MethodInfo? stateOf = typeof(World).Assembly.GetType("Meitou.Simulation.Combat.CombatSystem")
        ?.GetMethod("StateOf", [typeof(CharacterId)]);

    /// <summary>The faction of whoever last landed a blow on that character (the engine's combat state, <c>HitFrom</c>, a slot), or -1.
    /// The slot is not tied to a generation, so a long-gone hitter's slot may now hold someone else: their faction is read as it is now,
    /// which at worst counts a stranger's kill as the town's.</summary>
    internal static int LastHitFaction(World world, CharacterId who)
    {
        try
        {
            if (stateOf is null || who.IsNone) return -1;
            var combat = world.Systems.FirstOrDefault(s => s.GetType() == stateOf.DeclaringType);
            if (combat is null) return -1;
            var state = stateOf.Invoke(combat, [who]);
            if (state?.GetType().GetField("HitFrom")?.GetValue(state) is not int from || from < 0) return -1;
            return from < world.Characters.HighWater && world.Characters.Cold(from) is { } hitter ? hitter.Faction : -1;
        }
        catch { return -1; }
    }

    /// <summary>Whether that character has a bounty posted by the town's faction (claimed or not).</summary>
    static bool WantedBy(World world, CharacterId who, int townFaction) =>
        townFaction >= 0 && !who.IsNone && world.Characters.TryResolveNext(who, out int slot) &&
        world.Characters.Cold(slot)?.Bounties?.Entries.Any(b => b.Faction == townFaction) == true;

    static bool Seen(World world, PopulationData data, int town, CharacterId taker) => world.Characters.TryResolveNext(taker, out int slot) &&
        TownRemarks.Witness(world, data, town, world.Characters.Next[slot].Position, TheftRules.ScavengeSight) is not null;

    /// <summary>A body picked over in or near a town with one of its own looking on (TheftRules.Kind): a little heat, capped below "wanted", in the town's own name.</summary>
    static void Scavenged(World world, LwDeeds deeds, string town, int townFaction, string node, string item, int units, double value)
    {
        double now = deeds.Heat.Here(town);
        double h = TheftRules.ScavengeHeat(value, now);
        string faction = townFaction >= 0 ? deeds.FactionName(townFaction) : "";
        if (h > 0) deeds.Heat.AddCrime(town, faction, h, node);
        if (h > 0 && deeds.Record.CrewStat("@scavenged " + town) == 0)
        {
            deeds.Record.SetCrewStat("@scavenged " + town, 1);
            deeds.Record.Note(TheftRules.ScavengeLine(town));
        }
        LwMod.Log($"thefts: picked over a body near {town} ({item} x{units}, {value:0} cats): scavenging, heat +{h:0.0} ({now:0.0} before; capped below {TheftRules.ScavengeCeiling})");
        LogTally.Add("scavenging");
    }

    static (string? Town, string Node, int Site) TownOfTake(World world, LwDeeds deeds, PopulationData data, string site, CharacterId taker)
    {
        (string?, string, int) FromPosition(System.Numerics.Vector3 position) => FromSite(data.TownAt(position));
        (string?, string, int) FromSite(int index) => TownHeatSite.Closed(data, index)
            ? (null, "", index) : (deeds.SiteName(index), deeds.PriceNode(index), index);

        if (site.Length > 0)
        {
            // GoodsTaken.Site is normally a fixture or machine key. A registered fixture can belong to a town even at its edge.
            if (world.Fixtures.Find(site) is { } fixture)
                return deeds.SiteName(fixture.Site) is not null ? FromSite(fixture.Site) : FromPosition(fixture.Position);
            if (world.Machines.Find(site) is { } machine)
                return FromPosition(machine.Position);
            for (int i = 0; i < data.Sites.Count; i++)
                if (data.Sites[i].InstanceId == site) return FromSite(i);
            var matches = data.Sites.Where(s => string.Equals(s.Town.Name, site, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.Record.Name, site, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches.Length == 1) return FromSite(matches[0].Index);
            if (matches.Length > 1) return (matches.FirstOrDefault(TownHeatSite.Inhabited)?.Town.Name, "", -1);
        }
        return world.Characters.TryResolveNext(taker, out int slot) ? FromPosition(world.Characters.Next[slot].Position) : (null, "", -1);
    }
}

/// <summary>Unseen thefts waiting to be missed, per town; saved with the game.</summary>
public sealed class TheftsSystem : ITickSystem, IModSaveData, IStateHashed
{
    const int PassEvery = 300, Format = 2;
    static readonly ConditionalWeakTable<World, TheftsSystem> byWorld = new();
    readonly SortedDictionary<string, PendingTheft> pending = new(StringComparer.Ordinal);
    World? seen;

    public static TheftsSystem? For(World world) => byWorld.TryGetValue(world, out var s) ? s : null;

    public IReadOnlyCollection<PendingTheft> Waiting => pending.Values;

    /// <summary>A take joins a waiting batch of the same town and owner taken within <see cref="TheftRules.SameTheft"/> game hours of the batch's
    /// first take; otherwise it waits on its own clock (one batch per town used to make a later take missed on the first one's clock, and
    /// kept the first owner after a takeover; from a review of the code).</summary>
    (string Town, string Item, double Hours, int Takes, int Units)? lastTake;

    /// <summary>
    /// The log line for an unseen take, or null for a repeat: #2957 logged 49 "took Blueprints (armour) x1" lines in a row. The same goods
    /// taken again in the same town within a game hour are counted, with a line at each tenth repeat.
    /// </summary>
    internal string? TakeLine(string town, string item, int units, double value, double hours)
    {
        if (lastTake is { } last && last.Town == town && last.Item == item && hours - last.Hours <= 1)
        {
            lastTake = last with { Hours = hours, Takes = last.Takes + 1, Units = last.Units + units };
            return (last.Takes + 1) % 10 == 0
                ? $"thefts: took {item} {last.Takes + 1} times in a row in {town} unseen ({last.Units + units} in all)"
                : null;
        }
        lastTake = (town, item, hours, 1, units);
        return $"thefts: took {item} x{units} ({value:0} cats) in {town} unseen; missed in {TheftRules.MissedAfter:0} game hours";
    }

    public void Pending(string town, string faction, string item, int units, double value, double hours) =>
        Pending(town, faction, item, units, value, hours, "");

    internal void Pending(string town, string faction, string item, int units, double value, double hours, string node)
    {
        var batch = pending.Values.FirstOrDefault(p => p.Town == town && p.Faction == faction && p.Node == node &&
            hours >= p.TakenHours && hours - p.TakenHours <= TheftRules.SameTheft);
        if (batch is not null) pending.Remove(Key(batch));
        var next = TheftRules.Add(batch, town, faction, item, units, value, hours) with { Node = node };
        pending[Key(next)] = next;
    }

    static string Key(PendingTheft p) => FormattableString.Invariant($"{p.Town}|{p.Faction}|{p.TakenHours:R}|{p.Node}");

    public void SlowWorld(World world)
    {
        if (!ReferenceEquals(seen, world)) { seen = world; byWorld.AddOrUpdate(world, this); }
        if (world.Tick % PassEvery != 170 || pending.Count == 0) return;
        Settle(world, world.GameHours);
    }

    /// <summary>Thefts missed by <paramref name="now"/> heat their town; History says so when the goods were worth a lot.</summary>
    public void Settle(World world, double now)
    {
        if (LwDeeds.For(world) is not { } deeds) return;
        foreach (var p in pending.Values.ToList())
        {
            if (TownHeatSite.Closed(deeds.Data, p.Town, p.Node)) { pending.Remove(Key(p)); continue; }
            if (!TheftRules.Missed(p, now, out bool drop)) { if (drop) pending.Remove(Key(p)); continue; }
            pending.Remove(Key(p));
            if (!TheftRules.Blamed(deeds.Heat.Here(p.Town)))
            {
                LwMod.Log($"thefts: {p.Town} missed {p.Items} ({p.Value:0} cats); blamed on nobody, the squad isn't known for trouble there");
                continue;
            }
            double h = TheftRules.Heat(p.Value, seen: false);
            string tierBefore = HeatMap.Tier(deeds.Heat.Here(p.Town));
            deeds.Heat.AddCrime(p.Town, p.Faction, h, p.Node);
            if (TheftRules.Line(p) is { } line)
            {
                // only what is dated today: a line taken back is written again now, so a day's window would follow a thief for weeks
                double sinceMidnight = deeds.Record.Hours - GameDay.FromHours(deeds.Record.Hours) * 24;
                var today = deeds.Record.History.Where(e => e.Hours <= deeds.Record.Hours && deeds.Record.Hours - e.Hours <= sinceMidnight &&
                    TheftRules.IsLine(e.Text, p.Town)).Select(e => e.Text).ToList();
                deeds.Record.TakeBack(t => TheftRules.IsLine(t, p.Town), deeds.Record.Hours, sinceMidnight);
                deeds.Record.Note(TheftRules.Joined(line, p.Town, today));
                RecapLink.Moment(line, p.Town, 55);
            }
            LwMod.Log($"thefts: {p.Town} missed {p.Items} ({p.Value:0} cats): heat +{h:0.0} ({tierBefore} to {HeatMap.Tier(deeds.Heat.Here(p.Town))})");
        }
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Format);
        w.Write(pending.Count);
        foreach (var p in pending.Values) { w.Write(p.Town); w.Write(p.Faction); w.Write(p.Items); w.Write(p.Value); w.Write(p.TakenHours); w.Write(p.Node); }
    }

    public void Read(Stream stream)
    {
        pending.Clear();
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Position >= stream.Length) return;
        int format = r.ReadInt32();
        if (format is < 1 or > Format) return;
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var p = new PendingTheft(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadDouble(), r.ReadDouble());
            if (format >= 2) p = p with { Node = r.ReadString() };
            pending[Key(p)] = p;
        }
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(pending.Count);
        foreach (var p in pending.Values)
        {
            h.Add(SquadRecord.StableHash(p.Town));
            h.Add(SquadRecord.StableHash(p.Faction));
            h.Add(SquadRecord.StableHash(p.Node));
            h.Add(SquadRecord.StableHash(p.Items));
            h.Add(p.Value);
            h.Add(p.TakenHours);
        }
    }
}
