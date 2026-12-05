using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Xunit;

[Collection("settings")]
public sealed class LookoutWorldTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fiefdom_residents_do_not_trigger_squad_town_or_lookout_calls(bool crier)
    {
        if (typeof(Squad).GetProperty("ModTags") is not { } tags) return;
        var at = new Vector3(14000, 150, 14000);
        var locals = W.Rec("locals", FcsRecordType.Faction, "Locals");
        var market = W.Rec("market", FcsRecordType.Town, "Market");
        market.Ints["type"] = 2;
        market.References["faction"] = [new("locals", 0, 0, 0)];
        var data = W.Data([locals, market], [new TownPlacement("market-placement", "market", at, null)]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        var residents = new Squad { Id = world.Squads.NextId(), TemplateId = "residents", Faction = W.Player };
        world.Squads.Add(residents);
        Assert.IsAssignableFrom<IDictionary<string, string>>(tags.GetValue(residents))["fiefdom"] = "town";
        W.Spawn(world, "Resident", W.Player, at, squad: residents.Id);
        W.Spawn(world, "Shopkeeper", data.FactionIndex("locals"), at + Vector3.UnitX * 150);
        W.Spawn(world, "Bandit", W.Bandits, at + Vector3.UnitX * 500);
        world.RunTicks(1);

        var lookout = new Lookout();
        void CheckCalls()
        {
            if (crier) Criers.Look(world, talk, data);
            else lookout.Look(world, talk, data);
        }
        var previous = LwMod.Log;
        bool logChanges = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        string prefix = crier ? "crier: " : "lookout: ";
        try
        {
            LwMod.Log = lines.Add;
            LwMod.Settings.LogChanges = true;
            CheckCalls();
            Assert.DoesNotContain(lines, line => line.StartsWith(prefix, StringComparison.Ordinal));
            W.Spawn(world, "Leaf", W.Player, at);
            world.RunTicks(1);
            CheckCalls();
            Assert.Single(lines, line => line.StartsWith(prefix, StringComparison.Ordinal));
        }
        finally { LwMod.Log = previous; LwMod.Settings.LogChanges = logChanges; }
    }

    [Fact]
    public void A_fresh_lookout_notices_its_first_hostile_and_then_waits()
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0));
        world.RunTicks(1);

        var previous = LwMod.Log;
        bool logChanges = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            LwMod.Settings.LogChanges = true;
            var lookout = new Lookout();
            lookout.Look(world, talk, data);
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
            lookout.Look(world, talk, data);
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally { LwMod.Log = previous; LwMod.Settings.LogChanges = logChanges; }
    }
}
