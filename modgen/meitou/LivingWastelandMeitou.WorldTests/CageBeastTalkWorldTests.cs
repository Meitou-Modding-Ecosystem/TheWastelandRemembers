using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Xunit;
using Kind = LivingWasteland.MeitouMod.CageBeastRules.Kind;

// Cage Beast - Roaming Fortress caravans (made here as platoons with the mod's template ids) get one word when the squad comes close.
[Collection("settings")]
public sealed class CageBeastTalkWorldTests
{
    static (Kind Kind, string Line)[] Run(string template, float distance, bool on = true, bool prisoner = false)
    {
        var settings = LwMod.Settings;
        var before = (settings.CageBeastTalk, settings.Talk);
        try
        {
            (settings.CageBeastTalk, settings.Talk) = (on, 25);
            while (CageBeastTalk.TestSaid.TryDequeue(out _)) { }
            using var world = W.World(new CageBeastTalk(null));
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = template, Faction = W.Bandits, Ai = new Blackboard([]) };
            world.Squads.Add(squad);
            W.Spawn(world, "Driver", squad.Faction, Vector3.UnitX * distance, squad: squad.Id);
            var platoon = new Platoon { Id = world.Platoons.NextId(), TemplateId = template, Faction = W.Bandits, Origin = 0, Key = 9 };
            platoon.SquadId = squad.Id;
            world.Platoons.Add(platoon);
            if (prisoner)
            {
                var caged = world.Characters.Cold(W.Spawn(world, "Caged", W.Bandits, new Vector3(distance, 0, 4)).Slot)!;
                caged.InWhat = "project.cagebeast.mobile:77:2";
                caged.InSomething = HeldState.Imprisoned;
            }
            world.RunTicks(600);
            return [.. CageBeastTalk.TestSaid];
        }
        finally { (settings.CageBeastTalk, settings.Talk) = before; }
    }

    [Theory]
    [InlineData(CageBeastRules.SlaverCaravan, Kind.Slavers)]
    [InlineData(CageBeastRules.GuildCaravan, Kind.Guild)]
    [InlineData(CageBeastRules.NobleHunt, Kind.Hunt)]
    public void A_caravan_crew_speaks_once_when_the_squad_comes_close(string template, Kind kind)
    {
        var said = Run(template, 380);         // 38 m: the game counts in tenths of a metre
        var one = Assert.Single(said);
        Assert.Equal(kind, one.Kind);
        Assert.Contains(one.Line, CageBeastRules.All(kind));
    }

    [Fact]
    public void A_caged_prisoner_on_a_slavers_beast_may_speak_for_the_caravan()
    {
        // the crew and the cage take turns by the roll; either way one word, from one of them
        var one = Assert.Single(Run(CageBeastRules.SlaverCaravan, 20, prisoner: true));
        Assert.Contains(one.Kind, new[] { Kind.Slavers, Kind.SlaveCage });
        Assert.Contains(one.Line, CageBeastRules.All(one.Kind));
    }

    [Fact]
    public void Nothing_from_far_off_from_other_squads_or_when_switched_off()
    {
        Assert.Empty(Run(CageBeastRules.SlaverCaravan, 450));
        Assert.Empty(Run("1234-gamedata.base", 20));
        Assert.Empty(Run(CageBeastRules.SlaverCaravan, 20, on: false));
    }
}
