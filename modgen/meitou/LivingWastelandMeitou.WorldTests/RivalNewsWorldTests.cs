using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

/// <summary>
/// Jame (Discord, 2026-12-19): "I keep accumulating rivals that I have never seen nor heard of before. There are times where it says they
/// are totally coming for me, but I still never see or hear from them again." The squad is told who a new rival was, and every hunt that
/// ends without reaching the squad says how it ended.
/// </summary>
[Collection("settings")]
public sealed class RivalNewsWorldTests
{
    static List<string> Run(World world, Action act)
    {
        var entries = new List<string>();
        var previous = LwMod.Log;
        try
        {
            LwMod.Log = entries.Add;
            act();
        }
        finally { LwMod.Log = previous; }
        return entries.Where(e => e.StartsWith("rivals: ", StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public void A_new_rival_is_introduced_with_who_they_were()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var player = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Opponent", W.Bandits, Vector3.One);
        rivals.Hit(world, W.Hit(world, player, foe), world.Characters.Cold(foe.Slot)!, world.Characters.Cold(player.Slot), "Leaf", leader: true);
        rivals.FightEnded(world, won: true);
        Assert.NotEqual("Opponent", world.Characters.Cold(foe.Slot)!.Name);

        var log = Run(world, () => { world.GameHours += 9; world.RunTicks(300); });

        Assert.Contains(log, e => e.Contains("(an Opponent, ", StringComparison.Ordinal) && e.Contains("They won't forget "));
    }

    [Fact]
    public void A_hunt_that_runs_out_tells_the_squad_the_trail_was_lost()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        W.Spawn(world, "Trail rival", W.Bandits, new Vector3(500, 150, 0));
        rivals.Read(W.SavedRival("Trail rival", "lost an arm", 1, 500, 0, next: 0));

        var log = Run(world, () => world.RunTicks(421));

        Assert.Contains(log, e => e.Contains("Word on the road: Trail rival, who lost an arm, lost your trail."));
    }

    [Fact]
    public void A_rival_held_up_on_the_way_is_told_once()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Held rival", W.Bandits, new Vector3(500, 150, 0));
        world.Characters.Cold(foe.Slot)!.SlaveState = 1;
        rivals.Read(W.SavedRival("Held rival", "lost an arm", 1, 500, 0));

        var log = Run(world, () => world.RunTicks(1021));

        Assert.Single(log, e => e.Contains("Word on the road: Held rival, who lost an arm, won't be coming for a while (enslaved)."));
    }

    /// <summary>Meitou #3592: the same news after every load, three times on one day.</summary>
    [Fact]
    public void A_rival_held_up_is_not_told_again_after_a_load()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(new LwDeedsSystem([], W.Data([])), rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Held rival", W.Bandits, new Vector3(500, 150, 0));
        world.Characters.Cold(foe.Slot)!.SlaveState = 1;
        rivals.Read(W.SavedRival("Held rival", "lost an arm", 1, 500, 0));
        world.RunTicks(1);
        LwDeeds.For(world)!.Record.Note("Held rival was held up on the way (enslaved).");      // what the save holds

        var log = Run(world, () => world.RunTicks(1021));

        Assert.DoesNotContain(log, e => e.Contains("won't be coming for a while"));
    }
}
