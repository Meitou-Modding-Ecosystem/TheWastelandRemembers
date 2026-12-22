using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class LivingVoicesWorldTests
{
    [SkippableFact]
    public void The_confirmed_release_uses_the_actual_releasers_lasting_id_once()
    {
        if (!LastingActors.Available || !KindnessReleases.NativeCauseAvailable ||
            !LifecycleWatch.BuildWatches().TryGetValue("Held", out var watch)) throw new SkipException("can't run here: !LifecycleWatch.BuildWatches().TryGetValue('Held', out var watch))");
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker, (ITickSystem)Activator.CreateInstance(watch)!);
        var at = PrisonerDealsWorldTests.At;
        W.Spawn(world, "Bystander", W.Player, at);
        var helper = W.Spawn(world, "Leaf", W.Player, at);
        var captive = W.Spawn(world, "Prisoner", W.Bandits, at);
        var cage = PrisonerDealsWorldTests.Hold(world, captive);
        cage.Owner = W.Bandits;
        cage.Lock!.Locked = false;
        world.RunTicks(2);

        using var api = new Fake(world);
        Assert.True(W.FreePrisoner(world, helper, W.Player, captive));
        world.RunTicks(121);

        Assert.Equal(1, tracker.Deeds.Kindness.Freed);
        Assert.Contains(tracker.Deeds.Record.History, row => row.Text == "Leaf freed Prisoner.");
        var received = Assert.Single(Fake.Received);
        Assert.Equal("FreedFromCage", received.Kind);
        Assert.Equal(LastingActors.Of(world.Characters.Cold(captive.Slot)!), received.Observer);
        Assert.Equal(LastingActors.Of(world.Characters.Cold(helper.Slot)!), received.Target);
        Assert.NotEqual(0UL, received.Target);
    }

    [SkippableFact]
    public void An_observed_squad_death_reaches_living_voices_without_enabling_squad_chatter()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        var saved = LwMod.Settings.SquadMemories;
        try
        {
            LwMod.Settings.SquadMemories = false;
            var tracker = new LwDeedsSystem([], W.Data([]));
            using var world = W.World(tracker);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            W.Spawn(world, "Bo", W.Player, Vector3.One);
            var fallen = W.Spawn(world, "Ruka", W.Player, Vector3.UnitX);
            world.RunTicks(91);
            using var api = new Fake(world);
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!
                .SetValue(world.Characters.Cold(fallen.Slot)!.Medical, true);
            world.RunTicks(182);

            var received = Assert.Single(Fake.Received);
            Assert.Equal(("LostMutualFriend", "Ruka"), (received.Kind, received.Detail));
            Assert.Single(tracker.Deeds.Record.FallenMembers);
            Assert.Contains(tracker.Deeds.Record.History, row => row.Text.Contains("Ruka"));
        }
        finally { LwMod.Settings.SquadMemories = saved; }
    }

    [SkippableTheory]
    [InlineData("new")]
    [InlineData("native")]
    [InlineData("unready")]
    [InlineData("uncovered")]
    public void Only_shared_death_memories_replace_the_squads_own_remembrance(string scene)
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        var tracker = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(tracker);
        var speaker = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var listener = W.Spawn(world, "Bo", W.Player, Vector3.One);
        world.RunTicks(2);
        using var api = new Fake(world);
        Fake.IsActive = scene != "unready";
        Fake.Coverage = scene != "uncovered";

        string key = tracker.Deeds.Who(world.Characters.Cold(speaker.Slot)!);
        tracker.Deeds.Record.Died("Ruka", 30, "Squin", "Bandit", "Dust Bandits", "bandit-chief");
        tracker.Deeds.Record.Avenge(key, "Bandit", "Dust Bandits", "bandit-chief");
        world.GameHours = 150;
        if (scene == "native") Fake.Native = new([new("LostMutualFriend", 30, "Ruka")]);

        SquadMemories.Look(world, tracker.Deeds);
        SquadMemories.Look(world, tracker.Deeds);

        if (scene == "new")
        {
            var received = Assert.Single(Fake.Received);
            Assert.Equal(("LostMutualFriend", "Ruka"), (received.Kind, received.Detail));
            Assert.Equal(LastingActors.Of(world.Characters.Cold(speaker.Slot)!), received.Observer);
            Assert.Equal(LastingActors.Of(world.Characters.Cold(listener.Slot)!), received.Target);
        }
        else Assert.Empty(Fake.Received);
        var barks = (IDictionary)typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        Assert.Equal(scene is "unready" or "uncovered", barks.Contains(speaker));
        Assert.Single(tracker.Deeds.Record.FallenMembers);
    }

    public sealed class Fake : IDisposable
    {
        static World? owner;
        static bool installed;
        public static bool IsActive, Coverage;
        public static List<string> Topics = [];
        public static readonly List<(ulong Observer, ulong Target, string Kind, string Detail)> Received = [];
        public sealed record Memory(string Kind, double GameHours, string Detail);
        public sealed record Relationship(List<Memory> Memories);
        public static Relationship? Native;

        public Fake(World world)
        {
            owner = world;
            Received.Clear();
            Native = null;
            IsActive = Coverage = true;
            Topics = [];
            if (installed) return;
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("LivingVoices"), AssemblyBuilderAccess.Run);
            var type = assembly.DefineDynamicModule("Stub").DefineType("LivingVoices.LivingVoicesApi", TypeAttributes.Public);
            type.DefineField("ApiVersion", typeof(int), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault)
                .SetConstant(1);
            foreach (var name in new[] { nameof(IsReady), nameof(IsMemoryKindCovered), nameof(RecordEventByName), nameof(GetBond), nameof(CoveredTopics) })
            {
                var forward = typeof(Fake).GetMethod(name)!;
                var parameters = forward.GetParameters().Select(p => p.ParameterType).ToArray();
                var il = type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, forward.ReturnType, parameters).GetILGenerator();
                for (short i = 0; i < parameters.Length; i++) il.Emit(OpCodes.Ldarg, i);
                il.Emit(OpCodes.Call, forward);
                il.Emit(OpCodes.Ret);
            }
            type.CreateType();
            installed = true;
        }

        public static bool IsReady(World world) => IsActive && ReferenceEquals(world, owner);
        public static bool IsMemoryKindCovered(string kind) => Coverage;
        public static IReadOnlyList<string> CoveredTopics() => Topics;
        public static Relationship? GetBond(World world, ulong observer, ulong target) => Native;
        public static bool RecordEventByName(World world, ulong observer, ulong target, int warmth, int trust, int respect,
            string kind, string detail, int strength)
        {
            Received.Add((observer, target, kind, detail));
            return true;
        }

        public void Dispose() => owner = null;
    }
}
