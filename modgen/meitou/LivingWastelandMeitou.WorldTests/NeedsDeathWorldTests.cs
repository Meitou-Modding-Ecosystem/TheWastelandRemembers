using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

// Flesh and Fear kills with MedicalState.Kill, which the death notice calls a vital part: its needs' status effects say what it was, unless a
// wound did it. The effects are made here with that mod's ids, as it isn't loaded.
[Collection("settings")]
public sealed class NeedsDeathWorldTests
{
    [SkippableTheory]
    [InlineData("thirsty", 2, false, "Died of thirst")]
    [InlineData("hot", 2, false, "Died of the heat")]
    [InlineData("cold", 2, false, "Froze to death")]
    [InlineData("blood-poisoning", 2, false, "Died of blood poisoning")]
    [InlineData("thirsty", 1, false, "Died of their wounds")]       // thirsty, but not dying of it
    [InlineData("thirsty", 2, true, "Died of their wounds")]        // dying of thirst, and a wound got there first
    [InlineData(null, 0, false, "Died of their wounds")]
    public void Someone_the_elements_killed_did_not_die_of_wounds(string? need, int stage, bool wound, string told)
    {
        var sim = typeof(World).Assembly;
        var payload = sim.GetType("Meitou.Simulation.Bodies.CharacterDeath");
        var kind = sim.GetType("Meitou.Simulation.Bodies.StatusEffect");
        if (payload is null || kind?.GetProperty("MaxStacks") is null) throw new SkipException("checked in part: this Meitou has no such status effects");

        var world = W.World();
        var deeds = new LwDeeds([], W.Data([]));
        LwDeeds.Register(world, deeds);
        var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(0, 150, 0));
        var cold = world.Characters.Cold(ruka.Slot)!;
        cold.Stats ??= new CharacterStats();
        if (need is not null) Put(world, ruka, need, stage);
        if (wound)
        {
            var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100);
            chest.Flesh = -chest.MaxHp - 5;
            cold.Medical = new MedicalState([chest]);
        }
        cold.Medical!.Kill();

        Enum Parse(string type, string name) => (Enum)Enum.Parse(payload.GetProperty(type)!.PropertyType, name);
        var death = payload.GetConstructors().Single(c => c.GetParameters().Length == 9)
            .Invoke([world.Tick, ruka, "r-Ruka", W.Player, -1, Parse("Cause", "VitalPart"), Parse("Site", "Other"), CharacterId.None, -1]);
        var watch = DeathNotices.BuildWatch()!;
        watch.GetInterface("ICharacterDeathObserver")!.GetMethod("Died")!.Invoke(Activator.CreateInstance(watch)!, [world, death]);
        deeds.Record.Died("Ruka", 48, "the wilds", null, null, null);
        Assert.Equal(told, Assert.Single(deeds.Record.FallenMembers).Cause);
    }

    /// <summary>The bench's first death in the Iron Valleys (2026-12-30): the rain on every part alike, and the Fallen page said wounds.</summary>
    [SkippableTheory]
    [InlineData(false, "Died of acid burns")]
    [InlineData(true, "Died of their wounds")]          // the wound had killed them already
    public void Someone_the_acid_rain_killed_did_not_die_of_wounds(bool wound, string told)
    {
        var payload = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.CharacterDeath");
        if (payload is null) throw new SkipException("this Meitou has no death notice");
        var world = W.World();
        var deeds = new LwDeeds([], W.Data([]));
        LwDeeds.Register(world, deeds);
        var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(0, 150, 0));
        HealthPart Part(string name, bool vital) => new(new BodyPartTemplate { StringId = name, Name = name, Vital = vital }, 1, 100);
        var body = new MedicalState([Part("Head", true), Part("Chest", true), Part("Stomach", true), Part("Left Arm", false)]);
        world.Characters.Cold(ruka.Slot)!.Medical = body;
        if (wound) body.Parts[1].Flesh = -body.Parts[1].MaxHp - 5;
        for (int i = 0; i < 100 && !body.Parts.Any(p => p.IsVital && p.Flesh - p.Stun < -p.MaxHp); i++)
            body.AcidRain(60, 0, new Meitou.Data.Gameplay.GameConstants());
        if (wound) body.AcidRain(60, 0, new Meitou.Data.Gameplay.GameConstants());
        body.Kill();
        Enum Parse(string type, string name) => (Enum)Enum.Parse(payload.GetProperty(type)!.PropertyType, name);
        var death = payload.GetConstructors().Single(c => c.GetParameters().Length == 9)
            .Invoke([world.Tick, ruka, "r-Ruka", W.Player, -1, Parse("Cause", "VitalPart"), Parse("Site", "Other"), CharacterId.None, -1]);
        var watch = DeathNotices.BuildWatch()!;
        watch.GetInterface("ICharacterDeathObserver")!.GetMethod("Died")!.Invoke(Activator.CreateInstance(watch)!, [world, death]);
        deeds.Record.Died("Ruka", 48, "the wilds", null, null, null);
        Assert.Equal(told, Assert.Single(deeds.Record.FallenMembers).Cause);
    }

    static void Put(World world, CharacterId who, string need, int stage)
    {
        var sim = typeof(World).Assembly;
        var kind = sim.GetType("Meitou.Simulation.Bodies.StatusEffect")!;
        string id = "fleshandfear." + need;
        var all = sim.GetType("Meitou.Simulation.Bodies.StatusEffects")!;
        object? effect = all.GetMethod("Find")!.Invoke(null, [id]);
        if (effect is null)
        {
            effect = Activator.CreateInstance(kind, id, need)!;
            kind.GetProperty("MaxStacks")!.SetValue(effect, 2);
            var stacking = kind.GetProperty("Stacking")!;
            stacking.SetValue(effect, Enum.Parse(stacking.PropertyType, "Stack"));
            all.GetMethod("Add", [kind])!.Invoke(null, [effect]);
        }
        Assert.Equal(true, kind.GetMethod("Apply")!.Invoke(effect, [world, who, 0.05, stage]));
    }

    [SkippableTheory]
    [InlineData("thirsty", 2, 0)]
    [InlineData("thirsty", 1, 1)]
    [InlineData(null, 0, 1)]
    public void A_collapse_from_thirst_is_no_beating(string? need, int stage, int downed)
    {
        if (typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.StatusEffect")?.GetProperty("MaxStacks") is null)
            throw new SkipException("checked in part: this Meitou has no such status effects");
        var deeds = new LwDeedsSystem([], null);
        using var world = W.World(deeds);
        var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(14000, 150, 14000));
        world.RunTicks(120);
        var cold = world.Characters.Cold(ruka.Slot)!;
        cold.Stats ??= new CharacterStats();
        if (need is not null) Put(world, ruka, need, stage);
        cold.Medical!.KnockOut(30, []);
        world.RunTicks(90);
        Assert.True(cold.Medical.Incapacitated);
        Assert.Equal(downed, deeds.Deeds.Record.Member("Ruka").TimesDowned);
    }
}
