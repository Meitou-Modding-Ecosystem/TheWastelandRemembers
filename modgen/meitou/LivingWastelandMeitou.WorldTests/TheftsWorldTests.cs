using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Towns miss stolen goods (Thefts.cs). Takes are fed in as the engine's GoodsTaken would be (an object with the same property names), so
// the town, value and heat rules run on every Meitou version; where Meitou has the observer (0.21+), the emitted system is checked to
// forward a real GoodsTaken.
public sealed record FakeTake(CharacterId Taker, int OwnerFaction, CharacterId Owner, string Site, string Record, int Units, bool Caught);

[Collection("settings")]
public class TheftsWorldTests
{
    static readonly Vector3 Squin = new(10000, 150, 10000);

    static (SimWorld World, TheftsSystem Thefts, CharacterId Leaf) Town(Vector3? takerAt = null, TownType townType = TownType.Town, bool combat = false,
        string raiders = "Reavers")
    {
        var sword = W.Rec("sword-t", FcsRecordType.Item, "Katana");
        sword.Ints["value"] = 3000;
        var bread = W.Rec("bread-t", FcsRecordType.Item, "Bread");
        bread.Ints["value"] = 20;
        var town = W.Rec("town-squin", FcsRecordType.Town, "Squin");
        town.Ints["type"] = (int)townType;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var reavers = W.Rec("61-t", FcsRecordType.Faction, raiders);
        var data = W.Data([reavers, sword, bread, town], [new TownPlacement("i-squin", "town-squin", Squin, null)]);
        var thefts = new TheftsSystem();
        var world = combat
            ? W.World(new LwDeedsSystem([], data), thefts,
                new Meitou.Simulation.Combat.CombatSystem(data.Combat.Techniques, data.Combat.Constants, data.Bodies.Constants, data.BodyOptions, new()))
            : W.World(new LwDeedsSystem([], data), thefts);
        var leaf = W.Spawn(world, "Leaf", W.Player, takerAt ?? Squin + new Vector3(100, 0, 0));
        world.RunTicks(31);
        return (world, thefts, leaf);
    }

    /// <summary>One of Squin's own, awake and looking on.</summary>
    static CharacterId Local(SimWorld world)
    {
        // Meitou 0.20 on; the theft notices themselves start with 0.21, so no player has the one without the other
        if (!PrisonerHandover.Available) throw new SkipException("can't run here: !PrisonerHandover.Available");
        return W.Spawn(world, "Guard", W.Bandits, Squin + new Vector3(120, 0, 40));
    }

    /// <summary>The town already knows the squad for trouble (noticed): it blames them for what it finds gone.</summary>
    static double Known(SimWorld world)
    {
        LwDeeds.For(world)!.Heat.AddCrime("Squin", LwDeeds.For(world)!.FactionName(W.Bandits), 6.5, "town:i-squin");
        return Heat(world);
    }

    static double Heat(SimWorld world) => LwDeeds.For(world)!.Heat.Here("Squin");

    [Fact]
    public void A_ruin_has_no_theft_or_scavenging_heat_and_drops_saved_thefts()
    {
        var (world, thefts, leaf) = Town(townType: TownType.Ruins);
        using var running = world;
        LwMod.Settings.TheftHeat = true;
        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "i-squin", "sword-t", 1, false));
        Assert.Empty(thefts.Waiting);

        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, true));
        var body = W.Spawn(world, "Downed stranger", W.Bandits, Squin);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(body.Slot)!.Medical, true);
        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, body, "", "sword-t", 1, false));
        thefts.Pending("Squin", "Dust Bandits", "Katana", 1, 3000, world.GameHours);
        thefts.Settle(world, world.GameHours + TheftRules.MissedAfter);
        Assert.Empty(thefts.Waiting);
        Assert.Equal(0, Heat(world));

        LwDeeds.For(world)!.Heat.AddCrime("Squin", "Dust Bandits", 28);
        world.GameHours += 1;
        world.RunTicks(31);
        Assert.Equal(0, Heat(world));
    }

    /// <summary>Meitou #3772: 61 of these in one game, five for Bark in one day.</summary>
    [Fact]
    public void A_day_of_stealing_in_one_town_is_one_line()
    {
        var (world, thefts, _) = Town();
        using var running = world;
        LwMod.Settings.TheftHeat = true;
        Known(world);
        foreach (string goods in new[] { "Katana", "4 Bread" })
        {
            thefts.Pending("Squin", "Dust Bandits", goods, 1, 3000, world.GameHours);
            thefts.Settle(world, world.GameHours + TheftRules.MissedAfter);
        }
        Assert.Equal("Squin is missing Katana, 4 Bread and wants to know who took it.",
            Assert.Single(LwDeeds.For(world)!.Record.History, h => h.Text.Contains("is missing")).Text);
    }

    /// <summary>Each join dates the line anew, so a day's window would gather weeks of thefts into one line.</summary>
    [Fact]
    public void Thefts_on_different_days_keep_their_own_lines()
    {
        var (world, thefts, _) = Town();
        using var running = world;
        LwMod.Settings.TheftHeat = true;
        Known(world);
        world.GameHours = Math.Floor(world.GameHours / 24) * 24 + 40;                // 16:00; the next is missed at 8:00
        world.RunTicks(31);
        foreach (string goods in new[] { "Katana", "4 Bread" })
        {
            thefts.Pending("Squin", "Dust Bandits", goods, 1, 3000, world.GameHours - TheftRules.MissedAfter);
            thefts.Settle(world, world.GameHours);
            world.GameHours += 16;
            world.RunTicks(31);                                     // the record's clock follows
        }
        Assert.Equal(2, LwDeeds.For(world)!.Record.History.Count(h => h.Text.Contains("is missing")));
    }

    [Fact]
    public void An_unseen_theft_is_missed_half_a_day_later_and_a_seen_one_heats_at_once()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: false));
            Assert.Equal(0, Heat(world));                                    // nobody knows yet
            Assert.Single(thefts.Waiting);
            double known = Known(world);
            thefts.Settle(world, world.GameHours + TheftRules.MissedAfter);
            Assert.Equal(known + TheftRules.Heat(3000, seen: false), Heat(world), 3);
            Assert.Contains(LwDeeds.For(world)!.Record.History, h => h.Text == "Squin is missing Katana and wants to know who took it.");
            Assert.Empty(thefts.Waiting);

            double before = Heat(world);
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: true));
            Assert.Equal(before + TheftRules.Heat(3000, seen: true), Heat(world), 3);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [Fact]
    public void The_squads_own_goods_cheap_goods_and_the_setting_off_count_for_nothing()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Thefts.Taken(world, new FakeTake(leaf, W.Player, CharacterId.None, "", "sword-t", 1, false));   // its own
            Thefts.Taken(world, new FakeTake(leaf, -1, CharacterId.None, "", "sword-t", 1, false));         // nobody's
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "bread-t", 2, false));  // 40 cats
            LwMod.Settings.TheftHeat = false;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, false));
            Assert.Empty(thefts.Waiting);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [Fact]
    public void Goods_taken_from_a_towns_stores_are_listed_for_economy_mods_whatever_their_value_and_the_setting()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            var game = LwDeeds.For(world)!;
            long before = TownImpactLog.Shared.Latest;
            LwMod.Settings.TheftHeat = true;
            Thefts.Taken(world, new FakeTake(leaf, W.Player, CharacterId.None, "", "sword-t", 1, false));   // its own: nothing
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "bread-t", 2, true));   // 40 cats, too cheap for heat
            var body = W.Spawn(world, "Dead stranger", W.Bandits, Squin);
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(body.Slot)!.Medical, true);
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, body, "", "sword-t", 1, false));              // off a body: not the town's stock
            LwMod.Settings.TheftHeat = false;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 3, false));

            var listed = TownImpactLog.Shared.Since(before, game);
            Assert.Equal(2, listed.Count);
            Assert.All(listed, i => Assert.Equal((TownImpactLog.GoodsTaken, "town:i-squin", "Squin", "Dust Bandits"), (i.Kind, i.Node, i.Town, i.Faction)));
            Assert.Equal(("bread-t", 2, 40.0, true), (listed[0].Item, listed[0].Units, listed[0].Value, listed[0].Seen));
            Assert.Equal(("sword-t", 3, 9000.0, false), (listed[1].Item, listed[1].Units, listed[1].Value, listed[1].Seen));

            var row = WastelandApi.TownImpacts(listed[0].Seq - 1);
            Assert.Equal(2, row.Count);
            Assert.Equal(("goods_taken", "bread-t", 2, 40.0, true), ((string)row[0]["Kind"], (string)row[0]["Item"], (int)row[0]["Units"],
                (double)row[0]["Value"], (bool)row[0]["Seen"]));
            Assert.Equal(listed[1].Seq, WastelandApi.TownImpactsLatest);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [Fact]
    public void Waiting_thefts_survive_a_save()
    {
        var (world, thefts, leaf) = Town();
        LwMod.Settings.TheftHeat = true;
        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 2, false));
        var saved = new MemoryStream();
        thefts.Write(saved);
        saved.Position = 0;
        var loaded = new TheftsSystem();
        loaded.Read(saved);
        var p = Assert.Single(loaded.Waiting);
        Assert.Equal(("Squin", "2 Katana", 6000.0, "town:i-squin"), (p.Town, p.Items, p.Value, p.Node));
    }

    [SkippableFact]
    public void The_emitted_observer_forwards_the_engines_GoodsTaken()
    {
        var observer = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.IGoodsTakenObserver");
        var takeType = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.GoodsTaken");
        if (observer is null || takeType is null) throw new SkipException("Meitou before 0.21: nothing to observe");
        var type = ObserverEmit.Build(observer, "GoodsTaken", typeof(Thefts).GetMethod(nameof(Thefts.Taken))!, "TheftWatchSystem");
        Assert.NotNull(type);
        var (world, thefts, leaf) = Town();
        LwMod.Settings.TheftHeat = true;
        var take = Activator.CreateInstance(takeType, 1L, leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, false)!;
        var watcher = Activator.CreateInstance(type!)!;
        observer.GetMethod("GoodsTaken")!.Invoke(watcher, [world, take]);
        Assert.Equal("Katana", Assert.Single(thefts.Waiting).Items);
    }

    [Fact]
    public void A_later_theft_waits_on_its_own_clock()
    {
        // from a review of the code: one batch per town, so a take nearly 12 hours after the first was missed with it, at once
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            double t0 = world.GameHours;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: false));
            world.GameHours = t0 + 11;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: false));
            Assert.Equal(2, thefts.Waiting.Count);
            double known = Known(world);
            thefts.Settle(world, t0 + TheftRules.MissedAfter);
            Assert.Equal(known + TheftRules.Heat(3000, seen: false), Heat(world), 3);              // only the first is missed yet
            Assert.Single(thefts.Waiting);
            world.GameHours = t0 + 11.5;
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: false));
            Assert.Single(thefts.Waiting);                                                  // within the hour: the same theft
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_container_take_is_attributed_to_the_goods_site_even_when_the_taker_is_elsewhere(bool caught)
    {
        var (world, thefts, leaf) = Town(Squin + new Vector3(20000, 0, 0));
        const string site = "shop-instance@storage3";
        var registry = typeof(FixtureRegistry).GetField("_byId", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var fixtures = (Dictionary<string, Fixture>)registry.GetValue(world.Fixtures)!;
        fixtures.Add(site, new Fixture { Id = site, Building = "shop-instance", Kind = FixtureKind.Container,
            Owner = W.Bandits, Site = 0, Position = Squin, Contents = new Inventory() });
        LwMod.Settings.TheftHeat = true;

        var observer = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.IGoodsTakenObserver");
        if (observer is not null)
        {
            var type = ObserverEmit.Build(observer, "GoodsTaken", typeof(Thefts).GetMethod(nameof(Thefts.Taken))!, "TheftAtSite");
            var method = observer.GetMethod("GoodsTaken")!;
            var payload = method.GetParameters()[1].ParameterType.GetElementType()!;
            var take = Activator.CreateInstance(payload, world.Tick, leaf, W.Bandits, CharacterId.None, site, "sword-t", 1, caught);
            method.Invoke(Activator.CreateInstance(type!), [world, take]);
        }
        else
            Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, site, "sword-t", 1, caught));

        double known = 0;
        if (!caught)
        {
            Assert.Equal("Squin", Assert.Single(thefts.Waiting).Town);
            known = Known(world);
            thefts.Settle(world, world.GameHours + TheftRules.MissedAfter);
        }
        Assert.Equal(known + TheftRules.Heat(3000, caught), Heat(world), 3);
        var deeds = LwDeeds.For(world)!;
        Assert.Equal(known + TheftRules.Heat(3000, caught), deeds.Heat.HereOwned("town:i-squin", deeds.FactionName(W.Bandits)), 3);
    }

    const int Reavers = 2;

    static CharacterId Body(SimWorld world, string name, int faction, Vector3 at)
    {
        var who = W.Spawn(world, name, faction, at);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(who.Slot)!.Medical, true);
        return who;
    }

    [SkippableFact]
    public void Picking_over_a_dead_Reaver_at_the_gates_is_scavenging_capped_below_wanted_never_theft()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Local(world);
            Assert.Equal(Reavers, world.Characters.Cold(Body(world, "Reaver", Reavers, Squin).Slot)!.Faction);
            var reaver = Body(world, "Reaver two", Reavers, Squin + new Vector3(150, 0, 0));
            Thefts.Taken(world, new FakeTake(leaf, Reavers, reaver, "", "sword-t", 1, Caught: false));
            Assert.Empty(thefts.Waiting);                                                    // not a theft to be missed
            Assert.Equal(TheftRules.ScavengeHeat(3000, 0), Heat(world), 3);
            Assert.Single(LwDeeds.For(world)!.Record.History, h => h.Text == TheftRules.ScavengeLine("Squin"));
            for (int i = 0; i < 20; i++)
                Thefts.Taken(world, new FakeTake(leaf, Reavers, reaver, "", "sword-t", 1, Caught: false));
            Assert.True(Heat(world) <= TheftRules.ScavengeCeiling);
            Assert.Equal("noticed", HeatMap.Tier(Heat(world)));
            Assert.Single(LwDeeds.For(world)!.Record.History, h => h.Text == TheftRules.ScavengeLine("Squin"));   // once per town
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    // a player's log (#2172): stripping Manhunters the Cities had a bounty on, at Sho-Battai's gate, took its heat to just below wanted
    [SkippableFact]
    public void Stripping_a_body_the_town_had_a_bounty_on_is_not_scavenging()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Local(world);
            int townFaction = LwDeeds.For(world)!.Data!.SiteFactions[0];
            Assert.True(townFaction >= 0);
            var wanted = Body(world, "Manhunter", Reavers, Squin + new Vector3(150, 0, 0));
            var ledger = new Meitou.Simulation.Crime.BountyLedger();
            ledger.Get(townFaction, "Squin watch").Amount = 500;
            world.Characters.Cold(wanted.Slot)!.Bounties = ledger;
            Thefts.Taken(world, new FakeTake(leaf, Reavers, wanted, "", "sword-t", 1, Caught: false));
            Assert.Equal(0, Heat(world));
            Assert.Empty(thefts.Waiting);
            Assert.DoesNotContain(LwDeeds.For(world)!.Record.History, h => h.Text == TheftRules.ScavengeLine("Squin"));

            var other = Body(world, "Reaver", Reavers, Squin + new Vector3(160, 0, 0));      // not wanted here: scavenging, as before
            Thefts.Taken(world, new FakeTake(leaf, Reavers, other, "", "sword-t", 1, Caught: false));
            Assert.Equal(TheftRules.ScavengeHeat(3000, 0), Heat(world), 3);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    // a player's log (#2188): Veldt Harrow, wanted by the Cities, awake in the squad's cage at Bark; taking his gear before turning him in
    // counted as theft there
    [SkippableFact]
    public void Taking_gear_from_a_wanted_captive_who_is_awake_is_not_theft()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Local(world);
            int townFaction = LwDeeds.For(world)!.Data!.SiteFactions[0];
            var captive = W.Spawn(world, "Veldt Harrow", Reavers, Squin + new Vector3(150, 0, 0));
            var ledger = new Meitou.Simulation.Crime.BountyLedger();
            ledger.Get(townFaction, "Squin watch").Amount = 15000;
            world.Characters.Cold(captive.Slot)!.Bounties = ledger;
            Thefts.Taken(world, new FakeTake(leaf, Reavers, captive, "", "sword-t", 1, Caught: false));
            Assert.Empty(thefts.Waiting);
            Assert.Equal(0, Heat(world));

            var stranger = W.Spawn(world, "Reaver", Reavers, Squin + new Vector3(160, 0, 0));   // not wanted here: picking over the helpless
            Thefts.Taken(world, new FakeTake(leaf, Reavers, stranger, "", "sword-t", 1, Caught: false));
            Assert.Empty(thefts.Waiting);
            Assert.Equal(TheftRules.ScavengeHeat(3000, 0), Heat(world), 3);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    // Meitou nightly 20261208 (c32e9faa6): a carried character counts as down, awake or not, so taking from one is no theft. TWR read only
    // dead or knocked-out owners as bodies, so stripping an awake captive the squad carried near a town was a theft to be missed.
    [SkippableFact]
    public void Taking_from_a_captive_the_squad_carries_is_picking_over_a_body_not_theft()
    {
        var (world, thefts, leaf) = Town();
        try
        {
            LwMod.Settings.TheftHeat = true;
            Local(world);
            var captive = W.Spawn(world, "Reaver", Reavers, Squin + new Vector3(150, 0, 0));    // awake
            world.Characters.Cold(captive.Slot)!.CarriedBy = leaf;
            Thefts.Taken(world, new FakeTake(leaf, Reavers, captive, "", "sword-t", 1, Caught: false));
            Assert.Empty(thefts.Waiting);
            Assert.Equal(TheftRules.ScavengeHeat(3000, 0), Heat(world), 3);

            world.Characters.Cold(captive.Slot)!.CarriedBy = CharacterId.None;                   // set down and awake: still a body
            Thefts.Taken(world, new FakeTake(leaf, Reavers, captive, "", "sword-t", 1, Caught: false));   // (Discord 2026-12-08)
            Assert.Empty(thefts.Waiting);
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [Fact]
    public void The_towns_own_dead_are_still_theft_and_a_body_out_on_the_road_counts_for_nothing()
    {
        var (world, thefts, leaf) = Town();
        LwMod.Settings.TheftHeat = true;
        var local = Body(world, "Townsman", W.Bandits, Squin + new Vector3(100, 0, 0));
        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, local, "", "sword-t", 1, Caught: false));
        Assert.Single(thefts.Waiting);
        Assert.Equal(0, Heat(world));

        var (far, farThefts, farLeaf) = Town(takerAt: Squin + new Vector3(8000, 0, 0));      // well past the town's radius
        var bandit = Body(far, "Road bandit", Reavers, Squin + new Vector3(8000, 0, 0));
        Thefts.Taken(far, new FakeTake(farLeaf, Reavers, bandit, "", "sword-t", 1, Caught: false));
        Assert.Empty(farThefts.Waiting);
        Assert.Equal(0, Heat(far));
    }

    /// <summary>Sets who last hit a character in the engine's combat state (its HitFrom), as a blow would.</summary>
    static void LastHitBy(SimWorld world, CharacterId victim, CharacterId hitter)
    {
        var combat = world.Systems.OfType<Meitou.Simulation.Combat.CombatSystem>().First();
        var read = (Array)typeof(Meitou.Simulation.Combat.CombatSystem).GetField("_read", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(combat)!;
        object state = read.GetValue(victim.Slot)!;
        state.GetType().GetField("HitFrom")!.SetValue(state, hitter.Slot);
        state.GetType().GetField("Generation")!.SetValue(state, victim.Generation);
        read.SetValue(state, victim.Slot);
    }

    [Fact]
    public void Gear_taken_from_someone_who_came_round_while_being_stripped_is_still_off_a_body()
    {
        // Discord 2026-12-08 (Bric3d's log): Sho-Battai's noble guards knocked a Sand Ninja out, Takao stripped him, the ninja came round
        // mid-way, and the rest of his gear (950 cats) went down as theft from the town, taking it from noticed to wanted
        var (world, thefts, leaf) = Town(combat: true);
        try
        {
            LwMod.Settings.TheftHeat = true;
            var guard = W.Spawn(world, "Noble guard", W.Bandits, Squin + new Vector3(140, 0, 0));
            var ninja = W.Spawn(world, "Sand Ninja", Reavers, Squin + new Vector3(150, 0, 0));     // awake again
            world.RunTicks(2);
            LastHitBy(world, ninja, guard);
            long before = TownImpactLog.Shared.Latest;
            Thefts.Taken(world, new FakeTake(leaf, Reavers, ninja, "", "sword-t", 1, Caught: false));
            Assert.Empty(thefts.Waiting);
            Assert.Equal(0, Heat(world));
            Assert.Empty(TownImpactLog.Shared.Since(before, LwDeeds.For(world)));             // a man's gear is not the town's stock
        }
        finally { LwMod.Settings.TheftHeat = true; }
    }

    [SkippableFact]
    public void Picking_over_someone_the_towns_own_guards_put_down_costs_nothing()
    {
        // #2207: a Sand Ninja Jounin attacked a samurai in Sho-Battai, the town's headhunters cut him down, and stripping him took the
        // town's heat from 0 to 5.3 as "scavenging"
        var (world, thefts, leaf) = Town(combat: true);
        LwMod.Settings.TheftHeat = true;
        Local(world);
        var guard = W.Spawn(world, "Headhunter", W.Bandits, Squin + new Vector3(140, 0, 0));
        var raider = Body(world, "Sand Ninja Jounin", Reavers, Squin + new Vector3(150, 0, 0));
        var other = Body(world, "Reaver", Reavers, Squin + new Vector3(160, 0, 0));
        world.RunTicks(2);                                                                 // the combat state takes in the new characters
        LastHitBy(world, raider, guard);
        Assert.Equal(W.Bandits, Thefts.LastHitFaction(world, raider));
        Thefts.Taken(world, new FakeTake(leaf, Reavers, raider, "", "sword-t", 1, Caught: false));
        Assert.Empty(thefts.Waiting);
        Assert.Equal(0, Heat(world));

        LastHitBy(world, other, leaf);                                                     // put down by someone else: scavenging, as before
        Thefts.Taken(world, new FakeTake(leaf, Reavers, other, "", "sword-t", 1, Caught: false));
        Assert.True(Heat(world) > 0);
    }

    // Bric3d (Discord, 2026-12-08, roadmap 2.72): "it might be counting crimes with no witnesses in general". The user's call that day: what
    // nobody saw costs nothing. Found not built when Meitou #3428 and #3408 (2026-12-22) had five towns "took against the squad for picking
    // over the dead at its gates". Both fail on dh's code.
    [SkippableFact]
    public void Picking_over_a_body_counts_only_with_a_local_looking_on()
    {
        var (world, _, leaf) = Town();
        LwMod.Settings.TheftHeat = true;
        var stranger = W.Spawn(world, "Traveller", Reavers, Squin + new Vector3(110, 0, 0));   // awake, but not one of the town's own
        var body = Body(world, "Reaver", Reavers, Squin + new Vector3(150, 0, 0));
        Thefts.Taken(world, new FakeTake(leaf, Reavers, body, "", "sword-t", 1, Caught: false));
        Assert.Equal(0, Heat(world));
        Assert.DoesNotContain(LwDeeds.For(world)!.Record.History, h => h.Text == TheftRules.ScavengeLine("Squin"));
        Assert.False(stranger.IsNone);

        var guard = Local(world);
        world.Characters.Next[guard.Slot].Position = Squin + new Vector3(100 + TheftRules.ScavengeSight + 50, 0, 0);   // too far off to see
        Thefts.Taken(world, new FakeTake(leaf, Reavers, body, "", "sword-t", 1, Caught: false));
        Assert.Equal(0, Heat(world));

        world.Characters.Next[guard.Slot].Position = Squin + new Vector3(120, 0, 40);
        Thefts.Taken(world, new FakeTake(leaf, Reavers, body, "", "sword-t", 1, Caught: false));
        Assert.Equal(TheftRules.ScavengeHeat(3000, 0), Heat(world), 3);
    }

    [Fact]
    public void An_unseen_theft_is_blamed_on_nobody_where_the_squad_isnt_known_for_trouble()
    {
        var (world, thefts, leaf) = Town();
        LwMod.Settings.TheftHeat = true;
        Thefts.Taken(world, new FakeTake(leaf, W.Bandits, CharacterId.None, "", "sword-t", 1, Caught: false));
        thefts.Settle(world, world.GameHours + TheftRules.MissedAfter);
        Assert.Empty(thefts.Waiting);
        Assert.Equal(0, Heat(world));
        Assert.DoesNotContain(LwDeeds.For(world)!.Record.History, h => h.Text.Contains("is missing"));
    }

    // Meitou #3428: Mongrel took against the squad for stripping Fogmen, whom its own guards fight at the gates every night
    [Fact]
    public void No_town_minds_what_is_taken_off_a_Fogman()
    {
        Assert.True(WorldKinds.Fogman("Fogmen", null));
        Assert.True(WorldKinds.Fogman("Nebelmenschen", "18893-rebirth.mod"));                     // a translated game
        Assert.False(WorldKinds.Fogman("Reavers", "61-t"));
    }

    [SkippableTheory]
    [InlineData("Reavers", true)]
    [InlineData("Fogmen", false)]
    public void Stripping_a_dead_Fogman_in_front_of_the_guards_heats_no_town(string raiders, bool heats)
    {
        var (world, _, leaf) = Town(raiders: raiders);
        LwMod.Settings.TheftHeat = true;
        Local(world);
        var body = Body(world, "Raider", Reavers, Squin + new Vector3(110, 0, 0));
        Thefts.Taken(world, new FakeTake(leaf, Reavers, body, "", "sword-t", 1, Caught: false));
        Assert.Equal(heats, Heat(world) > 0);
    }
}
