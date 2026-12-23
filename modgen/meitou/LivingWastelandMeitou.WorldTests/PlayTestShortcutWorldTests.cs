using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Player;
using Xunit;

[Collection("settings")]
public sealed class PlayTestShortcutWorldTests
{
    [Fact]
    public void Faction_shortcut_acts_on_the_world_only_in_a_play_test_build()
    {
        var data = W.Data([]);
        var system = new LwSystem(null, null, data);
        using var world = W.World(system);
        data.Relations.Add(W.Bandits, W.Player, -10);
        float initial = data.Relations.Get(W.Bandits, W.Player);

        world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(PlayTestShortcuts.Action.Hostile, "Dust Bandits", []) { Tick = world.Tick });
        world.RunTicks(2);

        Assert.Equal(PlayTest.On ? -30 : initial, data.Relations.Get(W.Bandits, W.Player));
    }

    [SkippableFact]
    public void Traders_called_to_an_outpost_walk_there_and_are_let_go_once_they_trade()
    {
        if (!Couriers.Available) throw new SkipException("can't run here: !Couriers.Available");
        var at = new Vector3(10000, 150, 10000);
        var origin = W.Rec("source", FcsRecordType.Town, "Squin");
        origin.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var race = W.Rec("race", FcsRecordType.Race, "People");
        var actor = W.Rec("person", FcsRecordType.Character, "Trader");
        actor.References["race"] = [new FcsReference(race.StringId, 100, 0, 0)];
        var package = W.Rec("ai", FcsRecordType.AiPackage, "Wander and trade");
        package.Ints["signal func"] = 16;
        var template = W.Rec("template", FcsRecordType.SquadTemplate, "Trade party");
        template.References["faction"] = [new FcsReference("hive", 0, 0, 0)];
        template.References["leader"] = [new FcsReference(actor.StringId, 1, 0, 100)];
        template.References["AI packages"] = [new FcsReference(package.StringId, 0, 0, 0)];
        var data = W.Data([origin, race, actor, package, template, W.Rec("hive", FcsRecordType.Faction, "Western Hive")],
            [new TownPlacement("placed", origin.StringId, new Vector3(150000, 150, 10000), null)]);
        using var world = W.World(new LwSystem(new PopulationSystem(data), null, data));
        var town = world.Buildings.AddTown(at, W.Player, "Rivergate");
        W.Spawn(world, "Leaf", W.Player, at);
        void call(string who) => world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(PlayTestShortcuts.Action.Traders, who, []) { Tick = world.Tick });

        call("hive");
        world.RunTicks(2);
        Assert.Empty(world.Platoons.All.Where(p => p is not null));         // the town is closed to the public
        town.Public = true;
        call("Traders Guild");
        world.RunTicks(2);
        Assert.Empty(world.Platoons.All.Where(p => p is not null));         // no such party
        call("hive");
        world.RunTicks(80);
        if (!PlayTest.On) { Assert.Empty(world.Platoons.All.Where(p => p is not null)); return; }

        var party = Assert.Single(world.Platoons.All, p => p is not null)!;
        var goal = typeof(Platoon).GetProperty("ModGoal")!;
        Assert.Equal(new Vector2(at.X, at.Z), goal.GetValue(party));
        var board = new Blackboard([]) { TraderState = 1 };
        board.InTown = board.Destination = CampaignTown.OfPlayer(town.Number);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "template", Faction = party.Faction, Ai = board, PlatoonId = party.Id };
        world.Squads.Add(squad);
        (party.SquadId, party.State) = (squad.Id, PlatoonState.Loaded);
        Assert.True(PlayTestShortcuts.CalledIn(world, squad.Id));
        world.RunTicks(80);
        Assert.Null(goal.GetValue(party));
        Assert.Equal(1, board.TraderState);                                 // the visit itself goes on
        Assert.Equal(false, typeof(Platoon).GetProperty("ModSpawned")!.GetValue(party));
    }

    [Fact]
    public void Teleport_moves_only_selected_squadmates_in_a_play_test_build()
    {
        var town = W.Rec("shortcut-place", FcsRecordType.Town, "The Gate");
        var destination = new Vector3(12000, 150, 800);
        var data = W.Data([town], [new TownPlacement("shortcut-marker", town.StringId, destination, null)]);
        var system = new LwSystem(null, null, data);
        using var world = W.World(system, new PlayerSystem(data));
        var leader = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var companion = W.Spawn(world, "Friend", W.Player, Vector3.Zero);
        var outsider = W.Spawn(world, "Guard", W.Bandits, Vector3.Zero);

        world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(PlayTestShortcuts.Action.Travel, "The Gate", [leader, outsider]) { Tick = world.Tick });
        world.RunTicks(5);

        Assert.Equal(PlayTest.On ? destination.X : 0, world.Characters.Next[leader.Slot].Position.X);
        Assert.Equal(0, world.Characters.Next[companion.Slot].Position.X);
        Assert.Equal(0, world.Characters.Next[outsider.Slot].Position.X);
    }

    [Fact]
    public void Envoy_clock_shortcut_is_consumed_once_and_stays_in_its_world()
    {
        using var world = W.World();
        using var another = W.World();
        PlayTestShortcuts.RequestEnvoyPass(world);
        Assert.False(PlayTestShortcuts.TakeEnvoyPass(another));
        Assert.Equal(PlayTest.On, PlayTestShortcuts.TakeEnvoyPass(world));
        Assert.False(PlayTestShortcuts.TakeEnvoyPass(world));
    }

    static void Press(World world, PlayTestShortcuts.Action action, string name, params CharacterId[] who) =>
        world.Commands.Enqueue(new PlayTestShortcuts.Shortcut(action, name, who) { Tick = world.Tick });

    [Fact]
    public void Knock_out_shortcut_drops_the_selected_squadmates_only()
    {
        var data = W.Data([]);
        using var world = W.World(new LwSystem(null, null, data), new PlayerSystem(data));
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var pike = W.Spawn(world, "Pike", W.Player, Vector3.One);
        var guard = W.Spawn(world, "Guard", W.Bandits, Vector3.One * 2);
        Press(world, PlayTestShortcuts.Action.KnockOut, "", leaf, guard);
        world.RunTicks(5);
        Assert.Equal(PlayTest.On, world.Characters.Cold(leaf.Slot)!.Medical!.Incapacitated);
        Assert.False(world.Characters.Cold(pike.Slot)!.Medical!.Incapacitated);
        Assert.False(world.Characters.Cold(guard.Slot)!.Medical!.Incapacitated);
    }

    [Fact]
    public void Contract_shortcut_takes_the_job_once()
    {
        var details = JobsPage.Details;
        try
        {
            JobsPage.Details = new Dictionary<string, JobDetails> { ["Contract test"] = new("Test", "Borun Vahl", 100, ["Shek Kingdom"], TargetRecord: "borun") };
            if (PlayTest.On) PlayTestShortcuts.Outlaws([new CampCode(0, "Borun Vahl", "borun", "borun-squad", [])]);
            var data = W.Data([]);
            using var world = W.World(new LwSystem(null, null, data));
            Press(world, PlayTestShortcuts.Action.Contract, "borun vahl");
            Press(world, PlayTestShortcuts.Action.Contract, "borun vahl");
            world.RunTicks(3);
            var state = LwState.For(world);
            Assert.Equal(PlayTest.On ? 1 : 0, state.Get("Contract test"));
            Assert.Equal(PlayTest.On ? 1 : 0, state.Get(LwMod.JobVariable));
        }
        finally { JobsPage.Details = details; PlayTestShortcuts.Outlaws([]); }
    }

    [SkippableFact]
    public void Truce_shortcut_makes_the_nearest_enemy_band_let_the_squad_pass()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        var data = HuntersWorldTests.Data();
        var talk = new DialogueSystem(data);
        using var world = W.World(new LwSystem(null, talk, data), talk);
        data.Relations.Add(W.Bandits, W.Player, -50);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        Squad Band(float x)
        {
            var band = new Squad { Id = world.Squads.NextId(), TemplateId = "band", Faction = W.Bandits };
            world.Squads.Add(band);
            band.Members.Add(W.Spawn(world, "Bandit", W.Bandits, new Vector3(x, 150, 0), squad: band.Id));
            return band;
        }
        var far = Band(900);
        var near = Band(400);
        world.RunTicks(2);
        Press(world, PlayTestShortcuts.Action.Truce, "", leaf);
        world.RunTicks(2);
        Assert.Equal(PlayTest.On, talk.Memory.HasShort(world, near.Id, leaf, MemoryTag.TempAlly));
        Assert.False(talk.Memory.HasShort(world, far.Id, leaf, MemoryTag.TempAlly));
    }

    [Fact]
    public void Reprisal_shortcut_sends_the_outlaws_own_men_once()
    {
        var old = (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps);
        try
        {
            (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = (true, false);
            IReadOnlyList<CampCode> kestrel = [new(8, "Kestrel", "kestrel", "camp", [], "crew-t")];
            PlayTestShortcuts.Outlaws(kestrel);
            var data = HuntersWorldTests.Data();
            var camps = new OutlawCampsSystem(kestrel, new PopulationSystem(data), data);
            using var world = W.World(new LwSystem(null, null, data), camps);
            W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            world.GameHours = 200;
            world.RunTicks(30);
            Press(world, PlayTestShortcuts.Action.Reprisal, "Kestrel");
            world.RunTicks(1400);
            Assert.Equal(PlayTest.On ? 1 : 0, world.Platoons.All.Count(p => p.TemplateId == "crew-t"));
        }
        finally
        {
            (LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = old;
            PlayTestShortcuts.Outlaws([]);
        }
    }
}
