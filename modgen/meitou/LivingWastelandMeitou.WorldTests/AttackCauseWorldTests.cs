using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Combat;
using Xunit;

// 2.68.1: a rival's attack order says why (AttackOrder.Cause, Meitou 0.27.0+), so the engine's event log and Charge Sheet name TWR's
// grudge instead of "Unknown reason". The shipped DLL builds against 0.17.3, which has no Cause: the helper sets it by reflection.
public class AttackCauseWorldTests
{
    [Fact]
    public void The_helper_gives_an_attack_order_its_cause()
    {
        var data = W.Data([]);
        var combat = new CombatSystem(data.Combat.Techniques, data.Combat.Constants, data.Bodies.Constants, data.BodyOptions, new());
        using var world = W.World(combat);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var rival = W.Spawn(world, "Orsa Quillon", W.Bandits, new Vector3(30, 150, 0));
        string cause = AttackCauses.Rival("Orsa Quillon");

        var order = AiCompat.WithCause(new AttackOrder([rival], leaf) { Tick = world.Tick + 1 }, cause);
        var said = typeof(AttackOrder).GetProperty("Cause")?.GetValue(order) as string;
        if (!AiCompat.CanSayCause) { Assert.Null(said); return; }    // an older client: the order goes out as before
        Assert.Equal(cause, said);
    }

    // The engine writes order.Cause into the fight line (CombatSystem.Engage, 0.27.0); these test worlds have no armed fighters to start a
    // fight, so this checks the order the rival's party is given when it closes in.
    [Fact]
    public void A_rival_closing_in_is_ordered_to_attack_for_its_grudge()
    {
        using var world = W.World();
        var prey = W.Spawn(world, "Leaf", W.Player, new Vector3(300, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "rival", Faction = W.Bandits };
        world.Squads.Add(squad);
        var rival = W.Spawn(world, "Orsa Quillon", W.Bandits, new Vector3(0, 150, 0), squad: squad.Id);
        squad.Leader = rival;
        squad.Members.Add(rival);
        var cold = world.Characters.Cold(rival.Slot)!;
        cold.Medical = new MedicalState([new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100)]);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = squad.TemplateId, Faction = W.Bandits,
            Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = squad.Id };
        world.Platoons.Add(party);

        Pursuit.Steer(world, party, [(300, 0)], null, "Orsa Quillon", rivalCue: true);

        var deferred = (System.Collections.IEnumerable)typeof(World).GetField("_deferred", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        var order = Assert.Single(deferred.OfType<AttackOrder>());
        Assert.Equal(prey, order.Target);
        var said = typeof(AttackOrder).GetProperty("Cause")?.GetValue(order) as string;
        Assert.Equal(AiCompat.CanSayCause ? AttackCauses.Rival("Orsa Quillon") : null, said);
    }
}
