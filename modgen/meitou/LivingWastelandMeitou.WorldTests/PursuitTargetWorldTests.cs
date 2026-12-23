using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Xunit;

// Bounty crews, reprisals, rivals and raids go for the squad (Pursuit.Players), never for another mod's people of the player's faction:
// Fiefdom's townsfolk, guards and caravans are player-faction squads it marks Independent (Meitou 0.21+).
public class PursuitTargetWorldTests
{
    [SkippableFact]
    public void Crews_go_for_the_squad_not_a_Fiefdom_caravan_nearer_to_them()
    {
        if (typeof(Squad).GetProperty("Independent") is not { } independent) throw new SkipException("can't run here: typeof(Squad).GetProperty('Independent') is not { } independent");
        var world = W.World();
        Squad Make(string name, string leader, Vector3 at)
        {
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "test", Faction = W.Player, Name = name };
            world.Squads.Add(squad);
            squad.Leader = W.Spawn(world, leader, W.Player, at, squad: squad.Id);
            squad.Members.Add(squad.Leader);
            return squad;
        }
        Make("Scouts", "Leaf", new Vector3(20000, 150, 0));
        var caravan = Make("Caravan guards", "Ruka", new Vector3(100, 150, 0));
        independent.SetValue(caravan, true);
        world.RunTicks(2);

        var players = Pursuit.Players(world);
        var only = Assert.Single(players);
        Assert.Equal(20000, only.X, 0);
    }
}
