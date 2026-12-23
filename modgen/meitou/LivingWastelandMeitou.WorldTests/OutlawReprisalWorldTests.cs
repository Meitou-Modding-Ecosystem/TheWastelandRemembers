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

    [Theory]
    [InlineData(0, true)]              // in the open
    [InlineData(5000, false)]          // in the middle of Squin
    public void An_outlaws_men_wait_outside_the_town_the_squad_is_in(float squadX, bool comes)
    {
        var data = HuntersWorldTests.Data();
        var system = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [], "crew-t")], new PopulationSystem(data), data);
        using var world = W.World(system);
        var leaf = new Vector3(squadX, 150, 2000);
        W.Spawn(world, "Leaf", W.Player, leaf);
        world.GameHours = 200;
        using var save = Saved(struck: false, enslaved: false, party: new(20000, 2000));
        system.Read(save);
        var lines = new List<string>();
        var log = LwMod.Log;
        try
        {
            LwMod.Log = lines.Add;
            world.RunTicks(700);
        }
        finally { LwMod.Log = log; }
        Assert.Single(world.Platoons.All, p => p.TemplateId == "crew-t" && !p.Dead);
        Assert.Equal(!comes, lines.Any(l => l.Contains("waits outside Squin")));
    }
}
