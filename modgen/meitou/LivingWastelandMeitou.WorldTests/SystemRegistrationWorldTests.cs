using System.Reflection;
using System.Runtime.Loader;
using LivingWasteland.MeitouMod;
using Meitou.Content;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

[Collection("settings")]
public sealed class SystemRegistrationWorldTests
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const int ContractGiver = 19421;
    const int Mourn = 27910;
    const int SquadNear = 27918;
    const int VoicesAfterBattle = 27928, VoicesPatching = 27929;
    const int Night = 27921;
    const int Said = 27922;
    static IReadOnlyDictionary<int, DialogueEffectHandler> LastEffects = new Dictionary<int, DialogueEffectHandler>();
    static readonly string[] Common =
    [
        "lw-atlas", "lw-cage-beast", "lw-camps", "lw-children", "lw-deeds", "lw-hunters", "lw-keepsakes", "lw-news",
        "lw-prisoner-cases", "lw-raids", "lw-rivals", "lw-road-parties", "lw-state", "lw-thefts", "lw-voices"
    ];
    static readonly string[] Modern =
    [
        "lw-aid-use", "lw-couriers", "lw-death-notices", "lw-hive-envoys", "lw-lifecycle-held", "lw-lifecycle-knockout", "lw-lifecycle-limb",
        "lw-lifecycle-recruit", "lw-lifecycle-removed", "lw-neck-meshes", "lw-outpost-memories", "lw-platoon-fates", "lw-prisoner-deaths", "lw-prisoner-escorts",
        "lw-prisoner-recovery", "lw-recovery-clues", "lw-relations", "lw-reputation", "lw-reputation-price", "lw-theft-watch",
        "lw-town-switch", "lw-wall-construction", "lw-world-ready"
    ];

    // Register through the real entry point, without changing the helpers' process-wide state in other fixtures.
    sealed class RegistrationContext(string helperPath) : AssemblyLoadContext(isCollectible: false)
    {
        internal IMod Create()
        {
            var entry = LoadFromAssemblyPath(helperPath).GetType(typeof(LwMod).FullName!, throwOnError: true)!;
            return (IMod)Activator.CreateInstance(entry)!;
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_release_client_registers_and_creates_every_expected_twr_system(bool shipped)
    {
        var helper = shipped ? Environment.GetEnvironmentVariable("TWR_SHIPPED_HELPER_DLL") : typeof(LwMod).Assembly.Location;
        if (string.IsNullOrWhiteSpace(helper)) throw new SkipException("A standalone test run has no release artefact.");
        using var world = StartWorld(Path.GetFullPath(helper), out var conditions);
        var names = world.Systems.Select(SimulationExtensions.FactoryOf).OfType<SystemFactory>().Select(f => f.Name).ToArray();
        var version = typeof(World).Assembly.GetName().Version!;
        var expected = version is { Major: 0, Minor: >= 23 } ? Common.Concat(Modern).ToArray() : Common;
        if (typeof(World).Assembly.GetType("Meitou.Simulation.ISnapshotSource") is not null &&
            (typeof(Meitou.Game.Ui.UiRegistration).GetMethod("AddCharacterStatusValue") is not null ||
             typeof(Meitou.Game.Ui.UiRegistration).GetMethod("AddCharacterStatus") is not null))
            expected = [..expected, "lw-custody-status"];
        if (version >= new Version(0, 26) && typeof(World).Assembly.GetType("Meitou.Simulation.Locks.IBedFilter") is not null &&
            typeof(Meitou.Game.Ui.UiRegistration).GetMethod("AddBuildingActions") is not null)
            expected = [..expected, "lw-guest-beds", "lw-guest-bed-filter"];
        // a hunting rival skips off-screen fights where the engine asks mods about them (Rivals.Road.cs)
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Population.IOffscreenFightRule") is not null)
            expected = [..expected, "lw-rival-road"];
        // Meitou 0.28.0 (API 9): the record window's networked extras (NetBridge, roadmap 2.91)
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Network.ISnapshotExtraCodec`1") is not null)
            expected = [..expected, "lw-net-record", "lw-net-atlas", "lw-net-settings", "lw-net-notices", "lw-net-panels", "lw-net-map", "lw-net-news"];
        // Meitou 0.26.3 (VlcekM/MeitouClient#1989, #1987)
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Crime.IBountyPaymentObserver") is not null)
            expected = [..expected, "lw-lifecycle-bountypaid"];
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Population.IRaidObserver") is not null)
            expected = [..expected, "lw-lifecycle-raidended"];
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Carrying.ICarryObserver") is not null)
            expected = [..expected, "lw-lifecycle-carry"];
        var missing = expected.Except(names, StringComparer.Ordinal);
        var extra = version is { Major: 0, Minor: 17 or >= 23 } ? names.Except(expected, StringComparer.Ordinal) : [];
        Assert.True(!missing.Any() && !extra.Any() && names.Distinct().Count() == names.Length,
            $"Meitou {version}. Missing: {string.Join(", ", missing)}. Unexpected: {string.Join(", ", extra)}. Actual: {string.Join(", ", names.Order())}.");
        var state = Assert.Single(world.Systems, system => SimulationExtensions.FactoryOf(system)?.Name == "lw-state");
        state.Inputs(world, []);
        var features = state.GetType().Assembly.GetType("LivingWasteland.MeitouMod.ActiveFeatures")!;
        var lines = (string[])features.GetMethod("Lines", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [])!;
        Assert.Contains("Squad Record, titles and History · On", lines);

        // Exercise a registered dialogue condition using the speaker's data record, not their display name.
        var vagrant = W.Spawn(world, "Fixture speaker one", W.Bandits, default);
        var townsperson = W.Spawn(world, "Fixture speaker two", W.Bandits, default);
        var player = W.Spawn(world, "Leaf", W.Player, default);
        var check = new DialogueCondition(ContractGiver, 0, 0, 1);
        Assert.True(conditions.TryGetValue(ContractGiver, out var giver));
        Assert.False(giver(new DialogueCheck(world, vagrant, player, check)));
        Assert.True(giver(new DialogueCheck(world, townsperson, player, check)));
    }

    // SWEEP.md: these conditions could all have gone missing and every world test still passed
    [Fact]
    public void Outlaw_and_war_talk_answers_through_the_registered_conditions()
    {
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions, withTown: true);
        var speaker = W.Spawn(world, "Speaker", W.Bandits, default);
        W.Spawn(world, "Leaf", W.Player, default);
        world.RunTicks(3);
        bool Holds(int code, int value) => conditions[code](new DialogueCheck(world, speaker, speaker, new DialogueCondition(code, 0, 0, value)));

        Assert.Single(Enumerable.Range(0, 6), doing => Holds(21000, doing));       // an outlaw is always up to exactly one thing

        Assert.False(Holds(22000, 1));
        Assert.False(Holds(24000, 1));
        var news = Assert.Single(world.Systems, s => SimulationExtensions.FactoryOf(s)?.Name == "lw-news");
        news.GetType().GetMethod("Report", Instance)!.Invoke(news, ["siege-began", "Stack", "The Holy Nation", "", 60, "test"]);
        world.RunTicks(700);
        Assert.True(Holds(22000, 1));
        Assert.True(Holds(24000, 1));
    }

    // SWEEP.md: every fog nest has a Fog Prince, so Meitou keeps no state for one in a cage and the paid job never took a live one
    [Fact]
    public void One_of_many_counts_as_held_while_in_the_squads_own_cage()
    {
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        var speaker = W.Spawn(world, "Speaker", W.Bandits, default);
        var prince = W.Spawn(world, "Fog Prince", W.Bandits, default);
        world.RunTicks(3);
        bool Held(int value = 1) => conditions[25800](new DialogueCheck(world, speaker, speaker, new DialogueCondition(25800, 0, 0, value)));
        Assert.False(Held());
        Assert.True(Held(0));

        var cage = PrisonerDealsWorldTests.Hold(world, prince);
        world.RunTicks(90);
        Assert.True(Held());
        cage.Owner = W.Bandits;            // somebody else's cage
        world.RunTicks(90);
        Assert.False(Held());
        cage.Owner = W.Player;
        world.Characters.Cold(prince.Slot)!.Medical!.Kill();
        world.RunTicks(90);
        Assert.False(Held());
    }

    [Fact]
    public void Optional_title_awards_and_tavern_tales_require_the_companion_record()
    {
        foreach (bool included in new[] { false, true })
        {
            using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions, included);
            world.RunTicks(2);
            var helper = Assert.Single(world.Systems, s => SimulationExtensions.FactoryOf(s)?.Name == "lw-deeds").GetType().Assembly;
            var deeds = helper.GetType(typeof(LwDeeds).FullName!)!.GetMethod("For")!.Invoke(null, [world])!;
            var record = deeds.GetType().GetProperty("Record")!.GetValue(deeds)!;
            var kill = record.GetType().GetMethod("Kill")!;
            for (int i = 0; i < 4; i++)
                kill.Invoke(record, ["Leaf", "Debt Collectors", false, null]);
            kill.Invoke(record, ["Leaf", "Dust Bandits", false, null]);
            var actor = W.Spawn(world, "Leaf", W.Player, default);
            const int tale = 29700;
            var known = new DialogueCheck(world, actor, actor, new DialogueCondition(tale, 0, 0, 1));
            Assert.False(conditions[tale](known));

            kill.Invoke(record, ["Leaf", "Debt Collectors", false, null]);
            Assert.Equal(included, conditions[tale](known));
        }
    }

    [SkippableFact]
    public void Victory_lines_require_a_nearby_squadmate()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        var speaker = W.Spawn(world, "Leaf", W.Player, default);
        SquadMembershipWorldTests.Resident(world);
        world.RunTicks(1);
        var moreThanZero = new DialogueCondition(SquadNear, CompareBy: 2, Who: 0, Value: 0);

        Assert.False(conditions[SquadNear](new DialogueCheck(world, speaker, speaker, moreThanZero)));

        W.Spawn(world, "Bud", W.Player, default);
        world.RunTicks(1);
        Assert.True(conditions[SquadNear](new DialogueCheck(world, speaker, speaker, moreThanZero)));
    }

    [Fact]
    public void Squad_lines_after_a_fight_and_at_first_aid_stand_down_while_Living_Voices_voices_them()
    {
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        var speaker = W.Spawn(world, "Leaf", W.Player, default);
        world.RunTicks(1);
        var notCovered = new DialogueCondition(VoicesAfterBattle, 0, 0, 0);
        var patchingNotCovered = new DialogueCondition(VoicesPatching, 0, 0, 0);
        bool Ask(int code, DialogueCondition c) => conditions[code](new DialogueCheck(world, speaker, speaker, c));

        // no Living Voices in this world yet: TWR's lines play
        Assert.True(Ask(VoicesAfterBattle, notCovered));
        using (new LivingVoicesWorldTests.Fake(world))
        {
            LivingVoicesWorldTests.Fake.Topics = ["AfterBattle"];
            Assert.False(Ask(VoicesAfterBattle, notCovered));
            Assert.True(Ask(VoicesPatching, patchingNotCovered));
            LivingVoicesWorldTests.Fake.Topics = ["AfterBattle", "PatchingUp"];
            Assert.False(Ask(VoicesPatching, patchingNotCovered));
            LivingVoicesWorldTests.Fake.IsActive = false;   // loaded but not running in this world
            Assert.True(Ask(VoicesAfterBattle, notCovered));
        }
    }

    [Fact]
    public void Night_lines_wait_for_night_on_the_game_clock()
    {
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        var speaker = W.Spawn(world, "Leaf", W.Player, default);
        world.RunTicks(1);
        var night = new DialogueCondition(Night, 0, 0, 1);

        world.GameHours = 10 * 24 + 12;   // noon
        Assert.False(conditions[Night](new DialogueCheck(world, speaker, speaker, night)));
        world.GameHours = 11 * 24;        // midnight
        Assert.True(conditions[Night](new DialogueCheck(world, speaker, speaker, night)));
        world.GameHours = 11 * 24 + 6;    // after sunrise
        Assert.False(conditions[Night](new DialogueCheck(world, speaker, speaker, night)));
    }

    [Fact]
    public void Our_conversations_are_logged_by_root_speaker_and_listener()
    {
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out _);
        var speaker = W.Spawn(world, "Barman", W.Bandits, default);
        var listener = W.Spawn(world, "Leaf", W.Player, default);
        world.RunTicks(1);
        var said = new List<string>();
        // the helper runs in its own load context here: set the log of that copy
        var handler = LastEffects[Said];
        var logField = handler.Method.DeclaringType!.Assembly.GetType("LivingWasteland.MeitouMod.LwMod")!
            .GetField("Log", BindingFlags.Static | BindingFlags.NonPublic)!;
        var log = logField.GetValue(null);
        logField.SetValue(null, (Action<string>)said.Add);
        try { handler(new DialogueAct(world, speaker, listener, new DialogueEffect(Said, 0))); }
        finally { logField.SetValue(null, log); }

        string line = Assert.Single(said, l => l.StartsWith("said ", StringComparison.Ordinal));
        Assert.StartsWith("said lw_fixture_talk by Barman to ", line);
    }

    // The test bench: a Southern Hive drone said a Hive Prince's line, as the game takes a race limit as the whole race group.
    [SkippableFact]
    public void A_line_for_a_prince_is_not_a_drones()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        CharacterId speaker = W.Spawn(world, "Leaf", W.Bandits, default), prince = W.Spawn(world, "Prince", W.Player, default),
            drone = W.Spawn(world, "Drone", W.Bandits, default);
        const int Greenlander = 27935, Prince = 27937, Drone = 27938;
        void Is(CharacterId who, string race) => typeof(CharacterCold).GetProperty(nameof(CharacterCold.Race))!
            .SetValue(world.Characters.Cold(who.Slot), new Meitou.Data.Gameplay.Bodies.RaceData { StringId = race, Name = race });
        Is(prince, "Hive Prince South Hive");
        Is(drone, "Hive Soldier Drone South Hive");
        Is(speaker, "Scorchlander");
        bool Fits(int code, CharacterId who) => conditions[code](new DialogueCheck(world, speaker, who, new DialogueCondition(code, 0, 1, 1)));

        Assert.True(Fits(Prince, prince));
        Assert.False(Fits(Prince, drone));
        Assert.True(Fits(Drone, drone));
        Assert.False(Fits(Greenlander, speaker));
    }

    [SkippableFact]
    public void Mourning_lines_require_a_fallen_squadmate()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = StartWorld(typeof(LwMod).Assembly.Location, out var conditions);
        var speaker = W.Spawn(world, "Leaf", W.Player, default);
        var resident = SquadMembershipWorldTests.Resident(world);
        var fallenSquadmate = W.Spawn(world, "Bud", W.Player, default);
        var medical = world.Characters.Cold(resident.Slot)!.Medical!;
        var dead = medical.GetType().GetProperty("Dead")!;
        dead.SetValue(medical, true);
        dead.SetValue(world.Characters.Cold(fallenSquadmate.Slot)!.Medical, true);
        var mourn = new DialogueCondition(Mourn, 0, 0, 1);

        Assert.False(conditions[Mourn](new DialogueCheck(world, speaker, resident, mourn)));
        Assert.True(conditions[Mourn](new DialogueCheck(world, speaker, fallenSquadmate, mourn)));

        // the test bench: somebody carrying a dead friend home mourned them every half hour, 62 times in a day and a half
        CharacterId second = W.Spawn(world, "Wick", W.Player, default), third = W.Spawn(world, "Moss", W.Player, default),
            fourth = W.Spawn(world, "Tam", W.Player, default);
        bool May(CharacterId who) => conditions[Mourn](new DialogueCheck(world, who, fallenSquadmate, mourn));
        void Said(CharacterId who) => LastEffects[Mourn](new DialogueAct(world, who, fallenSquadmate, new DialogueEffect(Mourn, 1)));
        Said(speaker);
        Assert.False(May(speaker));
        Assert.True(May(second));
        Said(second);
        Said(third);
        Assert.False(May(fourth));                              // three have spoken over them
        world.GameHours += Mourning.Hours;
        Assert.True(May(speaker));
    }

    [Fact]
    public void The_active_page_distinguishes_disabled_available_and_missing_features()
    {
        var settings = new LwSettings { OutpostCouriers = true, RememberOutposts = true, OtherModsNews = true };
        var systems = Common.ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Outpost couriers · Warning: needs a newer Meitou for platoon dispatch",
            ActiveFeatures.Describe(systems, settings, early: true));
        Assert.Contains("Outpost couriers · Warning: unavailable on this Meitou, missing platoon dispatch",
            ActiveFeatures.Describe(systems, settings, early: false));
        systems.Add("lw-couriers");
        Assert.Contains("Outpost couriers · On", ActiveFeatures.Describe(systems, settings, early: false));
        settings.RememberOutposts = false;
        Assert.Contains("Outpost couriers · Off in Settings",
            ActiveFeatures.Describe(systems, settings, early: false));
        settings.RememberOutposts = true;
        settings.OtherModsNews = false;
        Assert.Contains("Outpost couriers · Off, turn on Outpost stories and News of the world", ActiveFeatures.Describe(systems, settings, early: false));
        Assert.Contains("active", (string[])typeof(StatsUi).GetField("TabArgs", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!);
    }

    // Each copy of the helper would hook DialogueSystem.Line when it draws the record, and Harmony finds a hook by its module's id, the same in
    // every copy: whichever loaded first gets them all, and HeardLatelyWorldTests' own never runs. The game loads a mod once.
    static void KeepOffTheRenderedLine()
    {
        foreach (var copy in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (AssemblyLoadContext.GetLoadContext(copy) is not RegistrationContext) continue;
            copy.GetType(typeof(HeardLately).FullName!)?.GetField("attempted", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
        }
    }

    static World StartWorld(string helperPath, out IReadOnlyDictionary<int, DialogueConditionHandler> conditions,
        bool includeCompanion = false, bool withTown = false)
    {
        var folder = Directory.CreateTempSubdirectory("twr-registration-");
        try
        {
            // Exercise the same data-gated registrations as a full TWR installation, without any game files.
            File.WriteAllText(Path.Combine(folder.FullName, "lw_codes.json"), """
                {
                  "RaceKinds": [
                    { "Code": 27935, "Only": ["Greenlander"], "Others": ["Scorchlander"] },
                    { "Code": 27937, "Only": ["Hive Prince", "Hive Prince South Hive"], "Others": ["Hive Worker Drone", "Hive Soldier Drone South Hive"] },
                    { "Code": 27938, "Only": ["Hive Worker Drone", "Hive Soldier Drone South Hive"], "Others": ["Hive Prince", "Hive Prince South Hive"] }],
                  "variables": [], "takeItems": [], "build": "fixture",
                  "outlaws": [{ "code": 21000, "index": 0, "name": "Fixture outlaw" }],
                  "wars": [{ "code": 22000, "faction": "The Holy Nation", "player": false }],
                  "warTowns": { "factions": ["The Holy Nation"], "towns": [{ "code": 24000, "town": "Stack" }] },
                  "namedKills": [{ "name": "Fog Prince", "killed": 25000, "days": 25500 }],
                  "namedHeld": [{ "code": 25800, "item": "Fog Prince" }],
                  "night": 27921, "said": { "code": 27922, "roots": ["lw_fixture_talk"] },
                  "camps": [{ "index": 0, "name": "Fixture outlaw", "character": "camp-leader", "squad": "camp-squad", "biomes": [] }],
                  "atlas": {}, "hunters": { "squad": "hunt-fixture" },
                  "notoriety": { "titles": [
                    { "id": "baddebt", "name": "the Bad Debt", "scope": "member", "stat": "kills", "at": 5,
                      "faction": "Debt Collectors", "requiredRecord": "rent-fixture", "code": 19200, "tale": 29700 }
                  ], "heatCondition": 19100, "heatEffect": 19101 },
                  "temperaments": { "once": 19400, "mark": 19401, "despised": 19402, "giver": 19421 },
                  "memorials": { "mourn": 27910, "lossDays": 27911, "lossTown": 27912, "feud": 27913, "squadNear": 27918,
                    "voicesAfterBattle": 27928, "voicesPatching": 27929 },
                  "raids": [ { "name": "Fixture", "squad": "raid-fixture", "target": "Fixture", "state": 19102, "town": 19103 } ],
                  "trophies": { "keepsake": "neck-fixture", "keepsakes": ["neck-fixture"] }
                }
                """);
            File.WriteAllText(Path.Combine(folder.FullName, "lw_neck_meshes.json"), "[]");
            var records = new List<FcsRecord>
            {
                W.Rec("r-Fixture speaker one", FcsRecordType.Character, "Starving Vagrant"),
                W.Rec("r-Fixture speaker two", FcsRecordType.Character, "Town Trader"),
            };
            records.Add(W.Rec("r-Fog Prince", FcsRecordType.Character, "Fog Prince"));
            var town = W.Rec("town-stack", FcsRecordType.Town, "Stack");
            town.References["faction"] = [new FcsReference("hn", 0, 0, 0)];
            if (withTown) records.AddRange([town, W.Rec("hn", FcsRecordType.Faction, "The Holy Nation")]);
            if (includeCompanion) records.Add(W.Rec("rent-fixture", FcsRecordType.Faction, "Debt Collectors"));
            var data = W.Data(records, withTown ? [new TownPlacement("i-stack", "town-stack", new(10000, 150, 10000), null)] : null);
            var pending = Register(helperPath, folder.FullName, data);
            conditions = (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType().GetProperty("Conditions", Instance)!.GetValue(pending)!;
            LastEffects = (IReadOnlyDictionary<int, DialogueEffectHandler>)pending.GetType().GetProperty("Effects", Instance)!.GetValue(pending)!;
            var factories = (IEnumerable<SystemFactory>)pending.GetType().GetProperty("Systems", Instance)!.GetValue(pending)!;
            // Use the real engine build context with the native population system. A physics/rendering
            // installation is unnecessary here. Match the engine's behaviour of leaving out null factories.
            var pop = new PopulationSystem(data);
            var build = new SystemBuildContext(data, [pop]);
            var made = typeof(SimulationExtensions).GetMethod("Made", BindingFlags.Static | BindingFlags.NonPublic)!;
            var systems = new List<ITickSystem>();
            foreach (var factory in factories)
                if (factory.Create(build) is { } system)
                {
                    made.Invoke(null, [system, factory]);
                    systems.Add(system);
                }
            return W.World([.. systems]);
        }
        finally { folder.Delete(recursive: true); }
    }

    internal static object Register(string helperPath, string folder, PopulationData data)
    {
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(Instance));
        var args = ctor.GetParameters();
        var info = new ModInfo("LivingWasteland", Path.Combine(folder, "LivingWasteland.mod"), default);
        var manifest = new CodeModManifest("LivingWastelandMeitou", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(Instance)).Invoke([info, manifest]);
        var registry = Activator.CreateInstance(args[1].ParameterType, nonPublic: true);
        var context = W.NewContext(ctor, mod, registry, data.Db, data, (Func<World?>)(() => null), null);

        new RegistrationContext(helperPath).Create().Initialize(context);
        KeepOffTheRenderedLine();
        return typeof(ModContext).GetProperty("Pending", Instance)!.GetValue(context)!;
    }
}
