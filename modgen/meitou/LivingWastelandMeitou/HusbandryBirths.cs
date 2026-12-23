using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

/// <summary>Records the successful spawn inside Husbandry's breeding routine. The native spawn also serves capsules and other mods.</summary>
internal static class HusbandryBirths
{
    static readonly HashSet<Assembly> inspected = [];

    internal static void Install()
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var husbandry = assemblies.FirstOrDefault(a => a.GetName().Name == "Husbandry");
        // Reflection into breeding needs Animal Behaviors. A capsule-only consumer can load Husbandry before it.
        if (husbandry is null || !assemblies.Any(a => a.GetName().Name == "AnimalBehaviors")) return;
        lock (inspected)
        {
            if (!inspected.Add(husbandry)) return;
            try
            {
                var birth = husbandry.GetType("Husbandry.Breeding")?.GetMethod("Birth", BindingFlags.Instance | BindingFlags.NonPublic);
                var args = birth?.GetParameters();
                if (birth is null || birth.ReturnType != typeof(void) || args is not { Length: 3 } ||
                    args[0].ParameterType != typeof(World) || args[2].ParameterType != typeof(PopulationSystem))
                    return;

                new Harmony("livingwasteland.husbandrybirths").Patch(birth,
                    transpiler: new HarmonyMethod(typeof(HusbandryBirths), nameof(ObserveBirthSpawn)));
            }
            catch (Exception e)
            {
                LwMod.Log($"husbandry births: unable to attach to breeding ({e.GetBaseException().Message})");
            }
        }
    }

    static IEnumerable<CodeInstruction> ObserveBirthSpawn(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var spawn = typeof(PopulationSystem).GetMethod("SpawnIntoPlayerSquad",
            [typeof(World), typeof(int), typeof(string), typeof(Vector2), typeof(float)]);
        if (spawn is null || spawn.ReturnType != typeof(CharacterId) || code.Count(i => i.Calls(spawn)) != 1)
            return code;

        int afterSpawn = code.FindIndex(i => i.Calls(spawn)) + 1;
        code.InsertRange(afterSpawn,
        [
            new(OpCodes.Dup),     // Husbandry still gets the original result for its own checks and hitching.
            new(OpCodes.Ldarg_1), // Birth's first argument is the world.
            new(OpCodes.Call, AccessTools.Method(typeof(HusbandryBirths), nameof(Record))),
        ]);
        return code;
    }

    static void Record(CharacterId pup, World world)
    {
        if (!LwMod.Settings.AnimalCompanions || pup.IsNone || LwDeeds.For(world) is not { } deeds) return;
        try
        {
            var characters = world.Characters;
            if (!characters.TryResolveNext(pup, out int slot) ||
                characters.Cold(slot) is not { IsPlayer: true, Animal: not null } animal)
                return;

            var at = characters.Next[slot].Position;
            string place = world.Buildings.Towns
                .Where(t => t.Owner == world.Player.Faction &&
                    Vector2.DistanceSquared(new(t.Position.X, t.Position.Z), new(at.X, at.Z)) <= t.Radius * t.Radius)
                .MinBy(t => Vector2.DistanceSquared(new(t.Position.X, t.Position.Z), new(at.X, at.Z)))?.Name
                ?? deeds.TownAt(at).Town ?? PlaceWords.Wilds;
            string member = deeds.Who(world, pup, animal, markCompanion: true);
            deeds.Record.Note(UiLanguage.Format("{0} was born {1}.", animal.Name, PlaceWords.At(place)), world.GameHours, place, [member]);
        }
        catch (Exception e)
        {
            LwMod.Log($"husbandry births: unable to record pup ({e.GetBaseException().Message})");
        }
    }
}
