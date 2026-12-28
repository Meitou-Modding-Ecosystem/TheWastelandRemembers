using Meitou.Simulation.Navigation;
using Meitou.Simulation.Movement;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Xunit;

[Collection("settings")]
public class PursuitIsolationWorldTests
{
    static readonly List<(int Slot, Vector2 Goal)> Walks = [];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unloaded_pursuer_stays_on_walkable_ground(bool canGoAround)
    {
        var walk = new OpenGroundWalkability((x, z) =>
            x >= 200 && x <= 300 && (!canGoAround || MathF.Abs(z) < 30) ? -1000 : 150);
        using var world = new World(new WorldSettings { Seed = 3 }, walk, []);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew",
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Unloaded };

        Pursuit.Steer(world, party, [(1000, 0)]);
        Pursuit.Steer(world, party, [(1000, 0)]);

        Assert.True(walk.IsWalkable(party.Position.X, party.Position.Y));
        if (canGoAround)
        {
            Assert.True(party.Position.X > 0);
            Assert.NotEqual(0, party.Position.Y);
        }
        else Assert.True(party.Position.X < 200);   // an endless wall: it may walk along it (2.128), never through it
    }

    [Fact]
    public void A_loaded_crew_without_a_challenge_line_still_walks_to_the_squad()
    {
        var data = W.Data([]);
        using var world = W.World(new AiSystem(data));
        var player = new Squad { Id = world.Squads.NextId(), TemplateId = "player", Faction = W.Player };
        world.Squads.Add(player);
        var at = new Vector3(250, 150, 400);
        player.Leader = W.Spawn(world, "Leaf", W.Player, at, squad: player.Id);
        player.Members.Add(player.Leader);
        var crew = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits };
        world.Squads.Add(crew);
        crew.Leader = W.Spawn(world, "Hunter", W.Bandits, at + Vector3.UnitX * 100, squad: crew.Id);
        crew.Members.Add(crew.Leader);
        crew.Members.Add(W.Spawn(world, "Second hunter", W.Bandits, at + Vector3.UnitZ * 100, squad: crew.Id));
        for (int i = 0; i < crew.Members.Count; i++)
            world.Characters.Cold(crew.Members[i].Slot)!.Ai = new AiMind { Squad = crew, MemberIndex = i };
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = crew.TemplateId,
            Faction = W.Bandits, SquadId = crew.Id, Position = new Vector2(at.X + 100, at.Z), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        var target = new Vector2(at.X, at.Z);
        try
        {
            Pursuit.Walking = (where, slot, goal) => { if (ReferenceEquals(where, world)) Walks.Add((slot, goal)); };
            Pursuit.Steer(world, party, [(at.X, at.Z)], bark: null);
            Assert.Equal("attacking", Pursuit.Stage(world, crew.Id));
            Assert.Equal(crew.Members.Select(id => (id.Slot, target)), Walks);
        }
        finally
        {
            Pursuit.Walking = null;
            Walks.Clear();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_named_pursuer_can_challenge_once_they_can_speak(bool carried)
    {
        using var world = W.World();
        var player = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits };
        world.Squads.Add(squad);
        var rival = W.Spawn(world, "Hollin", W.Bandits, Vector3.UnitX * 100, squad: squad.Id);
        var backup = W.Spawn(world, "Backup", W.Bandits, Vector3.UnitX * 100, squad: squad.Id);
        squad.Members.Add(rival);
        squad.Members.Add(backup);
        squad.Leader = rival;
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", SquadId = squad.Id,
            Faction = W.Bandits, Position = new Vector2(100, 0), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        world.RunTicks(2);
        var actor = world.Characters.Cold(rival.Slot)!;
        var held = typeof(CharacterCold).GetProperty(nameof(CharacterCold.CarriedBy))!;
        var unconscious = typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!;
        if (carried) held.SetValue(actor, player);
        else unconscious.SetValue(actor.Medical, true);

        var barks = (System.Collections.IDictionary)typeof(World).GetField("_barks",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        void Approach() => Pursuit.Steer(world, party, [(0, 0)], "Remember me?", "Hollin", rivalCue: false);
        Approach();
        Assert.False(barks.Contains(rival));
        Assert.False(barks.Contains(backup));
        if (carried) held.SetValue(actor, CharacterId.None);
        else unconscious.SetValue(actor.Medical, false);
        Approach();
        Assert.True(barks.Contains(rival));
        Assert.Contains("Remember me?", barks[rival]!.ToString());
        barks.Clear();
        Approach();
        Assert.False(barks.Contains(rival));
    }

    [Fact]
    public void A_stalled_pursuer_far_off_attacks_but_keeps_its_line_until_within_earshot()
    {
        // the by play test: Heng's crew stalled 242 m off, was ordered to attack from there and said its line at 243 m, unheard
        using var world = W.World();
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits };
        world.Squads.Add(squad);
        var captain = W.Spawn(world, "Captain", W.Bandits, Vector3.UnitX * 2400, squad: squad.Id);
        squad.Members.Add(captain);
        squad.Leader = captain;
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", SquadId = squad.Id,
            Faction = W.Bandits, Position = new Vector2(2400, 0), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        world.RunTicks(2);
        var barks = (System.Collections.IDictionary)typeof(World).GetField("_barks",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        for (int i = 0; i < 14; i++) Pursuit.Steer(world, party, [(0, 0)], "We've come to collect.", null, rivalCue: false);
        Assert.False(barks.Contains(captain));                          // the old code said it here, 240 m off
        world.Characters.Next[captain.Slot].Position = Vector3.UnitX * 300;
        Pursuit.Steer(world, party, [(0, 0)], "We've come to collect.", null, rivalCue: false);
        Assert.True(barks.Contains(captain));
    }

    sealed class Pass : ITickSystem
    {
        internal Action<World>? Run;
        public void SlowWorld(World world) => Run?.Invoke(world);
    }

    // On the bench a bounty crew paced the same 20 m for ten game hours, 1 km off: told to walk again every pass, they turned back each time to where
    // the late answer began. Told once, they walk on, and are led after a squad that moves.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pursuer_on_the_way_is_not_sent_again_until_the_squad_has_moved(bool rival)
    {
        var walk = new OpenGroundWalkability((_, _) => 0);
        var pass = new Pass();
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk,
            [new AiSystem(W.Data([])), new MovementSystem(new PathService(walk, true)), pass]);
        world.Player.Faction = W.Player;
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits };
        world.Squads.Add(squad);
        var captain = W.Spawn(world, "Captain", W.Bandits, Vector3.UnitX * 9000, squad: squad.Id);
        squad.Members.Add(captain);
        squad.Leader = captain;
        world.Characters.Cold(captain.Slot)!.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        squad.Ai = new Blackboard([new SlottedPackage(0, new AiPackage { Id = "home", Name = "Home patrol", Roles = [[], [], [], [], []] })]);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", SquadId = squad.Id,
            Faction = W.Bandits, Position = new Vector2(9000, 0), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        float z = 0;
        pass.Run = sim =>
        {
            sim.Characters.Next[leaf.Slot].Position = new Vector3(0, 0, z);
            Pursuit.Steer(sim, party, [(0, z)], null, "Captain", rivalCue: rival);
        };
        try
        {
            Pursuit.Walking = (where, slot, goal) => { if (ReferenceEquals(where, world)) Walks.Add((slot, goal)); };
            world.RunTicks(10);
            Assert.Equal([(captain.Slot, Vector2.Zero)], Walks);
            z = 500;
            world.RunTicks(3);
            Assert.Single(Walks);                                       // a step to the side, from 900 m off
            z = 1500;
            world.RunTicks(1);
            Assert.Equal((captain.Slot, new Vector2(0, 1500)), Walks[^1]);
            Assert.Equal(2, Walks.Count);
        }
        finally
        {
            Pursuit.Walking = null;
            Walks.Clear();
        }
    }

    // The bench (2026-12-27): a crew that got no nearer was ordered to attack from 1,065 m. The game drops such a chase within seconds, and the
    // captain said "Damn, they got away..." a kilometre from a squad they never saw.
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stalled_party_far_off_is_ordered_to_walk_over_not_to_attack(bool rival)
    {
        Skip.If(AiCompat.CanAssault || !AiCompat.CanOrderAttack, "older clients have no order queue");
        var walk = new OpenGroundWalkability((_, _) => 0);
        var pass = new Pass();
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, walk, [new AiSystem(data), new MovementSystem(new PathService(walk, true)), pass]);
        world.Player.Faction = W.Player;
        var own = new Squad { Id = world.Squads.NextId(), TemplateId = "player", Faction = W.Player };
        world.Squads.Add(own);
        own.Leader = W.Spawn(world, "Leaf", W.Player, Vector3.Zero, squad: own.Id);
        own.Members.Add(own.Leader);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "crew", Faction = W.Bandits };
        world.Squads.Add(squad);
        var captain = W.Spawn(world, "Captain", W.Bandits, Vector3.UnitX * 9000, squad: squad.Id);
        squad.Members.Add(captain);
        squad.Leader = captain;
        var cold = world.Characters.Cold(captain.Slot)!;
        cold.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        squad.Ai = new Blackboard([new SlottedPackage(0, new AiPackage { Id = "home", Name = "Home patrol", Roles = [[], [], [], [], []] })]);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "crew", SquadId = squad.Id,
            Faction = W.Bandits, Position = new Vector2(9000, 0), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        var rows = new HashSet<string>();
        pass.Run = sim =>
        {
            Pursuit.Steer(sim, party, [(0, 0)], null, "Captain", rivalCue: rival);
            foreach (var o in (System.Collections.IEnumerable)cold.GetType().GetProperty("OrderQueue")!.GetValue(cold)!)
                rows.Add(o.GetType().GetProperty("Row")!.GetValue(o)!.ToString()!);
            if (cold.Running is { } running) rows.Add(running.Row.ToString()!);
        };
        world.RunTicks(30);                                                 // nobody has legs here: no nearer in twelve passes
        Assert.Contains("MoveCusOrdered", rows);
        Assert.DoesNotContain("DefeatSquad", rows);
        Assert.DoesNotContain(rows, r => r.Contains("Attack"));
    }

    [Fact]
    public void A_pursuer_in_a_new_world_does_not_move_from_the_old_platoons_coordinates()
    {
        var first = W.World();
        var second = W.World();
        static Platoon StandIn(Meitou.Simulation.World world, float x)
        {
            var platoon = new Platoon { Id = world.Platoons.NextId(), Origin = 0, TemplateId = "crew", Key = 1,
                Position = new Vector2(x, 0), State = PlatoonState.Unloaded };
            world.Platoons.Add(platoon);
            return platoon;
        }
        var old = StandIn(first, 1000);
        var reloaded = StandIn(second, 9000);
        Assert.Equal(old.Id, reloaded.Id);

        Pursuit.Steer(first, old, [(0, 0)]);
        Pursuit.Steer(second, reloaded, [(0, 0)]);
        Assert.Equal(new Vector2(9000, 0), reloaded.Position);
        Pursuit.Steer(second, reloaded, [(0, 0)]);
        Assert.Equal(new Vector2(8750, 0), reloaded.Position); // The pacing fallback still works across passes.
    }
}
