using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

/// <summary>What the squad's record makes of fights and deaths (SWEEP.md F14, F23, F24, F25).</summary>
public sealed class SquadFeudWorldTests
{
    [Theory]
    [InlineData(3, 2, false)]          // three bandits, two of ours down, the last one ran out of their sight
    [InlineData(0, 2, true)]           // the same, but the only bandit is the one who went down
    [InlineData(1, 0, true)]           // one of two bandits ran
    public void Running_from_a_lost_fight_is_not_a_win(int left, int ourDown, bool won)
    {
        var tracker = new LwDeedsSystem([], null);
        using var world = W.World(tracker);
        string[] names = ["Leaf", "Ruka", "Beep"];
        var squad = names.Select((n, i) => W.Spawn(world, n, W.Player, new Vector3(i * 10, 0, 0))).ToArray();
        var beaten = W.Spawn(world, "Bandit", W.Bandits, new Vector3(0, 0, 900));
        var others = Enumerable.Range(0, left).Select(i => W.Spawn(world, "Bandit", W.Bandits, new Vector3(i * 20, 0, 950))).ToArray();
        foreach (var id in squad) world.Characters.Cold(id.Slot)!.InCombat = true;
        world.RunTicks(31);
        foreach (var id in others) tracker.HitResolved(world, W.Hit(world, id, squad[0]));
        tracker.HitResolved(world, W.Hit(world, squad[0], beaten));
        tracker.Deeds.Record.Knockout("Leaf");
        Down(world, beaten);
        for (int i = 0; i < ourDown; i++) Down(world, squad[i + 1]);
        foreach (var id in squad) world.Characters.Cold(id.Slot)!.InCombat = false;
        world.RunTicks(30 * 8);

        Assert.False(tracker.Deeds.Record.InFight);
        Assert.Equal(won ? 1 : 0, tracker.Deeds.Record.Member("Leaf").FightsWon);
        Assert.Equal(won && ourDown == 2 ? 1 : 0, tracker.Deeds.Record.Member("Leaf").LastStands);
    }

    static void Down(World world, CharacterId id)
    {
        var medical = world.Characters.Cold(id.Slot)!.Medical;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(medical, true);
        typeof(MedicalState).GetProperty(nameof(MedicalState.KoTimer))!.SetValue(medical, 10000f);
    }

    [SkippableFact]
    public void Only_the_one_who_did_it_avenges_a_squadmate()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        var data = W.Data([]);
        var tracker = new LwDeedsSystem([], data);
        using var world = W.World(tracker);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var killer = W.Spawn(world, "Dust Bandit", W.Bandits, Vector3.UnitX * 50);
        var other = W.Spawn(world, "Dust Bandit", W.Bandits, Vector3.UnitX * 90);
        world.RunTicks(31);
        var record = tracker.Deeds.Record;
        string mark = LwDeedsSystem.KillerMark(world, killer, world.Characters.Cold(killer.Slot)!)!;
        record.Died("Ruka", 10, "Squin", "Dust Bandit", "Dust Bandits", null, killerMark: mark);

        // through a save, as the lasting id is
        using var save = new MemoryStream();
        using (var w = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true)) record.Write(w);
        save.Position = 0;
        using (var r = new BinaryReader(save)) Assert.True(record.Read(r));

        Kill(other);
        Assert.Null(Assert.Single(record.FallenMembers).AvengedBy);
        Kill(killer);
        Assert.Equal("Leaf", Assert.Single(record.FallenMembers).AvengedBy);

        void Kill(CharacterId id)
        {
            tracker.HitResolved(world, W.Hit(world, leaf, id));
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(id.Slot)!.Medical, true);
            world.RunTicks(61);
        }
    }

    [Fact]
    public void A_theft_from_a_guild_shop_leaves_the_towns_heat_with_the_town()
    {
        var data = HuntersWorldTests.Data(townFaction: "United Cities");
        var deeds = new LwDeeds([], data);
        string node = deeds.PriceNode(0);
        deeds.Heat.AddCrime("Squin", "United Cities", 20, node);
        deeds.Heat.AddCrime("Squin", "Traders Guild", 2, node);
        Assert.Equal(22, deeds.Heat.Here("Squin"));
        Assert.Equal(11, deeds.Heat.For(null, "United Cities"));           // the other towns still hear of it
        Assert.Equal(0, deeds.Heat.For(null, "Traders Guild"));
        Assert.Equal(2, deeds.Heat.HereOwned(node, "Traders Guild"));      // the guild's own prices keep their share
        Assert.Equal(11, deeds.Heat.Settle("Squin", "United Cities"));
    }

    sealed class Commander { public int Faction = W.Bandits, TargetTown; public bool Won; public string Reason = "Losses"; }
    sealed class FakeRaidCommander { readonly IDictionary commanders; public FakeRaidCommander(Commander c) => commanders = new Dictionary<int, Commander> { [7] = c }; public int Count => commanders.Count; }

    [Fact]
    public void A_beaten_raid_is_told_under_the_name_of_the_squads_own_base()
    {
        var data = HuntersWorldTests.Data(other: Meitou.Data.Gameplay.TownType.Town);
        var deeds = new LwDeeds([], data);
        using var world = W.World();
        var town = world.Buildings.AddTown(new(9000, 150, 9000), W.Player, "Rivergate");
        Assert.NotNull(deeds.SiteName(town.Number));                       // the same number also means a vanilla town
        var raids = typeof(CompanionLink).GetMethod("Raids", BindingFlags.Static | BindingFlags.NonPublic)!;
        raids.Invoke(null, [world, new FakeRaidCommander(new() { TargetTown = town.Number }), deeds, new List<string>()]);
        raids.Invoke(null, [world, new FakeRaidCommander2(new() { TargetTown = 99 }), deeds, new List<string>()]);
        Assert.Contains(deeds.Record.HistoryLines(), l => l.EndsWith("raiders were beaten back from Rivergate."));
        Assert.Contains(deeds.Record.HistoryLines(), l => l.EndsWith("raiders were beaten back from your base."));
    }

    sealed class FakeRaidCommander2 { readonly IDictionary commanders; public FakeRaidCommander2(Commander c) => commanders = new Dictionary<int, Commander> { [8] = c }; public int Count => commanders.Count; }
}
