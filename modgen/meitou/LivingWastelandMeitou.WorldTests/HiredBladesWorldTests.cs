using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Xunit;

public sealed class HiredBladesWorldTests
{
    [Fact]
    public void Only_bodyguards_on_the_players_contract_count_as_hired_blades()
    {
        using var world = W.World();
        var at = new Vector3(10000, 150, 10000);
        var player = W.Spawn(world, "Leaf", W.Player, at);
        var other = W.Spawn(world, "Merchant", W.Bandits, at);
        CharacterCold Contract(int signal, CharacterId target)
        {
            var board = new Blackboard([]);
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "bodyguards", Faction = 2, Ai = board };
            world.Squads.Add(squad);
            var actor = W.Spawn(world, "Bodyguard", squad.Faction, at, squad: squad.Id);
            var job = new AiPackage { Id = "test-hire", Name = "Hire", Signal = signal, Roles = [[], [], [], [], []] };
            board.StartContract(job, world.GameHours, 24, target: target);
            world.RunTicks(2);
            return world.Characters.Cold(actor.Slot)!;
        }

        Assert.False(LwDeedsSystem.IsHired(world, Contract(12, other)));
        Assert.True(LwDeedsSystem.IsHired(world, Contract(12, player)));
        Assert.False(LwDeedsSystem.IsHired(world, Contract(12, CharacterId.None)));
        Assert.False(LwDeedsSystem.IsHired(world, Contract(12, new CharacterId(player.Slot, player.Generation + 1))));
    }

    [SkippableFact]
    public void A_party_TWR_sent_after_the_squad_is_not_hired_though_its_contract_names_a_squadmate()
    {
        // play log 2026-12-05: a Stack bounty crew (follow contract on a squadmate) fought Grey Ribbon ninjas, logged as "your squad struck"
        var tagProp = typeof(Meitou.Simulation.Factions.Platoon).GetProperty("ModTag");
        if (tagProp is null) throw new SkipException("can't run here: tagProp is null");
        using var world = W.World();
        var at = new Vector3(10000, 150, 10000);
        var player = W.Spawn(world, "Leaf", W.Player, at);
        CharacterCold Party(string tag)
        {
            var board = new Blackboard([]);
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = 2, Ai = board };
            world.Squads.Add(squad);
            var actor = W.Spawn(world, "Mercenary", squad.Faction, at, squad: squad.Id);
            var platoon = new Meitou.Simulation.Factions.Platoon { Id = world.Platoons.NextId(), TemplateId = "crew", Faction = 2, Origin = 0, Key = 1 };
            platoon.SquadId = squad.Id;
            tagProp.SetValue(platoon, tag);
            world.Platoons.Add(platoon);
            var job = new AiPackage { Id = Pursuit.FollowPackage, Name = "Follow", Signal = 12, Roles = [[], [], [], [], []] };
            board.StartContract(job, world.GameHours, 24, target: player);
            world.RunTicks(2);
            return world.Characters.Cold(actor.Slot)!;
        }

        Assert.False(LwDeedsSystem.IsHired(world, Party("lw:bounty:Stack:146.66")));
        Assert.False(LwDeedsSystem.IsHired(world, Party("lw:rival:Pike")));
        Assert.False(LwDeedsSystem.IsHired(world, Party("lw:reprisal:Sayo:3")));
        Assert.True(LwDeedsSystem.IsHired(world, Party("lw:prisoner-escort:1")));   // our friendly escorts still are
    }
}
