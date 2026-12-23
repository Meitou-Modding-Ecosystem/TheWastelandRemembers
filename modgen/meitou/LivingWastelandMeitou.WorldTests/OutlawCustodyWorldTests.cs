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
        world.RunTicks(121);
        Assert.Equal("alive", camps.ApiRows(world)[0]["Status"]);
        Assert.Equal(2, news.AtlasRows().Count());
        Assert.Contains(news.AtlasRows(), row => row.Row.Contains("Elric Vosk is free again"));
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
