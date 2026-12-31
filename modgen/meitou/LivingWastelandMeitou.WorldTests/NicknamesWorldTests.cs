using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using Xunit;
using SimWorld = Meitou.Simulation.World;

[Collection("settings")]
public sealed class NicknamesWorldTests : IDisposable
{
    static readonly Vector3 Camp = new(14000, 150, 14000);
    readonly (bool On, int Talk) before = (LwMod.Settings.SquadNicknames, LwMod.Settings.Talk);
    readonly Action<string> log = LwMod.Log;
    readonly List<string> lines = [];

    public NicknamesWorldTests()
    {
        (LwMod.Settings.SquadNicknames, LwMod.Settings.Talk) = (true, 100);
        LwMod.Log = lines.Add;
    }

    public void Dispose()
    {
        (LwMod.Settings.SquadNicknames, LwMod.Settings.Talk) = before;
        LwMod.Log = log;
    }

    string[] Called => [.. lines.Where(l => l.StartsWith("nicknames: ", StringComparison.Ordinal))];

    internal static (SimWorld World, LwDeedsSystem Deeds, CharacterId Leaf, CharacterId Ruka) Scene(float apart = 50, bool downed = true)
    {
        var deeds = new LwDeedsSystem([], null);
        var world = W.World(deeds, new LwSystem(null, null, null));
        var leaf = W.Spawn(world, "Leaf", W.Player, Camp);
        var ruka = W.Spawn(world, "Ruka", W.Player, Camp + Vector3.UnitX * apart);
        world.GameHours = 100;
        world.RunTicks(31);
        if (downed) for (int i = 0; i < 6; i++) deeds.Deeds.Record.Downed("Ruka");
        return (world, deeds, leaf, ruka);
    }

    static string? Barking(SimWorld world, CharacterId who)
    {
        var barks = (IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        return barks.Contains(who) ? barks[who]!.ToString() : null;
    }

    [Fact]
    public void An_old_squadmate_is_named_answers_and_is_left_alone_for_hours()
    {
        var (world, deeds, leaf, ruka) = Scene();
        using var _ = world;
        world.RunTicks(1000);
        Assert.Empty(Called);                                             // days together count, not minutes
        world.GameHours = 400;
        world.RunTicks(901);
        Assert.Equal(["nicknames: Leaf called Ruka Kipper"], Called);
        Assert.Contains("fish on a slab", Barking(world, leaf));
        world.RunTicks(240);
        Assert.NotNull(Barking(world, ruka));
        world.RunTicks(2700);
        Assert.Single(Called);
        Assert.DoesNotContain(deeds.Deeds.Record.History, h => h.Text.Contains("Kipper"));

        using var saved = new MemoryStream();                             // a load doesn't start the names over
        deeds.Write(saved);
        saved.Position = 0;
        deeds.Read(saved);
        world.RunTicks(901);
        Assert.Single(Called);
        world.GameHours += 20;
        world.RunTicks(901);
        Assert.Equal(2, Called.Length);
        Assert.DoesNotContain("fish on a slab", Barking(world, leaf) ?? "");
    }

    [Theory]
    [InlineData("off")]
    [InlineData("quiet")]
    [InlineData("death")]
    [InlineData("far")]
    [InlineData("fighting")]
    [InlineData("nothing to say")]
    [InlineData("hurt")]
    [InlineData("caged")]
    [InlineData("carried")]
    public void Nobody_jokes_when_its_not_the_time(string why)
    {
        var (world, deeds, leaf, ruka) = Scene(why == "far" ? 400 : 50, why != "nothing to say");
        using var _ = world;
        world.GameHours = 400;
        if (why == "off") LwMod.Settings.SquadNicknames = false;
        if (why == "quiet") LwMod.Settings.Talk = 0;
        if (why == "death") deeds.Deeds.Record.Died("Beep", 350, "Squin", "Bandit", "Dust Bandits", "b");
        if (why == "fighting") world.Characters.Cold(ruka.Slot)!.InCombat = true;
        if (why is "hurt" or "caged" or "carried")
        {
            var friend = W.Spawn(world, "Beep", W.Player, Camp + Vector3.UnitZ * 20);
            if (why == "caged") PrisonerCasesWorldTests.Cage(world, "theirs", friend, W.Bandits);
            else typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(friend.Slot)!.Medical, true);
            if (why == "carried") world.Characters.Cold(friend.Slot)!.CarriedBy = leaf;
        }
        world.RunTicks(1801);
        Assert.Empty(Called);
    }

    /// <summary>A baby of Children of Kenshi: one of the squad, asleep for weeks on its mother's arm.</summary>
    internal static CharacterId Baby(SimWorld world, Vector3 at, CharacterId? mother = null)
    {
        var baby = W.Spawn(world, "Pip", W.Player, at);
        var cold = world.Characters.Cold(baby.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(cold.Medical, true);
        var look = new Meitou.Data.Fcs.FcsRecord { StringId = "", Name = "", RecordType = default };
        look.Floats[Babies.Mark] = 1;
        var drawn = (Meitou.Data.Characters.CharacterAppearance)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
            typeof(Meitou.Data.Characters.CharacterAppearance));
        typeof(Meitou.Data.Characters.CharacterAppearance).GetProperty("Body")!.SetValue(drawn, new Meitou.Data.Characters.AppearanceFile { Record = look });
        cold.Appearance = drawn;
        if (mother is { } hers) (world.Characters.Cold(hers.Slot)!.Carrying, cold.CarriedBy) = (baby, hers);
        return baby;
    }

    [Fact]
    public void A_baby_on_its_mothers_arm_is_nobody_hurt()
    {
        var (world, deeds, leaf, ruka) = Scene();
        using var _ = world;
        Baby(world, Camp + Vector3.UnitZ * 20, leaf);
        world.GameHours = 400;
        world.RunTicks(1801);
        Assert.Equal(["nicknames: Leaf called Ruka Kipper"], Called);
        Assert.Equal(0, deeds.Deeds.Record.Members.GetValueOrDefault("Leaf")?.SecondsOf(NicknameRules.Carrying) ?? 0);
        Assert.Equal(0, deeds.Deeds.Record.Members.GetValueOrDefault("Pip")?.TimesDowned ?? 0);
    }

    /// <summary>That mod calls every one of them "Baby" until it can walk, and only then asks for a name.</summary>
    [Fact]
    public void A_baby_named_when_it_can_walk_is_no_news()
    {
        var (world, deeds, leaf, _) = Scene(downed: false);
        using var w = world;
        var cold = world.Characters.Cold(Baby(world, Camp + Vector3.UnitZ * 20, leaf).Slot)!;
        world.RunTicks(60);
        world.GameHours += 500;
        world.RunTicks(60);
        (cold.Appearance, cold.Name) = (null, "Ada");
        world.RunTicks(60);
        cold.Name = "Adabel";                                             // and changed at once in the window it opens
        world.RunTicks(60);
        Assert.DoesNotContain(deeds.Deeds.Record.HistoryLines(), l => l.Contains("goes by"));
        world.GameHours += 5;
        world.RunTicks(60);
        cold.Name = "Pip";
        world.RunTicks(60);
        Assert.Contains(deeds.Deeds.Record.HistoryLines(), l => l.Contains("Adabel goes by Pip now."));
    }

    [Fact]
    public void The_record_learns_who_carries_who_sat_in_a_cell_and_who_lay_hurt()
    {
        var (world, deeds, leaf, ruka) = Scene(downed: false);
        using var _ = world;
        double Of(string who, string what) => deeds.Deeds.Record.Members.GetValueOrDefault(who)?.SecondsOf(what) ?? 0;
        CharacterCold carrier = world.Characters.Cold(leaf.Slot)!, hurt = world.Characters.Cold(ruka.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(hurt.Medical, true);
        (carrier.Carrying, hurt.CarriedBy) = (ruka, leaf);
        world.RunTicks(120);
        (carrier.Carrying, hurt.CarriedBy) = (CharacterId.None, CharacterId.None);
        Assert.InRange(Of("Leaf", NicknameRules.Carrying), 2, 5);

        var leg = new HealthPart(new BodyPartTemplate { StringId = "left", Name = "Left leg", Type = BodyPartType.Leg, CollapsePart = 0x20 }, 1, 100) { Flesh = 30 };
        hurt.Medical = new MedicalState([leg]);
        hurt.InSomething = HeldState.Bed;
        world.RunTicks(120);
        Assert.InRange(Of("Ruka", NicknameRules.Abed), 2, 5);
        hurt.InSomething = HeldState.None;

        PrisonerCasesWorldTests.Cage(world, "own", leaf);
        world.RunTicks(120);
        Assert.Equal(0, Of("Leaf", NicknameRules.Cell));
        PrisonerCasesWorldTests.Cage(world, "theirs", leaf, W.Bandits);
        world.RunTicks(120);
        Assert.InRange(Of("Leaf", NicknameRules.Cell), 2, 5);
    }

    [Theory]
    [InlineData("Booked", "Theft", 1)]
    [InlineData("Booked", "Assault", 0)]
    [InlineData("Witnessed", "Theft", 0)]
    public void A_booked_theft_counts_as_being_caught(string kind, string code, int caught)
    {
        var (world, deeds, leaf, _) = Scene(downed: false);
        using var __ = world;
        var type = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent")!;
        var p = type.GetConstructors().Single(c => c.GetParameters().Length == 7).GetParameters();
        LifecycleWatch.Crime(world, Activator.CreateInstance(type, world.Tick, Enum.Parse(p[1].ParameterType, kind), leaf,
            Enum.Parse(p[3].ParameterType, code), W.Bandits, 2500, CharacterId.None)!);
        Assert.Equal(caught, deeds.Deeds.Record.Members.GetValueOrDefault("Leaf")?.SecondsOf(NicknameRules.Caught) ?? 0);
    }
}
