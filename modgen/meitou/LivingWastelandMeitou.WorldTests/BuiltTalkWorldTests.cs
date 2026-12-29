using System.Numerics;
using System.Reflection;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Modding;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Population;
using Xunit;
using Xunit.Abstractions;

// The private masters are only needed for this opt-in release check.
[Collection("settings")]
public sealed class BuiltTalkWorldTests(ITestOutputHelper output)
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const string Suffix = "-LivingWasteland.mod";

    [SkippableFact]
    public void Squad_acid_rain_warning_has_a_two_hour_root_cooldown()
    {
        var db = LoadFixture(out _);
        if (db is null) throw new SkipException("can't run here: db is null");
        var root = db.OfType((FcsRecordType)18).Single(r => r.Name == "sq_acid_rain_squad");
        var data = PopulationData.Create(db, []);
        Assert.Equal(2f, data.Dialogue.Node(root.StringId)!.CooldownHours);
    }

    // roadmap 2.140: a player's log listed 15 of our own records as "game data problems"
    [SkippableFact]
    public void Meitou_finds_no_problem_with_our_records()
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        var ours = db.Issues.Where(i => i.File == "LivingWasteland.mod").Select(i => $"{i.Kind}: {i.StringId} {i.Message}").ToArray();
        output.WriteLine($"{db.Issues.Count} issues in all, {ours.Length} ours");
        Assert.True(ours.Length == 0, string.Join("\n", ours.Take(20)));

        var twice = FcsReader.ReadFile(Path.Combine(folder, "LivingWasteland.mod")).Records
            .GroupBy(r => r.StringId).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        Assert.True(twice.Length == 0, "listed twice: " + string.Join(", ", twice.Take(20)));
    }

    // roadmap 1.41: the speaker's faction measured against itself is always 100
    [SkippableFact]
    public void No_built_line_measures_the_speakers_faction_against_itself()
    {
        var db = LoadFixture(out _);
        if (db is null) throw new SkipException("can't run here: db is null");
        var bad = db.OfType(FcsRecordType.DialogAction).Where(r => r.StringId.EndsWith(Suffix, StringComparison.Ordinal)
            && r.GetInt("condition name") is 1 or 24 or 25 && r.GetInt("who") == 0 && r.StringId.EndsWith(Suffix, StringComparison.Ordinal))
            .Select(r => r.StringId).ToArray();
        Assert.True(bad.Length == 0, string.Join(", ", bad.Take(20)));
    }

    // roadmap 2.141: after 0.43.3 Meitou asks everyone in sight whether they'd talk; a line that claims the talk pacer's turn when it is only
    // asked would silence the town
    [SkippableFact]
    public void Talk_To_never_carries_the_talk_pacer()
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        using var codes = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        int pacer = codes.RootElement.GetProperty("talk").GetProperty("code").GetInt32();
        var data = PopulationData.Create(db, []);
        var roots = db.OfType((FcsRecordType)18).Concat(db.OfType(FcsRecordType.DialoguePackage)).SelectMany(r => r.GetReferences("dialogs"))
            .Where(r => r.Values.Value0 == DialogueEvents.PlayerTalkToMe).Select(r => r.TargetStringId).ToHashSet();
        Assert.True(roots.Count > 500, $"only {roots.Count} Talk To dialogues found");
        var seen = new HashSet<DialogueNode>();
        bool Paces(DialogueNode n) => seen.Add(n) && (n.Conditions.Any(c => c.Condition == pacer) || n.Children.Any(Paces));
        Assert.Empty(roots.Select(data.Dialogue.Node).OfType<DialogueNode>().Where(Paces).Select(n => n.StringId));
    }

    [SkippableFact]
    public void Built_standing_checks_read_the_travellers_faction()
    {
        var db = LoadFixture(out _);
        if (db is null) throw new SkipException("can't run here: db is null");
        (string Root, string Faction, int Passes, int Fails)[] probes =
        [
            ("bl_hn_cold", "1083-gamedata.base", 9, 10),
            ("bl_hn_warm", "1083-gamedata.base", 10, 9),
            ("bl_shek_cold", "11624-Dialogue (10).mod", 9, 10),
            ("bl_shek_warm", "11624-Dialogue (10).mod", 10, 9),
            ("bl_uc_cold", "defaultEmpireFactionSID", 9, 10),
            ("bl_uc_warm", "defaultEmpireFactionSID", 10, 9),
            ("bl_tg_cold", "1088-gamedata.base", 9, 10),
            ("bl_tg_warm", "1088-gamedata.base", 10, 9),
            ("bl_ft_cold", "1229-gamedata.base", 9, 10),
            ("bl_ft_warm", "1229-gamedata.base", 10, 9),
            ("bl_nm_cold", "42097-rebirth.mod", 9, 10),
            ("bl_nm_warm", "42097-rebirth.mod", 10, 9),
            ("bl_th_cold", "1233-gamedata.base", 9, 10),
            ("bl_th_warm", "1233-gamedata.base", 10, 9),
            ("bl_mc_cold", "50358-rebirth.mod", 9, 10),
            ("bl_mc_warm", "50358-rebirth.mod", 10, 9),
            ("bl_as_cold", "58229-Dialogue.mod", 9, 10),
            ("bl_as_warm", "58229-Dialogue.mod", 10, 9),
            ("bl_sl_cold", "1084-gamedata.base", 9, 10),
            ("bl_sl_warm", "1084-gamedata.base", 10, 9),
            ("bl_hv_cold", "18000-gamedata.base", 9, 10),
            ("bl_hv_warm", "18000-gamedata.base", 10, 9),
            ("bl_hv_cold", "56777-Dialogue.mod", 9, 10),
            ("bl_hv_warm", "56777-Dialogue.mod", 10, 9),
            ("bl_sk_cold", "42088-rebirth.mod", 9, 10),
            ("bl_sk_warm", "42088-rebirth.mod", 10, 9),
            ("bl_mg_cold", "1214-gamedata.base", 9, 10),
            ("bl_mg_warm", "1214-gamedata.base", 10, 9),
            ("bl_mg_cold", "1171-gamedata.base", 9, 10),
            ("bl_mg_warm", "1171-gamedata.base", 10, 9),
            ("bl_dr_cold", "51707-rebirth.mod", 9, 10),
            ("bl_dr_warm", "51707-rebirth.mod", 10, 9),
            ("bl_dr_cold", "96156-rebirth.mod", 9, 10),
            ("bl_dr_warm", "96156-rebirth.mod", 10, 9),
            ("bl_fr_cold", "51646-Dialogue.mod", 9, 10),
            ("bl_fr_warm", "51646-Dialogue.mod", 10, 9),
            ("bl_fr_cold", "54297-rebirth.mod", 9, 10),
            ("bl_fr_warm", "54297-rebirth.mod", 10, 9),
            ("bl_bn_cold", "18007-rebirth.mod", 9, 10),
            ("bl_bn_warm", "18007-rebirth.mod", 10, 9),
            ("bl_tg_permit_visit", "1088-gamedata.base", 9, 10),
            ("bl_sl_hunter", "55101-rebirth.mod", 9, 10),
            ("bl_sl_hunter", "54587-rebirth.mod", 9, 10),
            ("bl_bh_neut", "14508-gamedata.base", 9, 10),
            ("bl_dr_join", "51707-rebirth.mod", 0, -1),
            ("bl_dr_join", "96156-rebirth.mod", 0, -1),
            ("bl_uc_illegal_hostile", "defaultEmpireFactionSID", -21, -20),
            ("bl_uc_illegal_mid", "defaultEmpireFactionSID", -20, -21),
            ("bl_uc_illegal_mid", "defaultEmpireFactionSID", 39, 40),
            ("bl_uc_illegal_ally", "defaultEmpireFactionSID", 40, 39),
        ];
        foreach (var (root, faction, passes, fails) in probes)
            CheckStanding(db, root, faction, passes, fails);
    }

    static void CheckStanding(GameDatabase db, string rootName, string factionRecord, int passes, int fails)
    {
        var data = PopulationData.Create(db, []);
        var root = db.OfType((FcsRecordType)18).Single(r => r.Name == rootName);
        var conditions = data.Dialogue.Node(root.StringId)!.Conditions.Where(c => c.Condition == 1).ToArray();
        Assert.NotEmpty(conditions);
        int faction = data.FactionIndex(factionRecord);
        Assert.True(faction >= 0 && faction != data.PlayerFaction);

        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        world.Player.Faction = data.PlayerFaction;
        var traveller = W.Spawn(world, "Traveller", data.PlayerFaction, Vector3.Zero);
        var speaker = W.Spawn(world, "Speaker", faction, Vector3.UnitX);
        world.RunTicks(2);

        var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        var state = Activator.CreateInstance(conversation, nonPublic: true)!;
        conversation.GetField("Npc", Instance)!.SetValue(state, speaker);
        conversation.GetField("Player", Instance)!.SetValue(state, traveller);
        var check = typeof(DialogueSystem).GetMethod("Condition", Instance)!;
        var speakerCold = world.Characters.Cold(speaker.Slot)!;

        bool MeetsStanding(int standing)
        {
            data.Relations.Set(faction, data.PlayerFaction, standing);
            return conditions.All(c => check.Invoke(talk, [world, state, c, speaker, speakerCold, traveller]) is true);
        }

        Assert.True(MeetsStanding(passes), $"{rootName} should pass at {passes}.");
        Assert.False(MeetsStanding(fails), $"{rootName} should fail at {fails}.");
    }

    // heard in a player's log (Meitou #4353): a guard told a slave the light had set them free, and bandits a squad without a pack that theirs looked heavy
    [SkippableFact]
    public void Release_and_pack_lines_fit_who_hears_them()
    {
        var db = LoadFixture(out _);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        world.Player.Faction = data.PlayerFaction;
        var traveller = W.Spawn(world, "Traveller", data.PlayerFaction, Vector3.Zero);
        var speaker = W.Spawn(world, "Speaker", data.Factions.Select((f, index) => (f, index)).First(p => p.f.Name == "Dust Bandits").index, Vector3.UnitX);
        world.RunTicks(2);
        var (speakerCold, cold) = (world.Characters.Cold(speaker.Slot)!, world.Characters.Cold(traveller.Slot)!);
        var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        var state = Activator.CreateInstance(conversation, nonPublic: true)!;
        conversation.GetField("Npc", Instance)!.SetValue(state, speaker);
        conversation.GetField("Player", Instance)!.SetValue(state, traveller);
        var check = typeof(DialogueSystem).GetMethod("Condition", Instance)!;
        bool Passes(DialogueNode node, int condition) =>
            node.Conditions.Where(c => c.Condition == condition).All(c => check.Invoke(talk, [world, state, c, speaker, speakerCold, traveller]) is true);

        const int IsSlave = 59, Backpacks = 37;
        var released = db.OfType((FcsRecordType)18).Where(r => r.Name.StartsWith("pc_free_", StringComparison.Ordinal))
            .Select(r => data.Dialogue.Node(r.StringId)!).ToArray();
        Assert.Equal(5, released.Length);
        Assert.All(released, n => Assert.True(Passes(n, IsSlave)));
        cold.SlaveState = 1;
        Assert.All(released, n => Assert.False(Passes(n, IsSlave)));
        cold.SlaveState = 0;

        var heavy = db.OfType((FcsRecordType)18).Where(r => r.Name.StartsWith("nv_nomercy_", StringComparison.Ordinal))
            .SelectMany(r => data.Dialogue.Node(r.StringId)!.Children).Where(n => n.Conditions.Any(c => c.Condition == Backpacks)).ToArray();
        Assert.Equal(5, heavy.Length);
        cold.Inventory = new Meitou.Simulation.Items.Inventory();
        Assert.All(heavy, n => Assert.False(Passes(n, Backpacks)));
        cold.Inventory.Items.Add(new Meitou.Simulation.Items.ItemInstance { Record = "bag", Name = "Small Backpack", Section = "backpack_attach" });
        Assert.All(heavy, n => Assert.True(Passes(n, Backpacks)));
    }

    [SkippableFact]
    public void Captives_keep_local_talk_and_skip_distant_service_gossip()
    {
        var db = LoadFixture(out _);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        world.Player.Faction = data.PlayerFaction;
        var traveller = W.Spawn(world, "Traveller", data.PlayerFaction, Vector3.Zero);
        int faction = data.Factions.Select((f, index) => (f, index)).Single(p => p.f.Name == "Slave Traders").index;
        var speaker = W.Spawn(world, "Stone Camp worker", faction, Vector3.UnitX);
        world.RunTicks(2);
        var speakerCold = world.Characters.Cold(speaker.Slot)!;

        var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        var state = Activator.CreateInstance(conversation, nonPublic: true)!;
        conversation.GetField("Npc", Instance)!.SetValue(state, speaker);
        conversation.GetField("Player", Instance)!.SetValue(state, traveller);
        var check = typeof(DialogueSystem).GetMethod("Condition", Instance)!;
        var roots = db.OfType((FcsRecordType)18).Where(r =>
            r.Name.StartsWith("gb_rum_svc_pac_", StringComparison.Ordinal) ||
            r.Name.StartsWith("gb_rum_svc_rob_", StringComparison.Ordinal) ||
            r.Name.StartsWith("gb_rum_svc_smith_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(16, roots.Length);

        bool MayTell(string id, byte slaveState)
        {
            speakerCold.SlaveState = slaveState;
            return data.Dialogue.Node(id)!.Conditions.Where(c => c.Condition == 59)
                .All(c => check.Invoke(talk, [world, state, c, speaker, speakerCold, traveller]) is true);
        }

        foreach (var root in roots)
        {
            Assert.True(MayTell(root.StringId, 0), root.Name);
            Assert.False(MayTell(root.StringId, 1), root.Name);
            Assert.False(MayTell(root.StringId, 2), root.Name);
        }

        var captiveStory = db.OfType((FcsRecordType)18).Single(r => r.Name == "pc_slave_passing");
        Assert.True(MayTell(captiveStory.StringId, 1));
        Assert.False(MayTell(captiveStory.StringId, 0));
    }

    // Sonsee, 2026-12-23: the job promised a duel, and Tora only had the talk every one of her people has
    [SkippableFact]
    public void Tora_answers_the_duel_once_its_terms_are_heard()
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
        var talk = new DialogueSystem(data) { Extensions = new SimulationExtensions() };
        foreach (var (code, handler) in (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType().GetProperty("Conditions", Instance)!.GetValue(pending)!)
            talk.Extensions.DialogueConditions.Add(code, handler);
        var stateSystem = ((IEnumerable<SystemFactory>)pending.GetType().GetProperty("Systems", Instance)!.GetValue(pending)!)
            .Single(f => f.Name == "lw-state").Create(new SystemBuildContext(data, [talk]))!;
        using var world = W.World(talk, stateSystem);
        world.Player.Faction = data.PlayerFaction;
        const string toraRecord = "98164-Dialogue.mod";
        var shek = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Shek"), db);
        int band = data.Factions.Select((f, index) => (f, index)).Single(p => p.f.Name == "Band of Bones").index;
        var traveller = world.Characters.Spawn(new CharacterHot { Alive = true },
            new CharacterCold { Name = "Traveller", Race = shek, IsPlayer = true, Faction = data.PlayerFaction, Medical = new MedicalState([]) }, world.Tick);
        var tora = world.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.UnitX },
            new CharacterCold { Name = "Tora The Fearless", Race = shek, Faction = band, RecordId = toraRecord, Medical = new MedicalState([]) }, world.Tick);
        world.RunTicks(2);
        var stateType = stateSystem.GetType().Assembly.GetType(typeof(LwState).FullName!, throwOnError: true)!;
        var state = stateType.GetMethod(nameof(LwState.For))!.Invoke(null, [world]);
        var set = data.Dialogue.SetFor(toraRecord, null, leader: true, player: false, animal: false);

        Assert.DoesNotContain("qc_duel", Opens() ?? "");            // no job: her own vanilla talk
        Step(1);
        Assert.DoesNotContain("qc_duel", Opens() ?? "");            // taken, the terms not heard yet
        Step(2);
        Assert.Equal("qc_duel_tora_talk", Opens());
        world.Characters.Cold(tora.Slot)!.InSomething = Meitou.Simulation.Locks.HeldState.Imprisoned;
        world.RunTicks(1);
        Assert.Equal("qc_duel_tora_held", Opens());
        world.Characters.Cold(tora.Slot)!.InSomething = Meitou.Simulation.Locks.HeldState.None;
        Step(99);
        Assert.DoesNotContain("qc_duel", Opens() ?? "");            // paid

        // "(Fight)" draws the swords, and only that
        var root = set.For(DialogueEvents.PlayerTalkToMe).Single(r => r.Record.Name == "qc_duel_tora_talk");
        foreach (var reply in root.Children.SelectMany(line => line.Children))
            Assert.Equal(reply.Texts.Any(s => s.EndsWith("(Fight)", StringComparison.Ordinal)),
                reply.Children.Any(answer => answer.Effects.Any(e => (int)e.Action == 6)));

        void Step(int step)
        {
            stateType.GetMethod(nameof(LwState.Set))!.Invoke(state, [world, "Quest qc_duel", step]);
            world.RunTicks(1);
        }

        string? Opens()
        {
            var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
            var pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;
            var turn = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(turn, tora);
            conversation.GetField("Player", Instance)!.SetValue(turn, traveller);
            conversation.GetField("Event", Instance)!.SetValue(turn, DialogueEvents.PlayerTalkToMe);
            conversation.GetProperty("DryRun", Instance)?.SetValue(turn, true);
            object?[] args = [world, turn, set.For(DialogueEvents.PlayerTalkToMe), 0, null];
            if (pick.GetParameters().Length == 6) args = [.. args, true];
            var chosen = pick.Invoke(talk, args);
            return ((DialogueNode?)chosen?.GetType().GetProperty("Root", Instance)?.GetValue(chosen))?.Record.Name;
        }
    }

    // SWEEP.md F30: these walked past the squad. They start the fight themselves now, but only with the squad: a trader, a farmer or a guard
    // they meet is left alone (the user, 2026-12-23).
    [SkippableTheory]
    [InlineData("Hask Morrow"), InlineData("Tobin Ashe"), InlineData("Ilsa Hearthmourn"), InlineData("Brother Caddoc"), InlineData("Hodd Crake")]
    [InlineData("Wenna Crake"), InlineData("Pyke Ludlow"), InlineData("Esme Ludlow"), InlineData("Aldric Roane"), InlineData("Brother Hale")]
    public void A_wanted_raider_goes_for_the_squad_and_for_nobody_else(string name)
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
        var talk = new DialogueSystem(data) { Extensions = new SimulationExtensions() };
        foreach (var (code, handler) in (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType().GetProperty("Conditions", Instance)!.GetValue(pending)!)
            talk.Extensions.DialogueConditions.Add(code, handler);
        var stateSystem = ((IEnumerable<SystemFactory>)pending.GetType().GetProperty("Systems", Instance)!.GetValue(pending)!)
            .Single(f => f.Name == "lw-state").Create(new SystemBuildContext(data, [talk]))!;
        using var world = W.World(talk, stateSystem);
        world.Player.Faction = data.PlayerFaction;
        var record = db.OfType(FcsRecordType.Character).Single(r => r.BaseName == name);
        var person = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander"), db);
        int Faction(string named) => data.Factions.Select((f, index) => (f, index)).Single(p => p.f.Name == named).index;
        int own = Faction(name is "Hodd Crake" or "Wenna Crake" or "Pyke Ludlow" or "Esme Ludlow" ? "Outlaw" : "Holy Nation Outlaws");
        CharacterId Spawn(string called, int faction, float x, bool player = false, string? id = null) => world.Characters.Spawn(
            new CharacterHot { Alive = true, Position = new Vector3(x, 0, 0) },
            new CharacterCold { Name = called, Race = person, IsPlayer = player, Faction = faction, RecordId = id, Medical = new MedicalState([]) }, world.Tick);
        var raider = Spawn(name, own, 0, id: record.StringId);
        var squad = Spawn("Traveller", data.PlayerFaction, 30, player: true);
        var others = new[] { "Traders Guild", "The Holy Nation", "United Cities", "Drifters" }.Select((f, i) => Spawn(f, Faction(f), 40 + i)).ToList();
        world.RunTicks(2);
        var set = data.Dialogue.SetFor(record.StringId, null, leader: true, player: false, animal: false);

        var threat = Says(squad);
        Assert.Equal($"ol_{name.ToLowerInvariant().Replace(' ', '_')}_taunt_stranger", threat?.Record.Name);
        Assert.All(threat!.Children, line => Assert.Contains(line.Effects, e => (int)e.Action == 6));
        foreach (var other in others)
            Assert.DoesNotContain(Says(other)?.Children ?? [], line => line.Effects.Any(e => (int)e.Action == 6));

        // one of them alone doesn't start on a crowd: the game's own "outnumbered" only counts people it already calls enemies
        for (int i = 0; i < 4; i++) Spawn($"Traveller {i}", data.PlayerFaction, 32 + i, player: true);
        world.RunTicks(2);
        Assert.False(Says(squad)?.Record.Name.EndsWith("_taunt_stranger") ?? false);

        DialogueNode? Says(CharacterId to)
        {
            var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
            var pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;
            var turn = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(turn, raider);
            conversation.GetField("Player", Instance)!.SetValue(turn, to);
            conversation.GetField("Event", Instance)!.SetValue(turn, 3);
            conversation.GetProperty("DryRun", Instance)?.SetValue(turn, true);
            object?[] args = [world, turn, set.For(3), 0, null];
            if (pick.GetParameters().Length == 6) args = [.. args, true];
            var chosen = pick.Invoke(talk, args);
            return (DialogueNode?)chosen?.GetType().GetProperty("Root", Instance)?.GetValue(chosen);
        }
    }

    [SkippableFact]
    public void Pacifier_offers_peace_before_veteran_advice_and_accepts_the_right_captive()
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
        var conditions = (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType()
            .GetProperty("Conditions", Instance)!.GetValue(pending)!;
        var talk = new DialogueSystem(data) { Extensions = new SimulationExtensions() };
        foreach (var (code, handler) in conditions) talk.Extensions.DialogueConditions.Add(code, handler);
        var factories = (IEnumerable<SystemFactory>)pending.GetType().GetProperty("Systems", Instance)!.GetValue(pending)!;
        var stateSystem = factories.Single(f => f.Name == "lw-state").Create(new SystemBuildContext(data, [talk]))!;
        // Meitou 0.48+ asks a faction's bounty through its legal system, which the crime system knows
        using var world = W.World(talk, stateSystem, new Meitou.Simulation.Crime.CrimeSystem(data.Relations));
        world.Player.Faction = data.PlayerFaction;
        int empire = data.FactionIndex("defaultEmpireFactionSID");
        data.Relations.Set(empire, data.PlayerFaction, -20);
        var race = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander"), db);
        const string pacifierRecord = "58278-Dialogue.mod";
        var traveller = world.Characters.Spawn(new CharacterHot { Alive = true },
            new CharacterCold { Name = "Traveller", Race = race, IsPlayer = true, Faction = data.PlayerFaction, Medical = new MedicalState([]) }, world.Tick);
        var pacifier = world.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.UnitX },
            new CharacterCold { Name = "Pacifier", Race = race, Faction = empire, RecordId = pacifierRecord, Medical = new MedicalState([]) }, world.Tick);
        world.RunTicks(2);
        var roots = data.Dialogue.SetFor(pacifierRecord, null, leader: false, player: false, animal: false).For(DialogueEvents.PlayerTalkToMe);
        var stateType = stateSystem.GetType().Assembly.GetType(typeof(LwState).FullName!, throwOnError: true)!;
        var state = stateType.GetMethod(nameof(LwState.For))!.Invoke(null, [world]);
        var set = stateType.GetMethod(nameof(LwState.Set))!;
        set.Invoke(state, [world, "Quest qc_dust_king", 1]);
        Assert.Equal("57907-Dialogue.mod", Pick(pacifier, roots)?.StringId);

        var advice = Assert.Single(roots, root => root.Record.Name == "qc_dust_king_step2");
        var mercenary = W.Spawn(world, "Mercenary", empire, Vector3.UnitX);
        world.RunTicks(2);
        Assert.Equal(advice.StringId, Pick(mercenary, [advice])?.StringId);

        const string contract = "cn_mother_brine_contract";
        set.Invoke(state, [world, "Contract " + contract, 1]);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        var recordId = manifest.RootElement.GetProperty("jobDetails").GetProperty("Contract " + contract)
            .GetProperty("targetRecord").GetString()!;
        var prisoner = world.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.One },
            new CharacterCold { Name = "Mother Brine", RecordId = recordId, Race = race, Faction = W.Bandits, Medical = new MedicalState([]) }, world.Tick);
        var captive = world.Characters.Cold(prisoner.Slot)!;
        captive.Bounties = new BountyLedger();
        captive.Bounties.Get(empire, "United Cities").Amount = 5000;
        captive.CarriedBy = traveller;
        world.Characters.Cold(traveller.Slot)!.Carrying = prisoner;
        world.RunTicks(2);
        Assert.Equal(contract + " - handin alive", Pick(pacifier, roots)?.Record.Name);

        DialogueNode? Pick(CharacterId speaker, IReadOnlyList<DialogueNode> choices)
        {
            var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
            var pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;
            var turn = Activator.CreateInstance(conversation, nonPublic: true)!;
            conversation.GetField("Npc", Instance)!.SetValue(turn, speaker);
            conversation.GetField("Player", Instance)!.SetValue(turn, traveller);
            conversation.GetField("Event", Instance)!.SetValue(turn, DialogueEvents.PlayerTalkToMe);
            conversation.GetProperty("DryRun", Instance)?.SetValue(turn, true);
            object?[] args = [world, turn, choices, 0, null];
            if (pick.GetParameters().Length == 6) args = [.. args, true];
            var chosen = pick.Invoke(talk, args);
            return (DialogueNode?)chosen?.GetType().GetProperty("Root", Instance)?.GetValue(chosen);
        }
    }

    [SkippableFact]
    public void Built_talk_to_preserves_guard_and_service_openings()
    {
        var db = LoadFixture(out string folder);
        if (db is null) throw new SkipException("can't run here: db is null");
        var data = PopulationData.Create(db, []);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        int offer = manifest.RootElement.GetProperty("contractOffers").GetProperty("offer").GetInt32();
        var pending = SystemRegistrationWorldTests.Register(typeof(LwMod).Assembly.Location, folder, data);
        var conditions = (IReadOnlyDictionary<int, DialogueConditionHandler>)pending.GetType()
            .GetProperty("Conditions", Instance)!.GetValue(pending)!;

        var race = RaceData.From(db.OfType(FcsRecordType.Race).Single(r => r.BaseName == "Greenlander"), db);
        (string Record, string Faction, string? Template, bool Leader, bool Guard, bool Offer)[] probes =
        [
            ("52324-rebirth.mod", "defaultEmpireFactionSID", null, false, true, true),
            ("469-gamedata.base", "defaultEmpireFactionSID", null, false, true, true),
            ("18880-rebirth.mod", "1083-gamedata.base", "18881-rebirth.mod", false, true, false),
            ("1408-gamedata.base", "1083-gamedata.base", "1406-gamedata.base", false, true, false),
            ("11623-Dialogue (10).mod", "11624-Dialogue (10).mod", "51289-rebirth.mod", false, true, false),
            ("11623-Dialogue (10).mod", "11624-Dialogue (10).mod", "11627-Dialogue (10).mod", false, true, false),
            ("43356-Dialogue.mod", "1083-gamedata.base", "43355-Dialogue.mod", true, false, false),
            ("50388-rebirth.mod", "1233-gamedata.base", "50357-rebirth.mod", true, false, false)
        ];
        var conversation = typeof(DialogueSystem).GetNestedType("Conversation", BindingFlags.NonPublic)!;
        var pick = typeof(DialogueSystem).GetMethod("Pick", Instance)!;
        bool hasRetarget = pick.GetParameters().Length == 6;
        foreach (var (recordId, factionId, template, leader, guard, needsOffer) in probes)
        {
            var record = db.Find(recordId);
            Assert.NotNull(record);
            int faction = data.FactionIndex(factionId);
            Assert.True(faction >= 0, $"Missing faction {factionId} for {record.Name}.");
            if (template is not null) Assert.NotNull(db.Find(template));
            var talk = new DialogueSystem(data) { Extensions = new SimulationExtensions() };
            foreach (var (code, handler) in conditions) talk.Extensions.DialogueConditions.Add(code, handler);

            using var world = W.World(talk);
            world.Player.Faction = data.PlayerFaction;
            var player = world.Characters.Spawn(new CharacterHot { Alive = true },
                new CharacterCold { Name = "Traveller", Race = race, IsPlayer = true, Faction = data.PlayerFaction, Medical = new MedicalState([]) }, world.Tick);
            var speaker = world.Characters.Spawn(new CharacterHot { Alive = true, Position = Vector3.UnitX },
                new CharacterCold { Name = record.Name, Race = race, Faction = faction, RecordId = recordId, Medical = new MedicalState([]) }, world.Tick);
            world.RunTicks(2);

            var set = data.Dialogue.SetFor(recordId, template, leader, player: false, animal: false);
            var roots = set.For(DialogueEvents.PlayerTalkToMe);
            DialogueNode? Pick(IReadOnlyList<DialogueNode> choices)
            {
                var state = Activator.CreateInstance(conversation, nonPublic: true)!;
                conversation.GetField("Npc", Instance)!.SetValue(state, speaker);
                conversation.GetField("Player", Instance)!.SetValue(state, player);
                conversation.GetField("Event", Instance)!.SetValue(state, DialogueEvents.PlayerTalkToMe);
                conversation.GetProperty("DryRun", Instance)?.SetValue(state, true);
                object?[] pickArgs = [world, state, choices, 0, null];
                if (hasRetarget) pickArgs = [.. pickArgs, true];
                var picked = pick.Invoke(talk, pickArgs);
                return (DialogueNode?)picked?.GetType().GetProperty("Root", Instance)?.GetValue(picked);
            }

            var twr = roots.Where(root => root.StringId.EndsWith(Suffix, StringComparison.Ordinal)).ToArray();
            var winner = Pick(roots);
            var passing = twr.Where(root => Pick([root]) is not null).ToArray();
            string speakerRole = $"{record.Name} ({recordId}, squad {template ?? "none"})";
            output.WriteLine($"TWR Talk To: {speakerRole}: {passing.Length}/{twr.Length} TWR roots passed. " +
                $"Pick: {winner?.Record.Name ?? "none"} ({winner?.StringId}).");
            if (guard) Assert.True(passing.Length > 0, $"{speakerRole} has no passing TWR Talk To root.");
            else Assert.True(set.Trades || record.GetBool("is trader"), $"{record.Name} has no trading dialogue.");
            if (recordId == "1408-gamedata.base")
            {
                // Bric3d, cy. Holy Sentinels and Paladins share the challenge package.
                const string challenge = "19085-Dialogue.mod";
                Assert.Contains(roots, r => r.StringId == challenge);
                foreach (string contract in new[] { "ol_aldous_peel_contract - offer", "ol_ilsa_hearthmourn_contract - offer" })
                {
                    var opening = Assert.Single(twr, root => root.Record.Name == contract);
                    Assert.Contains(opening.Conditions, c => c.Condition == 65 && c.Who == 1 && c.Value == 1);
                }
                foreach (string travellerRace in new[] { "Hive Worker Drone", "Shek", "Scorchlander" })
                {
                    var visitor = RaceData.From(db.OfType(FcsRecordType.Race).First(r => r.BaseName == travellerRace), db);
                    world.Characters.Cold(player.Slot)!.Race = visitor;
                    var work = twr.Where(root => root.Record.Name.EndsWith(" - offer", StringComparison.Ordinal) ||
                        root.Record.Name is "de_sibling_offer" or "iq_inquisitor_offer" or "bg_hn_fruit_offer").ToArray();
                    if (travellerRace == "Scorchlander")
                        Assert.Contains(work, root => Pick([root]) is not null);
                    else
                        Assert.DoesNotContain(work, root => Pick([root]) is not null);
                }
                world.Characters.Cold(player.Slot)!.Race = race;
                world.Characters.Cold(speaker.Slot)!.DialogueLocks = new() { [challenge] = false };
                Assert.DoesNotContain(twr, root => Pick([root]) is not null);
            }
            if (needsOffer)
            {
                Assert.Contains(twr, root => root.Conditions.Any(condition => condition.Condition == offer) ||
                    root.Children.Any(line => line.Conditions.Any(condition => condition.Condition == offer)));
            }
        }
    }

    // SMIDGE (Discord, 2026-12-26): on Meitou 0.51.0 di's DLL was refused, its data still loaded, and any shopkeeper paid for any errand, again
    // and again. Fails on di's data: nothing in it asks for the DLL.
    [SkippableFact]
    public void Without_the_dll_nothing_of_ours_is_said_or_paid()
    {
        var db = LoadFixture(out string folder, open: false);
        if (db is null) throw new SkipException("can't run here: db is null");
        var ours = db.OfType((FcsRecordType)18).Where(r => r.StringId.EndsWith(Suffix, StringComparison.Ordinal)).Select(r => r.StringId).ToList();
        Assert.NotEmpty(ours);

        var early = new DialogueDatabase(db);                        // built by another mod before our turn
        Assert.All(ours, id => Assert.Contains(early.Node(id)!.Conditions, c => c is { Condition: 12, CompareBy: 2, Value: 1_000_000 }));

        var table = Lock(folder);
        Assert.True(ScriptLock.Open(db, early, table, _ => { }));
        foreach (var dialogue in new[] { early, new DialogueDatabase(db) })
        {
            Assert.All(ours, id => Assert.Contains(dialogue.Node(id)!.Conditions, c => c.Condition == table.Code));
            Assert.All(ours, id => Assert.DoesNotContain(dialogue.Node(id)!.Conditions, c => c.Condition == 12 && c.Value == 1_000_000));
        }
    }

    static ScriptLock.Table Lock(string folder)
    {
        using var codes = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "lw_codes.json")));
        var entry = codes.RootElement.GetProperty("scriptLock");
        return new(entry.GetProperty("record").GetString()!, entry.GetProperty("code").GetInt32());
    }

    internal static GameDatabase? LoadFixture(out string folder, bool open = true)
    {
        folder = "";
        var masters = Environment.GetEnvironmentVariable("TWR_GAME_DATA");
        var mod = Environment.GetEnvironmentVariable("TWR_TALK_MOD");
        if (string.IsNullOrWhiteSpace(masters)) return null;
        Assert.False(string.IsNullOrWhiteSpace(mod), "Set TWR_TALK_MOD to the built LivingWasteland.mod.");

        var order = new LoadOrder();
        foreach (string name in new[] { "gamedata.base", "Newwworld.mod", "Dialogue.mod", "rebirth.mod" })
            order.Entries.Add(new LoadOrderEntry(name, Path.Combine(masters, name)));
        order.Entries.Add(new LoadOrderEntry("LivingWasteland.mod", mod));
        folder = Path.GetDirectoryName(mod)!;
        var loaded = GameDatabase.Load(order);
        if (open) ScriptLock.Open(loaded, null, Lock(folder), _ => { });          // as the DLL does when it starts
        return loaded;
    }

}
