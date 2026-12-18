using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>"Ask for news" with nothing on the board passes on town talk (News.RumourReply). Seen in the cv test in Stoat: the town had heard
/// one rumour, so every townsman asked passed on the same Tchik line, and asking one again gave "As I told you" with it.</summary>
public sealed class AskForNewsRelayWorldTests
{
    [Fact]
    public void Town_talk_is_passed_on_once_then_not_again_by_anyone_there_for_half_a_day()
    {
        var town = W.Rec("town-t", FcsRecordType.Town, "Stoat");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 3000;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var at = new Vector3(2000, 150, 2000);
        var data = W.Data([town], [new TownPlacement("i-town", town.StringId, at, null)]);
        using var world = W.World(new PopulationSystem(data));
        var first = W.Spawn(world, "Citizen", W.Bandits, at);
        var second = W.Spawn(world, "Guard", W.Bandits, at + new Vector3(30, 0, 0));
        const string tchik = "The clicking stops when Tchik's about to strike. It's like the world holding its breath.";
        GossipLink.For(world).Told("a patron", "Stoat", tchik, world.GameHours);

        var news = new NewsSystem(data);
        var reply = typeof(NewsSystem).GetMethod("RumourReply", BindingFlags.NonPublic | BindingFlags.Instance)!;
        string? Ask(Meitou.Simulation.CharacterId who) => (string?)reply.Invoke(news, [world, who, at, who.Slot]);

        Assert.EndsWith("the clicking stops when Tchik's about to strike. It's like the world holding its breath.", Ask(first));
        Assert.Null(Ask(first));      // asked again: not "As I told you" with the same line
        Assert.Null(Ask(second));     // someone else in town: not the same line again
        world.GameHours += GossipMemory.RelayAgainHours + 1;
        Assert.NotNull(Ask(second));
    }
}
