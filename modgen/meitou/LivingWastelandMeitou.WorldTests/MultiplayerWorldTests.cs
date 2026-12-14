using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Modding;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Roadmap 2.91 (EdwardJS on Discord, 2026-12-14): in a hosted Meitou game the Squad Record said "No world yet". Only the server runs our
// systems; every player's game is a replica. The server publishes the window's pages as networked snapshot extras and the window's asks
// come back as a networked command (NetBridge). These run the engine's own encode and decode (Meitou 0.28+; skipped on older ones).
[Collection("settings")]
public class MultiplayerWorldTests
{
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

    static SimWorld Server()
    {
        var settings = new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 1 };
        var server = typeof(WorldSettings).GetProperty("Server")!;
        server.SetValue(settings, Activator.CreateInstance(server.PropertyType));
        var world = new SimWorld(settings, new OpenGroundWalkability((_, _) => 150));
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
            Objective: "Bring back the ledger")];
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

    static SimCommand CommandThroughTheWire(FakeContext context, SimCommand command)
    {
        var table = Activator.CreateInstance(Sim.GetType("Meitou.Simulation.Network.ModCommands")!)!;
        var of = Sim.GetType("Meitou.Simulation.Network.ModCommandType")!.GetMethod("Of")!;
        foreach (var (name, type, codec) in context.Commands)
            table.GetType().GetMethod("Add")!.Invoke(table, [of.MakeGenericMethod(type).Invoke(null, ["LivingWastelandMeitou", name, codec, null])]);
        var bytes = (byte[])table.GetType().GetMethod("Encode")!.Invoke(table, [command])!;
        object?[] args = [bytes, 1, null];
        Assert.True((bool)table.GetType().GetMethod("TryDecode")!.Invoke(table, args)!);
        return (SimCommand)args[2]!;
    }

    [Fact]
    public void A_server_publishes_the_record_and_a_single_player_world_does_not()
    {
        if (!Networked) return;
        Run(context =>
        {
            Assert.Equal(["record", "atlas", "settings", "notices", "panels", "map"], context.Extras.Select(e => e.Name));
            Assert.Equal("ask", Assert.Single(context.Commands).Name);
            Assert.Equal(["lw-net-record", "lw-net-atlas", "lw-net-settings", "lw-net-notices", "lw-net-panels", "lw-net-map"], context.Systems.Select(e => e.Name));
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

    [Fact]
    public void A_players_window_gets_the_servers_pages_through_the_wire()
    {
        if (!Networked) return;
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
            Assert.Equal("-- Places --\n@@p:Squin|Squin", RecordHost.AtlasList);
            Assert.Equal("-- Squin --\nA town.", RecordHost.AtlasPages["p:Squin"]);
            Assert.Equal("12-wick", RecordHost.AtlasPortraits["n:wick"]);
            Assert.Contains("p:Squin", RecordHost.AtlasNear);
            Assert.Contains("n:wick", RecordHost.AtlasPins);
            Assert.Equal(99, RecordHost.AtlasSeen!["p:Squin"]);
        });
    }

    [Fact]
    public void A_players_asks_reach_the_servers_atlas_queue()
    {
        if (!Networked) return;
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

    [Fact]
    public void A_players_dismiss_goes_to_the_server()
    {
        if (!Networked) return;
        Run(context =>
        {
            FillRecord();
            using var server = Server();
            NetBridge.Frame(ThroughTheWire(context, NetBridge.PublishRecord(server)!));
            JobsPage.RequestDismiss(Assert.Single(JobsPage.Rows));
            var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued)));
            Assert.Equal(("job-dismiss", "job-a", 2, 5, 42L), (ask.Kind, ask.Key, ask.A, ask.B, ask.Tick));
        });
    }

    static (LwSettings Settings, Meitou.Modding.ModSettingsGroup Group) Settings()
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
        return (settings, group);
    }

    [Fact]
    public void Players_get_the_servers_settings_keep_their_own_window_and_get_theirs_back_alone()
    {
        if (!Networked) return;
        var before = SettingsFile.Group;
        try
        {
            Run(context =>
            {
                var (settings, _) = Settings();
                using var server = Server();
                // the server: news reaches 9, rivals off
                settings.NewsReach = 9;
                settings.Rivals = false;
                settings.NeckSlotX = 400;
                SettingsFile.Step(nameof(LwSettings.JobCap), 1);                  // a change the group hears
                var sent = ThroughTheWire(context, NetBridge.PublishSettings(server)!);
                Assert.Same(NetBridge.PublishSettings(server), NetBridge.PublishSettings(server));

                // the player's own game had other values
                settings.NewsReach = 3;
                settings.Rivals = true;
                settings.NeckSlotX = 300;
                NetBridge.Frame(sent);
                Assert.True(NetBridge.Replica);
                Assert.Equal(9, settings.NewsReach);
                Assert.False(settings.Rivals);
                Assert.Equal(300, settings.NeckSlotX);                           // where their window's slot sits stays theirs

                // a click on a server setting goes up; the server steps it
                Assert.True(NetBridge.Send("setting", nameof(LwSettings.Rivals), 1, 0));
                var ask = Assert.IsType<TwrAsk>(CommandThroughTheWire(context, Assert.Single(context.Queued)));
                settings.Rivals = false;                                         // the server's value
                NetBridge.Received(server, LwState.For(server), ask);
                Assert.True(settings.Rivals);

                // back to single player in the same game: their own values return
                NetBridge.LocalWorld();
                Assert.False(NetBridge.Replica);
                Assert.Equal(3, settings.NewsReach);
                Assert.True(settings.Rivals);
            });
        }
        finally
        {
            if (before is not null) SettingsFile.Use(before);
        }
    }

    [Fact]
    public void A_player_cannot_set_another_players_window_settings_on_the_server()
    {
        if (!Networked) return;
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

    [Fact]
    public void A_players_screen_shows_the_servers_new_notices_once_and_not_old_ones_on_joining()
    {
        if (!Networked) return;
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

    [Fact]
    public void A_players_squads_tab_shows_the_servers_squads_and_its_clicks_go_up()
    {
        if (!Networked || !SquadRoles.Available) return;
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

    [Fact]
    public void A_players_game_shows_the_servers_titles_panel_rows_and_map_marks()
    {
        if (!Networked) return;
        var leaf = new CharacterId(4, 2);
        var marks = NightlyHooks.Marks;
        var heat = NightlyHooks.MapHeat;
        try
        {
            Run(context =>
            {
                using var server = Server();
                CharacterTitleDisplay.Take(new Dictionary<ulong, string> { [42UL] = "the Bloodied" });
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
                PanelLines.Reset();
                NightlyHooks.Marks = [];
                NightlyHooks.MapHeat = null;

                context.Frame!(new FakeFrame { Snapshot = new FakeSnapshot { Extras = sent } });
                Assert.True(NetBridge.Replica);
                Assert.Equal("the Bloodied", CharacterTitleDisplay.Shown[42UL]);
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
