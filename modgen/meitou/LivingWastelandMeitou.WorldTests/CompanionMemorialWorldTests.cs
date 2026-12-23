using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using LivingWasteland.MeitouMod;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class CompanionMemorialWorldTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_squad_animal_gets_one_memorial_without_a_human_keepsake(bool enabled)
    {
        var setting = typeof(LwSettings).GetProperty("AnimalCompanions");
        Assert.NotNull(setting);
        var settings = LwMod.Settings;
        var before = setting.GetValue(settings);
        try
        {
            setting.SetValue(settings, enabled);
            var state = new LwSystem(null, null, null);
            var tracker = new LwDeedsSystem([], null);
            using var world = W.World(state, tracker);
            var dog = AddAnimal(world, "Hound", 101);
            AddAnimal(world, "Hound", 102);
            world.RunTicks(31);
            var medical = world.Characters.Cold(dog.Slot)!.Medical!;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(medical, true);
            world.RunTicks(181);

            Assert.Empty(tracker.Deeds.Record.FallenMembers);
            Assert.Equal(enabled, RecordHost.FallenText.Contains("Hound, a companion of the squad", StringComparison.Ordinal));
            Assert.Equal(enabled ? 1 : 0,
                tracker.Deeds.Record.History.Count(h => h.Text == "Hound, a companion of the squad, died in the wilds."));
            var bytes = Save(state);
            var restored = new LwSystem(null, null, null);
            Read(restored, bytes);
            Assert.Equal(bytes, Save(restored));
        }
        finally { setting.SetValue(settings, before); }
    }

    [Fact]
    public void A_companion_title_records_distinct_survived_fights_across_a_reload()
    {
        var setting = typeof(LwSettings).GetProperty("AnimalCompanions");
        Assert.NotNull(setting);
        var settings = LwMod.Settings;
        var before = setting.GetValue(settings);
        try
        {
            setting.SetValue(settings, true);
            var state = new LwSystem(null, null, null);
            var tracker = new LwDeedsSystem([], null);
            using var world = W.World(state, tracker);
            var dog = AddAnimal(world, "Hound", 101);
            var other = AddAnimal(world, "Hound", 102);
            for (int i = 0; i < 9; i++) Fight(world, dog);
            var record = tracker.Deeds.Record;
            Assert.Equal(9, record.Member(deedsKey(dog)).Fights);
            Assert.DoesNotContain("companion-battle-tested", record.Member(deedsKey(dog)).Titles);

            var resumedState = new LwSystem(null, null, null);
            var resumedTracker = new LwDeedsSystem([], null);
            Read(resumedState, Save(state));
            Read(resumedTracker, Save(tracker));
            using var reloaded = W.World(resumedState, resumedTracker);
            var otherAgain = AddAnimal(reloaded, "Hound", 102);
            var dogAgain = AddAnimal(reloaded, "Hound", 101);
            Assert.Equal(dog, otherAgain);
            Assert.Equal(other, dogAgain);
            Fight(reloaded, dogAgain);
            reloaded.RunTicks(100); // publish the next panel after the fight settles

            var retained = resumedTracker.Deeds.Record;
            Assert.Contains("companion-battle-tested", retained.Member(deedsKey(dog)).Titles);
            Assert.DoesNotContain("companion-battle-tested", retained.Member(deedsKey(other)).Titles);
            Assert.Contains("Battle-tested Companion", RecordHost.Panel);
            Assert.Single(retained.History, h => h.Text.Contains("Battle-tested Companion", StringComparison.Ordinal));

            string deedsKey(CharacterId id) => tracker.Deeds.Who(world.Characters.Cold(id.Slot)!);
        }
        finally { setting.SetValue(settings, before); }
    }

    [SkippableFact]
    public void Capsule_tag_reconnects_a_restored_companion_but_a_namesake_stays_separate()
    {
        var tags = typeof(World).GetProperty("CharacterTags");
        var set = tags?.PropertyType.GetMethod("Set", [typeof(CharacterId), typeof(string), typeof(string)]);
        var get = tags?.PropertyType.GetMethod("Get", [typeof(CharacterId), typeof(string)]);
        if (set is null || get is null) throw new SkipException("can't run here: set is null || get is null");

        bool previous = LwMod.Settings.AnimalCompanions;
        LwMod.Settings.AnimalCompanions = true;
        try
        {
            var tracker = new LwDeedsSystem([], null);
            using var world = W.World(new LwSystem(null, null, null), tracker);
            const string role = "LivingWastelandMeitou.companion";
            object registry = tags!.GetValue(world)!;
            var original = AddAnimal(world, "Hound", 101);
            world.RunTicks(31);
            var cold = world.Characters.Cold(original.Slot)!;
            var record = tracker.Deeds.Record;
            var key = tracker.Deeds.Who(cold);
            record.SetCrewStat("@companion fights " + key, 9);
            string? stamped = get.Invoke(registry, [original, role]) as string;
            string stored = stamped ?? LwDeeds.Identity(cold);
            // CI models the documented tag copy. A local run can use the same methods from Husbandry's released DLL.
            var husbandry = Environment.GetEnvironmentVariable("TWR_TEST_HUSBANDRY_DLL");
            var capsule = string.IsNullOrWhiteSpace(husbandry) ? null :
                Assembly.LoadFrom(Path.GetFullPath(husbandry)).GetType("Husbandry.Capsules.StoredBeast", throwOnError: true);
            var savedBeast = capsule?.GetMethod("Take")!.Invoke(null, [world, original, cold, false]);
            if (capsule is null) set.Invoke(registry, [original, role, null]);
            Assert.Null(get.Invoke(registry, [original, role]));
            Assert.True(world.Characters.Remove(original));

            var namesake = AddAnimal(world, "Hound", 102);
            var restored = AddAnimal(world, "Hound", 103);
            if (capsule is null) set.Invoke(registry, [restored, role, stored]);
            else capsule.GetMethod("Restore", [typeof(World), typeof(CharacterId), typeof(CharacterCold)])!
                .Invoke(savedBeast, [world, restored, world.Characters.Cold(restored.Slot)!]);
            world.RunTicks(31);
            Assert.Equal(key, tracker.Deeds.Who(world.Characters.Cold(restored.Slot)!));
            Assert.NotEqual(key, tracker.Deeds.Who(world.Characters.Cold(namesake.Slot)!));
            Assert.NotNull(stamped);

            Fight(world, restored);
            Assert.Contains(SquadRecord.CompanionTitleId, record.Member(key).Titles);
        }
        finally { LwMod.Settings.AnimalCompanions = previous; }
    }

    static CharacterId AddAnimal(World world, string name, uint serial)
    {
        var id = W.Spawn(world, name, W.Player, new Vector3(500, 150, 500));
        var cold = world.Characters.Cold(id.Slot)!;
        cold.PortraitSerial = serial;
        var animal = typeof(CharacterCold).GetProperty(nameof(CharacterCold.Animal))!;
        animal.SetValue(cold, RuntimeHelpers.GetUninitializedObject(animal.PropertyType));
        return id;
    }

    static void Fight(World world, CharacterId id)
    {
        var active = world.Characters.Cold(id.Slot)!;
        active.InCombat = true;
        world.RunTicks(90);
        active.InCombat = false;
        world.RunTicks(180);
    }

    static byte[] Save(IModSaveData system)
    {
        using var stream = new MemoryStream();
        system.Write(stream);
        return stream.ToArray();
    }

    static void Read(IModSaveData system, byte[] data)
    {
        using var stream = new MemoryStream(data);
        system.Read(stream);
    }
}
