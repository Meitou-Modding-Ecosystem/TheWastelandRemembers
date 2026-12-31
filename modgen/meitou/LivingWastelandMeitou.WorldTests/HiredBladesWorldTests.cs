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

    // The bench (2026-12-27): 26 hours into a hunt a bounty crew's captain told the squad "Job's finished, time to go": the follow contract that
    // walks them over had run out, and its end talk goes to whoever it names as the employer. Ending it early (the crew attacks) says it too.
    [SkippableFact]
    public void A_pursuers_follow_contract_never_runs_out_and_ends_without_a_word()
    {
        Skip.If(typeof(Blackboard).GetMethod("EndContract", Type.EmptyTypes) is null, "this Meitou can't end a contract");
        using var world = W.World();
        var prior = SquadRoles.Context;
        try
        {
            SquadRoles.Context = EscortSaveWorldTests.ContextFor(world);
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(3000, 150, 0));
            var board = new Blackboard([]);
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits, Ai = board };
            world.Squads.Add(squad);
            var captain = W.Spawn(world, "Mercenary Captain", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
            squad.Members.Add(captain);
            squad.Leader = captain;
            var party = new Meitou.Simulation.Factions.Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", Faction = W.Bandits,
                Position = Vector2.Zero, State = Meitou.Simulation.Factions.PlatoonState.Loaded, SquadId = squad.Id };
            world.Platoons.Add(party);
            world.RunTicks(2);
            var follow = new AiPackage { Id = Pursuit.FollowPackage, Name = "Bodyguard", Signal = 12, Roles = [[], [], [], [], []] };

            bool Given()
            {
                Pursuit.Steer(world, party, [(3000, 0)], null, "Mercenary Captain", rivalCue: false);
                bool given = world.Commands.TakeDue(world.Tick).Any(c => c.GetType().Name == "StartContract");
                if (given) board.StartContract(follow, world.GameHours, 24, target: leaf);
                return given;
            }

            Assert.True(Given(), "sent after the squad");
            Assert.False(Given(), "not again while it runs");
            world.GameHours += 21;
            Assert.True(Given(), "given again before the 24 hours are up");
            Assert.Null(board.TakeEnded());

            Pursuit.EndFollow(world, party);
            Assert.Null(board.Contract);
            Assert.Null(board.TakeEnded());
        }
        finally { SquadRoles.Context = prior; }
    }

    /// <summary>The order to follow is carried out after the attack's, so the crew was the squad's hired friend again while it struck (review 2026-12-28).</summary>
    [SkippableFact]
    public void One_near_enough_to_attack_is_not_hired_in_the_same_pass()
    {
        Skip.If(typeof(Blackboard).GetMethod("EndContract", Type.EmptyTypes) is null, "this Meitou can't end a contract");
        using var world = W.World();
        var prior = SquadRoles.Context;
        try
        {
            SquadRoles.Context = EscortSaveWorldTests.ContextFor(world);
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(400, 150, 0));
            var board = new Blackboard([]);
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits, Ai = board };
            world.Squads.Add(squad);
            var captain = W.Spawn(world, "Mercenary Captain", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
            squad.Members.Add(captain);
            squad.Leader = captain;
            var party = new Meitou.Simulation.Factions.Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", Faction = W.Bandits,
                Position = Vector2.Zero, State = Meitou.Simulation.Factions.PlatoonState.Loaded, SquadId = squad.Id };
            world.Platoons.Add(party);
            world.RunTicks(2);
            // it waited at the edge of a town (no progress kept, no contract), and the squad has walked out 40 m from it
            Pursuit.Steer(world, party, [(400, 0)], null, "Mercenary Captain", rivalCue: false);
            Assert.DoesNotContain(world.Commands.TakeDue(world.Tick + 1), c => c.GetType().Name == "StartContract" && c.ToString()!.Contains(Pursuit.FollowPackage));
        }
        finally { SquadRoles.Context = prior; }
    }
}
