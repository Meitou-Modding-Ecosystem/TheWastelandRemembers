using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Factions;
using Xunit;

// Fiefdom (and mods like it) give the player's faction townspeople in squads of their own, tagged with the mod's key: they are not the
// squad, so the squad record leaves them out (OtherModsPeople). TWR's own tag on a squad of the player's does not count.
public class OtherModsPeopleWorldTests
{
    [Fact]
    public void A_player_faction_squad_another_mod_tagged_is_not_the_squad_and_ours_is()
    {
        var world = W.World();
        int Squad(string? tagKey)
        {
            var squad = new Squad { Id = world.Squads.NextId(), Name = "s", TemplateId = "test", Faction = W.Player };
            world.Squads.Add(squad);
            if (tagKey is not null && typeof(Squad).GetProperty("ModTags")?.GetValue(squad) is IDictionary<string, string> tags) tags[tagKey] = "x";
            return squad.Id;
        }
        var mine = W.Spawn(world, "Zill", W.Player, Vector3.Zero, squad: Squad(null));
        var ourTag = W.Spawn(world, "Escorted", W.Player, Vector3.Zero, squad: Squad("LivingWastelandMeitou"));
        var resident = W.Spawn(world, "Resident", W.Player, Vector3.Zero, squad: Squad("fiefdom"));
        bool Runs(Meitou.Simulation.CharacterId id) => world.Characters.TryResolveNext(id, out int s) && OtherModsPeople.Runs(world, world.Characters.Cold(s)!);

        Assert.False(Runs(mine));
        Assert.False(Runs(ourTag));
        // clients before Squad.ModTags (0.21) have no way to tell: nobody is left out there
        Assert.Equal(typeof(Squad).GetProperty("ModTags") is not null, Runs(resident));
    }

    [Fact]
    public void A_slave_the_squad_owns_is_not_the_squad_but_an_enslaved_squadmate_is()
    {
        // dxseba's SlaverMod port enslaves people into a "Slaves" squad of the player's faction; a Rebirth start makes squadmates slaves
        var world = W.World();
        var squad = new Squad { Id = world.Squads.NextId(), Name = "Slaves", TemplateId = "test", Faction = W.Player };
        world.Squads.Add(squad);
        var owned = W.Spawn(world, "Captive", W.Player, Vector3.Zero, squad: squad.Id);
        var enslaved = W.Spawn(world, "Cat", W.Player, Vector3.Zero, squad: squad.Id);
        var c = world.Characters.Cold(owned.Slot)!;
        c.SlaveState = 1;
        c.SlaveOwner = world.Player.Faction;
        var e = world.Characters.Cold(enslaved.Slot)!;
        e.SlaveState = 1;
        e.SlaveOwner = W.Bandits;                       // someone else's slave: still the squad
        Assert.True(OtherModsPeople.Runs(world, c));
        Assert.False(OtherModsPeople.Runs(world, e));
        c.SlaveState = 0;                               // freed: one of the squad from now on
        Assert.False(OtherModsPeople.Runs(world, c));
    }
}
