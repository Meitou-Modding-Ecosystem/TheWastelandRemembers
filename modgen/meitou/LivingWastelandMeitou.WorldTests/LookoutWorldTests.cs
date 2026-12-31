using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Xunit;

[Collection("settings")]
public sealed class LookoutWorldTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fiefdom_residents_do_not_trigger_squad_town_or_lookout_calls(bool crier)
    {
        if (typeof(Squad).GetProperty("ModTags") is not { } tags) throw new SkipException("can't run here: typeof(Squad).GetProperty('ModTags') is not { } tags");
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

    // SWEEP.md F11: every other lookout test sets the bandits to -100 first, so none noticed that the ones who start at -10 or 0 were never called
    [Theory]
    [InlineData("Dust Bandits", -10, true)]
    [InlineData("Starving Bandits", -10, true)]
    [InlineData("Swamp Ninjas", 0, true)]
    [InlineData("Dust Bandits", 50, false)]            // allies
    [InlineData("The Holy Nation", -30, true)]         // the game's own line for attacking on sight
    [InlineData("The Holy Nation", -29, false)]
    [InlineData("Nomads", 0, false)]
    [InlineData("Manhunters", 0, false)]               // they only come for escaped slaves
    public void The_lookout_calls_the_people_who_come_for_you(string name, int relation, bool called)
    {
        var data = W.Data([W.Rec("them", FcsRecordType.Faction, name)]);
        int them = data.FactionIndex("them");
        foreach (var (a, b) in new[] { (them, W.Player), (W.Player, them) })
            data.Relations.Add(a, b, relation - data.Relations.Get(a, b));
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Stranger", them, new Vector3(500, 150, 0));
        world.RunTicks(1);
        var (previous, logChanges) = (LwMod.Log, LwMod.Settings.LogChanges);
        var lines = new List<string>();
        try
        {
            (LwMod.Log, LwMod.Settings.LogChanges) = (lines.Add, true);
            new Lookout().Look(world, talk, data);
        }
        finally { (LwMod.Log, LwMod.Settings.LogChanges) = (previous, logChanges); }
        Assert.Equal(called, lines.Any(line => line.StartsWith("lookout: ", StringComparison.Ordinal)));
    }

    // The test bench: "That's a Cities patrol. Close up." of one man dragging himself along without a leg, every half day.
    [Fact]
    public void Somebody_who_can_only_crawl_is_not_called_out()
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var bandit = world.Characters.Cold(W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0)).Slot)!;
        world.RunTicks(1);
        bandit.Medical = new MedicalState([
            new HealthPart(new BodyPartTemplate { StringId = "left", Name = "Left leg", Type = BodyPartType.Leg, CollapsePart = 0x20 }, 1, 100) { Limb = LimbState.Stump },
        ]) { Blood = 150, StayingLow = true };
        bandit.Medical.Tick(0.01f, new MedicalContext(GameConstants.Default, BodyOptions.Default, bandit.Race ?? new RaceData()));
        bandit.Medical.StayingLow = false;
        Assert.True(bandit.Medical.Crawling);
        var (previous, logChanges) = (LwMod.Log, LwMod.Settings.LogChanges);
        var lines = new List<string>();
        try
        {
            (LwMod.Log, LwMod.Settings.LogChanges) = (lines.Add, true);
            new Lookout().Look(world, talk, data);
        }
        finally { (LwMod.Log, LwMod.Settings.LogChanges) = (previous, logChanges); }
        Assert.DoesNotContain(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_slave_at_work_is_no_threat_to_call_out()
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var slave = world.Characters.Cold(W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0)).Slot)!;
        (slave.SlaveState, slave.SlaveOwner) = (1, W.Player);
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
            Assert.DoesNotContain(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
            slave.SlaveState = 2;                                       // broken loose, and armed for all anyone knows
            lookout.Look(world, talk, data);
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally { LwMod.Log = previous; LwMod.Settings.LogChanges = logChanges; }
    }

    // Pengo1 (Discord, 2026-12-29): one of the squad enslaved at Rebirth kept calling out its guards, "Okran's men, and they've seen us"
    [Theory]
    [InlineData((byte)1, false, false)]                // enslaved
    [InlineData((byte)0, false, true)]
    [InlineData((byte)2, false, true)]                       // on the run, and the guards are after them
    [InlineData((byte)1, true, true)]                        // a free squadmate near by calls instead
    public void Somebody_enslaved_keeps_no_lookout(byte slaveState, bool freeMate, bool called)
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var cold = world.Characters.Cold(leaf.Slot)!;
        cold.SlaveState = slaveState;
        if (freeMate) W.Spawn(world, "Moss", W.Player, new Vector3(30, 150, 0));
        W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0));
        world.RunTicks(1);
        var (previous, logChanges) = (LwMod.Log, LwMod.Settings.LogChanges);
        var lines = new List<string>();
        try
        {
            (LwMod.Log, LwMod.Settings.LogChanges) = (lines.Add, true);
            new Lookout().Look(world, talk, data);
        }
        finally { (LwMod.Log, LwMod.Settings.LogChanges) = (previous, logChanges); }
        Assert.Equal(called, lines.Any(line => line.StartsWith("lookout: ", StringComparison.Ordinal)));
        Assert.Equal(slaveState == 1, LwMod.Held(world, leaf));                   // the squad's written talk asks the same
        Assert.Equal(slaveState != 1, Anniversaries.CanSpeak(world, leaf.Slot) is not null);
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

    /// <summary>Meitou #3772: a prisoner let out for a spar was called out as "Samurai. Don't expect a trial." at 3 m.</summary>
    [Fact]
    public void Someone_who_lay_caged_beside_the_squad_is_not_called_out_when_let_out()
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var held = world.Characters.Cold(W.Spawn(world, "Prisoner", W.Bandits, new Vector3(30, 150, 0)).Slot)!;
        held.InSomething = HeldState.Imprisoned;
        world.RunTicks(1);

        var previous = (LwMod.Log, LwMod.Settings.LogChanges);
        var lines = new List<string>();
        try
        {
            (LwMod.Log, LwMod.Settings.LogChanges) = (lines.Add, true);
            var lookout = new Lookout();
            lookout.Look(world, talk, data);
            held.InSomething = default;
            world.RunTicks(1);
            lookout.Look(world, talk, data);
            Assert.DoesNotContain(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally { (LwMod.Log, LwMod.Settings.LogChanges) = previous; }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Held_people_do_not_use_up_a_lookout_warning(bool heldCaller, bool caged)
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var bandit = W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0));
        var held = world.Characters.Cold((heldCaller ? leaf : bandit).Slot)!;
        if (caged) held.InSomething = HeldState.Imprisoned;
        else held.CarriedBy = heldCaller ? bandit : leaf;
        world.RunTicks(1);

        var previous = (LwMod.Log, LwMod.Settings.LogChanges);
        var lines = new List<string>();
        try
        {
            (LwMod.Log, LwMod.Settings.LogChanges) = (lines.Add, true);
            var lookout = new Lookout();
            lookout.Look(world, talk, data);
            Assert.DoesNotContain(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));

            held.InSomething = default;
            held.CarriedBy = CharacterId.None;
            world.RunTicks(1);
            lookout.Look(world, talk, data);
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally { (LwMod.Log, LwMod.Settings.LogChanges) = previous; }
    }

    [Theory]
    [InlineData("Fogmen")]
    [InlineData("Renamed Fogmen")]
    public void Fogmen_are_called_only_once_they_are_close(string name)
    {
        var fog = W.Rec("18893-rebirth.mod", FcsRecordType.Faction, name);
        var data = W.Data([fog]);
        int fogmen = data.FactionIndex(fog.StringId);
        data.Relations.Add(fogmen, W.Player, -100);
        var talk = new DialogueSystem(data);
        var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Fogman", fogmen, new Vector3(500, 150, 0));         // 50 m: in the fog, not seen yet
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
            Assert.DoesNotContain(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));

            W.Spawn(world, "Fogman", fogmen, new Vector3(200, 150, 0));                    // 20 m
            world.RunTicks(1);
            lookout.Look(world, talk, data);
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal) && line.EndsWith(" 20 m", StringComparison.Ordinal));
        }
        finally { LwMod.Log = previous; LwMod.Settings.LogChanges = logChanges; }
        Assert.Equal(1500, Lookout.RangeFor("Dust Bandits"));
        Assert.Equal(300, Lookout.RangeFor("Fogmen"));
    }

    // Roadmap 2.51: cannibals and Skin Bandits get one more call when the squad already called closes to 30 m before a fight; others don't.
    [Theory]
    [InlineData("Cannibals", 2)]
    [InlineData("Skin Bandits", 2)]
    [InlineData("Dust Bandits", 1)]
    [InlineData("Swamp Ninjas", 1)]
    public void Some_enemies_are_called_again_up_close_once(string name, int calls)
    {
        var rec = W.Rec("close-" + name, FcsRecordType.Faction, name);
        var data = W.Data([rec]);
        int faction = data.FactionIndex(rec.StringId);
        data.Relations.Add(faction, W.Player, -100);
        var talk = new DialogueSystem(data);
        var world = W.World(talk);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Raider", faction, new Vector3(1000, 150, 0));                 // 100 m
        world.RunTicks(1);

        var previous = LwMod.Log;
        bool logChanges = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            LwMod.Settings.LogChanges = true;
            var lookout = new Lookout();
            lookout.Look(world, talk, data);                                            // the far call
            W.Spawn(world, "Raider", faction, new Vector3(200, 150, 0));                 // the same squad closes to 20 m
            world.RunTicks(30 * 5);
            lookout.Look(world, talk, data);                                            // under 10 s since: nothing yet
            Assert.Single(lines, line => line.StartsWith("lookout: ", StringComparison.Ordinal));
            world.RunTicks(30 * 6);
            lookout.Look(world, talk, data);                                            // the close call (cannibals, Skin Bandits)
            world.RunTicks(30 * 150);
            lookout.Look(world, talk, data);                                            // never a third
            var said = lines.Where(line => line.StartsWith("lookout: ", StringComparison.Ordinal)).ToList();
            Assert.True(calls == said.Count, string.Join(" | ", said));
            if (calls == 2) Assert.Contains("again, up close, at 20 m", said[1]);
        }
        finally { LwMod.Log = previous; LwMod.Settings.LogChanges = logChanges; }
    }
}
