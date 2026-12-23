using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F4 and F5: who sends men after the squad, and where those men go.</summary>
[Collection("settings")]
public sealed class OutlawReprisalWorldTests : IDisposable
{
    readonly (bool Reprisals, bool Camps) old = (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps);

    public OutlawReprisalWorldTests() => (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = (true, false);
    public void Dispose() => (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = old;

    static MemoryStream Saved(bool struck, bool enslaved, Vector2? party = null)
    {
        var save = new MemoryStream();
        using (var w = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(3);
            w.Write(0);                                    // camps
            w.Write(struck ? 1 : 0);
            if (struck) { w.Write(8); w.Write(100.0); w.Write(true); }
            w.Write(party is null ? 0 : 1);
            if (party is { } at) { w.Write(8); w.Write(198.0); w.Write(at.X); w.Write(at.Y); }
            w.Write(0);                                    // answered strikes
            if (enslaved) { w.Write(0x4C434844); w.Write(1); w.Write("kestrel"); w.Write((byte)OutlawHold.Enslaved); }
        }
        save.Position = 0;
        return save;
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void An_outlaw_in_slavers_chains_sends_no_men(bool enslaved, int parties)
    {
        var data = HuntersWorldTests.Data();
        var system = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [], "crew-t")], new PopulationSystem(data), data);
        using var world = W.World(system);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        world.GameHours = 200;
        using var save = Saved(struck: true, enslaved);
        system.Read(save);
        world.RunTicks(700);
        Assert.Equal(parties, world.Platoons.All.Count(p => p.TemplateId == "crew-t"));
    }

    // Nobody at the bar says where the camp is of someone sitting in slavers' chains.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Word_of_a_camp_is_only_of_an_outlaw_who_is_there(bool enslaved, bool told)
    {
        LwMod.Settings.OutlawCamps = true;
        var data = HuntersWorldTests.Data();
        var (towns, reach) = (OutlawCampsSystem.NewsTowns, LwMod.Settings.NewsReach);
        try
        {
            OutlawCampsSystem.NewsTowns = ["Squin"];
            LwMod.Settings.NewsReach = 10;
            var system = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [], "crew-t")], new PopulationSystem(data), data);
            using var world = W.World(system);
            var book = (CampBook)typeof(OutlawCampsSystem).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Single(f => f.FieldType == typeof(CampBook)).GetValue(system)!;
            book.Set(8, new CampEntry(6000, 2000, 0, 0));
            if (enslaved) book.Custody["kestrel"] = OutlawHold.Enslaved;
            var local = W.Spawn(world, "Local", W.Bandits, new Vector3(5000, 150, 2000));
            world.Uniques.Bind("kestrel", W.Spawn(world, "Kestrel", W.Bandits, new Vector3(6000, 150, 2000)));
            world.RunTicks(1);
            Assert.Equal(told, system.LocalReport(world, "Squin", world.Characters.Cold(local.Slot)!, new Vector3(5000, 150, 2000)) is not null);
        }
        finally { (OutlawCampsSystem.NewsTowns, LwMod.Settings.NewsReach) = (towns, reach); }
    }

    // The successor's contract and the talk about them ask whether they lead the gang now.
    [Theory]
    [InlineData(OutlawHold.Free, true)]
    [InlineData(OutlawHold.Jailed, true)]          // as in the build before: only chains change it
    [InlineData(OutlawHold.Enslaved, false)]
    public void A_successor_in_chains_leads_nobody(object hold, bool leads)
    {
        var data = HuntersWorldTests.Data();
        var system = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [], "crew-t", new("Wren", "wren", "wren-squad"))], new PopulationSystem(data), data);
        using var world = W.World(new LwSystem(null, null, data), system);
        world.Uniques.Bind("wren", W.Spawn(world, "Wren", W.Bandits, default));
        world.RunTicks(1);
        LwState.For(world).Core.Set("@succup 8", 1);
        var book = (CampBook)typeof(OutlawCampsSystem).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(CampBook)).GetValue(system)!;
        if ((OutlawHold)hold != OutlawHold.Free) book.Custody["wren"] = (OutlawHold)hold;
        Assert.True(system.SuccessorActive(world, 8));
        Assert.Equal(leads, system.SuccessorLeads(world, 8));
    }
}
