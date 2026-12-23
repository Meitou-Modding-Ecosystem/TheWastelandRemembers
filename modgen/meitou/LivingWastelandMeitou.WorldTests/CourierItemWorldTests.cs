using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Items;
using Xunit;

// Issue #31: a courier job's "You said you lost it? Here. Another." line outranks the speaker's own talk, so it must only show once the
// squad really has lost the item. Its condition is LwMod.SquadCarries == 0: the item counted across every living squad member, wherever
// they carry it (an NPC holding one, say the recipient, doesn't count).
public class CourierItemWorldTests
{
    [Fact]
    public void The_squad_carries_the_item_while_anyone_of_it_has_one()
    {
        var world = W.World();
        var leafBag = new Inventory();
        var rukaBag = new Inventory();
        var strangerBag = new Inventory();
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero, leafBag);
        W.Spawn(world, "Ruka", W.Player, new Vector3(30, 0, 0), rukaBag);
        W.Spawn(world, "Recipient", W.Bandits, new Vector3(60, 0, 0), strangerBag);
        world.RunTicks(1);

        Assert.Equal(0, LwMod.SquadCarries(world, "page"));                       // nobody has it: the giver may hand out another
        strangerBag.Items.Add(new ItemInstance { Record = "page", Name = "Folded Page" });
        Assert.Equal(0, LwMod.SquadCarries(world, "page"));                       // an NPC's copy isn't the squad's
        rukaBag.Items.Add(new ItemInstance { Record = "page", Name = "Folded Page" });
        Assert.Equal(1, LwMod.SquadCarries(world, "page"));                       // Ruka has it, though Leaf is the one talking
        rukaBag.Items.Clear();
        Assert.Equal(0, LwMod.SquadCarries(world, "page"));                       // lost: the line may show again
    }
}
