using System.Numerics;
using System.Reflection;
using HarmonyLib;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Items;
using Xunit;

[Collection("settings")]
public sealed class SquadMembershipWorldTests
{
    internal static CharacterId Resident(World world, string fiefdomTag = "town")
    {
        var residents = new Squad { Id = world.Squads.NextId(), TemplateId = "residents", Faction = W.Player };
        world.Squads.Add(residents);
        var tags = typeof(Squad).GetProperty("ModTags")!;
        Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(residents))["fiefdom"] = fiefdomTag;
        return W.Spawn(world, "Resident", W.Player, Vector3.Zero, squad: residents.Id);
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_settled_squadmate_keeps_their_record_and_is_remembered_on_death(bool nativeNotice)
    {
        if (typeof(Squad).GetProperty("ModTags") is null || nativeNotice && !DeathNotices.Available) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null || nativeNotice && !DeathNotices.Available");
        const string keepsake = "test-settled-keepsake";
        var previous = (Trophies.Keepsake, LwMod.Settings.Trophies, LwMod.Settings.Memorials);
        try
        {
            (Trophies.Keepsake, LwMod.Settings.Trophies, LwMod.Settings.Memorials) = (keepsake, true, true);
            var at = new Vector3(0, 150, 0);
            var data = W.Data([W.Rec(keepsake, FcsRecordType.Item, "Keepsake of the Fallen")]);
            var tracker = new LwDeedsSystem([], data);
            using var world = W.World(new LwSystem(null, null, data), tracker);
            world.Buildings.AddTown(at, W.Player, "Rivergate");
            var bag = new Inventory();
            W.Spawn(world, "Leaf", W.Player, at, bag);
            var sadneil = W.Spawn(world, "Sadneil", W.Player, at);
            var resident = Resident(world, "home:fixture-house");
            var settled = world.Characters.Cold(sadneil.Slot)!;
            var local = world.Characters.Cold(resident.Slot)!;
            local.Name = settled.Name;
            local.PortraitSerial = 2;
            settled.PortraitSerial = 1;
            if (nativeNotice) Assert.NotEqual(0UL, LastingActors.Grant(world, sadneil));
            int activeSquad = settled.SquadId;
            var squadId = typeof(CharacterCold).GetProperty(nameof(CharacterCold.SquadId))!;
            var dead = typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!;
            var record = tracker.Deeds.Record;

            world.RunTicks(91);
            string memberKey = tracker.Deeds.Who(settled);
            var member = record.Member(memberKey);
            member.Kills = 3;

            squadId.SetValue(settled, local.SquadId);
            world.RunTicks(91);
            Assert.DoesNotContain(RecordHost.Members, row => row.Name == "Sadneil");
            var bandit = W.Spawn(world, "Bandit", W.Bandits, at);
            tracker.HitResolved(world, W.Hit(world, sadneil, bandit));
            Assert.Equal(0, member.DamageDealt);

            squadId.SetValue(settled, activeSquad);
            world.RunTicks(91);
            Assert.Contains(RecordHost.Members, row => row.Name == "Sadneil");
            Assert.Same(member, record.Member(tracker.Deeds.Who(settled)));

            squadId.SetValue(settled, local.SquadId);
            dead.SetValue(local.Medical, true);
            dead.SetValue(settled.Medical, true);
            if (nativeNotice)
            {
                settled.PortraitSerial = 3;
                var payload = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.CharacterDeath")!;
                Enum Parse(string type, string name) => (Enum)Enum.Parse(payload.GetProperty(type)!.PropertyType, name);
                var death = payload.GetConstructors().Single(c => c.GetParameters().Length == 9)
                    .Invoke([world.Tick, sadneil, settled.RecordId, W.Player, -1, Parse("Cause", "VitalPart"),
                        Parse("Site", "Bolt"), bandit, W.Bandits]);
                DeathNotices.Died(world, death);
                Assert.Contains("Sadneil died at home in Rivergate.", tracker.Deeds.Pending);
                Assert.Equal("Shot dead", Assert.Single(record.FallenMembers).Cause);
            }
            world.RunTicks(91);

            var fallen = Assert.Single(record.FallenMembers);
            Assert.Equal((memberKey, "Rivergate", 3), (fallen.Name, fallen.Place, fallen.Kills));
            Assert.Contains(record.History, moment => moment.Text.Contains("Sadneil died at home in Rivergate"));
            Assert.Contains(record.FallenLines(), line => line.Contains("died at home in Rivergate"));
            Assert.Single(bag.Items, item => item.Record == keepsake);

            using var saved = new MemoryStream();
            using var writer = new BinaryWriter(saved);
            record.Write(writer);
            saved.Position = 0;
            var loaded = new SquadRecord([]);
            using var reader = new BinaryReader(saved);
            Assert.True(loaded.Read(reader));
            Assert.Contains(loaded.FallenLines(), line => line.Contains("died at home in Rivergate"));
            Assert.Equal(fallen.Cause, Assert.Single(loaded.FallenMembers).Cause);
        }
        finally
        {
            (Trophies.Keepsake, LwMod.Settings.Trophies, LwMod.Settings.Memorials) = previous;
        }
    }

    [SkippableFact]
    public void An_import_uses_portraits_when_the_new_world_reassigns_lasting_ids()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        var oldTracker = new LwDeedsSystem([], null);
        using var old = W.World(oldTracker);
        var original = W.Spawn(old, "Leaf", W.Player, Vector3.Zero);
        var originalCold = old.Characters.Cold(original.Slot)!;
        originalCold.PortraitSerial = 10;
        ulong oldId = LastingActors.Grant(old, original);
        old.RunTicks(31);
        oldTracker.Deeds.Record.Member(oldTracker.Deeds.Who(originalCold)).Kills = 3;
        using var saved = new MemoryStream();
        using var writer = new BinaryWriter(saved);
        oldTracker.Deeds.Record.Write(writer);

        var importedTracker = new LwDeedsSystem([], null);
        using var imported = W.World(importedTracker);
        var recruit = W.Spawn(imported, "Ruka", W.Player, Vector3.Zero);
        var recruitCold = imported.Characters.Cold(recruit.Slot)!;
        recruitCold.PortraitSerial = 20;
        Assert.NotEqual(0UL, oldId);
        Assert.Equal(oldId, LastingActors.Grant(imported, recruit));
        var returning = W.Spawn(imported, "Leaf", W.Player, Vector3.Zero);
        var returningCold = imported.Characters.Cold(returning.Slot)!;
        returningCold.PortraitSerial = 10;
        LastingActors.Grant(imported, returning);

        Assert.True(importedTracker.ImportRecord(saved.ToArray(), imported.GameHours));
        Assert.Equal("Ruka", importedTracker.Deeds.Who(recruitCold));
        Assert.Equal(3, importedTracker.Deeds.Record.Member(importedTracker.Deeds.Who(returningCold)).Kills);
    }

    [SkippableTheory]
    [InlineData("town")]
    [InlineData("caravan:town:rivergate:1")]
    [InlineData("patrol:town:rivergate:1")]
    public void A_courier_copy_carried_by_fiefdom_does_not_count_for_the_squad(string fiefdomTag)
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = W.World();
        var resident = Resident(world, fiefdomTag);
        var bag = new Inventory();
        world.Characters.Cold(resident.Slot)!.Inventory = bag;
        var copy = new ItemInstance { Record = "page", Name = "Folded page" };
        bag.Items.Add(copy);

        Assert.Equal(0, LwMod.SquadCarries(world, "page"));

        var squadBag = new Inventory();
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, squadBag);
        bag.Items.Clear();
        squadBag.Items.Add(copy);
        Assert.Equal(1, LwMod.SquadCarries(world, "page"));
    }

    [SkippableFact]
    public void Skill_notices_only_cover_squad_members()
    {
        if (typeof(Squad).GetProperty("ModTags") is null || Notices.LevelUpNotifyLoaded) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null || Notices.LevelUpNotifyLoaded");
        using var world = W.World();
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Notice fixture Leaf", W.Player, Vector3.Zero);
        var residentStats = world.Characters.Cold(resident.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Katanas] = 10 };
        var leafStats = world.Characters.Cold(leaf.Slot)!.Stats = new CharacterStats { [StatsEnumerated.Katanas] = 10 };
        var mode = Notices.Mode;
        try
        {
            Notices.Mode = "Skills only";
            world.RunTicks(1);
            Notices.Watch(world, null);
            residentStats[StatsEnumerated.Katanas] = leafStats[StatsEnumerated.Katanas] = 11;
            Notices.Watch(world, null);
            world.RunTicks(151);
            Notices.Watch(world, null);

            var skills = Notices.Current().Where(line => line.N.Kind == Notices.Kind.Skill);
            Assert.DoesNotContain(skills, line => line.N.Text == Notices.SkillLine("Resident", "Katanas", 11));
            Assert.Contains(skills, line => line.N.Text == Notices.SkillLine("Notice fixture Leaf", "Katanas", 11));
        }
        finally { Notices.Mode = mode; }
    }

    internal static object? fixtureSight;
    /// <summary>Where each slot is while <see cref="fixtureSight"/> is set; null puts everyone in "fixture-bar".</summary>
    internal static Func<int, string?>? fixtureBuilding;

    /// <summary>Puts the stand-in below in place before any test runs. After about 30 calls the runtime compiles the engine's small BuildingOf
    /// into the helper's BarTalk, and a patch made after that is never called: with enough tests before this one, it failed on working code.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void PatchBeforeAnythingIsCompiled()
    {
        if (typeof(World).GetProperty("Sight")?.PropertyType.GetMethod("BuildingOf", [typeof(int)]) is { } buildingOf)
            new Harmony("twr.test.bar-audience").Patch(buildingOf, prefix: new HarmonyMethod(typeof(SquadMembershipWorldTests), nameof(InFixtureBar)));
    }

    static bool InFixtureBar(object __instance, int __0, ref string? __result)
    {
        if (!ReferenceEquals(__instance, fixtureSight)) return true;
        __result = fixtureBuilding is { } where ? where(__0) : "fixture-bar";
        return false;
    }

    [SkippableTheory]
    [InlineData("settled")]
    [InlineData("animal")]
    [InlineData("unconscious")]
    [InlineData("carried")]
    [InlineData("asleep")]
    public void Bar_talk_waits_for_a_squadmate_who_can_listen(string listener)
    {
        if (listener == "settled" && typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: listener == 'settled' && typeof(Squad).GetProperty('ModTags') is null");
        var voice = W.Rec("r-Patron", FcsRecordType.Character, "Patron");
        var pack = W.Rec("bar-pack", (FcsRecordType)73, "Bar talk");
        var root = W.Rec("bar-root", (FcsRecordType)18, "Bar chat");
        var line = W.Rec("bar-line", (FcsRecordType)19, "Bar line");
        voice.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        pack.References["dialogs"] = [new(root.StringId, 12, 0, 0)];
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        root.Bools["monologue"] = true;
        root.Floats["chance temporary"] = root.Floats["chance permanent"] = 100;
        line.Floats["chance temporary"] = line.Floats["chance permanent"] = 100;
        line.Strings["text0"] = "The roads are rough.";
        var data = W.Data([voice, pack, root, line]);
        var dialogue = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true });
        using var world = W.World(dialogue);
        var state = new LwSystem(null, dialogue, data);
        var bar = typeof(LwSystem).GetMethod("BarTalk", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var patron = W.Spawn(world, "Patron", W.Bandits, Vector3.UnitX * 100);
        if (listener == "settled") Resident(world);
        else
        {
            var onlyListener = W.Spawn(world, "Only listener", W.Player, Vector3.Zero);
            var cold = world.Characters.Cold(onlyListener.Slot)!;
            switch (listener)
            {
                case "animal":
                    typeof(CharacterCold).GetProperty(nameof(CharacterCold.Animal))!.SetValue(cold, new AnimalData { StringId = "dog-fixture" });
                    break;
                case "unconscious":
                    typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(cold.Medical, true);
                    break;
                case "carried":
                    typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(cold, patron);
                    break;
                case "asleep":
                    if (typeof(CharacterCold).GetProperty("InSomething") is not { } held) throw new SkipException("can't run here: (typeof(CharacterCold).GetProperty('InSomething') is not { } held)");
                    held.SetValue(cold, Enum.Parse(held.PropertyType, "Bed"));
                    if (!Sleep.Is(world, onlyListener)) throw new SkipException("the older clients cannot expose sleep");
                    break;
            }
        }
        world.RunTicks(2);

        try
        {
            fixtureSight = world.Sight;
            bar.Invoke(state, [world]);
            world.RunTicks(12);
            Assert.DoesNotContain(dialogue.PublishSpeech(), bubble => bubble.Speaker == patron);

            var talker = world.Characters.Cold(patron.Slot)!;
            var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            float peace = data.Relations.Get(W.Bandits, W.Player);
            foreach (string trouble in new[] { "the speaker fights", "the squad fights", "they are enemies" })
            {
                talker.InCombat = trouble == "the speaker fights";
                world.Characters.Cold(leaf.Slot)!.InCombat = trouble == "the squad fights";
                if (trouble == "they are enemies") data.Relations.Add(W.Bandits, W.Player, -100);
                bar.Invoke(state, [world]);
                world.RunTicks(12);
                Assert.DoesNotContain(dialogue.PublishSpeech(), bubble => bubble.Speaker == patron);
            }
            (talker.InCombat, world.Characters.Cold(leaf.Slot)!.InCombat) = (false, false);
            data.Relations.Add(W.Bandits, W.Player, peace - data.Relations.Get(W.Bandits, W.Player));
            world.RunTicks(2);
            bar.Invoke(state, [world]);
            world.RunTicks(12);
            Assert.Contains(dialogue.PublishSpeech(), bubble => bubble.Speaker == patron && bubble.Text == line.Strings["text0"]);
        }
        finally
        {
            fixtureSight = null;
        }
    }

    [SkippableFact]
    public void A_rumour_needs_a_squadmate_in_earshot()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = W.World();
        Resident(world);
        Assert.False(GossipLink.InEarshot(world, Vector3.Zero));

        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        Assert.True(GossipLink.InEarshot(world, Vector3.Zero));
    }

    [SkippableFact]
    public void A_residents_blow_does_not_start_outlaw_retaliation_against_the_squad()
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        using var world = W.World();
        var outlaw = new CampCode(0, "Fixture outlaw", "fixture-outlaw", "fixture-crew", []);
        var camps = new OutlawCampsSystem([outlaw], null, null);
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var squad = world.Squads.NextId();
        var victim = W.Spawn(world, "Outlaw guard", W.Bandits, Vector3.Zero, squad: squad);
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1,
            TemplateId = outlaw.Squad, Faction = W.Bandits, SquadId = squad });
        var book = (CampBook)typeof(OutlawCampsSystem).GetField("book", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(camps)!;
        var apply = typeof(OutlawCampsSystem).GetMethod("ApplyBlows", BindingFlags.Instance | BindingFlags.NonPublic)!;

        camps.HitResolved(world, W.Hit(world, resident, victim));
        apply.Invoke(camps, [world]);
        Assert.Null(book.StruckOf(0));

        camps.HitResolved(world, W.Hit(world, leaf, victim));
        apply.Invoke(camps, [world]);
        Assert.NotNull(book.StruckOf(0));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_squad_carrying_an_unannounced_rival_ends_their_grudge(bool residentCarries)
    {
        if (typeof(Squad).GetProperty("ModTags") is null) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is null");
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var resident = Resident(world);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, "Opponent", W.Bandits, new Vector3(500, 150, 0));
        var opponent = world.Characters.Cold(enemy.Slot)!;

        rivals.Hit(world, W.Hit(world, leaf, enemy), opponent, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);
        typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!.SetValue(opponent, residentCarries ? resident : leaf);
        world.GameHours += 10;
        world.RunTicks(121);

        Assert.Equal(residentCarries, rivals.Told().Any());
    }
}
