using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F2: Meitou calls a one-of-a-kind character imprisoned as soon as someone picks them up, and keeps saying it after they
/// walk off. Meitou's own look at its people (RefreshUniques) runs in these, so they follow its rule, not a copy of it.</summary>
[Collection("settings")]
public sealed class HeldTruthWorldTests : IDisposable
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly MethodInfo refresh = typeof(PopulationSystem).GetMethod("RefreshUniques", Instance)!;
    static readonly PropertyInfo carriedBy = typeof(CharacterCold).GetProperty("CarriedBy")!, inSomething = typeof(CharacterCold).GetProperty("InSomething")!,
        unconscious = typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!;

    readonly (bool Successors, bool Camps) settings = (LwMod.Settings.OutlawSuccessors, LwMod.Settings.OutlawCamps);
    readonly IReadOnlyList<string> targets = HeldTruth.Targets;
    static readonly MethodInfo successors = typeof(OutlawCampsSystem).GetMethod("Successors", Instance)!;
    readonly PopulationData data;
    readonly PopulationSystem pop;
    readonly OutlawCampsSystem camps;
    readonly World world;
    readonly CharacterId leaf, who;

    public HeldTruthWorldTests()
    {
        (LwMod.Settings.OutlawSuccessors, LwMod.Settings.OutlawCamps) = (true, false);
        var squad = W.Rec("gang", FcsRecordType.SquadTemplate, "Gang");
        squad.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var old = W.Rec("old", FcsRecordType.Character, "Old");
        var next = W.Rec("next", FcsRecordType.Character, "Next");
        old.Bools["unique"] = next.Bools["unique"] = true;
        var city = W.Rec("c", FcsRecordType.Town, "Heft");
        city.References["faction"] = [new("204-gamedata.base", 0, 0, 0)];
        data = W.Data([squad, old, next, city], [new TownPlacement("heft", "c", new Vector3(60000, 150, 60000), null)]);
        pop = new PopulationSystem(data);
        camps = new OutlawCampsSystem([new CampCode(0, "Old", "old", "old-squad", [], Successor: new("Next", "next", "gang"))], pop, data);
        world = W.World(new LwSystem(null, null, data), camps);
        leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        who = W.Spawn(world, "Old", W.Bandits, new Vector3(20, 150, 0));
        world.Characters.Cold(who.Slot)!.RecordId = "old";
        world.Uniques.Bind("old", who);
        world.GameHours = 300;
        Look();
    }

    public void Dispose()
    {
        (LwMod.Settings.OutlawSuccessors, LwMod.Settings.OutlawCamps) = settings;
        HeldTruth.Targets = targets;
        world.Dispose();
    }

    CharacterCold Old => world.Characters.Cold(who.Slot)!;
    // Meitou's look, a pass of ours, and the successors' own pass (it only runs by itself in a world with a biome map)
    void Look()
    {
        refresh.Invoke(pop, [world]);
        world.RunTicks(320);
        refresh.Invoke(pop, [world]);
        successors.Invoke(camps, [world, pop, data]);
    }
    void Carry(bool up) { unconscious.SetValue(Old.Medical, true); carriedBy.SetValue(Old, up ? leaf : CharacterId.None); Look(); }
    void Stand() { unconscious.SetValue(Old.Medical, false); Look(); }
    void Cage() { carriedBy.SetValue(Old, CharacterId.None); inSomething.SetValue(Old, HeldState.Imprisoned); Look(); }
    void DaysLater() { world.GameHours += 100; world.RunTicks(1300); Look(); }
    int Down => LwState.For(world).Core.Get("@succdown 0");

    [Fact]
    public void An_outlaw_put_down_again_is_alive_and_nobody_takes_their_gang()
    {
        Carry(true);
        Assert.Equal(UniqueState.Imprisoned, world.Uniques.StateOf("old"));     // the game's own word for it
        Assert.Equal(0, Down);
        Carry(false);
        Assert.Equal(0, Down);                                                  // lying there: nothing is settled
        Stand();
        Assert.Equal(UniqueState.Alive, world.Uniques.StateOf("old"));
        DaysLater();
        Assert.Equal(0, Down);
        Assert.Equal("alive", camps.ApiRows(world)[0]["Status"]);
    }

    [Fact]
    public void An_outlaw_in_a_cage_is_gone_until_they_are_let_out()
    {
        Carry(true);
        Cage();
        Assert.Equal(UniqueState.Imprisoned, world.Uniques.StateOf("old"));
        Assert.True(HeldTruth.Held(world, "old"));
        Assert.NotEqual(0, Down);
        inSomething.SetValue(Old, HeldState.None);
        Stand();
        Assert.Equal(UniqueState.Alive, world.Uniques.StateOf("old"));
        Assert.Equal(0, Down);                                                  // back before anyone took over: the wait starts afresh
        Carry(true);
        Cage();
        Assert.Equal((int)(world.GameHours / 24) + 1, Down);
    }

    // review of di: sold alive at a desk and let go by it before the squad got back to whoever wanted them
    [Fact]
    public void One_the_squad_sold_alive_counts_for_the_job_whatever_became_of_them()
    {
        var deeds = new LwDeedsSystem([], data);
        using var sold = W.World(new LwSystem(null, null, data), deeds);
        sold.RunTicks(3);
        var them = W.Spawn(sold, "Old", W.Bandits, new Vector3(20, 150, 0));
        sold.Uniques.Bind("old", them);
        Assert.False(HeldTruth.Delivered(sold, "old"));
        deeds.Deeds.Record.PaidCapture("old", "Old", "Leaf");
        Assert.True(HeldTruth.Delivered(sold, "old"));
        Assert.False(HeldTruth.Held(sold, "old"));                              // the Atlas and the gossip still know better
        sold.Uniques.Died("old", false);
        Assert.False(HeldTruth.Delivered(sold, "old"));
    }

    [Fact]
    public void A_target_who_got_away_pays_for_nothing_even_out_of_sight()
    {
        const string boss = "boss";
        HeldTruth.Targets = [boss];
        var captive = W.Spawn(world, "Boss Simion", W.Bandits, new Vector3(30, 150, 0));
        world.Uniques.Bind(boss, captive);
        var cold = world.Characters.Cold(captive.Slot)!;
        Assert.False(HeldTruth.Held(world, boss));

        carriedBy.SetValue(cold, leaf);
        Look();
        Assert.True(HeldTruth.Held(world, boss));                              // slung over a shoulder at the giver's door
        carriedBy.SetValue(cold, CharacterId.None);
        Look();
        Assert.Equal(UniqueState.Imprisoned, world.Uniques.StateOf(boss));     // not ours: the game's own state stays as it is
        Assert.False(HeldTruth.Held(world, boss));
        world.Uniques.Left(captive);
        Assert.False(HeldTruth.Held(world, boss));                             // and that's remembered once they're out of sight

        world.Uniques.Bind(boss, captive);
        inSomething.SetValue(cold, HeldState.Imprisoned);
        Look();
        Assert.True(HeldTruth.Held(world, boss));
        world.Uniques.Left(captive);
        Assert.True(HeldTruth.Held(world, boss));
    }
}
