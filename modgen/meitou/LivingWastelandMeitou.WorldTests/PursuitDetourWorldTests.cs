using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// The owner's play test (2026-12-20, Merrow the Unbowed): a hunting rival off screen stood 2073 m from the squad for ten game hours. The
// hand walk that moves a stand-in the game leaves still checked only straight on and 5 or 10 m to either side, so a rock or cliff wider than
// that stopped it dead. It now walks round: turning away on one side and keeping to it until the way is clear. Fails on dc's code (stuck at the wall).
public class PursuitDetourWorldTests
{
    /// <summary>Open ground with a wall 20 m thick and 600 m long across the way, at x 2000 to 2200, z -3000 to 3000.</summary>
    sealed class Walled : IWalkability
    {
        readonly OpenGroundWalkability open = new((_, _) => 150);
        static bool Wall(float x, float z) => x is >= 2000 and <= 2200 && z is >= -3000 and <= 3000;
        public float GroundHeight(float x, float z) => 150;
        public bool IsWalkable(float x, float z) => !Wall(x, z);
        public PathResult FindPath(Vector3 from, Vector3 to) => open.FindPath(from, to);
    }

    [Fact]
    public void An_off_screen_stand_in_walks_round_a_wall_rather_than_stopping_at_it()
    {
        using var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 1 }, new Walled());
        var p = new Platoon { Id = world.Platoons.NextId(), Key = 1, Origin = 0, TemplateId = "rival", Faction = W.Bandits,
            Position = new Vector2(0, 0), State = PlatoonState.Unloaded };
        world.Platoons.Add(p);
        var squad = (6000f, 0f);
        for (int pass = 0; pass < 400; pass++) Pursuit.Steer(world, p, [squad], null, "Rival", true);
        Assert.True(p.Position.X > 2200, $"stopped at {p.Position}");                        // got past the wall
        Assert.True(Vector2.Distance(p.Position, new Vector2(squad.Item1, squad.Item2)) < 400, $"ended at {p.Position}");
    }

    /// <summary>A valley: steep all round at 200 to 220 m from the start, with a way out the engine knows (the real land, Cuddy Pell's men, 2026-12-27).</summary>
    sealed class Valley(bool wayOut) : IWalkability
    {
        public float GroundHeight(float x, float z) => 150;
        public bool IsWalkable(float x, float z) => new Vector2(x, z).Length() is < 2000 or > 2200;
        public PathResult FindPath(Vector3 from, Vector3 to) =>
            new(wayOut ? [from, new(0, 150, 1900), new(0, 150, 4000), new(4000, 150, 4000), to] : [from, to]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Boxed_in_it_takes_the_way_the_engine_knows(bool wayOut)
    {
        using var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 1 }, new Valley(wayOut));
        var p = new Platoon { Id = world.Platoons.NextId(), Key = 1, Origin = 0, TemplateId = "rival", Faction = W.Bandits,
            Position = new Vector2(0, 0), State = PlatoonState.Unloaded };
        world.Platoons.Add(p);
        float longest = 0;
        for (int pass = 0; pass < (wayOut ? 3000 : 200) && Vector2.Distance(p.Position, new Vector2(6000, 0)) >= 400; pass++)
        {
            var was = p.Position;
            Pursuit.Steer(world, p, [(6000f, 0f)], null, "Rival", true);
            longest = Math.Max(longest, Vector2.Distance(was, p.Position));
            Thread.Sleep(1);                                                    // the way is looked for beside the game
        }
        float short_ = Vector2.Distance(p.Position, new Vector2(6000, 0));
        Assert.True(wayOut ? short_ < 400 : short_ > 3000, $"ended at {p.Position}");
        Assert.True(longest <= 251, $"{longest / 10} m in one pass");                 // no faster than on foot
    }

    [Fact]
    public void On_open_ground_it_still_walks_straight_at_the_squad()
    {
        using var world = W.World();
        var p = new Platoon { Id = world.Platoons.NextId(), Key = 1, Origin = 0, TemplateId = "rival", Faction = W.Bandits,
            Position = new Vector2(0, 0), State = PlatoonState.Unloaded };
        world.Platoons.Add(p);
        for (int pass = 0; pass < 10; pass++) Pursuit.Steer(world, p, [(6000f, 0f)], null, "Rival", true);
        Assert.Equal(0, p.Position.Y, 1);
        Assert.True(p.Position.X > 2000);
    }
}
