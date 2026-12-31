using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

// Bric3d's log (Meitou #2380, build cu): a hunting rival, Wick the Unbowed, was still closing in when a town's gate guards knocked him out.
// The squad's own scuffle nearby ended without a win and with nobody of the squad down, and the news said Wick "beat your squad and walked
// away laughing". Only blows between the rival and the squad put him in the squad's fight, and a fight the squad didn't win is the rival's
// win only if someone of the squad went down.
public class RivalFightEndWorldTests
{
    const int Hunting = 1;

    static (Meitou.Simulation.World World, RivalsSystem Rivals, CharacterId Leaf, CharacterId Wick) Hunted()
    {
        var rivals = new RivalsSystem(null);
        var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Wick the Unbowed", W.Bandits, new Vector3(150, 150, 0));
        rivals.Read(W.SavedRival("Wick the Unbowed", "was beaten by your squad", Hunting, 150, 0));
        world.RunTicks(301);                                             // a pass finds the rival again by name
        world.TakeMessages();
        return (world, rivals, leaf, W.Find(world, "Wick the Unbowed"));
    }

    [Fact]
    public void Guards_beating_a_hunting_rival_do_not_make_him_the_squads_victor()
    {
        var (world, rivals, _, wick) = Hunted();
        var guard = W.Spawn(world, "Samurai Gate Sergeant", 2, new Vector3(160, 150, 0));
        world.RunTicks(1);
        rivals.Hit(world, W.Hit(world, guard, wick), world.Characters.Cold(wick.Slot)!, world.Characters.Cold(guard.Slot), null, false);
        rivals.FightEnded(world, won: false);                            // the squad's own scuffle ended without a win
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("beat your squad"));
    }

    [Fact]
    public void A_rival_the_squad_fought_wins_only_if_someone_of_the_squad_went_down()
    {
        var (world, rivals, leaf, wick) = Hunted();
        rivals.Hit(world, W.Hit(world, wick, leaf), world.Characters.Cold(leaf.Slot)!, world.Characters.Cold(wick.Slot), null, false);
        rivals.FightEnded(world, won: false, squadDown: false);          // traded blows, nobody down: no winner
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("beat your squad"));

        rivals.Hit(world, W.Hit(world, wick, leaf), world.Characters.Cold(leaf.Slot)!, world.Characters.Cold(wick.Slot), null, false);
        rivals.FightEnded(world, won: false, squadDown: true);           // control: the squad went down, Wick is on his feet
        Assert.Contains(world.TakeMessages(), m => m.Contains("Wick the Unbowed beat your squad"));
    }
}
