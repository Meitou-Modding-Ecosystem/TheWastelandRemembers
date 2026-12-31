using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Roadmap 2.91 (EdwardJS on Discord, 2026-12-14): in a hosted Meitou game the Squad Record said "No world yet". Only the server runs our
// systems; every player's game is a replica. The server publishes the window's pages as networked snapshot extras and the window's asks
// come back as a networked command (NetBridge). These run the engine's own encode and decode (Meitou 0.28+; skipped on older ones).
[Collection("settings")]
public class MultiplayerWorldTests
{
    [SkippableFact]
    public void Players_can_reserve_a_lawful_delivery_and_stale_requests_are_rechecked()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var previous = (LwMod.Settings.PrisonerCases, LwMod.Settings.PrisonerDeals);
        LwMod.Settings.PrisonerCases = LwMod.Settings.PrisonerDeals = true;
        try
        {
            Run(context =>
            {
                var data = PrisonerDealsWorldTests.Data();
                var cases = new PrisonerCases(data, []);
                using var server = Server(new LwDeedsSystem([], data), cases);
                var (player, captive) = PrisonerDealsWorldTests.Actors(server, PrisonerCases.WesternQueen);
                PrisonerDealsWorldTests.Hold(server, captive);
                var cold = server.Characters.Cold(captive.Slot)!;
                cold.Bounties = new Meitou.Simulation.Crime.BountyLedger();
                var bounty = cold.Bounties.Get(data.FactionIndex("empire"), "United Cities");
                bounty.Amount = 4000;
                var ui = new RecruitmentRegistration();
                PrisonerMenu.Register(ui);
                server.RunTicks(150);
                NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishPanels(server)!));
                var row = Assert.Single(ui.Verbs!(new RecruitmentMenu(new(captive, cold.Name), [player], server.Tick,
                    _ => throw new InvalidOperationException("Replica queued a local command."))));
                Assert.Equal("Reserve delivery to United Cities", row.Caption);
                row.Choose();
                var command = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued), seat: 0));

                bounty.Amount = 0;
                NetBridge.Received(server, LwState.For(server), command);
                Assert.Equal(PrisonerCases.Route.Open, cases.RouteOf(PrisonerCases.WesternQueen));

                bounty.Amount = 4000;
                NetBridge.Received(server, LwState.For(server), command);
                Assert.Equal(PrisonerCases.Route.Lawful, cases.RouteOf(PrisonerCases.WesternQueen));
            });
        }
        finally { (LwMod.Settings.PrisonerCases, LwMod.Settings.PrisonerDeals) = previous; }
    }

    [SkippableFact]
    public void A_players_acceptance_of_a_rival_offer_goes_back_to_the_server()
    {
        if (!Networked || !RivalOffers.CanJoin || !Pursuit.HasTags) throw new SkipException("can't run here: !Networked || !RivalOffers.CanJoin || !Pursuit.HasTags");
        var previous = (LwMod.Settings.RecruitRivals, LwMod.Settings.Rivals);
        LwMod.Settings.RecruitRivals = LwMod.Settings.Rivals = true;
        try
        {
            Run(context =>
            {
                using var seed = RivalRecruitmentWorldTests.Legacy();
                var scene = new RivalRecruitmentWorldTests.Scene(seed, createWorld: Server);
                using var server = scene.World;
                for (int i = 0; i < 2; i++) { scene.Defeat(); scene.NextHunt(); }
                scene.Defeat();
                NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishPanels(server)!));
                var row = Assert.Single(scene.Verbs(_ => throw new InvalidOperationException("Replica queued a local command.")),
                    v => v.Caption == "Take them in");
                row.Choose();
                var command = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued), seat: 0));
                NetBridge.Received(server, LwState.For(server), command);
                Assert.Contains(scene.Rival, scene.PlayerSquad.Members);
            });
        }
        finally { (LwMod.Settings.RecruitRivals, LwMod.Settings.Rivals) = previous; }
    }

    [SkippableFact]
    public void Guest_bed_button_uses_the_server_menu_and_sends_a_registered_choice()
    {
        if (!Networked || !GuestBeds.Available) throw new SkipException("can't run here: !Networked || !GuestBeds.Available");
        bool previous = LwMod.Settings.GuestBeds;
        LwMod.Settings.GuestBeds = true;
        try
        {
            Run(context =>
            {
                var lodging = new GuestBeds(W.Data([]));
                using var server = Server(lodging);
                var town = server.Buildings.AddTown(PrisonerDealsWorldTests.At, W.Player, "Rivergate");
                town.Public = true;
                var bed = GuestBedsWorldTests.AddBed(server, town, "network-bed");
                server.RunTicks(2);

                var ui = typeof(Meitou.Game.Ui.UiRegistration).Assembly;
                var hostType = ui.GetType("Meitou.Game.Ui.UiHost", true)!;
                var host = Activator.CreateInstance(hostType, nonPublic: true)!;
                using var registration = Assert.IsAssignableFrom<IDisposable>(hostType.GetMethod("Register",
                    [typeof(Meitou.Game.Ui.IUiExtension)])!.Invoke(host, [new StatsUi("guest-bed.network.test")]));
                var selected = Activator.CreateInstance(ui.GetType("Meitou.Game.Ui.UiSelectedBuilding", true)!,
                    [bed.Building, GuestBeds.StockBed, bed.Building, "Bed", true]);
                var localQueue = new List<SimCommand>();
                var panel = Activator.CreateInstance(ui.GetType("Meitou.Game.Ui.UiBuildingContext", true)!,
                    [selected, WorldSnapshot.Empty, (Func<long>)(() => server.Tick), (Action<SimCommand>)localQueue.Add]);

                object Button()
                {
                    NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishPanels(server)!));
                    return Assert.Single(((IEnumerable)hostType.GetMethod("BuildingActions")!.Invoke(host, [panel])!).Cast<object>());
                }
                var button = Button();
                Assert.IsType<Action>(button.GetType().GetProperty("Press")!.GetValue(button))();
                Assert.Empty(localQueue);
                var order = Assert.Single(context.Queued);
                var state = LwState.For(server);
                // There is no seat one in this test server.
                NetBridge.Received(server, state, Assert.IsType<TwrAsk>(CommandThroughTheWire(context, order)));
                server.RunTicks(2);
                var before = Button();
                Assert.Equal("Offer guest bed (100 cats)", before.GetType().GetProperty("Caption")!.GetValue(before));

                NetBridge.Received(server, state, Assert.IsType<TwrAsk>(CommandThroughTheWire(context, order, seat: 0)));
                server.RunTicks(2);
                var after = Button();
                Assert.Equal("Stop offering guest bed", after.GetType().GetProperty("Caption")!.GetValue(after));
            });
        }
        finally { LwMod.Settings.GuestBeds = previous; }
    }

    [SkippableFact]
    public void A_verified_custody_status_reaches_the_client_and_clears_when_the_cage_is_empty()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        bool previous = LwMod.Settings.PrisonerCases;
        LwMod.Settings.PrisonerCases = true;
        try
        {
            Run(context =>
            {
                var data = PrisonerCasesWorldTests.Data();
                var cases = new PrisonerCases(data, []);
                using var server = Server(new LwDeedsSystem([], data), cases);
                var captive = PrisonerCasesWorldTests.Arrest(server, PrisonerCases.WesternQueen, "Queen");
                var cage = PrisonerCasesWorldTests.Cage(server, "network-custody", captive);
                server.RunTicks(150);
                Assert.NotNull(CustodyStatusPanel.Publish(server));
                var value = typeof(CustodyStatusPanel).GetMethod("Value", BindingFlags.NonPublic | BindingFlags.Static)!;
                var actor = (CharacterSnapshot)Activator.CreateInstance(typeof(CharacterSnapshot), nonPublic: true)!;
                typeof(CharacterSnapshot).GetProperty(nameof(CharacterSnapshot.Id))!.SetValue(actor, captive);
                typeof(CharacterSnapshot).GetProperty(nameof(CharacterSnapshot.Imprisoned))!.SetValue(actor, true);

                string? ClientStatus() => value.Invoke(null, [actor, ThroughTheWire(context, NetBridge.PublishPanels(server)!)]) as string;
                Assert.Equal("Held near Squin", ClientStatus());
                Assert.True(cases.TryHeld(server, PrisonerCases.WesternQueen, out var held));
                Assert.True(cases.ReserveRansom(held));
                Assert.Equal("Ransom reserved", ClientStatus());
                cage.Occupant = CharacterId.None;
                Assert.Null(ClientStatus());
            });
        }
        finally { LwMod.Settings.PrisonerCases = previous; }
    }

    [SkippableFact]
    public void Grave_choices_reach_the_server_and_each_panel_shows_its_own_snapshot()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            Graves.Register(new object(), GraveWorldTests.Table, _ => { });
            var book = new GraveBook();
            using var server = Server(new LwDeedsSystem([], W.Data([])), book);
            var site = GraveWorldTests.Grave(server, "mem", "grave-memorial", W.Player);
            server.RunTicks(31);
            var record = LwDeeds.For(server)!.Record;
            record.Died("Tom", 2, "Stack", null, null, null);
            record.Died("Leaf", 3, "Squin", null, null, null);
            var leaf = W.Spawn(server, "Leaf", W.Player, System.Numerics.Vector3.Zero);
            var member = server.Characters.Cold(leaf.Slot)!;
            member.Race = new() { Name = "Skeleton" };
            GraveBook.NoteRole(server, "Leaf", member);
            server.RunTicks(121);
            var first = ThroughTheWire(context, NetBridge.PublishPanels(server)!);
            Assert.Contains("Here lies Leaf.", GraveBook.Rows[site.Id].Tooltip);

            void Choose()
            {
                Assert.True(NetBridge.Send("grave-choose", site.Id, 0, 0));
                var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued), seat: 0));
                context.Queued.Clear();
                NetBridge.Received(server, LwState.For(server), ask);
                server.RunTicks(31);
            }

            site.Complete = false;
            Choose();
            Assert.StartsWith("Leaf", GraveBook.Rows[site.Id].Caption);
            site.Complete = true;
            Choose();
            Assert.StartsWith("Tom", GraveBook.Rows[site.Id].Caption);
            var second = ThroughTheWire(context, NetBridge.PublishPanels(server)!);
            NetBridge.Frame(first);
            Assert.Equal("skeleton", GraveBook.Rows[site.Id].Role);
            Assert.Contains("Here lies Leaf.", GraveBook.Rows[site.Id].Tooltip);
            NetBridge.Frame(second);
            Assert.Null(GraveBook.Rows[site.Id].Role);
            Assert.Contains("Here lies Tom.", GraveBook.Rows[site.Id].Tooltip);
            Assert.StartsWith("Tom", GraveBook.Rows[site.Id].Caption);
        });
    }

    /// <summary>A stand-in for ModContext with the members NetBridge looks for.</summary>
    public sealed class FakeContext
    {
        public readonly List<(string Name, Type Type, object Codec)> Extras = [], Commands = [];
        public readonly List<SimCommand> Queued = [];
        public readonly List<(string Name, ITickSystem System)> Systems = [];
        public void AddSystem(string name, Func<object, ITickSystem> factory, SystemAnchor anchor) => Systems.Add((name, factory(this)));
        public void RegisterSnapshotExtra<T>(string name, object codec) where T : class => Extras.Add((name, typeof(T), codec));
        public void RegisterCommand<T>(string name, object codec, object? allow) where T : SimCommand => Commands.Add((name, typeof(T), codec));
        public void Enqueue(SimCommand command) => Queued.Add(command);
        public long Tick => 42;
        public Action<FakeFrame>? Frame;
        public void AddFrame(Action<FakeFrame> frame) => Frame = frame;
    }

    public sealed class FakeSnapshot { public IReadOnlyList<object> Extras { get; init; } = []; }
    public sealed class FakeFrame { public FakeSnapshot Snapshot { get; init; } = new(); }

    static readonly Assembly Sim = typeof(SimWorld).Assembly;
    static bool Networked => Sim.GetType("Meitou.Simulation.Network.ISnapshotExtraCodec`1") is not null;

    static void Run(Action<FakeContext> test)
    {
        var saved = (RecordHost.Panel, RecordHost.CatalogText, RecordHost.HistoryText, RecordHost.HistoryKeys, RecordHost.FallenText,
            RecordHost.Chronicle, RecordHost.Members, JobsPage.Rows, RecordHost.World, RecordHost.AtlasList, RecordHost.AtlasPages,
            RecordHost.AtlasPortraits, RecordHost.AtlasNear, RecordHost.AtlasPins, RecordHost.AtlasSeen);
        var context = new FakeContext();
        NetBridge.Reset();
        try
        {
            Assert.True(NetBridge.Register(context, _ => { }));
            test(context);
        }
        finally
        {
            NetBridge.Reset();
            while (RecordHost.AtlasAsks.TryDequeue(out _)) { }
            (RecordHost.Panel, RecordHost.CatalogText, RecordHost.HistoryText, RecordHost.HistoryKeys, RecordHost.FallenText,
                RecordHost.Chronicle, RecordHost.Members, JobsPage.Rows, RecordHost.World, RecordHost.AtlasList, RecordHost.AtlasPages,
                RecordHost.AtlasPortraits, RecordHost.AtlasNear, RecordHost.AtlasPins, RecordHost.AtlasSeen) = saved;
        }
    }

    static SimWorld Server(params ITickSystem[] systems)
    {
        var settings = new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 1 };
        var server = typeof(WorldSettings).GetProperty("Server")!;
        server.SetValue(settings, Activator.CreateInstance(server.PropertyType));
        var world = new SimWorld(settings, new OpenGroundWalkability((_, _) => 150), systems);
        world.Player.Faction = W.Player;
        return world;
    }

    static void FillRecord()
    {
        RecordHost.World = 7;
        RecordHost.Panel = "-- Leaf: Bloodied --\nCombat:   3 kills";
        RecordHost.CatalogText = "the Bloodied: 3 kills";
        RecordHost.HistoryText = "Day 3: Leaf beat Wick the Unbowed.";
        RecordHost.HistoryKeys = [["leaf", "wick"]];
        RecordHost.FallenText = "Tom: fell on day 2 at Squin.";
        RecordHost.Chronicle = [("Chapter one", "They set out from the Hub.")];
        RecordHost.Members = [new RecordView.MemberRow("Leaf", 3, 1, 4, 3, 1, 120.5, 14.25, "leaf")];
        JobsPage.Rows = [new JobRow("job-a", 2, 5, "Mara's Debt", "Mara", "Squin", "500 cats", "Mara", null, "Traders Guild", 10,
            Objective: "Bring back the ledger", From: "threeleggedbonedog")];
        RecordHost.AtlasList = "-- Places --\n@@p:Squin|Squin";
        RecordHost.AtlasPages = new Dictionary<string, string> { ["p:Squin"] = "-- Squin --\nA town." };
        RecordHost.AtlasPortraits = new Dictionary<string, string> { ["n:wick"] = "12-wick" };
        RecordHost.AtlasNear = new HashSet<string> { "p:Squin" };
        RecordHost.AtlasPins = new HashSet<string> { "n:wick" };
        RecordHost.AtlasSeen = new Dictionary<string, int> { ["p:Squin"] = 99 };
    }

    /// <summary>Encodes and decodes <paramref name="extras"/> through the engine's ModSnapshotExtras with the codecs NetBridge registered.</summary>
    static IReadOnlyList<object> ThroughTheWire(FakeContext context, params object[] extras)
    {
        var table = Activator.CreateInstance(Sim.GetType("Meitou.Simulation.Network.ModSnapshotExtras")!)!;
        var of = Sim.GetType("Meitou.Simulation.Network.ModExtraType")!.GetMethod("Of")!;
        foreach (var (name, type, codec) in context.Extras)
            table.GetType().GetMethod("Add")!.Invoke(table, [of.MakeGenericMethod(type).Invoke(null, ["LivingWastelandMeitou", name, codec])]);
        var blobs = table.GetType().GetMethod("Encode")!.Invoke(table, [extras.ToList()])!;
        Assert.Equal(extras.Length, ((ICollection)blobs).Count);
        return (IReadOnlyList<object>)table.GetType().GetMethod("Decode")!.Invoke(table, [blobs])!;
    }

    static SimCommand CommandThroughTheWire(FakeContext context, SimCommand command, int seat = 1)
    {
        var table = Activator.CreateInstance(Sim.GetType("Meitou.Simulation.Network.ModCommands")!)!;
        var of = Sim.GetType("Meitou.Simulation.Network.ModCommandType")!.GetMethod("Of")!;
        foreach (var (name, type, codec) in context.Commands)
            table.GetType().GetMethod("Add")!.Invoke(table, [of.MakeGenericMethod(type).Invoke(null, ["LivingWastelandMeitou", name, codec, null])]);
        var bytes = (byte[])table.GetType().GetMethod("Encode")!.Invoke(table, [command])!;
        object?[] args = [bytes, seat, null];
        Assert.True((bool)table.GetType().GetMethod("TryDecode")!.Invoke(table, args)!);
        return (SimCommand)args[2]!;
    }

    [SkippableFact]
    public void A_server_publishes_the_record_and_a_single_player_world_does_not()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            Assert.Equal(["record", "atlas", "settings", "notices", "panels", "map", "news"], context.Extras.Select(e => e.Name));
            Assert.Equal("ask", Assert.Single(context.Commands).Name);
            Assert.Equal(["lw-net-record", "lw-net-atlas", "lw-net-settings", "lw-net-notices", "lw-net-panels", "lw-net-map", "lw-net-news"], context.Systems.Select(e => e.Name));
            var publish = Sim.GetType("Meitou.Simulation.ISnapshotSource")!.GetMethod("Publish")!;
            FillRecord();
            using var single = W.World();
            Assert.Null(NetBridge.PublishRecord(single));
            Assert.Null(NetBridge.PublishAtlas(single));
            using var server = Server();
            var record = NetBridge.PublishRecord(server);
            Assert.NotNull(record);
            Assert.Same(record, NetBridge.PublishRecord(server));          // unchanged: the same object, written once
            RecordHost.Panel = "-- Leaf: Bloodied --\nCombat:   4 kills";
            Assert.NotSame(record, NetBridge.PublishRecord(server));
            Assert.IsType<NetAtlas>(publish.Invoke(context.Systems[1].System, [server]));   // the registered system is the source
        });
    }

    [SkippableFact]
    public void A_players_window_gets_the_servers_pages_through_the_wire()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            FillRecord();
            using var server = Server();
            var sent = ThroughTheWire(context, NetBridge.PublishRecord(server)!, NetBridge.PublishAtlas(server)!);

            // the player's game: nothing of its own
            RecordHost.World = 0;
            RecordHost.Panel = RecordHost.CatalogText = RecordHost.HistoryText = RecordHost.FallenText = "No world yet.";
            RecordHost.HistoryKeys = [];
            RecordHost.Chronicle = [];
            RecordHost.Members = [];
            JobsPage.Rows = [];
            RecordHost.AtlasList = "Nothing here yet.";
            RecordHost.AtlasPages = RecordHost.AtlasPortraits = new Dictionary<string, string>();
            RecordHost.AtlasNear = RecordHost.AtlasPins = new HashSet<string>();
            RecordHost.AtlasSeen = null;
            Assert.False(NetBridge.Replica);

            context.Frame!(new FakeFrame { Snapshot = new FakeSnapshot { Extras = sent } });     // as the engine calls it each frame
            Assert.True(NetBridge.Replica);
            Assert.Equal(7, RecordHost.World);
            Assert.Equal("-- Leaf: Bloodied --\nCombat:   3 kills", RecordHost.Panel);
            Assert.Equal("the Bloodied: 3 kills", RecordHost.CatalogText);
            Assert.Equal("Day 3: Leaf beat Wick the Unbowed.", RecordHost.HistoryText);
            Assert.Equal(["leaf", "wick"], Assert.Single(RecordHost.HistoryKeys));
            Assert.Equal("Tom: fell on day 2 at Squin.", RecordHost.FallenText);
            Assert.Equal(("Chapter one", "They set out from the Hub."), Assert.Single(RecordHost.Chronicle));
            Assert.Equal(new RecordView.MemberRow("Leaf", 3, 1, 4, 3, 1, 120.5, 14.25, "leaf"), Assert.Single(RecordHost.Members));
            var job = Assert.Single(JobsPage.Rows);
            Assert.Equal(("job-a", 2, 5, "Traders Guild", (string?)null, "Bring back the ledger", 10),
                (job.Id, job.Step, job.Revision, job.Faction, job.Replacement, job.Objective, job.StandingLoss));
            Assert.Equal("threeleggedbonedog", job.From);
            Assert.Equal("-- Places --\n@@p:Squin|Squin", RecordHost.AtlasList);
            Assert.Equal("-- Squin --\nA town.", RecordHost.AtlasPages["p:Squin"]);
            Assert.Equal("12-wick", RecordHost.AtlasPortraits["n:wick"]);
            Assert.Contains("p:Squin", RecordHost.AtlasNear);
            Assert.Contains("n:wick", RecordHost.AtlasPins);
            Assert.Equal(99, RecordHost.AtlasSeen!["p:Squin"]);
        });
    }

    [SkippableFact]
    public void A_players_asks_reach_the_servers_atlas_queue()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            FillRecord();
            using var server = Server();
            NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishRecord(server)!));   // now a player's game
            RecordHost.AtlasAsks.Enqueue(("pin", "n:wick", 0));
            RecordHost.AtlasAsks.Enqueue(("seen", "p:Squin", 123));
            RecordHost.AtlasAsks.Enqueue(("seen-all", "", 0));
            NetBridge.Frame([]);
            Assert.True(RecordHost.AtlasAsks.IsEmpty);                     // sent up, not kept for an Atlas this game doesn't run
            Assert.Equal(3, context.Queued.Count);
            Assert.All(context.Queued, c => Assert.Equal(42, c.Tick));

            // the server's side
            var state = LwState.For(server);
            foreach (var queued in context.Queued)
                NetBridge.Received(server, state, Assert.IsType<TwrAsk>(CommandThroughTheWire(context, queued)));
            var asks = new List<(string, string, int)>();
            while (RecordHost.AtlasAsks.TryDequeue(out var ask)) asks.Add(ask);
            Assert.Equal([("pin", "n:wick", 0), ("seen", "p:Squin", 123), ("seen-all", "", 0)], asks);
        });
    }

    [SkippableFact]
    public void A_players_dismiss_goes_to_the_server()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            FillRecord();
            using var server = Server();
            NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishRecord(server)!));
            JobsPage.RequestDismiss(Assert.Single(JobsPage.Rows));
            Assert.Empty(context.Queued);                                  // another mod's job: nothing of ours to give up
            JobsPage.RequestDismiss(JobsPage.Rows[0] with { From = null });
            var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued)));
            Assert.Equal(("job-dismiss", "job-a", 2, 5, 42L), (ask.Kind, ask.Key, ask.A, ask.B, ask.Tick));
        });
    }

    /// <param name="ours">Our own way, as before Meitou 0.53, whatever this Meitou has.</param>
    static (LwSettings Settings, Meitou.Modding.ModSettingsGroup Group) Settings(bool ours = true)
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var data = W.Data([]);
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var manifest = new Meitou.Content.CodeModManifest("twr-net-test", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!);
        var info = new Meitou.Content.ModInfo("twr-net-test", "net-fixture.mod", default);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([info, manifest]);
        var registry = Activator.CreateInstance(args[1].ParameterType, nonPublic: true);
        var ctx = W.NewContext(ctor, mod, registry, data.Db, data, (Func<SimWorld?>)(() => null), null);
        var settings = new LwSettings();
        var group = ctx.AddSettings(settings);
        SettingsFile.Use(group);
        if (ours) typeof(SettingsFile).GetProperty("ServerDecides", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, false);
        return (settings, group);
    }

    [SkippableFact]
    public void Players_get_the_servers_settings_keep_their_own_window_and_get_theirs_back_alone()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = SettingsFile.Group;
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                // the server: news reaches 9, rivals off
                settings.Gossip = 90;
                settings.Rivals = false;
                settings.NeckSlotX = 400;
                SettingsFile.Step(nameof(LwSettings.JobCap), 1);                  // a change the group hears
                var sent = ThroughTheWire(context, NetBridge.PublishSettings(server)!);
                Assert.Same(NetBridge.PublishSettings(server), NetBridge.PublishSettings(server));

                // the player's own game had other values
                settings.Gossip = 30;
                settings.Rivals = true;
                settings.NeckSlotX = 300;
                NetBridge.Frame(sent);
                Assert.True(NetBridge.Replica);
                Assert.Equal(90, settings.Gossip);
                Assert.False(settings.Rivals);
                Assert.Equal(300, settings.NeckSlotX);                           // where their window's slot sits stays theirs

                // a click on a server setting goes up; the server steps it
                Assert.True(NetBridge.Send("setting", nameof(LwSettings.Rivals), 1, 0));
                var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued)));
                settings.Rivals = false;                                         // the server's value
                NetBridge.Received(server, LwState.For(server), ask);
                Assert.True(settings.Rivals);

                // a change to a setting of their own writes their settings, not the server's (SWEEP.md F26), and it stays theirs afterwards
                settings.NeckSlotX = 350;
                var file = SavedSettings();
                Assert.Contains("Gossip=30", file);
                Assert.Contains("NeckSlotX=350", file);
                Assert.DoesNotContain(file, l => l.StartsWith("Rivals=", StringComparison.Ordinal) || l.StartsWith("Gossip=90", StringComparison.Ordinal));

                // back to single player in the same game: their own values return
                NetBridge.LocalWorld();
                Assert.False(NetBridge.Replica);
                Assert.Equal(30, settings.Gossip);
                Assert.True(settings.Rivals);
                Assert.Equal(350, settings.NeckSlotX);
            });
        }
        finally
        {
            if (before is not null) SettingsFile.Use(before);
        }
    }

    // A hosted game's server is a second process with the same settings file. The host changed the job cap for their game, then moved their own
    // neck slot: the save wrote the cap from when they joined over it (a review of this build).
    [SkippableFact]
    public void A_servers_settings_are_gone_from_the_players_next_game()
    {
        // Meitou keeps what a mod's settings are set to in its own file, a server's values too: a real player's next game started with them (2026-12-23)
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = SettingsFile.Group;
        var path = typeof(SettingsFile).GetField("path", BindingFlags.Static | BindingFlags.NonPublic)!;
        var load = typeof(SettingsFile).GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pathBefore = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                string file = Path.Combine(folder.FullName, "mods", "settings.txt");
                path.SetValue(null, file);                                            // a player who never changed anything has no file
                bool usual = settings.Rivals;
                settings.Rivals = !usual;
                SettingsFile.Step(nameof(LwSettings.JobCap), 1);
                var sent = ThroughTheWire(context, NetBridge.PublishSettings(server)!);
                (settings.Rivals, settings.JobCap) = (usual, 5);
                NetBridge.Frame(sent);
                Assert.Equal(!usual, settings.Rivals);

                load.Invoke(null, [file]);                                            // the next start, with Meitou's kept values set on the group
                Assert.Equal((usual, 5), (settings.Rivals, settings.JobCap));
            });
        }
        finally
        {
            path.SetValue(null, pathBefore);
            folder.Delete(true);
            if (before is not null) SettingsFile.Use(before);
        }
    }

    [Fact]
    public void Settings_are_kept_in_meitous_data_folder_and_read_from_the_old_place_once()
    {
        string home = Path.Combine("home", "Meitou"), usual = Path.Combine(home, "mods", "twr.settings.txt"), own = Path.Combine("data", "mods", "twr.settings.txt");
        Assert.Equal((usual, usual), SettingsFile.Place(null, home, "twr", _ => true));
        Assert.Equal((usual, usual), SettingsFile.Place(" ", home, "twr", _ => true));
        Assert.Equal((own, own), SettingsFile.Place("data", home, "twr", _ => true));        // a dedicated server's image keeps nothing else
        Assert.Equal((own, usual), SettingsFile.Place("data", home, "twr", path => path == usual));
    }

    [SkippableFact]
    public void A_server_is_not_a_players_game_to_itself()
    {
        // a server runs mods' frames as well, with its own snapshot's extras: seen on a real one on 2026-12-23, when no question for news was answered
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = (SettingsFile.Group, NightlyHooks.CurrentAsks);
        var path = typeof(SettingsFile).GetField("path", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pathBefore = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                string file = Path.Combine(folder.FullName, "settings.txt");
                path.SetValue(null, file);
                var asks = NightlyHooks.CurrentAsks = new NightlyHooks.AskSession([(0f, 0f)]);
                object[] Shown() => new[] { NetBridge.PublishRecord(server), NetBridge.PublishAtlas(server), NetBridge.PublishSettings(server),
                    NetBridge.PublishNotices(server), NetBridge.PublishPanels(server), NetBridge.PublishMap(server), NetBridge.PublishNews(server) }.OfType<object>().ToArray();
                var shown = Shown();
                Assert.Equal(7, shown.Length);
                foreach (var one in shown) NetBridge.Frame([one]);
                Assert.False(NetBridge.Replica);

                var ask = CommandThroughTheWire(context, new TwrAsk("ask-news", "3,1", 0, 0) { Tick = 1 });
                NetBridge.Received(server, LwState.For(server), Assert.IsType<TwrAsk>(ask));
                NetBridge.Received(server, LwState.For(server), new TwrAsk("setting", nameof(LwSettings.JobCap), 1, 0) { Tick = 1 });
                Assert.NotSame(shown[2], NetBridge.PublishSettings(server));
                NetBridge.Frame(shown);                                               // the snapshot shown is a tick or more behind the newest
                NetBridge.Frame(Shown());
                Assert.Empty(context.Queued);                                         // nothing sent to itself
                Assert.Single(asks.Asks);                                             // and the question waits for the news pass
                typeof(SettingsFile).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
                Assert.Contains($"JobCap={settings.JobCap}", File.ReadAllLines(file)); // the change is kept for the next time the server runs
            });
        }
        finally
        {
            NightlyHooks.CurrentAsks = before.CurrentAsks;
            if (before.Group is not null) SettingsFile.Use(before.Group);
            path.SetValue(null, pathBefore);
            folder.Delete(true);
        }
    }

    [SkippableFact]
    public void A_hosts_change_to_the_servers_settings_survives_a_change_to_their_own_window()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = SettingsFile.Group;
        var path = typeof(SettingsFile).GetField("path", BindingFlags.Static | BindingFlags.NonPublic)!;
        var save = typeof(SettingsFile).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pathBefore = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                string file = Path.Combine(folder.FullName, "settings.txt");
                path.SetValue(null, file);
                settings.Gossip = 30;
                save.Invoke(null, null);
                NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishSettings(server)!));
                Assert.True(NetBridge.Replica);

                File.WriteAllLines(file, ["Gossip=30", "JobCap=9"]);            // the server's process saved the host's change
                settings.NeckSlotX = 350;
                save.Invoke(null, null);
                Assert.Equal(["Defaults=2", "Defaults=3", "Gossip=30", "JobCap=9", "NeckSlotX=350"], File.ReadAllLines(file).Order(StringComparer.Ordinal));

                NetBridge.LocalWorld();
                Assert.Equal((9, 30, 350), (settings.JobCap, settings.Gossip, settings.NeckSlotX));
                save.Invoke(null, null);
                Assert.Contains("JobCap=9", File.ReadAllLines(file));
            });
        }
        finally
        {
            path.SetValue(null, pathBefore);
            folder.Delete(true);
            if (before is not null) SettingsFile.Use(before);
        }
    }

    /// <summary>Meitou 0.53 and later: the server's host and admins change our settings, through Meitou (ServerWorldSettings and its Rule, Unrule).</summary>
    [SkippableFact]
    public void On_a_newer_Meitou_the_server_decides_our_settings_and_the_players_file_stays_theirs()
    {
        if (!Networked || typeof(Meitou.Modding.ModSettingsGroup).GetMethod("MakeServerWide") is null) throw new SkipException("can't run here: before Meitou 0.53");
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var before = SettingsFile.Group;
        var path = typeof(SettingsFile).GetField("path", BindingFlags.Static | BindingFlags.NonPublic)!;
        var save = typeof(SettingsFile).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pathBefore = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            Run(context =>
            {
                var (settings, group) = Settings(ours: false);
                Assert.True(SettingsFile.ServerDecides);
                foreach (var one in group.Settings)
                    Assert.Equal(!SettingsFile.PlayersOwn.Contains(one.Key), (bool)typeof(Meitou.Modding.ModSetting).GetProperty("ServerWide")!.GetValue(one)!);
                void Tell(string how, string key, params object[] with) =>
                    typeof(Meitou.Modding.ModSetting).GetMethod(how, hidden)!.Invoke(group.Settings.Single(st => st.Key == key), with);

                string file = Path.Combine(folder.FullName, "settings.txt");
                path.SetValue(null, file);
                group.Changed += _ => save.Invoke(null, null);                          // as Attach does
                settings.Gossip = 30;                                                 // the player's own, not saved yet
                using var server = Server();
                var sent = NetBridge.PublishSettings(server)!;
                Tell("Rule", nameof(LwSettings.JobCap), "9");                           // they join: Meitou sets the server's values
                Tell("Rule", nameof(LwSettings.Gossip), "70");
                Assert.Equal((9, 70), (settings.JobCap, settings.Gossip));
                Assert.True(SettingsFile.Ruled);
                Assert.Equal(["Defaults=2", "Defaults=3", "Gossip=30"], File.ReadAllLines(file).Order(StringComparer.Ordinal));

                NetBridge.Frame(ThroughTheWire(context, sent));                         // ours is late: it must not undo what Meitou set
                Assert.True(NetBridge.Replica);
                Assert.Equal((9, 70), (settings.JobCap, settings.Gossip));
                settings.NeckSlotX = 350;                                               // their own window's place is theirs, and kept
                save.Invoke(null, null);
                Assert.Equal(["Defaults=2", "Defaults=3", "Gossip=30", "NeckSlotX=350"], File.ReadAllLines(file).Order(StringComparer.Ordinal));

                SettingsFile.RecordOnly();                                              // the buttons change the server's settings, not the player's own
                SettingsFile.Defaults();
                Assert.Equal((true, 350), (settings.RivalNameTags, settings.NeckSlotX));
                Tell("Unrule", nameof(LwSettings.JobCap));                              // they leave
                Tell("Unrule", nameof(LwSettings.Gossip));
                NetBridge.LocalWorld();
                Assert.False(SettingsFile.Ruled);
                Assert.Equal((new LwSettings().JobCap, 30, 350), (settings.JobCap, settings.Gossip, settings.NeckSlotX));
                Assert.Equal(["Defaults=2", "Defaults=3", "Gossip=30", "NeckSlotX=350"], File.ReadAllLines(file).Order(StringComparer.Ordinal));

                int cap = settings.JobCap;                                              // on the server: a player's own ask changes nothing
                NetBridge.Received(server, LwState.For(server), new TwrAsk("setting", nameof(LwSettings.JobCap), 1, 0) { Tick = 1 });
                NetBridge.Received(server, LwState.For(server), new TwrAsk("preset", "record", 0, 0) { Tick = 1 });
                Assert.Equal((cap, true), (settings.JobCap, settings.Rivals));
            });
        }
        finally
        {
            path.SetValue(null, pathBefore);
            folder.Delete(true);
            if (before is not null) SettingsFile.Use(before);
        }
    }

    static void InAFile(Action<string, Action> run)
    {
        const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
        var before = SettingsFile.Group;
        var path = typeof(SettingsFile).GetField("path", hidden)!;
        var save = typeof(SettingsFile).GetMethod("Save", hidden)!;
        var pathBefore = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            string file = Path.Combine(folder.FullName, "settings.txt");
            path.SetValue(null, file);
            run(file, () => save.Invoke(null, null));
        }
        finally
        {
            path.SetValue(null, pathBefore);
            folder.Delete(true);
            if (before is not null) SettingsFile.Use(before);
        }
    }

    /// <summary>A game hosted from the menu runs its server as a second process with the same settings file (review 2026-12-28).</summary>
    [Fact]
    public void The_server_process_leaves_the_hosts_own_window_as_the_file_has_it() => InAFile((file, save) =>
    {
        var (settings, group) = Settings(ours: false);
        save();
        File.WriteAllLines(file, ["NeckSlotX=350", "Defaults=2"]);                      // the host's own game wrote this meanwhile
        settings.JobCap = 9;                                                            // the server takes a change of theirs
        save();
        Assert.Equal(["Defaults=2", "Defaults=3", "JobCap=9", "NeckSlotX=350"], File.ReadAllLines(file).Order(StringComparer.Ordinal));
        group.Settings.Single(st => st.Key == nameof(LwSettings.NeckSlotX)).Set(200d);  // one this process changed is its own to write
        save();
        Assert.Contains("NeckSlotX=200", File.ReadAllLines(file));
        settings.NeckSlotX = new LwSettings().NeckSlotX;
        save();
        Assert.DoesNotContain(File.ReadAllLines(file), l => l.StartsWith("NeckSlotX"));
    });

    /// <summary>Meitou changes the player's own values without a word: its "Restore defaults" on somebody's server, and a host's click (review 2026-12-28).</summary>
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_Meitou_changes_quietly_reaches_the_players_file(bool host)
    {
        Skip.If(typeof(Meitou.Modding.ModSettingsGroup).GetMethod("MakeServerWide") is null, "before Meitou 0.53");
        InAFile((file, save) =>
        {
            var (settings, group) = Settings(ours: false);
            group.Changed += _ => save();
            settings.Gossip = 30;
            save();
            void Tell(string how, string key, params object[] with) =>
                typeof(Meitou.Modding.ModSetting).GetMethod(how, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
                    .Invoke(group.Settings.Single(st => st.Key == key), with);
            Tell("Rule", nameof(LwSettings.JobCap), "9");
            Tell("Rule", nameof(LwSettings.Gossip), "70");
            if (host)
            {
                group.Settings.Single(st => st.Key == nameof(LwSettings.Gossip)).Set(60d);
                Tell("Adopt", nameof(LwSettings.Gossip));
            }
            else Tell("ResetOwn", nameof(LwSettings.Gossip));
            for (int i = 0; i < 40; i++) SettingsFile.Settle();
            Assert.Equal(host ? ["Defaults=2", "Defaults=3", "Gossip=60"] : ["Defaults=2", "Defaults=3"], File.ReadAllLines(file).Order(StringComparer.Ordinal));
        });
    }

    /// <summary>What the settings page writes to the player's own file, through the real save.</summary>
    static string[] SavedSettings()
    {
        var path = typeof(SettingsFile).GetField("path", BindingFlags.Static | BindingFlags.NonPublic)!;
        var before = path.GetValue(null);
        var folder = Directory.CreateTempSubdirectory("twr-settings-");
        try
        {
            var file = Path.Combine(folder.FullName, "settings.txt");
            path.SetValue(null, file);
            typeof(SettingsFile).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
            return File.ReadAllLines(file);
        }
        finally { path.SetValue(null, before); folder.Delete(true); }
    }

    [SkippableFact]
    public void A_player_cannot_set_another_players_window_settings_on_the_server()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = SettingsFile.Group;
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                string look = settings.RecordLook;
                NetBridge.Received(server, LwState.For(server), new TwrAsk("setting", nameof(LwSettings.RecordLook), 1, 0) { Tick = 1 });
                Assert.Equal(look, settings.RecordLook);
                NetBridge.Received(server, LwState.For(server), new TwrAsk("preset", "../anything", 0, 0) { Tick = 1 });
            });
        }
        finally
        {
            if (before is not null) SettingsFile.Use(before);
        }
    }

    [SkippableFact]
    public void A_players_screen_shows_the_servers_new_notices_once_and_not_old_ones_on_joining()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        Run(context =>
        {
            using var server = Server();
            string before = "Leaf  Melee Attack 23 " + Guid.NewGuid().ToString("N")[..6], after = "Holy Nation +3 " + Guid.NewGuid().ToString("N")[..6];
            Notices.Controls(before);                                                    // the server's, before the player joined
            NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishNotices(server)!));
            int Shown(string text) => Notices.Current().Count(n => n.N.Text == text);
            Assert.Equal(1, Shown(before));                                              // only the server's own (same process here)

            Notices.Controls(after);
            var sent = ThroughTheWire(context, NetBridge.PublishNotices(server)!);
            NetBridge.Frame(sent);
            NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishNotices(server)!));  // the same again: not shown twice
            Assert.Equal(2, Shown(after));                                               // the server's and the player's copy
            Assert.Equal(1, Shown(before));
        });
    }

    [SkippableFact]
    public void A_players_squads_tab_shows_the_servers_squads_and_its_clicks_go_up()
    {
        if (!Networked || !SquadRoles.Available) throw new SkipException("can't run here: !Networked || !SquadRoles.Available");
        var saved = (SquadRoles.Squads, SquadRoles.Problem);
        try
        {
            Run(context =>
            {
                FillRecord();
                SquadRoles.Squads = [new SquadRoles.Row(4, "Leaf's squad", 3, true, 1, "Shack", "b:12", "the shack", new CharacterId(5, 2), -1),
                    new SquadRoles.Row(6, "Ruka's squad", 2, false, 0, null, null, null, new CharacterId(9, 1), -1, RunBy: null, EscortStatus: "idle")];
                SquadRoles.Problem = null;
                using var server = Server();
                var sent = ThroughTheWire(context, NetBridge.PublishRecord(server)!);
                SquadRoles.Squads = [];
                NetBridge.Frame(sent);
                Assert.Equal(2, SquadRoles.Squads.Count);
                Assert.Equal(new SquadRoles.Row(6, "Ruka's squad", 2, false, 0, null, null, null, new CharacterId(9, 1), -1, RunBy: null, EscortStatus: "idle"),
                    SquadRoles.Squads[1]);

                SquadRoles.SetRole(6, ~4);                                         // escort Leaf's squad, from the player's window
                SquadRoles.ToggleHome(4);
                var asks = context.Queued.Select(q => Assert.IsType<TwrAsk>(CommandThroughTheWire(context, q))).ToList();
                Assert.Equal([("squad-role", "6", ~4), ("squad-home", "4", 0)], asks.Select(a => (a.Kind, a.Key, a.A)));
                Assert.Equal("Escort Leaf's squad (starting...)", SquadRoles.RoleLabel(SquadRoles.Squads[1]));
            });
        }
        finally
        {
            (SquadRoles.Squads, SquadRoles.Problem) = saved;
        }
    }

    // The user, 2026-12-23: "Does our squad autonomy work in MP?" A player's pick in a co-op game, through Meitou's own autonomy rules. A clan's
    // squads are not the server faction's: they aren't in the tab, and nobody can change them from it.
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_players_role_for_a_squad_reaches_meitous_autonomy(bool clansSquad)
    {
        var rules = Sim.GetType("Meitou.Simulation.Ai.SquadAutonomy");
        if (!Networked || !SquadRoles.Available || rules is null) throw new SkipException("can't run here: !Networked || !SquadRoles.Available || rules is null");
        var saved = (SquadRoles.Squads, SquadRoles.Problem, SquadRoles.Context);
        try
        {
            Run(context =>
            {
                using var server = Server();
                int faction = clansSquad ? W.Bandits : W.Player;           // any faction but the server's stands in for a clan
                var squad = new Squad { Id = server.Squads.NextId(), TemplateId = "test", Faction = faction, Name = "Guard" };
                server.Squads.Add(squad);
                squad.Leader = W.Spawn(server, "Leaf", faction, default, squad: squad.Id);
                squad.Members.Add(squad.Leader);
                server.RunTicks(1);
                SquadRoles.Context = EscortSaveWorldTests.ContextFor(server);
                SquadRoles.Refresh(server, new LwCore());
                Assert.Equal(clansSquad ? 0 : 1, SquadRoles.Squads.Count);

                NetBridge.Received(server, LwState.For(server), Assert.IsType<TwrAsk>(CommandThroughTheWire(context,
                    new TwrAsk("squad-role", squad.Id.ToString(), 1, 0) { Tick = 1 }, seat: 0)));      // Guard home
                var autonomy = Activator.CreateInstance(rules, W.Data([]))!;
                var orders = server.Commands.TakeDue(server.Tick).ToList();
                foreach (var order in orders) rules.GetMethod("Apply")!.Invoke(autonomy, [server, order, null]);
                Assert.Equal(!clansSquad, typeof(Squad).GetProperty("Autonomous")!.GetValue(squad));
                Assert.Equal(clansSquad ? 0 : 1, orders.Count(o => o.GetType().Name == "ChangeAi"));
            });
        }
        finally { (SquadRoles.Squads, SquadRoles.Problem, SquadRoles.Context) = saved; }
    }

    // A player in another clan gets the squad's pages too, but their clicks must not reach the host faction's squads, jobs or graves (the
    // test server has no seat one: a seat that doesn't play the squad's faction).
    [SkippableFact]
    public void A_seat_outside_the_squads_faction_cannot_change_its_squads_jobs_or_graves()
    {
        if (!Networked || !SquadRoles.Available) throw new SkipException("can't run here: !Networked || !SquadRoles.Available");
        var saved = (SquadRoles.Squads, SquadRoles.Problem, SquadRoles.Context);
        try
        {
            Run(context =>
            {
                using var server = Server();
                var squad = new Squad { Id = server.Squads.NextId(), TemplateId = "test", Faction = W.Player, Name = "Guard" };
                server.Squads.Add(squad);
                squad.Leader = W.Spawn(server, "Leaf", W.Player, default, squad: squad.Id);
                squad.Members.Add(squad.Leader);
                server.RunTicks(1);
                SquadRoles.Context = EscortSaveWorldTests.ContextFor(server);
                SquadRoles.Refresh(server, new LwCore());
                Assert.Single(SquadRoles.Squads);
                var state = LwState.For(server);
                state.Core.Set("Quest qc_test", 2);

                foreach (var ask in new[]
                {
                    new TwrAsk("squad-role", squad.Id.ToString(), 1, 0) { Tick = 1 },
                    new TwrAsk("squad-home", squad.Id.ToString(), 0, 0) { Tick = 1 },
                    new TwrAsk("job-dismiss", "Quest qc_test", 2, state.Core.JobRevision("Quest qc_test")) { Tick = 1 },
                    new TwrAsk("grave-choose", "no-such-grave", 0, 0) { Tick = 1 },
                })
                    NetBridge.Received(server, state, Assert.IsType<TwrAsk>(CommandThroughTheWire(context, ask, seat: 1)));

                Assert.Empty(server.Commands.TakeDue(server.Tick));
                Assert.Equal(2, state.Core.Get("Quest qc_test"));

                // the same give-up from the host's own seat goes through
                NetBridge.Received(server, state, Assert.IsType<TwrAsk>(CommandThroughTheWire(context,
                    new TwrAsk("job-dismiss", "Quest qc_test", 2, state.Core.JobRevision("Quest qc_test")) { Tick = 1 }, seat: 0)));
                Assert.Equal(0, state.Core.Get("Quest qc_test"));
            });
        }
        finally { (SquadRoles.Squads, SquadRoles.Problem, SquadRoles.Context) = saved; }
    }

    [SkippableFact]
    public void A_players_question_for_news_is_answered_by_the_server()
    {
        // Mask, 2026-12-23: in multiplayer "Ask for news" did nothing. The row was left over from a world of their own.
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var before = (NightlyHooks.CurrentAsks, LwMod.Settings.AskForNews);
        try
        {
            Run(context =>
            {
                LwMod.Settings.AskForNews = true;
                var at = new System.Numerics.Vector3(2000, 150, 2000);
                var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", at, null)]);
                using var server = Server(new NewsSystem(data));
                var local = W.Spawn(server, "Barman", W.Bandits, at);
                server.RunTicks(61);
                var serversAsks = NightlyHooks.CurrentAsks!;
                var news = NetBridge.PublishNews(server);
                Assert.NotNull(news);
                server.RunTicks(60);
                Assert.Same(news, NetBridge.PublishNews(server));      // nothing changed: nothing to send again
                using (var single = W.World()) Assert.Null(NetBridge.PublishNews(single));

                // the player's game: a row left from their own world, whose queue nobody reads
                var menu = new FakeRegistration();
                NightlyHooks.RegisterUi(menu, _ => { });
                var target = new FakeMenuContext(new global::FakeSnapshot { Id = local, Position = at });
                var stale = new NightlyHooks.AskSession([(at.X, at.Z)]);
                NightlyHooks.CurrentAsks = stale;
                NetBridge.Replica = true;
                context.Frame!(new FakeFrame { Snapshot = new FakeSnapshot { Extras = [] } });
                Assert.Empty(menu.Verbs!(target));

                context.Frame(new FakeFrame { Snapshot = new FakeSnapshot { Extras = ThroughTheWire(context, news!) } });
                var row = Assert.Single(menu.Verbs(target));
                // someone else changes while the menu is open
                context.Frame(new FakeFrame { Snapshot = new FakeSnapshot { Extras = [new NetNews { Towns = [(at.X, at.Z)], Silent = new HashSet<CharacterId> { new(900, 1) } }] } });
                row.Choose();
                context.Frame(new FakeFrame { Snapshot = new FakeSnapshot { Extras = [] } });
                Assert.Empty(stale.Asks);
                var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued)));

                NightlyHooks.CurrentAsks = serversAsks;                // the server's process has its own
                NetBridge.Received(server, LwState.For(server), new TwrAsk("ask-news", "not,anyone", 0, 0) { Tick = 1 });
                Assert.Empty(serversAsks.Asks);
                NetBridge.Received(server, LwState.For(server), ask);
                server.RunTicks(61);
                Assert.NotNull(BarkOf(server, local));
            });
        }
        finally { (NightlyHooks.CurrentAsks, LwMod.Settings.AskForNews) = before; }
    }

    static string? BarkOf(SimWorld world, CharacterId who)
    {
        var barks = (IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        return barks.Contains(who) ? barks[who]!.ToString() : null;
    }

    [SkippableFact]
    public void A_players_game_shows_the_servers_titles_panel_rows_and_map_marks()
    {
        if (!Networked) throw new SkipException("can't run here: !Networked");
        var leaf = new CharacterId(4, 2);
        var marks = NightlyHooks.Marks;
        var heat = NightlyHooks.MapHeat;
        try
        {
            Run(context =>
            {
                using var server = Server();
                CharacterTitleDisplay.Take(new Dictionary<ulong, string> { [42UL] = "the Bloodied" });
                RivalNameTags.Take(new Dictionary<CharacterId, string> { [new(9, 3)] = "Wick" });
                PanelLines.Take(new Dictionary<CharacterId, IReadOnlyList<PanelLines.Row>> { [leaf] = [new("Known as", "the Bloodied", "Titles: the Bloodied.")] },
                    new Dictionary<string, IReadOnlyList<PanelLines.Row>> { ["tom"] = [new("Not yet avenged", null)] });
                NightlyHooks.Marks = [new MapMark(MarkKind.Rival, 100, -200, "Wick", "Wick the Unbowed hunts you.", 1)];
                NightlyHooks.MapHeat = new NightlyHooks.MapHeatView(
                    new Dictionary<string, (System.Numerics.Vector2, System.Numerics.Vector3)> { ["Squin"] = (new(5, 6), new(1, 0.5f, 0)) },
                    new HashSet<System.Numerics.Vector2> { new(7, 8) });
                var panels = NetBridge.PublishPanels(server);
                Assert.Same(panels, NetBridge.PublishPanels(server));
                var map = NetBridge.PublishMap(server);
                Assert.Same(map, NetBridge.PublishMap(server));
                var sent = ThroughTheWire(context, panels!, map!);

                // the player's game: nothing of its own
                CharacterTitleDisplay.Take(new Dictionary<ulong, string>());
                RivalNameTags.Clear();
                PanelLines.Reset();
                NightlyHooks.Marks = [];
                NightlyHooks.MapHeat = null;

                context.Frame!(new FakeFrame { Snapshot = new FakeSnapshot { Extras = sent } });
                Assert.True(NetBridge.Replica);
                Assert.Equal("the Bloodied", CharacterTitleDisplay.Shown[42UL]);
                Assert.Equal("Wick", RivalNameTags.Shown[new CharacterId(9, 3)]);
                RivalNameTags.Clear();
                Assert.Equal(new PanelLines.Row("Known as", "the Bloodied", "Titles: the Bloodied."), Assert.Single(PanelLines.ForCharacter(leaf)!));
                Assert.Equal(new PanelLines.Row("Not yet avenged", null), Assert.Single(PanelLines.FallenRows()["tom"]));
                var mark = Assert.Single(NightlyHooks.Marks);
                Assert.Equal((MarkKind.Rival, 100f, -200f, "Wick", "Wick the Unbowed hunts you.", 1), (mark.Kind, mark.X, mark.Z, mark.Label, mark.Tooltip, mark.FromLevel));
                Assert.Equal((new System.Numerics.Vector2(5, 6), new System.Numerics.Vector3(1, 0.5f, 0)), NightlyHooks.MapHeat!.Towns["Squin"]);
                Assert.Contains(new System.Numerics.Vector2(7, 8), NightlyHooks.MapHeat.Camps);
            });
        }
        finally
        {
            CharacterTitleDisplay.Take(new Dictionary<ulong, string>());
            PanelLines.Reset();
            (NightlyHooks.Marks, NightlyHooks.MapHeat) = (marks, heat);
        }
    }
}
