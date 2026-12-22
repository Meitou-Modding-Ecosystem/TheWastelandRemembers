using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Ai;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Xunit;

[Collection("settings")]
public sealed class GuestBedsWorldTests : IDisposable
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly System.Numerics.Vector3 At = PrisonerDealsWorldTests.At;
    readonly bool previous = LwMod.Settings.GuestBeds;

    public void Dispose() => LwMod.Settings.GuestBeds = previous;

    [SkippableTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_booked_trader_can_find_the_offered_bed_and_pays_once_after_arrival_and_reload(bool fundsOnArrival, bool pauseBeforeArrival)
    {
        if (typeof(World).Assembly.GetName().Version < new Version(0, 26)) throw new SkipException("can't run here: typeof(World).Assembly.GetName().Version < new Version(0, 26)");
        Assert.True(GuestBeds.Available);
        LwMod.Settings.GuestBeds = true;
        var data = W.Data([]);
        var lodging = new GuestBeds(data);
        var filter = Assert.IsAssignableFrom<ITickSystem>(Activator.CreateInstance(GuestBeds.Adapter!));
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(deeds, lodging, filter);
        var town = world.Buildings.AddTown(At, W.Player, "Rivergate");
        town.Public = true;
        var offered = AddBed(world, town, "offered");
        var privateBed = AddBed(world, town, "private");
        var occupiedBed = AddBed(world, town, "occupied");
        var fiefdom = world.Buildings.AddTown(At + new System.Numerics.Vector3(1000, 0, 0), W.Player, "Fiefdom");
        fiefdom.Public = true;
        var tags = (IDictionary<string, string>)typeof(PlayerTown).GetProperty("ModTags")!.GetValue(fiefdom)!;
        tags["fiefdom"] = "town:managed";
        var fiefdomBed = AddBed(world, fiefdom, "fiefdom");
        var resident = W.Spawn(world, "Resident", W.Player, At);
        Assert.True(world.Fixtures.EnterBed(world, resident, occupiedBed));

        var squad = AddTrader(world, town);
        var traveller = W.Spawn(world, "Trader", W.Bandits, At, squad: squad.Id);
        var outsider = W.Spawn(world, "Outsider", W.Bandits, At);
        world.RunTicks(2);

        var ui = typeof(UiRegistration);
        var hostType = ui.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        using var registration = Assert.IsAssignableFrom<IDisposable>(hostType.GetMethod("Register", [typeof(IUiExtension)])!
            .Invoke(host, [new StatsUi("guest-bed.test")]));

        var selectedBuilding = ui.Assembly.GetType("Meitou.Game.Ui.UiSelectedBuilding", true)!;
        var context = ui.Assembly.GetType("Meitou.Game.Ui.UiBuildingContext", true)!;
        var actions = hostType.GetMethod("BuildingActions")!;
        var queued = new List<SimCommand>();
        object[] Buttons(Fixture bed, bool owned = true)
        {
            var selected = Activator.CreateInstance(selectedBuilding, [bed.Building, GuestBeds.StockBed, bed.Building, "Bed", owned]);
            var panel = Activator.CreateInstance(context, [selected, WorldSnapshot.Empty, (Func<long>)(() => world.Tick), (Action<SimCommand>)queued.Add]);
            return ((IEnumerable)actions.Invoke(host, [panel])!).Cast<object>().ToArray();
        }
        void Press(Fixture bed)
        {
            var button = Assert.Single(Buttons(bed));
            Assert.IsType<Action>(button.GetType().GetProperty("Press")!.GetValue(button)).Invoke();
            Assert.Single(queued);
            lodging.Inputs(world, queued);
            queued.Clear();
            world.RunTicks(2);
        }
        Fixture? FindBed(CharacterId visitor)
        {
            var method = typeof(FixtureRegistry).GetMethods().Single(m => m.Name == "FindBed" && m.GetParameters().Length == 5);
            return method.Invoke(world.Fixtures, [world, visitor.Slot, data.Relations, null, null]) as Fixture;
        }

        Assert.Empty(Buttons(offered, owned: false));
        Assert.Empty(Buttons(fiefdomBed));
        Assert.Null(FindBed(traveller));
        Press(occupiedBed);
        Assert.Null(FindBed(traveller));

        squad.Money = GuestBeds.Fee - 1;
        Press(offered);
        Assert.Null(FindBed(traveller));
        squad.Money = GuestBeds.Fee * 2;
        var traderTags = (IDictionary<string, string>)typeof(Squad).GetProperty("ModTags")!.GetValue(squad)!;
        traderTags["bathhouse.customers.1"] = "visit";
        world.RunTicks(60);
        Assert.Null(FindBed(traveller));
        traderTags.Clear();
        world.RunTicks(60);
        var active = Assert.Single(Buttons(offered));
        Assert.Equal("Stop offering guest bed", active.GetType().GetProperty("Caption")!.GetValue(active));
        Assert.True(GuestBeds.Allows(world, traveller, offered.Id, false));
        Assert.Same(offered, FindBed(traveller));
        Assert.False(GuestBeds.Allows(world, traveller, privateBed.Id, false));
        Assert.False(GuestBeds.Allows(world, outsider, offered.Id, false));
        Assert.True(GuestBeds.Allows(world, outsider, offered.Id, true));

        long startingMoney = world.Player.Money;
        void Restore()
        {
            using var save = new MemoryStream();
            lodging.Write(save);
            save.Position = 0;
            lodging.Read(save);
        }
        Restore();
        if (pauseBeforeArrival)
        {
            LwMod.Settings.GuestBeds = false;
            world.RunTicks(1);
            Assert.Empty(Buttons(offered));
            LwMod.Settings.GuestBeds = true;
        }
        if (!fundsOnArrival) squad.Money = GuestBeds.Fee - 1;
        var beds = new BedSystem(data);
        typeof(BedSystem).GetMethod("LieIn", Private)!.Invoke(beds,
            [world, traveller.Slot, world.Characters.Cold(traveller.Slot), offered]);
        Assert.Equal(traveller, offered.Occupant);
        world.RunTicks(2);
        if (!fundsOnArrival)
        {
            Assert.True(offered.Occupant.IsNone);
            Assert.Equal(startingMoney, world.Player.Money);
            Assert.Equal(GuestBeds.Fee - 1, squad.Money);
            return;
        }
        if (pauseBeforeArrival)
        {
            Assert.Equal(startingMoney, world.Player.Money);
            Assert.Equal(GuestBeds.Fee * 2, squad.Money);
            return;
        }
        Assert.Equal(startingMoney + GuestBeds.Fee, world.Player.Money);
        Assert.Equal(GuestBeds.Fee, squad.Money);
        Assert.Single(deeds.Deeds.Record.History, entry => entry.Text == "Trader paid for a bed at Rivergate.");

        Restore();
        world.RunTicks(150);
        Assert.Equal(startingMoney + GuestBeds.Fee, world.Player.Money);
        Assert.Equal(GuestBeds.Fee, squad.Money);
    }

    internal static Fixture AddBed(World world, PlayerTown town, string id)
    {
        var house = new BuildSite { Id = id + "-house", Record = "house", Position = At, Complete = true, Owner = W.Player, Materials = [], Town = town.Number };
        var site = new BuildSite { Id = id, Record = GuestBeds.StockBed, Parent = house.Id, Position = At, Complete = true, Owner = W.Player, Materials = [] };
        world.Buildings.Add(house);
        world.Buildings.Add(site);
        var bed = new Fixture { Id = id + "@bed0", Building = site.Id, Kind = FixtureKind.Bed, Position = At, Owner = W.Player,
            Bed = new BedData(6, null, 1) };
        ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", Private)!.GetValue(world.Fixtures)!).Add(bed);
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", Private)!.GetValue(world.Fixtures)!).Add(bed.Id, bed);
        return bed;
    }

    static Squad AddTrader(World world, PlayerTown town)
    {
        var board = new Blackboard([]);
        typeof(Blackboard).GetProperty(nameof(Blackboard.Current))!.SetValue(board,
            new AiPackage { Id = "trade", Name = "Trade", Signal = 16, Roles = [[], [], [], [], []] });
        board.InTown = board.Destination = CampaignTown.OfPlayer(town.Number);
        board.TraderState = 1;
        var party = new Squad { Id = world.Squads.NextId(), TemplateId = "traders", Faction = W.Bandits, Ai = board };
        world.Squads.Add(party);
        return party;
    }
}
