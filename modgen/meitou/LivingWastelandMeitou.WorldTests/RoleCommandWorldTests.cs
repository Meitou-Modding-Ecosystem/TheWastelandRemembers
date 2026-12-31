using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Factions;
using Xunit;

[Collection("settings")]
public sealed class RoleCommandWorldTests
{
    [SkippableFact]
    public void Choosing_an_autonomous_role_uses_the_engines_current_command_constructor()
    {
        if (!SquadRoles.Available) throw new SkipException("can't run here: !SquadRoles.Available");
        var world = W.World();
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "test", Faction = W.Player, Name = "Guard" };
        world.Squads.Add(squad);
        squad.Leader = W.Spawn(world, "Leaf", W.Player, Vector3.Zero, squad: squad.Id);
        squad.Members.Add(squad.Leader);
        world.RunTicks(1);

        SquadRoles.Refresh(world, new LwCore());
        Assert.False(Assert.Single(SquadRoles.Squads).Autonomous);
        // This is the same path as picking Guard home in the Squads tab.
        SquadRoles.SetRole(squad.Id, 1);
        SquadRoles.SetRole(squad.Id, 0);
    }

    // Squad Autonomy (Workshop 3844431127) switches a squad's autonomy on with its own owner id. The Squads tab shows that squad as run by it
    // and leaves it alone: an off/on from here would clear that mod's hold on it.
    [SkippableFact]
    public void A_squad_another_mod_runs_is_shown_and_left_alone()
    {
        if (!SquadRoles.Available || typeof(Squad).GetProperty("AutonomyOwner") is not { } owner) throw new SkipException("can't run here: !SquadRoles.Available || typeof(Squad).GetProperty('AutonomyOwner') is not { } owner");
        var world = W.World();
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "test", Faction = W.Player, Name = "Scouts" };
        world.Squads.Add(squad);
        squad.Leader = W.Spawn(world, "Ruka", W.Player, Vector3.Zero, squad: squad.Id);
        squad.Members.Add(squad.Leader);
        typeof(Squad).GetProperty("Autonomous")!.SetValue(squad, true);
        owner.SetValue(squad, "dxseba.squadautonomy");
        world.RunTicks(1);

        SquadRoles.Refresh(world, new LwCore());
        var row = Assert.Single(SquadRoles.Squads);
        Assert.Equal("Squad Autonomy", row.RunBy);
        Assert.Equal("Run by Squad Autonomy", SquadRoles.RoleLabel(row));
        SquadRoles.SetRole(squad.Id, 0);                                   // ignored: no "did not take" note, the label stays
        Assert.Equal("Run by Squad Autonomy", SquadRoles.RoleLabel(row));

        owner.SetValue(squad, "LivingWastelandMeitou");                    // our own hold (or none) is ours to change
        SquadRoles.Refresh(world, new LwCore());
        Assert.Null(Assert.Single(SquadRoles.Squads).RunBy);
    }

    // Fiefdom runs its town's guards, shops and homes as player-faction squads of its own (Independent). They are not squads the player
    // commands, so the Squads tab doesn't list them (a Fiefdom town would otherwise fill it).
    [SkippableFact]
    public void A_squad_another_mod_runs_as_its_own_people_is_not_listed()
    {
        if (!SquadRoles.Available || typeof(Squad).GetProperty("Independent") is not { } independent) throw new SkipException("can't run here: !SquadRoles.Available || typeof(Squad).GetProperty('Independent') is not { } independent");
        var world = W.World();
        Squad Make(string name, string leader)
        {
            var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "test", Faction = W.Player, Name = name };
            world.Squads.Add(squad);
            squad.Leader = W.Spawn(world, leader, W.Player, Vector3.Zero, squad: squad.Id);
            squad.Members.Add(squad.Leader);
            return squad;
        }
        var ours = Make("Scouts", "Leaf");
        var guards = Make("Gate guards", "Ruka");
        independent.SetValue(guards, true);
        world.RunTicks(1);

        SquadRoles.Refresh(world, new LwCore());
        Assert.Equal(ours.Id, Assert.Single(SquadRoles.Squads).Id);
    }
}
