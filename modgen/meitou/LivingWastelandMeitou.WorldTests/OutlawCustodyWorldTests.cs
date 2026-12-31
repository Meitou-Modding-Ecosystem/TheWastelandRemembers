using System.Numerics;
using LivingWasteland.MeitouMod;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Xunit;

[Collection("settings")]
public sealed class OutlawCustodyWorldTests
{
    static readonly CampCode Vosk = new(0, "Elric Vosk", "vosk", "vosk-band", []);
    static readonly CampCode Vask = new(1, "Orrin Vask", "vask", "vask-band", []);
    static readonly Vector3 Road = new(50000, 150, 50000);

    [SkippableFact]
    public void An_outlaw_the_squad_sells_has_a_new_master_and_was_not_taken_on_the_road()
    {
        var enslave = typeof(FixtureRegistry).GetMethods().FirstOrDefault(m => m.Name == "Enslave" && m.GetParameters().Length == 4);
        if (enslave is null) throw new SkipException("can't run here: enslave is null");
        var slaveTraders = W.Rec("1084-gamedata.base", FcsRecordType.Faction, "Slave Traders");
        var data = W.Data([slaveTraders]);
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk, Vask], null, data);
        using var world = W.World(camps, news);
        W.Spawn(world, "Leaf", W.Player, Road);
        int traders = data.FactionIndex(slaveTraders.StringId);
        var buyers = new Squad { Id = world.Squads.NextId(), TemplateId = "slavers", Faction = traders };
        world.Squads.Add(buyers);
        W.Spawn(world, "Slaver", traders, Road, squad: buyers.Id);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, target);
        var captive = world.Characters.Cold(target.Slot)!;
        (captive.SlaveState, captive.SlaveOwner) = (1, W.Player);
        world.RunTicks(181);
        Assert.Empty(news.AtlasRows());
        enslave.Invoke(null, [world, captive, traders, buyers.Id]);
        world.RunTicks(181);
        string row = Assert.Single(news.AtlasRows()).Row;
        Assert.Contains("Elric Vosk has a new master", row);
        Assert.Equal("enslaved", camps.ApiRows(world)[0]["Status"]);
    }

    /// <summary>The user, 2026-12-30: History says so for somebody who matters, turned in by the squad and then led off by slavers.</summary>
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]          // the squad had nothing to do with it
    public void An_outlaw_the_squad_turned_in_who_is_sold_on_goes_into_History_once(bool turnedIn)
    {
        var enslave = typeof(FixtureRegistry).GetMethods().FirstOrDefault(m => m.Name == "Enslave" && m.GetParameters().Length == 4);
        if (enslave is null) throw new SkipException("can't run here: enslave is null");
        var slaveTraders = W.Rec("1084-gamedata.base", FcsRecordType.Faction, "Slave Traders");
        var data = W.Data([slaveTraders]);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(new LwSystem(null, null, data), deeds, new OutlawCampsSystem([Vosk], null, data), new NewsSystem(data));
        W.Spawn(world, "Leaf", W.Player, Road);
        int traders = data.FactionIndex(slaveTraders.StringId);
        var buyers = new Squad { Id = world.Squads.NextId(), TemplateId = "slavers", Faction = traders };
        world.Squads.Add(buyers);
        W.Spawn(world, "Slaver", traders, Road, squad: buyers.Id);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, target);
        world.RunTicks(61);
        if (turnedIn) deeds.Deeds.Record.PaidCapture(Vosk.Character, "Elric Vosk", "Leaf");
        enslave.Invoke(null, [world, world.Characters.Cold(target.Slot)!, traders, buyers.Id]);
        world.RunTicks(601);
        Assert.Equal(turnedIn ? 1 : 0, deeds.Deeds.Record.HistoryLines().Count(l => l.Contains("Elric Vosk was sold on as a slave.")));
    }

    [SkippableTheory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void A_named_outlaw_taken_by_another_crew_makes_one_local_story(bool named, bool playerCaptor, bool viaKnockout)
    {
        var enslave = typeof(FixtureRegistry).GetMethods().FirstOrDefault(m => m.Name == "Enslave" && m.GetParameters().Length == 4);
        if (enslave is null) throw new SkipException("can't run here: enslave is null");
        var slaveTraders = W.Rec("1084-gamedata.base", FcsRecordType.Faction, "Slave Traders");
        var fogmen = W.Rec("18893-rebirth.mod", FcsRecordType.Faction, "Renamed Fogmen");
        var data = W.Data([slaveTraders, fogmen]);
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk, Vask], null, data);
        using var world = W.World(camps, news);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var distant = W.Spawn(world, "Distant slaver", data.FactionIndex(slaveTraders.StringId), Vector3.Zero);
        var nearby = W.Spawn(world, "Nearby slaver", data.FactionIndex(slaveTraders.StringId), Road);
        var silent = W.Spawn(world, "Fogman", data.FactionIndex(fogmen.StringId), Road);
        var faction = playerCaptor ? W.Player : W.Bandits;
        var captors = new Squad { Id = world.Squads.NextId(), TemplateId = Vask.Squad, Faction = faction };
        world.Squads.Add(captors);
        var slaver = W.Spawn(world, "A slaver", faction, Road, squad: captors.Id);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(named ? Vosk.Character : "unlisted-character", target);
        world.RunTicks(61);

        var captive = world.Characters.Cold(target.Slot)!;
        if (viaKnockout)
        {
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(captive.Medical, true);
            camps.HitResolved(world, W.Hit(world, slaver, target));
        }
        enslave.Invoke(null, [world, captive, faction, viaKnockout ? -1 : captors.Id]);
        world.RunTicks(121);

        Assert.Empty(news.AtlasRows());
        W.Spawn(world, "Scout", W.Player, Road);
        world.RunTicks(121);
        if (!named || playerCaptor)
        {
            Assert.Empty(news.AtlasRows());
            Assert.NotEqual("enslaved", camps.ApiRows(world)[0]["Status"]);
            return;
        }

        Assert.Equal("enslaved", camps.ApiRows(world)[0]["Status"]);
        Assert.Equal(0, OutlawCampsSystem.DoingIn(world, Vosk.Index));
        Assert.Contains("Orrin Vask", Assert.Single(news.AtlasRows()).Row);
        Assert.Contains("Elric Vosk", Assert.Single(news.AtlasRows()).Row);
        Assert.Equal(1, news.SlotValue(world, 0, nearby));
        Assert.Equal(0, news.SlotValue(world, 0, distant));
        Assert.Equal(0, news.SlotValue(world, 0, silent));

        using var saved = new MemoryStream();
        camps.Write(saved);
        saved.Position = 0;
        camps.Read(saved);
        world.RunTicks(121);
        Assert.Single(news.AtlasRows());

        captive.SlaveState = 2;
        if (typeof(ItemInstance).GetProperty("LockedOn") is { } wornLock &&
            typeof(ItemInstance).GetProperty("Lock") is { } lockProperty)
        {
            var shackles = new ItemInstance { Record = "shackles", Name = "Shackles", Type = FcsRecordType.Armour, Section = "legs" };
            var lockState = new LockState { Locked = true, Level = 20 };
            lockProperty.SetValue(shackles, lockState);
            captive.Inventory = new Inventory();
            captive.Inventory.Items.Add(shackles);
            Assert.True(wornLock.GetValue(shackles) is true);
            world.RunTicks(121);
            Assert.Equal("enslaved", camps.ApiRows(world)[0]["Status"]);
            Assert.Single(news.AtlasRows());
            lockState.Locked = false;
        }
        if (viaKnockout) typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(captive.Medical, false);   // out cold is not free
        world.RunTicks(121);
        Assert.Equal("alive", camps.ApiRows(world)[0]["Status"]);
        Assert.Equal(2, news.AtlasRows().Count());
        Assert.Contains(news.AtlasRows(), row => row.Row.Contains("Elric Vosk is free again"));
    }

    /// <summary>A crew's knockout of a named outlaw is credited for two game hours and is part of the world's hash: a save made between the
    /// knockout and the chains kept neither, so the loaded world hashed differently and the news blamed nameless slavers.</summary>
    [SkippableFact]
    public void A_crews_knockout_credit_survives_a_save_before_the_chains()
    {
        var enslave = typeof(FixtureRegistry).GetMethods().FirstOrDefault(m => m.Name == "Enslave" && m.GetParameters().Length == 4);
        if (enslave is null) throw new SkipException("can't run here: enslave is null");
        var slaveTraders = W.Rec("1084-gamedata.base", FcsRecordType.Faction, "Slave Traders");
        var data = W.Data([slaveTraders]);
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk, Vask], null, data);
        using var world = W.World(camps, news);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        W.Spawn(world, "Nearby slaver", data.FactionIndex(slaveTraders.StringId), Road);
        var captors = new Squad { Id = world.Squads.NextId(), TemplateId = Vask.Squad, Faction = W.Bandits };
        world.Squads.Add(captors);
        var slaver = W.Spawn(world, "A slaver", W.Bandits, Road, squad: captors.Id);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, target);
        world.RunTicks(61);

        var captive = world.Characters.Cold(target.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(captive.Medical, true);
        camps.HitResolved(world, W.Hit(world, slaver, target));

        var before = new StateHasher();
        camps.Hash(ref before);
        using (var saved = new MemoryStream())
        {
            camps.Write(saved);
            saved.Position = 0;
            camps.Read(saved);
            Assert.Equal(saved.Length, saved.Position);
        }
        var after = new StateHasher();
        camps.Hash(ref after);
        Assert.Equal(before.Value, after.Value);

        enslave.Invoke(null, [world, captive, W.Bandits, -1]);
        world.RunTicks(121);
        W.Spawn(world, "Scout", W.Player, Road);
        world.RunTicks(121);
        Assert.Equal("enslaved", camps.ApiRows(world)[0]["Status"]);
        Assert.Contains("Orrin Vask", Assert.Single(news.AtlasRows()).Row);
    }

    /// <summary>Meitou #3465 (2026-12-23): Orsa Quillon was jailed at Waystation, "free again" five minutes later while still out cold, and
    /// counted as jailed ever after (the game waits for a friendly town, and an outlaw has none).</summary>
    [Fact]
    public void An_outlaw_out_of_the_cage_is_free_once_on_their_feet_and_no_longer_counts_as_jailed()
    {
        var data = W.Data([]);
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk], null, data);
        using var world = W.World(camps, news);
        W.Spawn(world, "Leaf", W.Player, Road);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, target);
        world.Uniques.Captured(Vosk.Character, false);
        var captive = world.Characters.Cold(target.Slot)!;
        var unconscious = typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!;
        unconscious.SetValue(captive.Medical, true);
        world.RunTicks(181);
        Assert.Equal("jailed", camps.ApiRows(world)[0]["Status"]);
        Assert.Empty(news.AtlasRows());

        unconscious.SetValue(captive.Medical, false);
        world.RunTicks(181);
        Assert.Equal("alive", camps.ApiRows(world)[0]["Status"]);
    }

    /// <summary>One the squad handed in stays the squad's prisoner, as in the game, for as long as they're behind bars.</summary>
    [Fact]
    public void An_outlaw_the_squad_turned_in_still_counts_as_jailed()
    {
        var data = W.Data([]);
        var camps = new OutlawCampsSystem([Vosk], null, data);
        using var world = W.World(camps, new NewsSystem(data));
        W.Spawn(world, "Leaf", W.Player, Road);
        var vosk = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, vosk);
        world.Uniques.Captured(Vosk.Character, true);
        world.Characters.Cold(vosk.Slot)!.InSomething = Meitou.Simulation.Locks.HeldState.Imprisoned;   // on their own feet they'd be free: HeldTruth
        world.RunTicks(181);
        Assert.Equal("jailed", camps.ApiRows(world)[0]["Status"]);
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_outlaws_police_caging_is_news_except_for_a_player_turn_in(bool byPlayer)
    {
        if (!LifecycleWatch.BuildWatches().TryGetValue(nameof(LifecycleWatch.Held), out var watcher)) throw new SkipException("can't run here: !LifecycleWatch.BuildWatches().TryGetValue(nameof(LifecycleWatch.Held), out var watcher)");
        var imprison = typeof(FixtureRegistry).GetMethod("Imprison", [typeof(World), typeof(CharacterId), typeof(Fixture), typeof(float), typeof(CharacterId?)]);
        if (imprison is null) throw new SkipException("can't run here: imprison is null");
        var city = W.Rec("test-city", FcsRecordType.Town, "Heft");
        city.Ints["type"] = (int)Meitou.Data.Gameplay.TownType.Town;
        city.References["faction"] = [new("60-t", 0, 0, 0)];
        var data = W.Data([city], [new TownPlacement("heft", city.StringId, Road, null)]);
        var driver = new NextTick();
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk], null, data);
        using var world = W.World(driver, camps, news, (ITickSystem)Activator.CreateInstance(watcher)!);
        var player = W.Spawn(world, "Leaf", W.Player, Road);
        var guard = W.Spawn(world, "Guard", W.Bandits, Road);
        var target = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, target);
        var cage = new Fixture { Id = "station-cage", Building = "station", Kind = FixtureKind.Cage, Position = Road, Owner = W.Bandits };
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", flags)!.GetValue(world.Fixtures)!).Add(cage);
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", flags)!.GetValue(world.Fixtures)!).Add(cage.Id, cage);
        world.RunTicks(61);

        driver.Action = () =>
        {
            world.Uniques.Captured(Vosk.Character, byPlayer);
            Assert.Equal(true, imprison.Invoke(world.Fixtures, [world, target, cage, 1f, byPlayer ? player : guard]));
        };
        world.RunTicks(121);
        if (byPlayer) Assert.Empty(news.AtlasRows());
        else Assert.Contains("The town guards jailed Elric Vosk near Heft", Assert.Single(news.AtlasRows()).Row);
    }

    // roadmap 2.206: Meitou names nobody for a cage filled on a player's order, so "the town guards jailed" whoever the squad had carried in
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_outlaw_put_in_a_cage_on_an_order_was_not_jailed_by_the_guards(bool bySquad)
    {
        if (!LifecycleWatch.BuildWatches().TryGetValue("Carry", out var carry) || !LifecycleWatch.BuildWatches().TryGetValue("Held", out var held))
            throw new SkipException("this Meitou doesn't tell of carrying");
        var city = W.Rec("test-city", FcsRecordType.Town, "Heft");
        city.Ints["type"] = (int)Meitou.Data.Gameplay.TownType.Town;
        city.References["faction"] = [new("60-t", 0, 0, 0)];
        var data = W.Data([city], [new TownPlacement("heft", city.StringId, Road, null)]);
        var driver = new NextTick();
        var news = new NewsSystem(data);
        var camps = new OutlawCampsSystem([Vosk], null, data);
        using var world = W.World(driver, camps, news, (ITickSystem)Activator.CreateInstance(held)!, (ITickSystem)Activator.CreateInstance(carry)!);
        var leaf = W.Spawn(world, "Leaf", W.Player, Road);
        var guard = W.Spawn(world, "Guard", W.Bandits, Road);
        var vosk = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, vosk);
        var cage = new Fixture { Id = "station-cage", Building = "station", Kind = FixtureKind.Cage, Position = Road, Owner = W.Bandits };
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", flags)!.GetValue(world.Fixtures)!).Add(cage);
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", flags)!.GetValue(world.Fixtures)!).Add(cage.Id, cage);
        var by = bySquad ? leaf : guard;
        void Holds(CharacterId whom, CharacterId carrier)
        {
            typeof(CharacterCold).GetProperty("Carrying")!.SetValue(world.Characters.Cold(by.Slot)!, whom);
            typeof(CharacterCold).GetProperty("CarriedBy")!.SetValue(world.Characters.Cold(vosk.Slot)!, carrier);
        }
        world.RunTicks(61);
        Holds(vosk, by);
        world.RunTicks(1);
        driver.Action = () =>
        {
            Holds(CharacterId.None, CharacterId.None);
            var imprison = world.Fixtures.GetType().GetMethods().First(m => m.Name == "Imprison" && m.GetParameters().Length is >= 3 and <= 6);
            Assert.Equal(true, imprison.Invoke(world.Fixtures, imprison.GetParameters().Select((p, i) => i switch { 0 => world, 1 => vosk, 2 => cage, 3 => 1f, _ => p.DefaultValue }).ToArray()));
        };
        world.RunTicks(400);
        Assert.Equal(bySquad, world.Uniques.Find(Vosk.Character)?.Player == true);       // so it still holds after a load
        if (bySquad) Assert.Empty(news.AtlasRows());
        else Assert.Contains("Elric Vosk", Assert.Single(news.AtlasRows()).Row);
    }

    [SkippableFact]
    public void Our_notice_of_a_cage_keeps_the_clan_the_game_noted()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var noted = typeof(UniqueCharacters).GetMethod("Captured", any, [typeof(string), typeof(bool), typeof(int)]);
        Skip.If(noted is null, "this Meitou keeps no clan");
        var news = new NewsSystem(W.Data([], []));
        var camps = new OutlawCampsSystem([Vosk], null, W.Data([], []));
        using var world = W.World(camps, news);
        var vosk = W.Spawn(world, "Elric Vosk", W.Bandits, Road);
        world.Uniques.Bind(Vosk.Character, vosk);
        noted!.Invoke(world.Uniques, [Vosk.Character, true, 7]);
        camps.SquadCaged(world, vosk);
        var entry = world.Uniques.Find(Vosk.Character)!;
        Assert.Equal(7, entry.GetType().GetProperties(any).Where(p => p.Name.StartsWith("Responsible", StringComparison.Ordinal) && p.PropertyType == typeof(int)).Select(p => (int)p.GetValue(entry)!).First());
    }

    sealed class NextTick : ITickSystem
    {
        internal Action? Action;

        public void SlowWorld(World world)
        {
            var action = Action;
            Action = null;
            action?.Invoke();
        }
    }
}
