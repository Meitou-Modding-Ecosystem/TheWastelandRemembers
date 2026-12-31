using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Bodies;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// The owner's play test (2026-12-20, Merrow the Unbowed): a rival made from a squad of the wilds has no party of their own (Meitou keeps
// those squads in the sector's list, not as a party). Once hunting, nothing sent them: they stood with their crew, fought a passing Tech
// Hunter, and the F10 row said "on the road (off screen)" two metres from the squad. In the world, such a rival is now sent at the nearest
// squad member, and the row says they are in the world. Both fail on dc's code.
[Collection("settings")]
public class RivalWithoutPartyWorldTests
{
    const int Hunting = 1;

    static (SimWorld World, RivalsSystem Rivals, CharacterId Leaf, CharacterId Merrow) Partyless(float leafX, bool feet = false)
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);                // the engine drops an attack order on a party it is not hostile to
        var rivals = new RivalsSystem(data);
        var world = feet
            ? W.World(new AiSystem(data), new MovementSystem(new PathService(new OpenGroundWalkability((_, _) => 150), true)), new Legs(), rivals)
            : W.World(new AiSystem(data), rivals);
        var own = new Squad { Id = world.Squads.NextId(), TemplateId = "player", Faction = W.Player };   // an attack order needs a squad to defeat
        world.Squads.Add(own);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(leafX, 150, 0), squad: own.Id);
        own.Members.Add(leaf);
        own.Leader = leaf;
        var crew = new Squad { Id = world.Squads.NextId(), TemplateId = "dust", Faction = W.Bandits };   // no party holds this squad
        world.Squads.Add(crew);
        var merrow = W.Spawn(world, "Merrow the Unbowed", W.Bandits, new Vector3(0, 150, 0), squad: crew.Id);
        crew.Members.Add(merrow);
        crew.Leader = merrow;
        rivals.Read(W.SavedRival("Merrow the Unbowed", "watched your squad break their crew", Hunting, 0, 0));
        return (world, rivals, leaf, merrow);
    }

    static bool OrderedAt(SimWorld world, CharacterId who, CharacterId target)
    {
        Assert.True(world.Characters.TryResolveNext(who, out int slot));
        var cold = world.Characters.Cold(slot)!;                  // the order queue is API 3 only: read by reflection (the tests build on 0.17.3 too)
        var queue = (System.Collections.IEnumerable)cold.GetType().GetProperty("OrderQueue")!.GetValue(cold)!;
        return queue.Cast<object>().Any(o => o.GetType().GetProperty("Row")!.GetValue(o)!.ToString() == "DefeatSquad"
            && (CharacterId)o.GetType().GetProperty("Target")!.GetValue(o)! == target);
    }

    /// <summary>People made in memory have no speed of their own.</summary>
    sealed class Legs : ITickSystem
    {
        public void SlowWorld(SimWorld world)
        {
            for (int i = 0; i < world.Characters.HighWater; i++)
            {
                if (world.Characters.Cold(i) is not { IsPlayer: false } cold) continue;
                cold.SpeedOverride = 45;
                world.Characters.Next[i].MaxSpeed = world.Characters.Next[i].WalkSpeed = 45;
            }
        }
    }

    static bool Ordered(SimWorld world, CharacterId who, string row)
    {
        Assert.True(world.Characters.TryResolveNext(who, out int slot));
        var cold = world.Characters.Cold(slot)!;
        var queue = (System.Collections.IEnumerable)cold.GetType().GetProperty("OrderQueue")!.GetValue(cold)!;
        return queue.Cast<object>().Any(o => o.GetType().GetProperty("Row")!.GetValue(o)!.ToString() == row);
    }

    static readonly List<string> logged = [];

    static void Run(Action test)
    {
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        logged.Clear();
        try { LwMod.Settings.Rivals = true; LwMod.Log = l => { lock (logged) logged.Add(l); }; test(); }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    [SkippableFact]
    public void A_hunting_rival_with_no_party_is_sent_at_the_squad_nearby() => Run(() =>
    {
        if (AiCompat.CanAssault || !AiCompat.CanOrderAttack) throw new SkipException("older clients use the old assault order (the hunters' tests)");
        var (world, rivals, leaf, merrow) = Partyless(500);            // 50 m off: close enough to see
        using var _ = world;
        world.RunTicks(301);
        Assert.Contains("in the world", rivals.Shown.Text);
        Assert.DoesNotContain("off screen", rivals.Shown.Text);
        Assert.True(OrderedAt(world, merrow, leaf), string.Join(" | ", logged.Where(l => l.Contains("Merrow"))));
        Assert.Contains(logged, l => l.Contains("Merrow the Unbowed has no party of their own; sent at the squad (50 m)"));
    });

    // The bench (2026-12-27, Meitou 0.54.0): Vance, 340 m off, was ordered to attack from there. The engine gives up a chase of somebody not in
    // sight within seconds: they said "Screw it, let them run" and walked home, every game hour. Fails on the old code (attacks from 300 m).
    [SkippableFact]
    public void One_out_of_sight_walks_up_first_and_attacks_once_close() => Run(() =>
    {
        if (AiCompat.CanAssault || !AiCompat.CanOrderAttack) throw new SkipException("older clients use the old assault order (the hunters' tests)");
        var (world, rivals, leaf, merrow) = Partyless(3000, feet: true);
        using var _ = world;
        world.RunTicks(301);
        Assert.False(OrderedAt(world, merrow, leaf), "no attack from 300 m off");
        Assert.Contains(logged, l => l.Contains("walks up to the squad"));
        Assert.Contains("in the world", rivals.Shown.Text);
        Assert.True(Ordered(world, merrow, "MoveCusOrdered"), "a walk to where they are");
        for (int i = 0; i < 20 && !logged.Any(l => l.Contains("sent at the squad")); i++) world.RunTicks(300);
        Assert.Contains(logged, l => l.Contains("Merrow the Unbowed has no party of their own; sent at the squad"));
        float off = Vector3.Distance(world.Characters.Next[merrow.Slot].Position, world.Characters.Next[leaf.Slot].Position);
        Assert.True(off < RivalsSystem.AttackReach, $"still {off / 10:0} m off");
    });

    [SkippableFact]
    public void One_far_beyond_reach_is_not_sent_but_still_shows_in_the_world() => Run(() =>
    {
        if (AiCompat.CanAssault || !AiCompat.CanOrderAttack) throw new SkipException("can't run here: (AiCompat.CanAssault || !AiCompat.CanOrderAttack)");
        var (world, rivals, leaf, merrow) = Partyless(RivalsSystem.SendReach + 2000);
        using var _ = world;
        world.RunTicks(301);
        Assert.False(OrderedAt(world, merrow, leaf));
        Assert.Contains("in the world", rivals.Shown.Text);
    });

    // At walking pace (275 m a game hour) four days reach 26 km: a rival who set out from across the map gave up on the road. The hunt now
    // lasts the walk and two days more. Fails on dc's code (96 h whatever the distance).
    [SkippableTheory]
    [InlineData(2000, 96)]                     // 200 m off: four days, as before
    [InlineData(400000, 193)]                  // 40 km off: 145 h of walking and two days
    public void A_rival_setting_out_from_far_off_has_the_time_to_walk_there(float units, int hours) => Run(() =>
    {
        var modTag = typeof(Platoon).GetProperty("ModTag");
        if (modTag is null) throw new SkipException("the tag that finds an off-screen party (Meitou with ModTag)");
        var rivals = new RivalsSystem(W.Data([]));
        using var world = W.World(rivals);
        var own = new Platoon { Id = world.Platoons.NextId(), Origin = default, Key = default, TemplateId = "rival-squad", Faction = W.Bandits,
            Position = new Vector2(units, 0), State = PlatoonState.Unloaded };
        modTag.SetValue(own, "lw:rival:Hollin One-Arm");
        world.Platoons.Add(own);
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", 0, units, 0, next: 0));   // recovered, off screen
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        world.RunTicks(301);
        Assert.Contains(logged, l => l.Contains("Hollin One-Arm is hunting the squad") && l.Contains($"gives up in {hours} h"));
    });

    // #3 of the owner's list (2026-12-20): a rival past the date with no party found was marked lost 12 hours on ("nobody has seen ... in
    // days") even while a stored party held them. Two parties holding the name stop the search (it never guesses), the case here. Fails on
    // dc's code (lost).
    [Fact]
    public void A_rival_still_on_a_stored_roster_is_not_marked_lost() => Run(() =>
    {
        var rivals = new RivalsSystem(W.Data([]));
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        rivals.Read(W.SavedRival("Rival", "held a grudge", 0, 1500, 0, boosted: 0, next: 0));
        for (int i = 0; i < 2; i++)
        {
            var cold = new CharacterCold { Name = "Rival", Faction = W.Bandits, Race = new RaceData() };
            var stored = new StoredSquad { Name = "Rival party" };
            stored.Members.Add(new StoredMember(cold, new Vector3(1500 + i * 500, 150, 0), 0, true));
            world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = (ulong)(1 + i), TemplateId = "rival-party",
                Faction = W.Bandits, Position = new Vector2(1500 + i * 500, 0), State = PlatoonState.Unloaded, Stored = stored });
        }
        world.RunTicks(301);
        world.GameHours += 13;
        world.RunTicks(300);
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Contains(logged, l => l.Contains("rosters with their id: none; by name only:") && l.Contains("stored"));
    });

    [Theory]
    [InlineData(36, ", back in 1.5 days")]
    [InlineData(0, ", due back (sets out once seen in the world)")]
    [InlineData(-5, ", due back (sets out once seen in the world)")]
    [InlineData(-5, ", due back (waits its turn: another party is after the squad or was till lately, or the Composer wants a quiet spell)", true)]
    [InlineData(36, ", back in 1.5 days", true)]
    public void Past_the_recovery_date_the_row_says_due_back_not_zero_days(double hours, string row, bool turn = false) =>
        Assert.Equal(row, RivalsSystem.RecoveryLeft(hours, turn));
}
