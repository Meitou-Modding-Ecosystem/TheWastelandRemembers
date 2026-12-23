using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Xunit;

[Collection("settings")]
public sealed class HusbandryBirthWorldTests
{
    [SkippableFact]
    public void Only_the_released_breeding_path_records_a_birth_even_when_the_post_is_full()
    {
        var path = Environment.GetEnvironmentVariable("TWR_TEST_HUSBANDRY_DLL");
        var spawn = typeof(PopulationSystem).GetMethod("SpawnIntoPlayerSquad",
            [typeof(World), typeof(int), typeof(string), typeof(Vector2), typeof(float)]);
        if (string.IsNullOrWhiteSpace(path) || spawn is null) throw new SkipException("can't run here: string.IsNullOrWhiteSpace(path) || spawn is null");

        var animalBehaviors = Environment.GetEnvironmentVariable("TWR_TEST_ANIMAL_BEHAVIORS_DLL");
        Assert.False(string.IsNullOrWhiteSpace(animalBehaviors));
        var husbandry = Assembly.LoadFrom(Path.GetFullPath(path));
        // A separately loaded capsule adapter can expose Husbandry before the breeding dependency is available.
        using (var earlyWorld = W.World())
            new LwDeedsSystem([], null).SlowWorld(earlyWorld);
        Assembly.LoadFrom(Path.GetFullPath(animalBehaviors));
        var birth = husbandry.GetType("Husbandry.Breeding", throwOnError: true)!
            .GetMethod("Birth", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var breederType = birth.DeclaringType!;
        var constructor = Assert.Single(breederType.GetConstructors());
        var animalState = DispatchProxy.Create(constructor.GetParameters()[1].ParameterType, typeof(FullPost));
        var breeder = constructor.Invoke([Activator.CreateInstance(constructor.GetParameters()[0].ParameterType), animalState, null, (Action<string>)(_ => { })]);

        bool previous = LwMod.Settings.AnimalCompanions;
        LwMod.Settings.AnimalCompanions = true;
        var harmony = new Harmony("twr.tests.husbandry.birth");
        harmony.Patch(spawn, prefix: new HarmonyMethod(typeof(HusbandryBirthWorldTests), nameof(FixtureSpawn)));
        try
        {
            var tracker = new LwDeedsSystem([], null);
            using var world = W.World(new LwSystem(null, null, null), tracker);
            var mother = W.Spawn(world, "Mother", W.Player, new Vector3(500, 150, 500));
            world.RunTicks(31);
            var motherCold = world.Characters.Cold(mother.Slot)!;
            var hitchedType = birth.GetParameters()[1].ParameterType;
            var hitchedCtor = Assert.Single(hitchedType.GetConstructors());
            var hitched = hitchedCtor.Invoke(hitchedCtor.GetParameters().Select(p => p.ParameterType == typeof(CharacterCold) ? motherCold :
                p.Name == "Slot" ? mother.Slot : Activator.CreateInstance(p.ParameterType)).ToArray());

            var record = tracker.Deeds.Record;
            var population = RuntimeHelpers.GetUninitializedObject(typeof(PopulationSystem));
            object[] spawnArgs = [world, motherCold.SquadId, motherCold.RecordId, new Vector2(512, 500), 0.05f];
            birth.Invoke(breeder, [world, hitched, null]); // failed birth, no population system
            var youngArrival = (CharacterId)spawn.Invoke(population, spawnArgs)!;
            var capsule = husbandry.GetType("Husbandry.Capsules.StoredBeast", throwOnError: true)!;
            var stored = capsule.GetMethod("Take")!.Invoke(null, [world, youngArrival, world.Characters.Cold(youngArrival.Slot)!, false]);
            Assert.True(world.Characters.Remove(youngArrival));
            var summoned = (CharacterId)spawn.Invoke(population, spawnArgs)!;
            capsule.GetMethod("Restore", [typeof(World), typeof(CharacterId), typeof(CharacterCold)])!
                .Invoke(stored, [world, summoned, world.Characters.Cold(summoned.Slot)!]);
            Assert.DoesNotContain(record.History, h => h.Text.Contains("was born", StringComparison.Ordinal));

            birth.Invoke(breeder, [world, hitched, population]);
            world.RunTicks(31);
            Assert.Single(record.History, h => h.Text.Contains("was born", StringComparison.Ordinal));
        }
        finally
        {
            harmony.Unpatch(spawn, HarmonyPatchType.Prefix, harmony.Id);
            LwMod.Settings.AnimalCompanions = previous;
        }
    }

    public class FullPost : DispatchProxy
    {
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
        {
            "TryHitch" => false,
            "Capacity" => 1,
            _ => throw new InvalidOperationException(targetMethod.Name),
        };
    }

    static bool FixtureSpawn(World __0, int __1, string __2, Vector2 __3, float __4, ref CharacterId __result)
    {
        Assert.Equal(0.05f, __4);
        __result = W.Spawn(__0, "Garru", W.Player, new Vector3(__3.X, 150, __3.Y), squad: __1);
        var cold = __0.Characters.Cold(__result.Slot)!;
        var animal = typeof(CharacterCold).GetProperty(nameof(CharacterCold.Animal))!;
        animal.SetValue(cold, RuntimeHelpers.GetUninitializedObject(animal.PropertyType));
        return false;
    }
}
