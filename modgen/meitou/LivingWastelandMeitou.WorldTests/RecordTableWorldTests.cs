using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

// The Record tab's table (RecordHost.Members) lists the squad members here, published with the record's text; each new world is counted
// (RecordHost.World), so the window forgets the last world's pages and marks.
[Collection("display cadence")]
public sealed class RecordTableWorldTests
{
    [Fact]
    public void The_table_lists_the_members_here_and_a_new_world_is_counted()
    {
        var before = (RecordHost.Panel, RecordHost.Members);
        try
        {
            int worlds = RecordHost.World;
            var deeds = new LwDeedsSystem([], null);
            using var world = W.World(deeds);
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(20, 150, 0));
            W.Spawn(world, "Stranger", W.Bandits, new Vector3(400, 150, 0));
            world.RunTicks(2);
            foreach (var id in new[] { leaf, ruka }) deeds.Deeds.Record.Member(deeds.Deeds.Who(world.Characters.Cold(id.Slot)!));   // on the record
            world.RunTicks(200);
            Assert.Equal(["Leaf", "Ruka"], RecordHost.Members.Select(m => m.Name).OrderBy(n => n));
            Assert.All(RecordHost.Members, m => Assert.Equal(0, m.Kills));
            Assert.Equal(worlds + 1, RecordHost.World);
            world.RunTicks(200);
            Assert.Equal(worlds + 1, RecordHost.World);                    // once a world, not once a publish
        }
        finally { (RecordHost.Panel, RecordHost.Members) = before; }
    }
}
