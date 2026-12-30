using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

[Collection("settings")]
public sealed class KindnessAidWorldTests
{
    static readonly Type? itemUse = typeof(World).Assembly.GetType("Meitou.Simulation.Items.ItemUsed");

    [SkippableFact]
    public void Each_charge_is_attributed_to_its_current_patient_in_a_medic_chain()
    {
        if (itemUse is null || !LastingActors.Available) throw new SkipException("can't run here: itemUse is null || !LastingActors.Available");
        var deeds = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(deeds);
        var medic = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var first = W.Spawn(world, "Traveller", W.Bandits, Vector3.UnitX);
        var second = W.Spawn(world, "Traveller", W.Bandits, Vector3.UnitZ);
        var minor = W.Spawn(world, "Merchant", W.Bandits, -Vector3.UnitZ);
        foreach (var critical in new[] { first, second })
        {
            var health = world.Characters.Cold(critical.Slot)!.Medical!;
            health.Blood = 12;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(health, true);
        }
        world.Characters.Cold(minor.Slot)!.Medical!.Blood = 100;
        world.RunTicks(2);
        var kind = Enum.Parse(itemUse.GetProperty("Kind")!.PropertyType, "FirstAid");
        foreach (var patient in new[] { first, first, minor, second, second })
        {
            world.Characters.Cold(medic.Slot)!.TreatTarget = patient;
            AidUseWatch.Used(world, Activator.CreateInstance(itemUse, world.Tick, kind, "kit", medic, null, 0.25f, false)!);
        }

        Assert.Equal(new[] { LastingActors.Of(world.Characters.Cold(first.Slot)!),
            LastingActors.Of(world.Characters.Cold(second.Slot)!) }, deeds.Deeds.Kindness.People.Select(row => row.Actor));
    }

    // Meitou #4182 (2026-12-28): five of the squad on patients of one name in a minute, five lines in History. Each patient still remembers it.
    [SkippableFact]
    public void Several_medics_on_people_of_one_name_make_one_line_in_History()
    {
        if (itemUse is null || !LastingActors.Available) throw new SkipException("can't run here: itemUse is null || !LastingActors.Available");
        var deeds = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(deeds);
        var medics = new[] { W.Spawn(world, "Leaf", W.Player, Vector3.Zero), W.Spawn(world, "Bark", W.Player, new Vector3(3, 0, 0)) };
        var patients = new[] { W.Spawn(world, "Shek Warrior", W.Bandits, Vector3.UnitX), W.Spawn(world, "Shek Warrior", W.Bandits, Vector3.UnitZ) };
        foreach (var patient in patients)
        {
            var health = world.Characters.Cold(patient.Slot)!.Medical!;
            health.Blood = 12;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(health, true);
        }
        world.RunTicks(2);
        var kind = Enum.Parse(itemUse.GetProperty("Kind")!.PropertyType, "FirstAid");
        for (int i = 0; i < 2; i++)
        {
            world.Characters.Cold(medics[i].Slot)!.TreatTarget = patients[i];
            AidUseWatch.Used(world, Activator.CreateInstance(itemUse, world.Tick, kind, "kit", medics[i], null, 0.25f, false)!);
        }
        Assert.Equal(2, deeds.Deeds.Kindness.People.Count());
        Assert.Equal("Leaf kept Shek Warrior from bleeding out.",
            Assert.Single(deeds.Deeds.Record.History, h => h.Text.EndsWith("from bleeding out.", StringComparison.Ordinal)).Text);
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Aid_remembers_one_critical_outsider_and_carries_the_exact_patient_through_a_save(bool squadDownedPatient)
    {
        if (itemUse is null || !LastingActors.Available) throw new SkipException("can't run here: itemUse is null || !LastingActors.Available");
        var deeds = new LwDeedsSystem([], W.Data([]));
        using var world = W.World(deeds);
        world.GameHours = 145;
        var medic = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var patient = W.Spawn(world, "Ruka", W.Bandits, Vector3.UnitX);
        var other = W.Spawn(world, "Ruka", W.Bandits, Vector3.UnitZ);
        world.RunTicks(2);
        var cold = world.Characters.Cold(patient.Slot)!;
        cold.Medical!.Blood = 12;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(cold.Medical, true);
        var patientId = LastingActors.Grant(world, patient);
        var otherId = LastingActors.Grant(world, other);
        Assert.NotEqual(patientId, otherId);
        if (squadDownedPatient) deeds.HitResolved(world, W.Hit(world, medic, patient));

        world.Characters.Cold(medic.Slot)!.TreatTarget = patient;
        var kind = Enum.Parse(itemUse.GetProperty("Kind")!.PropertyType, "FirstAid");
        var use = Activator.CreateInstance(itemUse, world.Tick, kind, "kit", medic, null, 0.25f, false)!;
        AidUseWatch.Used(world, use);
        AidUseWatch.Used(world, use);
        using var save = new MemoryStream();
        deeds.Write(save);
        save.Position = 0;
        var restored = new LwDeedsSystem([], W.Data([]));
        restored.Read(save);

        var property = typeof(LwDeeds).GetProperty("Kindness", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(property);
        var book = property.GetValue(restored.Deeds)!;
        var people = (System.Collections.IEnumerable)book.GetType().GetProperty("People", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(book)!;
        var rows = people.Cast<object>().ToArray();
        if (squadDownedPatient) Assert.Empty(rows);
        else
        {
            var row = Assert.Single(rows);
            Assert.Equal(patientId, row.GetType().GetProperty("Actor")!.GetValue(row));
            Assert.Equal("Leaf", row.GetType().GetProperty("Helper")!.GetValue(row));
        }
    }
}
