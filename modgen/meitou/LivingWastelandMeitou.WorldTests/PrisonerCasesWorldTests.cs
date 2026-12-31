using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

[Collection("settings")]
public sealed class PrisonerCasesWorldTests : IDisposable
{
    static readonly Vector3 Cell = new(14000, 150, 14000);
    readonly bool previous = LwMod.Settings.PrisonerCases, stories = LwMod.Settings.FallenLeaderStories;
    static readonly CampCode[] Known = Enumerable.Range(1, 4)
        .Select(i => new CampCode(i, $"Outlaw {i}", $"t-outlaw-{i}", "", [])).ToArray();

    public void Dispose() => (LwMod.Settings.PrisonerCases, LwMod.Settings.FallenLeaderStories) = (previous, stories);

    internal static PopulationData Data()
    {
        var town = W.Rec("t-town", FcsRecordType.Town, "Squin");
        var leader = W.Rec(PrisonerCases.Esata, FcsRecordType.Character, "Esata the Stone Golem");
        return W.Data([town, leader], [new TownPlacement("i-squin", town.StringId, Cell + new Vector3(10000, 0, 0), null)]);
    }

    internal static Fixture Cage(SimWorld world, string key, CharacterId id, int owner = W.Player)
    {
        var site = new BuildSite { Id = "building-" + key, Record = "cage-building", Position = Cell, Materials = [], Complete = true, Owner = owner };
        world.Buildings.Add(site);
        var cage = new Fixture { Id = key, Building = site.Id, Kind = FixtureKind.Cage, Position = Cell, Owner = owner, Occupant = id };
        var cold = world.Characters.Cold(id.Slot)!;
        cold.InWhat = key;
        cold.InSomething = HeldState.Imprisoned;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", flags)!.GetValue(world.Fixtures)!).Add(cage);
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", flags)!.GetValue(world.Fixtures)!).Add(key, cage);
        return cage;
    }

    internal static CharacterId Arrest(SimWorld world, string record, string name)
    {
        var captive = W.Spawn(world, name, W.Bandits, Cell);
        world.Uniques.Bind(record, captive);
        return captive;
    }

    // On the bench, 2026-12-27: Coll Varrick, talked round five hours after going in the cage, joined, and History said nothing
    [Fact]
    public void One_talked_round_before_the_capture_was_told_is_told_as_joining_too()
    {
        LwMod.Settings.PrisonerCases = true;
        var town = W.Rec("t-town", FcsRecordType.Town, "Squin");
        var outlaw = W.Rec("lw-ol-coll", FcsRecordType.Character, "Coll Varrick");
        var data = W.Data([town, outlaw], [new TownPlacement("i-squin", town.StringId, Cell + new Vector3(10000, 0, 0), null)]);
        var deeds = new LwDeedsSystem([], data);
        var cases = new PrisonerCases(data, [new CampCode(0, "Coll Varrick", "lw-ol-coll", "", [])]);
        using var world = W.World(deeds, cases);
        var captive = Arrest(world, "lw-ol-coll", "Coll Varrick");
        Cage(world, "owned", captive);
        world.RunTicks(150);
        Assert.True(cases.TryHeld(world, "lw-ol-coll", out _));
        Assert.Empty(deeds.Deeds.Record.History);                                  // nobody has told the capture yet
        world.Characters.Cold(captive.Slot)!.IsPlayer = true;
        world.RunTicks(150);
        Assert.Contains(deeds.Deeds.Record.History, h => h.Text.Contains("Coll Varrick joined the squad."));
    }

    // roadmap 2.164
    [Fact]
    public void A_captive_who_joins_the_squad_is_told_as_that()
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var deeds = new LwDeedsSystem([], data);
        var cases = new PrisonerCases(data, []);
        using var world = W.World(deeds, cases);
        var captive = Arrest(world, PrisonerCases.Esata, "Esata");
        Cage(world, "owned", captive);
        world.RunTicks(150);
        Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out _));
        world.Characters.Cold(captive.Slot)!.IsPlayer = true;
        world.RunTicks(150);
        Assert.False(cases.TryHeld(world, PrisonerCases.Esata, out _));
        Assert.Contains(deeds.Deeds.Record.History, h => h.Text.Contains("Esata the Stone Golem joined the squad."));
    }

    [SkippableTheory]
    [InlineData("Released", true, false, "The squad released Esata the Stone Golem from its cage.")]
    [InlineData("Released", false, false, "Esata the Stone Golem was freed from the squad's cage.")]
    [InlineData("GotOut", false, false, "Esata the Stone Golem escaped the squad's cage.")]
    [InlineData("Bailed", false, false, "Esata the Stone Golem left the squad's cage on bail.")]
    [InlineData("Other", false, false, "Esata the Stone Golem is no longer in the squad's custody.")]
    [InlineData("GotOut", false, true, null)]
    public void Native_cage_departures_record_the_cause_only_if_custody_ends(string cause, bool bySquad, bool recage, string? history)
    {
        var engine = typeof(SimWorld).Assembly;
        if (engine.GetType("Meitou.Simulation.Locks.HeldCause") is null) throw new SkipException("can't run here: engine.GetType('Meitou.Simulation.Locks.HeldCause') is null");
        var watch = LifecycleWatch.BuildWatches()[nameof(LifecycleWatch.Held)];
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var deeds = new LwDeedsSystem([], data);
        var cases = new PrisonerCases(data, []);
        using var world = W.World(deeds, cases, (ITickSystem)Activator.CreateInstance(watch)!);
        var releaser = W.Spawn(world, "Releaser", bySquad ? W.Player : W.Bandits, Cell);
        var captive = Arrest(world, PrisonerCases.Esata, "Esata");
        Cage(world, "owned", captive);
        world.RunTicks(150);
        Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out _));

        var action = cause switch
        {
            "Released" => W.FreePrisoner(world, releaser, bySquad ? W.Player : W.Bandits, captive),
            "GotOut" or "Bailed" => typeof(FixtureRegistry).GetMethod(cause == "GotOut" ? "GetOut" : "GetOutLegit")!
                .Invoke(world.Fixtures, [world, captive, null]),
            _ => world.Fixtures.Release(world, captive),
        };
        Assert.Equal(true, action);
        world.RunTicks(2);
        using var save = new MemoryStream();
        cases.Write(save);
        save.Position = 0;
        cases.Read(save);
        if (recage) Cage(world, "transfer", captive);
        world.RunTicks(300);

        var notes = deeds.Deeds.Record.History.Select(h => h.Text).ToArray();
        if (history is not null)
        {
            Assert.Single(notes, line => line == history);
            Assert.Empty(cases.AtlasRows());
        }
        else
        {
            Assert.DoesNotContain(notes, line => line.Contains("escaped"));
            Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out var held));
            Assert.Equal("transfer", held.Cage.Id);
        }
    }

    // Open Arms (0.4.97): an overseer lets the squad's slaves out each morning and locks them in at night. Custody ends when they get away.
    [Theory]
    [InlineData("escaped")]
    [InlineData("sold")]
    [InlineData("freed")]
    public void A_slave_let_out_to_work_is_still_the_squads_captive(string end)
    {
        LwMod.Settings.PrisonerCases = true;
        LwMod.Settings.FallenLeaderStories = false;                       // on in a play test build: the capture's news would be a second line
        var data = Data();
        var deeds = new LwDeedsSystem([], data);
        var cases = new PrisonerCases(data, []);
        using var world = W.World([deeds, cases, .. LifecycleWatch.BuildWatches().Where(w => w.Key == nameof(LifecycleWatch.Held))
            .Select(w => (ITickSystem)Activator.CreateInstance(w.Value)!)]);
        var overseer = W.Spawn(world, "Overseer", W.Player, Cell);
        var captive = Arrest(world, PrisonerCases.Esata, "Esata");
        bool caused = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Locks.HeldCause") is not null;
        bool LetOut() => world.Fixtures.Release(world, captive, W.Player);                 // as its overseer opens the cage
        var cage = Cage(world, "owned", captive);
        var cold = world.Characters.Cold(captive.Slot)!;
        (cold.SlaveState, cold.SlaveOwner) = (1, W.Player);
        world.RunTicks(150);
        string[] Told() => [.. deeds.Deeds.Record.History.Select(h => h.Text)];
        Assert.Equal(["The squad took Esata the Stone Golem alive."], Told());

        for (int day = 0; day < 3; day++)
        {
            Assert.True(LetOut());
            world.RunTicks(300);
            Assert.Single(cases.AtlasRows());
            (cold.InWhat, cold.InSomething, cage.Occupant) = (cage.Id, HeldState.Imprisoned, captive);
            world.RunTicks(300);
        }
        Assert.Single(Told());

        if (end == "freed" && caused) Assert.True(W.FreePrisoner(world, overseer, W.Player, captive));     // the player's own hand on the lock
        else Assert.True(LetOut());
        world.RunTicks(300);
        if (end == "escaped" || !caused) cold.SlaveState = 2;
        else if (end == "sold") cold.SlaveOwner = W.Bandits;
        world.RunTicks(300);
        Assert.Equal(end == "freed" && caused ? "The squad released Esata the Stone Golem from its cage."
            : "Esata the Stone Golem is no longer in the squad's custody.", Told()[^1]);
        Assert.Equal(2, Told().Length);
        Assert.Empty(cases.AtlasRows());
    }

    [SkippableFact]
    public void Character_status_uses_only_verified_custody_from_its_own_snapshot()
    {
        var ui = typeof(UiRegistration);
        var hook = ui.GetMethod("AddCharacterStatusValue");
        if (hook is null) throw new SkipException("can't run here: hook is null");
        const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var hostType = ui.Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!;
        var host = Activator.CreateInstance(hostType, nonPublic: true)!;
        var registrationCtor = Assert.Single(ui.GetConstructors(members));
        UiRegistration Register(string id) => (UiRegistration)registrationCtor.Invoke([host, id,
            .. registrationCtor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        using var registration = Register("custody.test");
        new StatsUi().Register(registration);
        Assert.True((bool)hostType.GetProperty("HasCharacterStatusValues")!.GetValue(host)!);
        var ownHook = ui.GetMethod("AddCharacterStatus");
        var ownLookup = hostType.GetMethod("CharacterStatus");
        if (ownHook is not null)
            Assert.True((bool)hostType.GetProperty("HasCharacterStatuses")!.GetValue(host)!);

        var publisher = typeof(PrisonerCases).Assembly.GetType("LivingWasteland.MeitouMod.CustodyStatusPanel", throwOnError: true)!;
        var adapter = (Type)publisher.GetProperty("Adapter", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, []);
        using var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = true, MinPartitionSize = 1 },
            new Meitou.Simulation.OpenGroundWalkability((_, _) => 150),
            [new LwDeedsSystem([], data), cases, (ITickSystem)Activator.CreateInstance(adapter)!]);
        world.Player.Faction = W.Player;
        var captive = Arrest(world, PrisonerCases.WesternQueen, "Queen");
        var namesake = W.Spawn(world, "Queen", W.Bandits, Cell);
        var cage = Cage(world, "status-cage", captive);
        world.RunTicks(150);

        var contextType = hook.GetParameters()[0].ParameterType.GenericTypeArguments[0];
        var lookup = hostType.GetMethod("CharacterStatusValue")!;
        object Context(CharacterId actor, WorldSnapshot snapshot) => Activator.CreateInstance(contextType,
            [world.Snapshot.Characters.Single(ch => ch.Id == actor), snapshot, (Func<long>)(() => world.Tick), (Action<SimCommand>)(_ => { })])!;
        string? Status(CharacterId actor, WorldSnapshot snap) => lookup.Invoke(host, [Context(actor, snap)]) as string;
        object? OwnStatus(CharacterId actor, WorldSnapshot snap) => ownLookup?.Invoke(host, [Context(actor, snap)]);
        string? Part(object? status, string property) => status?.GetType().GetProperty(property)?.GetValue(status) as string;
        Assert.Equal("Held near Squin", Status(captive, world.Snapshot));
        Assert.Null(Status(namesake, world.Snapshot));
        Assert.Null(Status(captive, WorldSnapshot.Empty));
        if (ownHook is not null)
        {
            var shown = OwnStatus(captive, world.Snapshot);
            Assert.Equal("Squad custody", Part(shown, "Label"));
            Assert.Equal("Held near Squin", Part(shown, "Value"));
            Assert.Equal("Your squad is holding this prisoner in a cage.", Part(shown, "Tooltip"));
            Assert.Null(OwnStatus(namesake, world.Snapshot));
            Assert.Null(OwnStatus(captive, WorldSnapshot.Empty));
        }
        using (var competitor = Register("custody.competitor"))
        {
            var contextArg = System.Linq.Expressions.Expression.Parameter(contextType);
            var other = System.Linq.Expressions.Expression.Lambda(hook.GetParameters()[0].ParameterType,
                System.Linq.Expressions.Expression.Constant("Another mod"), contextArg).Compile();
            hook.Invoke(competitor, [other]);
            Assert.Equal("Held near Squin", Status(captive, world.Snapshot));
            Assert.Equal("Another mod", Status(namesake, world.Snapshot));
        }
        Assert.True(cases.TryHeld(world, PrisonerCases.WesternQueen, out var held));
        Assert.True(cases.ReserveRansom(held));
        world.RunTicks(1);
        Assert.Equal("Ransom reserved", Status(captive, world.Snapshot));
        if (ownHook is not null) Assert.Equal("Ransom reserved", Part(OwnStatus(captive, world.Snapshot), "Value"));

        cage.Occupant = CharacterId.None;
        world.Characters.Cold(captive.Slot)!.InSomething = HeldState.None;
        world.RunTicks(2);
        Assert.Null(Status(captive, world.Snapshot));
        Assert.Null(OwnStatus(captive, world.Snapshot));
    }

    [SkippableTheory]
    [InlineData("town", false)]
    [InlineData("town:fixture", false)]
    [InlineData("town:fixture", true)]
    public void A_cage_in_a_Fiefdom_town_is_outside_squad_custody(string mark, bool indoor)
    {
        if (typeof(PlayerTown).GetProperty("ModTags") is not { } tags) throw new SkipException("can't run here: typeof(PlayerTown).GetProperty('ModTags') is not { } tags");
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, []);
        using var world = W.World(new LwDeedsSystem([], data), cases);
        var city = world.Buildings.AddTown(Cell, W.Player, "Fiefdom");
        var markers = Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(city));
        markers["fiefdom"] = mark;
        var captive = Arrest(world, PrisonerCases.Esata, "Esata");
        string? parent = indoor ? "house" : null;
        if (parent is not null)
            world.Buildings.Add(new BuildSite { Id = parent, Record = "house", Position = Cell, Materials = [],
                Complete = true, Owner = W.Player, Town = city.Number });
        PrisonerDealsWorldTests.Hold(world, captive, town: indoor ? 0 : city.Number, position: Cell, parent: parent);
        world.RunTicks(150);
        Assert.Empty(cases.AtlasRows());
        Assert.False(cases.TryHeld(world, PrisonerCases.Esata, out _));

        markers["fiefdom"] = "off:fixture";
        world.RunTicks(150);
        Assert.Equal(PrisonerCases.Esata, Assert.Single(cases.AtlasRows()).Key);
        Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out _));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_prisoner_transfer_keeps_the_case_open_only_in_squad_custody(bool residentCarries)
    {
        if (typeof(Meitou.Simulation.Factions.Squad).GetProperty("ModTags") is not { } tags) throw new SkipException("can't run here: typeof(Meitou.Simulation.Factions.Squad).GetProperty('ModTags') is not { } tags");
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, []);
        using var world = W.World(new LwDeedsSystem([], data), cases);
        var residents = new Meitou.Simulation.Factions.Squad
            { Id = world.Squads.NextId(), TemplateId = "residents", Faction = W.Player };
        world.Squads.Add(residents);
        Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(residents))["fiefdom"] = "town";
        var resident = W.Spawn(world, "Resident", W.Player, Cell, squad: residents.Id);
        var leaf = W.Spawn(world, "Leaf", W.Player, Cell);
        var captive = Arrest(world, PrisonerCases.WesternQueen, "Queen");
        var cage = Cage(world, "owned", captive);
        world.RunTicks(150);
        Assert.True(cases.QueenEpisode > 0);

        cage.Occupant = CharacterId.None;
        var cold = world.Characters.Cold(captive.Slot)!;
        cold.InSomething = HeldState.None;
        cold.InWhat = null;
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(cold, residentCarries ? resident : leaf);
        world.RunTicks(150);

        Assert.Equal(!residentCarries, cases.QueenEpisode > 0);
    }

    // review of di: turning the cases on in an old save announced every captive as taken today
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Someone_caged_before_anyone_kept_track_is_no_news(bool nearby)
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        using var earlier = new MemoryStream();
        new PrisonerCases(data, Known).Write(earlier);                  // what a save holds that never had the setting on
        earlier.Position = 0;
        var cases = new PrisonerCases(data, Known);
        cases.Read(earlier);
        using var world = W.World(new LwSystem(null, null, data), new LwDeedsSystem([], data), new NewsSystem(data), cases);
        world.GameHours = 2400;
        var esata = Arrest(world, PrisonerCases.Esata, "Esata");
        world.Uniques.Captured(PrisonerCases.Esata, true);
        if (!nearby) world.RunTicks(300);                               // the squad comes home later
        Cage(world, "owned", esata);
        world.RunTicks(150);
        Assert.Empty(LwDeeds.For(world)!.Record.History);
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("Esata"));
        Assert.Contains("Held since before day 1", Assert.Single(cases.AtlasRows()).Page);

        // the next one is news again, and so is Esata taken a second time
        var second = Arrest(world, Known[0].Character, Known[0].Name);
        Cage(world, "owned-2", second);
        world.Fixtures.Release(world, esata);
        world.RunTicks(300);
        Cage(world, "owned-3", esata);
        world.GameHours += 7;
        world.RunTicks(300);
        Assert.Contains(LwDeeds.For(world)!.Record.History, h => h.Text == $"The squad took {Known[0].Name} alive.");
        Assert.Contains(LwDeeds.For(world)!.Record.History, h => h.Text == "The squad took Esata the Stone Golem alive.");
        Assert.DoesNotContain(LwDeeds.For(world)!.Record.History, h => h.Text.Contains("captured Esata"));   // told once, not twice
    }

    [Fact]
    public void A_captive_there_was_no_room_for_is_not_announced_weeks_later()
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, Known);
        using var world = W.World(new LwDeedsSystem([], data), new NewsSystem(data), cases);
        var people = Known.Select(c => Arrest(world, c.Character, c.Name)).ToArray();
        for (int i = 0; i < people.Length; i++) Cage(world, $"owned-{i}", people[i]);
        world.RunTicks(150);
        world.GameHours += 7;
        world.RunTicks(150);
        world.GameHours += 240;
        world.RunTicks(150);
        world.Fixtures.Release(world, people[0]);
        world.RunTicks(300);
        Assert.Contains(cases.AtlasRows(), r => r.Name == "Outlaw 4");
        Assert.DoesNotContain(LwDeeds.For(world)!.Record.History, h => h.Text == "The squad took Outlaw 4 alive.");
    }

    // review 2026-12-31: three leaders are told at a time, and the fourth never came into History at all
    [Fact]
    public void A_leader_there_was_no_room_for_is_still_in_History()
    {
        (LwMod.Settings.PrisonerCases, LwMod.Settings.FallenLeaderStories) = (true, true);
        string[] rulers = [PrisonerCases.Esata, "17225-Dialogue.mod", "57334-Newwworld.mod", "51751-Dialogue.mod"];
        var data = Data();
        using var world = W.World(new LwDeedsSystem([], data), new NewsSystem(data), new PrisonerCases(data, Known));
        for (int i = 0; i < rulers.Length; i++)
        {
            Cage(world, $"owned-{i}", Arrest(world, rulers[i], $"Ruler {i}"));
            world.RunTicks(150);
            world.GameHours += 1;
        }
        world.GameHours += 40;
        world.RunTicks(300);
        var told = LwDeeds.For(world)!.Record.History.Where(h => h.Text.StartsWith("The squad", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, told.Count);
        Assert.True(told.Count(h => h.Text.Contains("captured")) == 1, string.Join("|", told.Select(h => h.Text)));
    }

    // review 2026-12-31: the update turned the leaders' stories on for everybody, and a ruler caged weeks before was fresh news in their town
    [Fact]
    public void A_leader_told_before_their_stories_were_on_is_no_news_again()
    {
        (LwMod.Settings.PrisonerCases, LwMod.Settings.FallenLeaderStories) = (true, false);
        var data = Data();
        var news = new NewsSystem(data);
        using var world = W.World(new LwDeedsSystem([], data), news, new PrisonerCases(data, Known));
        Cage(world, "owned", Arrest(world, PrisonerCases.Esata, "Esata"));
        world.RunTicks(150);
        world.GameHours += 300;
        world.RunTicks(150);
        var board = (NewsBoard)typeof(NewsSystem).GetField("board", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(news)!;
        int before = board.Items.Count;
        LwMod.Settings.FallenLeaderStories = true;
        world.RunTicks(300);
        Assert.Equal(before, board.Items.Count);
        Assert.Contains("The squad captured", string.Join("|", LeaderStories.FactionLines(data, LwDeeds.For(world)!.Record, "Shek Kingdom")));
    }

    [Fact]
    public void A_captive_laid_down_by_the_cage_and_put_back_is_the_same_case()
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, []);
        using var world = W.World(new LwDeedsSystem([], data), new NewsSystem(data), cases);
        var esata = Arrest(world, PrisonerCases.Esata, "Esata");
        Cage(world, "owned", esata);
        world.RunTicks(150);
        Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out var before));
        world.Fixtures.Release(world, esata);
        typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Unconscious")!.SetValue(world.Characters.Cold(esata.Slot)!.Medical, true);
        world.RunTicks(450);
        Cage(world, "owned-2", esata);
        world.GameHours += 30;
        world.RunTicks(150);
        Assert.True(cases.TryHeld(world, PrisonerCases.Esata, out var after));
        Assert.Equal((before.Episode, before.Since), (after.Episode, after.Since));
        Assert.Single(LwDeeds.For(world)!.Record.History);

        world.Fixtures.Release(world, esata);                          // and one who gets up and walks is gone
        typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Unconscious")!.SetValue(world.Characters.Cold(esata.Slot)!.Medical, false);
        world.RunTicks(300);
        Assert.False(cases.TryHeld(world, PrisonerCases.Esata, out _));
        Assert.Empty(cases.AtlasRows());
    }

    [Fact]
    public void Genuine_leaders_have_first_claim_on_three_cases_and_a_cage_transfer_survives_reload()
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var first = new PrisonerCases(data, Known);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(deeds, new NewsSystem(data), first);
        var ordinary = Known.Select(c => Arrest(world, c.Character, c.Name)).ToArray();
        for (int i = 0; i < ordinary.Length; i++) Cage(world, $"owned-{i}", ordinary[i]);
        var esata = Arrest(world, PrisonerCases.Esata, "Esata");
        var imposter = Arrest(world, "t-esata-copy", "Esata the Stone Golem");
        Cage(world, "owned-imposter", imposter);
        Cage(world, "foreign-esata", esata, W.Bandits);
        world.RunTicks(150);
        Assert.Empty(first.AtlasRows());
        world.GameHours += 7;
        world.RunTicks(150);
        Assert.Equal(Known.Take(3).Select(c => c.Name), first.AtlasRows().Select(c => c.Name));
        Cage(world, "owned-esata", esata);
        world.RunTicks(150);
        Assert.Equal(new[] { "Esata the Stone Golem", "Outlaw 1", "Outlaw 2" }, first.AtlasRows().Select(c => c.Name));
        Assert.Single(LwDeeds.For(world)!.Record.History, h => h.Text == "The squad took Esata the Stone Golem alive.");
        Assert.DoesNotContain(world.Platoons.All, p => p is not null);

        using var dataSave = new MemoryStream();
        first.Write(dataSave);
        dataSave.Position = 0;
        var restored = new PrisonerCases(data, Known);
        restored.Read(dataSave);
        using var next = W.World(new LwDeedsSystem([], data), new NewsSystem(data), restored);
        next.GameHours = world.GameHours + 1;
        W.Spawn(next, "Leaf", W.Player, Cell);
        next.RunTicks(150);
        Assert.Empty(restored.AtlasRows()); // missing from the loaded area is not a release
        var reloaded = Arrest(next, PrisonerCases.Esata, "Esata");
        next.Characters.Cold(reloaded.Slot)!.InSomething = HeldState.Imprisoned;
        next.Characters.Cold(reloaded.Slot)!.InWhat = "new-cell";
        next.RunTicks(150);
        Assert.Empty(restored.AtlasRows());
        Cage(next, "new-cell", reloaded);
        next.RunTicks(150);
        Assert.Equal(PrisonerCases.Esata, Assert.Single(restored.AtlasRows()).Key);
        // Late news may reach town on reload when leader stories are enabled by the play-test profile.
        Assert.DoesNotContain(LwDeeds.For(next)!.Record.History, h => h.Text == "The squad took Esata the Stone Golem alive.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Execution_gossip_requires_a_confirmed_player_lethal_execution_and_survives_a_pending_save(bool execution)
    {
        LwMod.Settings.PrisonerCases = true;
        var data = Data();
        var cases = new PrisonerCases(data, []);
        using var world = W.World(new LwDeedsSystem([], data), cases);
        var keeper = W.Spawn(world, "Leaf", W.Player, Cell);
        var captive = Arrest(world, PrisonerCases.Esata, "Esata");
        Cage(world, "owned", captive);
        world.RunTicks(150);

        var medical = world.Characters.Cold(captive.Slot)!.Medical!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(medical, true);
        var hit = new CombatHit(world.Tick, execution ? CombatHitSource.Execution : CombatHitSource.Melee, keeper, captive,
            0, 0, 0, default, default, Cell, default, 0, -1, false, true, true, true);
        if (PrisonerCases.BuildDeathWatch() is { } adapter)
        {
            var report = adapter.GetMethod("Died")!;
            var payload = report.GetParameters()[1].ParameterType.GetElementType()!;
            var site = Enum.Parse(payload.GetProperty("Site")!.PropertyType, execution ? "Execution" : "Melee");
            var cause = Enum.Parse(payload.GetProperty("Cause")!.PropertyType, "None");
            report.Invoke(Activator.CreateInstance(adapter)!, [world,
                Activator.CreateInstance(payload, world.Tick, captive, PrisonerCases.Esata, W.Bandits, -1, cause, site, keeper, W.Player)]);
        }
        else cases.HitResolved(world, hit);

        using var save = new MemoryStream();
        cases.Write(save);
        save.Position = 0;
        var reloaded = new PrisonerCases(data, []);
        reloaded.Read(save);
        using var next = W.World(new LwDeedsSystem([], data), new NewsSystem(data), reloaded);
        next.GameHours = world.GameHours + 1;
        Arrest(next, PrisonerCases.Esata, "Esata");
        next.Uniques.Find(PrisonerCases.Esata)!.State = Meitou.Simulation.Factions.UniqueState.Dead;
        next.RunTicks(300);
        Assert.Empty(reloaded.AtlasRows());
        var lines = LwDeeds.For(next)!.Record.History.Select(h => h.Text);
        Assert.Single(lines, line => line == (execution
            ? "The squad executed Esata the Stone Golem in custody."
            : "The custody case closed when Esata the Stone Golem died."));
        Assert.DoesNotContain(next.Platoons.All, p => p is not null);
    }
}
