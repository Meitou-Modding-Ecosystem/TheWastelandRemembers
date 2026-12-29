using System.Collections;
using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Roadmap 2.200 and 2.201: the squad talks about a last stand or a bail, a day or more later.</summary>
[Collection("settings")]
public sealed class SquadTaleWorldTests
{
    static string Said(SimWorld world, CharacterId who)
    {
        var up = (IDictionary)typeof(SimWorld).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        return up.Contains(who) ? up[who]!.ToString()! : "";
    }

    [Theory]
    [InlineData("told")]
    [InlineData("too soon")]
    [InlineData("nobody from it near")]
    [InlineData("one has died")]
    [InlineData("talk is off")]
    public void A_last_stand_is_talked_over_by_two_who_were_in_it(string how)
    {
        int talk = LwMod.Settings.Talk;
        LwMod.Settings.Talk = how == "talk is off" ? 0 : 100;
        try
        {
            using var world = W.World(new LwDeedsSystem([], W.Data([])));
            var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(0, 150, 0));
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(how == "nobody from it near" ? 900 : 60, 150, 0));
            var bram = W.Spawn(world, "Bram", W.Player, new Vector3(0, 150, 60));
            world.RunTicks(2);
            var record = LwDeeds.For(world)!.Record;
            var tale = new SquadTale(true, "Ruka", world.GameHours, 0, ["Leaf"]);
            record.AddTale(tale);
            if (how == "one has died") record.Died("Leaf", world.GameHours, "Squin", null, null, null);
            world.GameHours += how == "too soon" ? 10 : 30;
            world.RunTicks(200);

            var (first, say, reply) = SquadTaleRules.Lines(tale, (ulong)SquadRecord.StableHash("Ruka") + (ulong)tale.Hours);
            bool told = how == "told";
            Assert.Equal(told, Said(world, first ? ruka : leaf).Contains(say));
            Assert.Equal(told, Said(world, first ? leaf : ruka).Contains(reply));
            Assert.Equal("", Said(world, bram));
            Assert.Equal(told || how == "one has died" ? 0 : 1, record.Tales.Count);
        }
        finally { LwMod.Settings.Talk = talk; }
    }
}
