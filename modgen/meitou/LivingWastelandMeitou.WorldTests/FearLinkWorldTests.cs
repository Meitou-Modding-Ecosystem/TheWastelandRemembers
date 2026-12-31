using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;

/// <summary>Stands in for Flesh and Fear 0.3.0's FleshAndFearApi, with the members we use.</summary>
public static class FearStandIn
{
    public static readonly List<(CharacterId Who, CharacterId Foe)> Defeats = [];
    public static Func<World, CharacterId, (string Key, string Name)?>? Namer;
    public static event Action<World, CharacterId, string, string>? Happened;
    public static void NameFoes(string mod, Func<World, CharacterId, (string Key, string Name)?> namer) => Namer = namer;
    public static bool RememberDefeat(World world, CharacterId who, CharacterId foe) { Defeats.Add((who, foe)); return true; }
    public static void Tell(World world, CharacterId who, string what, string about) => Happened!(world, who, what, about);
}

public static class NotTheApiWeKnow { public static void NameFoes(string mod) { } }

/// <summary>Roadmap 2.214: our rivals as Flesh and Fear knows them.</summary>
[Collection("settings")]
public sealed class FearLinkWorldTests : IDisposable
{
    readonly (int Talk, bool Rivals, Action<string> Log) was = (LwMod.Settings.Talk, LwMod.Settings.Rivals, LwMod.Log);
    readonly RivalsSystem rivals;
    readonly World world;
    readonly CharacterId leaf, moss, hollin;

    public FearLinkWorldTests()
    {
        (LwMod.Settings.Talk, LwMod.Settings.Rivals, LwMod.Log) = (0, true, _ => { });
        FearStandIn.Defeats.Clear();
        FearLink.Bind(typeof(FearStandIn));
        var data = W.Data([W.Rec("r-Hollin", Meitou.Data.Fcs.FcsRecordType.Character, "Hollin")]);
        rivals = new(data);
        world = W.World(new LwDeedsSystem([RivalsSystem.FearTitle], data), rivals);
        leaf = W.Spawn(world, "Leaf", W.Player, new(0, 150, 0));
        moss = W.Spawn(world, "Moss", W.Player, new(20, 150, 0));
        hollin = W.Spawn(world, "Hollin", W.Bandits, new(100, 150, 0));
        foreach (var id in new[] { leaf, moss, hollin }) world.Characters.Cold(id.Slot)!.Medical = Body();
        world.RunTicks(2);
    }

    static MedicalState Body() => new([new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 90 },
        new HealthPart(new BodyPartTemplate { StringId = "arm", Name = "Arm", Type = BodyPartType.Arm, CollapsePart = 4 }, 1, 100) { Flesh = 90 }]) { Blood = 95 };

    CharacterCold Cold(CharacterId id) => world.Characters.Cold(id.Slot)!;

    // Hollin puts Moss down, and Leaf takes Hollin's arm: that makes a rival
    void TheFight()
    {
        typeof(MedicalState).GetProperty("Unconscious")!.SetValue(Cold(moss).Medical, true);
        rivals.Hit(world, W.Hit(world, hollin, moss), Cold(moss), Cold(hollin), null, false);
        rivals.Hit(world, W.Hit(world, hollin, leaf), Cold(leaf), Cold(hollin), null, false);
        Cold(hollin).Medical!.Parts[1].Limb = LimbState.Stump;
        rivals.Hit(world, W.Hit(world, leaf, hollin) with { Part = 1 }, Cold(hollin), Cold(leaf), "Leaf", false);
        rivals.FightEnded(world, won: true);
    }

    [Fact]
    public void Whom_a_new_rival_beat_down_fears_them_by_name()
    {
        Assert.Null(FearStandIn.Namer!(world, hollin));                              // nobody yet
        TheFight();
        var r = Assert.Single(rivals.All);
        Assert.Equal([(moss, hollin)], FearStandIn.Defeats);                         // not Leaf, who stayed up
        var named = FearStandIn.Namer(world, hollin)!.Value;
        Assert.Equal(r.Name, named.Name);
        Assert.StartsWith(r.Slot + "-", named.Key);
        Assert.Null(FearStandIn.Namer(world, leaf));
        LwMod.Settings.Rivals = false;
        Assert.Null(FearStandIn.Namer(world, hollin));
    }

    [Fact]
    public void One_who_takes_the_grudge_over_after_the_fight_is_told_of_too_and_an_older_fight_is_not()
    {
        typeof(MedicalState).GetProperty("Unconscious")!.SetValue(Cold(moss).Medical, true);
        rivals.Hit(world, W.Hit(world, hollin, moss), Cold(moss), Cold(hollin), null, false);
        rivals.FightEnded(world, won: false);
        void Grudge() => typeof(RivalsSystem).GetMethod("TellOfTheFelled", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(rivals, [world, new RivalsSystem.Rival { Id = hollin }]);
        Grudge();
        Assert.Equal([(moss, hollin)], FearStandIn.Defeats);
        var other = W.Spawn(world, "Bandit", W.Bandits, new(120, 150, 0));
        world.RunTicks(2);
        typeof(MedicalState).GetProperty("Unconscious")!.SetValue(Cold(leaf).Medical, true);
        rivals.Hit(world, W.Hit(world, other, leaf), Cold(leaf), Cold(other), null, false);       // the next fight
        Grudge();
        Assert.Single(FearStandIn.Defeats);
    }

    [Fact]
    public void A_rival_no_longer_feared_goes_into_History_and_earns_a_title()
    {
        TheFight();
        string name = rivals.All[0].Name;
        var record = LwDeeds.For(world)!.Record;
        FearStandIn.Tell(world, moss, "overcame", "Dust Bandits");                   // that mod says so itself
        FearStandIn.Tell(world, moss, "panicked", "");
        Assert.False(record.AnyHolds("lw_unshaken"));
        FearStandIn.Tell(world, moss, "overcame", name);
        Assert.True(record.Holds("Moss", "lw_unshaken"));
        Assert.False(record.Holds("Leaf", "lw_unshaken"));
        Assert.Contains(record.History, h => h.Text.Contains($"beat {name} and isn't afraid of them anymore"));
    }

    [Theory]
    [InlineData("died-thirst", "Died of thirst")]
    [InlineData("died-cold", "Froze to death")]
    [InlineData("died-blood-poisoning", "Died of blood poisoning")]
    public void What_a_need_did_is_known_a_moment_later_and_no_longer(string told, string cause)
    {
        FearStandIn.Tell(world, moss, told, "");
        Assert.Null(FearLink.Cause(world, leaf));
        Assert.Equal(cause, FearLink.Cause(world, moss));
        Assert.Null(FearLink.Cause(world, moss));
        FearStandIn.Tell(world, moss, told, "");
        world.RunTicks(61);
        Assert.Null(FearLink.Cause(world, moss));
    }

    [Fact]
    public void An_api_we_do_not_know_and_none_at_all_change_nothing()
    {
        FearLink.Bind(typeof(NotTheApiWeKnow));
        TheFight();
        FearLink.Bind(null);
        Assert.Single(rivals.All);
        Assert.Empty(FearStandIn.Defeats);
    }

    public void Dispose()
    {
        FearLink.Reset();
        (LwMod.Settings.Talk, LwMod.Settings.Rivals, LwMod.Log) = was;
        world.Dispose();
    }
}
