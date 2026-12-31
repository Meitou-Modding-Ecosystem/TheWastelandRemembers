using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Rivals announced as coming were mostly killed by someone else on the way (Jame and Bric3d, Discord 2026-12-19). A hunting rival's party
// skips the fights of the road off screen (Meitou's off-screen fight rule, where the engine has it), and on screen a hunting rival knocked
// down by anyone but the squad is kept alive until up or struck by the squad (Rivals.Road.cs).
[Collection("settings")]
public class RivalRoadWorldTests
{
    const int Recovering = 0, Hunting = 1;

    static void Run(Action test)
    {
        bool rivals = LwMod.Settings.Rivals;
        try { LwMod.Settings.Rivals = true; test(); }
        finally { LwMod.Settings.Rivals = rivals; }
    }

    static MedicalState Med(SimWorld world, CharacterId who) => world.Characters.Cold(who.Slot)!.Medical!;

    /// <summary>Wick, hunting the squad, loaded with a one-part body; Leaf of the squad far off.</summary>
    static (SimWorld World, RivalsSystem Rivals, CharacterId Leaf, CharacterId Wick) OnTheRoad()
    {
        var rivals = new RivalsSystem(null);
        var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "dust", Faction = W.Bandits };
        world.Squads.Add(squad);
        var wick = W.Spawn(world, "Wick the Unbowed", W.Bandits, new Vector3(3000, 150, 0), squad: squad.Id);
        squad.Members.Add(wick);
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Key = 9, Origin = 0, TemplateId = "dust", Faction = W.Bandits,
            SquadId = squad.Id, Position = new Vector2(3000, 0), State = PlatoonState.Loaded });
        world.Characters.Cold(wick.Slot)!.Medical = new MedicalState([
            new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100)]);
        rivals.Read(W.SavedRival("Wick the Unbowed", "was beaten by your squad", Hunting, 3000, 0));
        world.RunTicks(301);
        Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);
        return (world, rivals, leaf, wick);
    }

    [Fact]
    public void A_hunting_rival_downed_by_a_beast_on_the_way_is_not_finished_off() => Run(() =>
    {
        var (world, _, _, wick) = OnTheRoad();
        using var w = world;
        var med = Med(world, wick);
        med.KnockOut(600);                                                 // beak things on the road
        var chest = med.Parts[0];
        chest.Flesh = -95;
        med.Blood = 1;
        world.RunTicks(1);
        Assert.True(chest.Flesh >= RivalRules.ShieldFloor(chest.Stun, chest.MaxHp) - 1, $"flesh {chest.Flesh}");
        Assert.True(med.Blood > 1, $"blood {med.Blood}");
        Assert.False(med.Dead);
    });

    [Fact]
    public void A_blow_from_the_squad_lifts_the_road_shield() => Run(() =>
    {
        var (world, rivals, leaf, wick) = OnTheRoad();
        using var w = world;
        rivals.Hit(world, W.Hit(world, leaf, wick), world.Characters.Cold(wick.Slot)!, world.Characters.Cold(leaf.Slot), "Leaf", false);
        var med = Med(world, wick);
        med.KnockOut(600);
        var chest = med.Parts[0];
        chest.Flesh = -95;
        world.RunTicks(1);
        Assert.True(chest.Flesh < RivalRules.ShieldFloor(chest.Stun, chest.MaxHp) - 10, $"flesh {chest.Flesh}");   // the squad's to finish
    });

    static Platoon Party(SimWorld world, string tag, float x)
    {
        var p = new Platoon { Id = world.Platoons.NextId(), Origin = default, Key = default, TemplateId = "party", Faction = W.Bandits, Position = new Vector2(x, 0) };
        if (tag.Length > 0) Assert.True(Pursuit.Mark(p, tag));
        world.Platoons.Add(p);
        return p;
    }

    [SkippableFact]
    public void A_hunting_rivals_party_skips_the_fights_of_the_road() => Run(() =>
    {
        if (typeof(Platoon).GetProperty("ModTag") is null) throw new SkipException("can't run here: (typeof(Platoon).GetProperty('ModTag') is null)");
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var hunter = Party(world, "lw:rival:Hollin One-Arm", 50000);
        var resting = Party(world, "lw:rival:Pike Twice-Born", 60000);
        var strangers = Party(world, "", 50100);
        var others = Party(world, "", 60100);
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", Hunting, 50000, 0));
        world.RunTicks(301);

        Assert.Equal(RivalsSystem.SkipFight, RivalsSystem.JudgeRoad(world, hunter, strangers));
        Assert.Equal(RivalsSystem.SkipFight, RivalsSystem.JudgeRoad(world, strangers, hunter));
        Assert.Equal(RivalsSystem.FightAsUsual, RivalsSystem.JudgeRoad(world, strangers, others));
        rivals.Read(W.SavedRival("Pike Twice-Born", "was left for dead by your squad", Recovering, 60000, 0, next: 500));
        world.RunTicks(300);
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Equal(RivalsSystem.FightAsUsual, RivalsSystem.JudgeRoad(world, resting, others));     // not hunting: the engine's call

        // the engine asks the rule made at load (Meitou with the hook; 0.17.3 has none, and nothing is registered there)
        if (RivalsSystem.NewRoadRule() is not { } rule)
        {
            Assert.Null(typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Population.IOffscreenFightRule"));
            return;
        }
        var askedRivals = new RivalsSystem(null);
        using var asked = W.World(askedRivals, rule);
        W.Spawn(asked, "Leaf", W.Player, Vector3.Zero);
        var hunter2 = Party(asked, "lw:rival:Hollin One-Arm", 50000);
        var strangers2 = Party(asked, "", 50100);
        askedRivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", Hunting, 50000, 0));
        asked.RunTicks(301);
        Assert.Equal(RivalsSystem.SkipFight, RivalsSystem.JudgeRoad(asked, hunter2, strangers2));
        var rules = typeof(SimWorld).GetProperty("OffscreenFightRules", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(asked)!;
        var judge = rules.GetType().GetMethod("Judge", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Assert.Equal(RivalsSystem.SkipFight, Convert.ToByte(judge.Invoke(rules, [asked, hunter2, strangers2])));
    });
}
