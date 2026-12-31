using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// The hooks of v0.20.2-nightly.20261117 (NightlyHooks.cs). The UI ones take stand-in registrations with the engine's shapes (a function
// from a context to markers or menu rows), so the reflection wiring is checked on every Meitou version; the relation observer runs only
// where the engine has it.
public sealed record FakeMarker(Vector2 At, string Group, Vector4 Colour, string Label = "", string Tooltip = "", int FromLevel = 0, float Scale = 1);
public sealed record FakeMapContext(int Level);
public sealed record FakeMapMarkerAsk(string Name, Vector2 At, Vector4 Colour, string Group = "Town");
public sealed record FakeVerb(string Caption, Action Choose);
public sealed class FakeSnapshot { public CharacterId Id { get; set; } public bool IsPlayer { get; set; } public bool FightsPlayer { get; set; } public Vector3 Position { get; set; } }
public sealed record FakeMenuContext(FakeSnapshot? Target);

public sealed class FakeRegistration
{
    public Func<FakeMapContext, IEnumerable<FakeMarker>>? Markers;
    public Func<FakeMenuContext, IEnumerable<FakeVerb>>? Verbs;
    public Func<FakeMapMarkerAsk, Vector4?>? Filter;
    public void AddMapMarkers(Func<FakeMapContext, IEnumerable<FakeMarker>> markers) => Markers = markers;
    public void AddCharacterMenuVerbs(Func<FakeMenuContext, IEnumerable<FakeVerb>> verbs) => Verbs = verbs;
    public void AddMapMarkerFilter(Func<FakeMapMarkerAsk, Vector4?> filter) => Filter = filter;
}

[Collection("settings")]
public class NightlyHooksWorldTests
{
    [SkippableFact]
    public void The_map_heat_filter_registers_with_the_released_game()
    {
        if (typeof(UiRegistration).GetMethod("AddMapMarkerFilter") is null) throw new SkipException("can't run here: typeof(UiRegistration).GetMethod('AddMapMarkerFilter') is null");
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var hostType = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var make = Assert.Single(typeof(UiRegistration).GetConstructors(any));
        using var registration = (UiRegistration)make.Invoke([host, "LivingWastelandMeitou",
            .. make.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        NightlyHooks.RegisterUi(registration, _ => { });
        Assert.True(NightlyHooks.MapHeatRegistered);
    }

    [Fact]
    public void Native_map_markers_use_current_world_heat_and_respect_the_setting()
    {
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        Assert.NotNull(reg.Filter);
        var original = LwMod.Settings.MapHeat;
        var heatWasEnabled = LwMod.Settings.Heat;
        var at = new Vector3(15500, 150, 0);
        var town = W.Rec("market", FcsRecordType.Town, "Market");
        town.Ints["type"] = (int)TownType.Town;
        var data = W.Data([town], [new TownPlacement("market-placement", town.StringId, at, null)]);
        var marker = new FakeMapMarkerAsk("map-town-0", new Vector2(at.X, at.Z), new Vector4(1, 1, 1, .6f));
        try
        {
            using var world = W.World(new NewsSystem(data));
            var deeds = new LwDeeds([], data);
            LwDeeds.Register(world, deeds);
            LwMod.Settings.Heat = true;
            LwMod.Settings.MapHeat = true;
            world.RunTicks(42);
            Assert.Equal(marker.Colour, reg.Filter(marker));

            deeds.Heat.AddCrime("Market", "Dust Bandits", 6);
            world.RunTicks(60);
            var noticed = Assert.IsType<Vector4>(reg.Filter(marker));
            deeds.Heat.AddCrime("Market", "Dust Bandits", 8);
            world.RunTicks(60);
            var wanted = Assert.IsType<Vector4>(reg.Filter(marker));
            deeds.Heat.AddCrime("Market", "Dust Bandits", 10);
            world.RunTicks(60);

            var hot = Assert.IsType<Vector4>(reg.Filter(marker));
            Assert.True(marker.Colour.Y > noticed.Y && noticed.Y > wanted.Y && wanted.Y > hot.Y);
            Assert.Equal(marker.Colour.W, hot.W);
            Assert.Equal(marker.Colour, reg.Filter(marker with { Name = "map-outpost-0" }));
            Assert.Equal(marker.Colour, reg.Filter(marker with { At = Vector2.Zero }));

            NightlyHooks.MapHeat = NightlyHooks.MapHeat! with { Camps = new HashSet<Vector2> { marker.At } };
            var camp = marker with { Name = "map-camp-0", Group = "Camp" };
            Assert.NotEqual(camp.Colour, reg.Filter(camp));
            Assert.Equal(camp.Colour, reg.Filter(camp with { Group = "Nest" }));
            Assert.Equal(camp.Colour, reg.Filter(camp with { At = Vector2.Zero }));

            LwMod.Settings.MapHeat = false;
            Assert.Equal(marker.Colour, reg.Filter(marker));
            LwMod.Settings.MapHeat = true;
            using var next = W.World(new NewsSystem(data));
            next.RunTicks(2);
            Assert.Equal(marker.Colour, reg.Filter(marker));
        }
        finally
        {
            LwMod.Settings.Heat = heatWasEnabled;
            LwMod.Settings.MapHeat = original;
            NightlyHooks.MapHeat = null;
        }
    }

    [Fact]
    public void Map_marks_reach_the_engines_marker_type_only_with_the_setting_on()
    {
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        NightlyHooks.Marks = [new MapMark(MarkKind.Rival, 10, 20, "Hollin One-Arm", "Rival\thunting your squad", 0)];
        try
        {
            LwMod.Settings.MapMarks = false;
            Assert.Empty(reg.Markers!(new FakeMapContext(0)));
            LwMod.Settings.MapMarks = true;
            var m = Assert.Single(reg.Markers!(new FakeMapContext(0)));
            Assert.Equal(new Vector2(10, 20), m.At);
            Assert.Equal("Character", m.Group);
            Assert.Equal("Hollin One-Arm", m.Label);
        }
        finally { LwMod.Settings.MapMarks = false; NightlyHooks.Marks = []; }
    }

    [Theory]
    [InlineData(false, true, "Rennik Salt")]          // Light has the job marks without the rest
    [InlineData(true, false, "Hollin One-Arm")]
    [InlineData(false, false, "")]
    public void Job_marks_and_the_other_map_marks_are_apart(bool marks, bool jobs, string shown)
    {
        var old = (LwMod.Settings.MapMarks, LwMod.Settings.JobMarks);
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        NightlyHooks.Marks = [new MapMark(MarkKind.Rival, 10, 20, "Hollin One-Arm", "", 0), new MapMark(MarkKind.Job, 30, 40, "Rennik Salt", "", 0)];
        try
        {
            (LwMod.Settings.MapMarks, LwMod.Settings.JobMarks) = (marks, jobs);
            Assert.Equal(shown, string.Join(",", reg.Markers!(new FakeMapContext(0)).Select(m => m.Label)));
        }
        finally { (LwMod.Settings.MapMarks, LwMod.Settings.JobMarks) = old; NightlyHooks.Marks = []; }
    }

    [Fact]
    public void Map_marks_use_only_the_current_worlds_rivals()
    {
        bool enabled = LwMod.Settings.MapMarks;
        var previous = NightlyHooks.Marks;
        try
        {
            LwMod.Settings.MapMarks = true;
            var rivals = new RivalsSystem(null);
            using var rivalSave = W.SavedRival("Hollin One-Arm", "lost an arm", 1, 1000, 2000);
            rivals.Read(rivalSave);
            using var first = W.World(rivals, new NewsSystem(null));
            first.RunTicks(42);
            Assert.Contains(NightlyHooks.Marks, mark => mark is { Kind: MarkKind.Rival, Label: "Hollin One-Arm" });

            using var next = W.World(new NewsSystem(null));
            next.RunTicks(2);
            Assert.Empty(NightlyHooks.Marks);
            next.RunTicks(40);
            Assert.Empty(NightlyHooks.Marks);
        }
        finally { LwMod.Settings.MapMarks = enabled; NightlyHooks.Marks = previous; }
    }

    [Fact]
    public void Townsfolk_offer_ask_for_news_and_choosing_it_queues_the_ask()
    {
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        var session = new NightlyHooks.AskSession([(1000, 2000)]);
        NightlyHooks.CurrentAsks = session;
        var local = new FakeSnapshot { Id = new CharacterId(5, 1), Position = new Vector3(1200, 150, 2000) };
        try
        {
            LwMod.Settings.AskForNews = true;
            var verb = Assert.Single(reg.Verbs!(new FakeMenuContext(local)));
            Assert.Equal("Ask for news", verb.Caption);
            verb.Choose();
            Assert.True(session.Asks.TryDequeue(out var asked) && asked == local.Id);

            Assert.Empty(reg.Verbs!(new FakeMenuContext(new FakeSnapshot { IsPlayer = true, Position = local.Position })));
            Assert.Empty(reg.Verbs!(new FakeMenuContext(new FakeSnapshot { FightsPlayer = true, Position = local.Position })));
            Assert.Empty(reg.Verbs!(new FakeMenuContext(new FakeSnapshot { Position = new Vector3(90000, 150, 2000) })));   // the wilds
            Assert.Empty(reg.Verbs!(new FakeMenuContext(null)));
            LwMod.Settings.AskForNews = false;
            Assert.Empty(reg.Verbs!(new FakeMenuContext(local)));
        }
        finally { LwMod.Settings.AskForNews = true; NightlyHooks.CurrentAsks = null; }
    }

    [Fact]
    public void An_old_menu_cannot_ask_somebody_in_the_next_world()
    {
        var stack = new Vector3(10000, 150, 10000);
        var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", stack, null)]);
        try
        {
            LwMod.Settings.AskForNews = true;
            var reg = new FakeRegistration();
            NightlyHooks.RegisterUi(reg, _ => { });
            var first = W.World(new NewsSystem(data));
            var old = W.Spawn(first, "Old speaker", W.Bandits, stack);
            first.RunTicks(2);
            var oldRow = Assert.Single(reg.Verbs!(new FakeMenuContext(new FakeSnapshot { Id = old, Position = stack })));

            var next = W.World(new NewsSystem(data));
            var replacement = W.Spawn(next, "New speaker", W.Bandits, stack);
            Assert.Equal(old, replacement);
            next.RunTicks(2);
            oldRow.Choose();  // The host can still hold a callback after the new world's initial tick.
            var barks = (System.Collections.IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(next)!;
            next.RunTicks(60);
            Assert.False(barks.Contains(replacement));
            Assert.Single(reg.Verbs(new FakeMenuContext(new FakeSnapshot { Id = replacement, Position = stack }))).Choose();
            next.RunTicks(60);
            Assert.True(barks.Contains(replacement));
        }
        finally { LwMod.Settings.AskForNews = true; }
    }

    [Fact]
    public void Someone_asked_says_the_news_and_the_squad_has_heard_it()
    {
        var stack = new Vector3(10000, 150, 10000);
        var data = W.Data([W.Rec("town-stack", FcsRecordType.Town, "Stack")], [new TownPlacement("i-stack", "town-stack", stack, null)]);
        var news = new NewsSystem(data);
        var world = W.World(news);
        W.Spawn(world, "Leaf", W.Player, new Vector3(300000, 150, 300000));
        world.RunTicks(2);
        Assert.True(news.Report("siege-began", "Stack", "Shek Kingdom", "", 70, "test"));
        var local = W.Spawn(world, "Stack local", W.Bandits, stack + new Vector3(2000, 0, 0));
        world.RunTicks(1);
        Assert.Empty(news.AtlasRows());

        news.AnswerAsk(world, local);
        var barks = (System.Collections.IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        Assert.Contains("laid siege to Stack", barks[local]!.ToString());
        Assert.Single(news.AtlasRows());                                  // heard now, without going there
    }

    [SkippableFact]
    public void A_faction_turning_on_the_squad_goes_into_History_with_the_reason()
    {
        var observer = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Factions.IRelationChangeObserver");
        if (observer is null) throw new SkipException("Meitou before v0.20.2-nightly.20261117: nothing to watch");
        var type = RelationWatch.Build(observer);
        Assert.NotNull(type);
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var world = W.World(deeds, (ITickSystem)Activator.CreateInstance(type!)!);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        world.RunTicks(31);
        var add = typeof(Meitou.Simulation.Factions.PlayerRelations).GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "Add");
        Assert.True(add is not null, "PlayerRelations.Add not found");
        try
        {
            LwMod.Settings.RelationNews = true;
            var args = add!.GetParameters().Select(p => p.Name switch
            {
                "world" => (object?)world, _ when p.ParameterType.IsInstanceOfType(data.Relations) => data.Relations,
                _ when p.Position == 2 => W.Bandits, _ when p.Position == 3 => world.Player.Faction,
                _ when p.Position == 4 => Convert.ChangeType(-100, p.ParameterType),
                _ => p.HasDefaultValue ? p.DefaultValue : null,
            }).ToArray();
            add.Invoke(null, args);
            world.RunTicks(1);
            var history = LwDeeds.For(world)!.Record.History.Select(h => h.Text).ToList();
            Assert.Contains(history, l => l.Contains("turned against the squad", StringComparison.Ordinal));

            // Meitou #3428: they warmed, and turned again, within six hours. One line stands for the day, and the next day has its own
            Change(150);
            Assert.Contains("warmed to the squad", Assert.Single(Told()), StringComparison.Ordinal);
            Change(-150);
            Assert.Contains("turned against the squad", Assert.Single(Told()), StringComparison.Ordinal);
            world.GameHours += 30;
            Change(150);
            Assert.Equal(2, Told().Count);

            void Change(int by)
            {
                args[4] = Convert.ChangeType(by, add.GetParameters()[4].ParameterType);
                add.Invoke(null, args);
                world.RunTicks(1);
            }

            List<string> Told() => LwDeeds.For(world)!.Record.History.Select(h => h.Text).Where(l => l.Contains(" the squad, ")).ToList();
        }
        finally { LwMod.Settings.RelationNews = false; }
    }
}
