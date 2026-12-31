using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Locks;
using Xunit;

// Amputations (SurgeryLink.cs): a squadmate who has an arm taken off on an operating table lost it all the same, but no town took it: no
// scar there, and History says it was amputated. The same loss anywhere else is the ordinary one. Both of TWR's ways of noticing a lost
// limb are checked: Meitou's limb event (0.23+) and the once-a-second squad look.
[Collection("settings")]
public class SurgeryWorldTests
{
    static (World World, LwDeedsSystem Deeds, HealthPart Arm) Squadmate(string? lyingOn, bool limbEvents)
    {
        var deeds = new LwDeedsSystem([], W.Data([]));
        var systems = new List<ITickSystem> { deeds };
        if (limbEvents && LifecycleWatch.BuildWatches().TryGetValue("Limb", out var watch)) systems.Add((ITickSystem)Activator.CreateInstance(watch)!);
        var world = W.World([.. systems]);
        var at = new Vector3(100, 150, 0);
        var leaf = W.Spawn(world, "Leaf", W.Player, at);
        var arm = new HealthPart(new BodyPartTemplate { StringId = "left-arm", Name = "Left Arm", Type = BodyPartType.Arm }, 1, 100);
        var cold = world.Characters.Cold(leaf.Slot)!;
        cold.Medical = new MedicalState([arm]);
        if (lyingOn is not null)
        {
            var site = new BuildSite { Id = "clinic", Record = "clinic", Position = at, Materials = [], Complete = true, Owner = W.Player };
            world.Buildings.Add(site);
            var table = new Fixture { Id = "table", Building = site.Id, Kind = FixtureKind.Bed, RecordId = lyingOn, Position = at, Owner = W.Player };
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", fields)!.GetValue(world.Fixtures)!).Add(table);
            ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", fields)!.GetValue(world.Fixtures)!).Add(table.Id, table);
            cold.InSomething = HeldState.Bed;
            cold.InWhat = table.Id;
        }
        world.RunTicks(31);
        return (world, deeds, arm);
    }

    static SquadRecord Cut((World World, LwDeedsSystem Deeds, HealthPart Arm) s)
    {
        s.Arm.Limb = LimbState.Stump;
        s.World.RunTicks(31);
        return s.Deeds.Deeds.Record;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_arm_taken_on_an_operating_table_is_amputated_not_lost_to_the_town(bool limbEvents)
    {
        var record = Cut(Squadmate("1-OperatingTables.mod", limbEvents));
        Assert.Equal(1, record.Members["Leaf"].LimbsLost);
        Assert.Empty(record.Members["Leaf"].Scars);
        Assert.Contains(record.History, h => h.Text.Contains("had an arm amputated"));

        var control = Cut(Squadmate(null, limbEvents));                         // the same loss off the table
        Assert.Equal(1, control.Members["Leaf"].LimbsLost);
        Assert.Contains(control.History, h => h.Text.Contains("lost an arm"));
        Assert.DoesNotContain(control.History, h => h.Text.Contains("amputated"));

        var bed = Cut(Squadmate("17-gamedata.base", limbEvents));               // an ordinary bed is no operating table
        Assert.DoesNotContain(bed.History, h => h.Text.Contains("amputated"));
    }

    [Fact]
    public void A_limb_the_engine_reports_as_surgery_is_amputated_wherever_the_patient_lies()
    {
        // Amputations 1.2.0 on Meitou 0.33 takes limbs through LimbSurgery, whose limb event says "Surgery": TWR read that as an ordinary
        // loss, with a scar against the town, because only a blank or "Other" cause on an operating table counted as surgery
        var deeds = new LwDeedsSystem([], W.Data([]));
        var world = W.World(deeds);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(100, 150, 0));
        var cold = world.Characters.Cold(leaf.Slot)!;
        world.RunTicks(31);
        typeof(LwDeedsSystem).GetField("observeLimbs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(deeds, true);
        deeds.LimbLost(world, leaf, cold, "arm", "Surgery", CharacterId.None);
        var record = deeds.Deeds.Record;
        Assert.Equal(1, record.Members["Leaf"].LimbsLost);
        Assert.Empty(record.Members["Leaf"].Scars);
        Assert.Contains(record.History, h => h.Text.Contains("had an arm amputated"));
    }
}
