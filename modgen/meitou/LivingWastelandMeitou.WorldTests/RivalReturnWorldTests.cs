using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Xunit;

[Collection("settings")]
public sealed class RivalReturnWorldTests
{
    sealed class HuntStep : ITickSystem
    {
        internal Action<World>? Run;
        public void SlowWorld(World world)
        {
            if (world.Tick != 2) return;
            Run?.Invoke(world);
        }
    }

    [Fact]
    public void A_stripped_wounded_rival_recovers_and_rearms_on_the_same_return()
    {
        const string name = "Returning rival";
        var sword = W.Rec("return-weapon", FcsRecordType.Weapon, "Sabre");
        var coat = W.Rec("return-armour", FcsRecordType.Armour, "Coat");
        coat.Ints["slot"] = (int)AttachSlot.Body;
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["weapons"] = [new FcsReference(sword.StringId, 1, 0, 100)];
        character.References["clothing"] = [new FcsReference(coat.StringId, 1, 100, 0)];
        var rivals = new RivalsSystem(W.Data([character, sword, coat]));
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var bag = new Inventory(20, 20);
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        var cold = world.Characters.Cold(enemy.Slot)!;
        cold.Race = new RaceData();
        var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 30 };
        var arm = new HealthPart(new BodyPartTemplate { StringId = "arm", Name = "Arm", Type = BodyPartType.Arm }, 1, 100) { Limb = LimbState.Stump };
        cold.Medical = new MedicalState([chest, arm]) { Blood = 25 };
        rivals.Read(W.SavedRival(name, "lost an arm", 0, 500, 0, boosted: 0, next: 0));

        var entries = new List<string>();
        var previousLog = LwMod.Log;
        try
        {
            LwMod.Log = entries.Add;
            world.RunTicks(421);
        }
        finally { LwMod.Log = previousLog; }

        var preparation = Assert.Single(entries, text => text.Contains("return 1; loaded, treatment applied"));
        Assert.Contains("blood 25.0", preparation);
        Assert.Contains("weapon none -> Sabre", preparation);
        Assert.Contains("coat none -> Coat", preparation);
        Assert.Single(entries, text => text.Contains("actor loaded, recovery complete"));
        Assert.True(chest.Flesh >= 90);
        Assert.True(cold.Medical.Blood > 40);
        Assert.Equal(LimbState.Stump, arm.Limb);
        Assert.Contains(bag.Items, i => i.Record == sword.StringId);
        Assert.Contains(bag.Items, i => i.Record == coat.StringId);

        chest.Flesh = 45;
        using var save = new MemoryStream();
        rivals.Write(save);
        save.Position = 0;
        rivals.Read(save);
        world.RunTicks(300);
        Assert.Equal(45, chest.Flesh);
    }

    // grizz (Discord, 2026-12-18): rivals came back shackled, or as escaped slaves in irons.
    [Fact]
    public void A_shackled_rival_sets_out_without_the_irons_and_with_a_coat()
    {
        const string name = "Shackled rival";
        var coat = W.Rec("irons-armour", FcsRecordType.Armour, "Coat");
        coat.Ints["slot"] = (int)AttachSlot.Body;
        var character = W.Rec("r-" + name, FcsRecordType.Character, name);
        character.References["clothing"] = [new FcsReference(coat.StringId, 1, 100, 0)];
        var rivals = new RivalsSystem(W.Data([character, coat]));
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var bag = new Inventory(20, 20);
        var irons = new ItemInstance { Record = "irons", Name = "Shackles", Type = FcsRecordType.Armour, EquipmentSection = "armour", IsLocked = true };
        bag.Items.Add(irons);
        irons.Section = "armour";
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0), bag);
        world.Characters.Cold(enemy.Slot)!.Race = new RaceData();
        rivals.Read(W.SavedRival(name, "lost an arm", 0, 500, 0, boosted: 0, next: 0));

        var entries = new List<string>();
        var previousLog = LwMod.Log;
        try
        {
            LwMod.Log = entries.Add;
            world.RunTicks(421);
        }
        finally { LwMod.Log = previousLog; }

        Assert.Contains(entries, text => text.Contains("return 1; loaded") && text.Contains("shackles off"));
        Assert.DoesNotContain(bag.Items, i => i.IsLocked);
        Assert.Contains(bag.Items, i => i.Record == coat.StringId);
        Assert.Contains(entries, text => text.Contains("is hunting the squad"));
    }

    [Fact]
    public void An_escaped_slave_rival_lies_low_until_no_longer_on_the_run()
    {
        const string name = "Runaway rival";
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var enemy = W.Spawn(world, name, W.Bandits, new Vector3(500, 150, 0));
        var cold = world.Characters.Cold(enemy.Slot)!;
        cold.SlaveState = 2;
        rivals.Read(W.SavedRival(name, "lost an arm", 0, 500, 0, boosted: 0, next: 0));

        var entries = new List<string>();
        var previousLog = LwMod.Log;
        try
        {
            LwMod.Log = entries.Add;
            world.RunTicks(421);
            Assert.DoesNotContain(entries, text => text.Contains("is hunting the squad"));
            Assert.Contains(entries, text => text.Contains("lying low"));
            cold.SlaveState = 3;
            world.GameHours += 2;
            world.RunTicks(300);
        }
        finally { LwMod.Log = previousLog; }

        Assert.Contains(entries, text => text.Contains("is hunting the squad"));
    }

    [Fact]
    public void A_hunting_rival_replaces_its_own_bodyguard_contract_with_a_walk_towards_the_squad()
    {
        var town = W.Rec("rival-home", FcsRecordType.Town, "Home");
        town.Ints["type"] = (int)TownType.Town;
        var data = W.Data([town], [new TownPlacement("home-placement", town.StringId, Vector3.Zero, null)]);
        var walk = new OpenGroundWalkability((_, _) => 150);
        var hunt = new HuntStep();
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk,
            [new AiSystem(data), new MovementSystem(new PathService(walk, true)), hunt]);
        world.Player.Faction = W.Player;
        var prey = W.Spawn(world, "Leaf", W.Player, new Vector3(4500, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "town-patrol", Faction = W.Bandits };
        world.Squads.Add(squad);
        var hunter = W.Spawn(world, "Rival", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
        squad.Leader = hunter;
        squad.Members.Add(hunter);
        var cold = world.Characters.Cold(hunter.Slot)!;
        cold.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        cold.SpeedOverride = 45;
        var board = new Blackboard([new SlottedPackage(0, new AiPackage { Id = "home", Name = "Home patrol", Roles = [[], [], [], [], []] })]);
        squad.Ai = board;
        var start = typeof(Blackboard).GetMethods().First(m => m.Name == "StartContract" && m.GetParameters().Length >= 5);
        var args = new List<object?> { new AiPackage { Id = Pursuit.FollowPackage, Name = "Bodyguard", Roles = [[], [], [], [], []] }, 0d, 24d, null, prey };
        args.AddRange(start.GetParameters().Skip(5).Select(p => p.HasDefaultValue ? p.DefaultValue : false));
        start.Invoke(board, args.ToArray());
        Assert.NotNull(board.Contract);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = squad.TemplateId,
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = squad.Id };
        world.Platoons.Add(party);

        hunt.Run = sim =>
        {
            sim.Characters.Next[hunter.Slot].MaxSpeed = 45;
            sim.Characters.Next[hunter.Slot].WalkSpeed = 45;
            Pursuit.Steer(sim, party, [(4500, 0)], null, "Rival", rivalCue: true);
            Assert.Equal(new Vector2(4500, 0), sim.Characters.Next[hunter.Slot].Goal);
            Assert.Equal(TaskSource.Order, cold.Running?.Source);
        };
        world.RunTicks(60);

        Assert.Null(board.Contract);
        Assert.True(world.Characters.Next[hunter.Slot].Position.X > 0);
        Assert.Equal(W.Bandits, party.Faction);
    }

    /// <summary>On the bench, 2026-12-27: Izumi, exiled, had been a travelling trader and went shopping between our orders, for a whole day.</summary>
    [SkippableFact]
    public void A_hunting_rival_leaves_its_old_job_until_the_hunt_is_over()
    {
        Skip.If(typeof(World).Assembly.GetType("Meitou.Simulation.Ai.StartContract") is null, "Meitou before 0.19 has no contracts");
        var assault = W.Rec(Pursuit.AssaultPackage, FcsRecordType.AiPackage, "Assault target squad (agg)");
        var data = W.Data([assault]);
        var walk = new OpenGroundWalkability((_, _) => 150);
        var hunt = new HuntStep();
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk,
            [new AiSystem(data), new MovementSystem(new PathService(walk, true)), hunt]);
        world.Player.Faction = W.Player;
        W.Spawn(world, "Leaf", W.Player, new Vector3(4500, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "trader", Faction = W.Bandits };
        world.Squads.Add(squad);
        var hunter = W.Spawn(world, "Izumi", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
        squad.Leader = hunter;
        squad.Members.Add(hunter);
        world.Characters.Cold(hunter.Slot)!.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        var board = new Blackboard([new SlottedPackage(0, new AiPackage { Id = "shopping", Name = "Bar trader", Roles = [[], [], [], [], []] })]);
        squad.Ai = board;
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = squad.TemplateId,
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = squad.Id };
        world.Platoons.Add(party);

        hunt.Run = sim => Pursuit.Steer(sim, party, [(4500, 0)], null, "Izumi", rivalCue: true);
        world.RunTicks(60);
        Assert.Equal(Pursuit.AssaultPackage, board.Contract?.Id);
        // nobody is taken for hired by the player (Meitou 0.17.3 has no separate employer)
        Assert.True(board.MissionTarget.IsNone && typeof(Blackboard).GetProperty("MissionEmployer")?.GetValue(board) is null or CharacterId { IsNone: true });

        Pursuit.StopRival(world, party);
        if (typeof(Blackboard).GetMethod("EndContract", Type.EmptyTypes) is not null) Assert.Null(board.Contract);   // without it, it runs out within 12 hours
    }

    /// <summary>One who waits for the hired men is still on the hunt: it went back to its old job for as long as it waited (review 2026-12-28).</summary>
    [SkippableFact]
    public void A_rival_waiting_for_hired_men_leaves_its_old_job_too()
    {
        Skip.If(typeof(World).Assembly.GetType("Meitou.Simulation.Ai.StartContract") is null, "Meitou before 0.19 has no contracts");
        var assault = W.Rec(Pursuit.AssaultPackage, FcsRecordType.AiPackage, "Assault target squad (agg)");
        var data = W.Data([assault]);
        var walk = new OpenGroundWalkability((_, _) => 150);
        var hunt = new HuntStep();
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk,
            [new AiSystem(data), new MovementSystem(new PathService(walk, true)), hunt]);
        world.Player.Faction = W.Player;
        W.Spawn(world, "Leaf", W.Player, new Vector3(4500, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "trader", Faction = W.Bandits };
        world.Squads.Add(squad);
        var hunter = W.Spawn(world, "Izumi", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
        squad.Leader = hunter;
        squad.Members.Add(hunter);
        world.Characters.Cold(hunter.Slot)!.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        var board = new Blackboard([new SlottedPackage(0, new AiPackage { Id = "shopping", Name = "Bar trader", Roles = [[], [], [], [], []] })]);
        squad.Ai = board;
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = squad.TemplateId,
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = squad.Id };
        world.Platoons.Add(party);

        hunt.Run = sim => Pursuit.WaitOutside(sim, party, new Vector2(-3000, 0), 0, hunting: true);
        world.RunTicks(60);
        Assert.Equal(Pursuit.AssaultPackage, board.Contract?.Id);
        // nobody is taken for hired by the player (Meitou 0.17.3 has no separate employer)
        Assert.True(board.MissionTarget.IsNone && typeof(Blackboard).GetProperty("MissionEmployer")?.GetValue(board) is null or CharacterId { IsNone: true });

        Pursuit.StopRival(world, party);
        if (typeof(Blackboard).GetMethod("EndContract", Type.EmptyTypes) is not null) Assert.Null(board.Contract);   // without it, it runs out within 12 hours
    }

    /// <summary>On the bench, 2026-12-27: a rival trod water a metre from the one squad member in the river, with the others on the bank.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hunting_rival_goes_for_somebody_on_dry_land(bool rivalSwimsToo)
    {
        var walk = new OpenGroundWalkability((_, _) => 150);
        var hunt = new HuntStep();
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk,
            [new MovementSystem(new PathService(walk, true)), hunt]);
        world.Player.Faction = W.Player;
        var swimmer = W.Spawn(world, "Beep", W.Player, new Vector3(20, 150, 0));
        var ashore = W.Spawn(world, "Leaf", W.Player, new Vector3(300, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "gang", Faction = W.Bandits };
        world.Squads.Add(squad);
        var hunter = W.Spawn(world, "Izumi", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
        squad.Leader = hunter;
        squad.Members.Add(hunter);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = squad.TemplateId,
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = squad.Id };
        world.Platoons.Add(party);
        Pursuit.Steering? told = null;
        CharacterId? foe = null;
        hunt.Run = sim =>
        {
            sim.Characters.Cold(swimmer.Slot)!.WaterState = 3;
            if (rivalSwimsToo) sim.Characters.Cold(hunter.Slot)!.WaterState = 3;
            told = Pursuit.Steer(sim, party, [(20, 0), (300, 0)], null, "Izumi", rivalCue: true);
            foe = Pursuit.NearestPlayer(sim, Vector2.Zero);
            if (rivalSwimsToo) Assert.Equal(new Vector2(300, 0), sim.Characters.Next[hunter.Slot].Goal);
        };
        world.RunTicks(3);

        Assert.Equal(ashore, foe);
        Assert.Equal(rivalSwimsToo ? Pursuit.Steering.Walk : Pursuit.Steering.Attack, told);
    }

    [Theory]
    [InlineData(18f)]
    [InlineData(40f)]
    [InlineData(90f)]
    public void A_wounded_rival_stabilises_before_the_next_encounter(float bleed)
    {
        var rivals = new RivalsSystem(W.Data([]));
        using var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var target = W.Spawn(world, "Rival", W.Bandits, new Vector3(500, 150, 0));
        var cold = world.Characters.Cold(target.Slot)!;
        cold.Race = new RaceData();
        var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 20 };
        cold.Medical = new MedicalState([chest]) { Blood = 20 };
        var wounds = (IList<float>)typeof(MedicalState).GetField("_wounds",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(cold.Medical)!;
        wounds.Add(bleed);
        rivals.Read(W.SavedRival("Rival", "held a grudge", 0, 500, 0, boosted: 0, next: 48));

        world.RunTicks(122);

        Assert.Empty(wounds);
        Assert.False(cold.Medical.Dead);
        Assert.True(chest.Bandage > 0);
        world.GameHours = 49;
        world.RunTicks(299);
        Assert.True(chest.Flesh >= 90);
        Assert.Contains(rivals.Told(), r => r.Name == "Rival" && r.Phase == "hunting");

        chest.Flesh = 20;
        cold.Medical.Blood = 22;
        wounds.Add(bleed);
        rivals.Hit(world, W.Hit(world, leaf, target), cold, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);
        Assert.Contains(rivals.Told(), r => r.Name == "Rival" && r.Phase == "recovering");
        world.GameHours = 150;
        world.RunTicks(300);

        Assert.Empty(wounds);
        Assert.False(cold.Medical.Dead);
        Assert.True(chest.Flesh >= 90);
        Assert.Contains(rivals.Told(), r => r.Name == "Rival" && r.Phase == "hunting" && r.Returns == 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_rival_is_treated_before_they_load_for_the_hunt(bool delayed)
    {
        var rivals = new RivalsSystem(W.Data([]));
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        rivals.Read(W.SavedRival("Rival", "held a grudge", 0, 1500, 0, boosted: 0, next: 0));
        if (delayed)
        {
            world.RunTicks(301);
            Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
            world.GameHours += 6;
        }
        var chest = new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100) { Flesh = 20 };
        var cold = new CharacterCold { Name = "Rival", Faction = W.Bandits, Race = new RaceData(), Medical = new MedicalState([chest]) };
        var stored = new StoredSquad { Name = "Rival party" };
        stored.Members.Add(new StoredMember(cold, new Vector3(1500, 150, 0), 0, true));
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "rival-party",
            Faction = W.Bandits, Position = new Vector2(1500, 0), State = PlatoonState.Unloaded, Stored = stored });
        world.RunTicks(301);
        Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);

        Assert.True(chest.Flesh >= 90);
        Assert.False(cold.Medical.Dead);
    }

    [Fact]
    public void An_existing_rival_death_logs_the_engine_cause()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var target = W.Spawn(world, "Rival", W.Bandits, new Vector3(500, 150, 0));
        rivals.Read(W.SavedRival("Rival", "held a grudge", 0, 500, 0));
        world.RunTicks(121);
        var log = LwMod.Log;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            var med = world.Characters.Cold(target.Slot)!.Medical!;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(med, true);
            var cause = typeof(MedicalState).GetProperty("Cause")!;
            cause.SetValue(med, Enum.Parse(cause.PropertyType, "BloodLoss"));
            world.RunTicks(300);

            Assert.Contains(lines, line => line.Contains("Rival", StringComparison.Ordinal) &&
                line.Contains("BloodLoss", StringComparison.Ordinal));
        }
        finally { LwMod.Log = log; }
    }
}
