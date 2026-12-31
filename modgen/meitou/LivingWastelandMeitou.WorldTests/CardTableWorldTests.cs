using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Xunit;

namespace PZA.CatCrawlers
{
    /// <summary>A stand-in for PZA's Minigames' public API (its version 1 surface that TWR reads: IsBusy), found by name.</summary>
    public static class BarGamesApi
    {
        public const int Version = 3;
        public static readonly HashSet<CharacterId> Seated = [];
        public static bool IsBusy(CharacterId id) => Seated.Contains(id);
    }
}

/// <summary>Roadmap 2.88: nobody at a card table of PZA's Minigames is used by TWR's talk; the lookout calls through someone else.</summary>
[Collection("settings")]
public sealed class CardTableWorldTests
{
    [Fact]
    public void A_squadmate_at_a_card_table_is_found_by_reflection_and_left_out_of_the_lookout()
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var talk = new DialogueSystem(data);
        using var world = W.World(talk);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Bandit", W.Bandits, new Vector3(500, 150, 0));
        world.RunTicks(1);

        var previous = LwMod.Log;
        bool logChanges = LwMod.Settings.LogChanges;
        var lines = new List<string>();
        try
        {
            LwMod.Log = lines.Add;
            RecordHost.Log = lines.Add;
            LwMod.Settings.LogChanges = true;
            PZA.CatCrawlers.BarGamesApi.Seated.Add(leaf);
            Assert.True(CardTable.Busy(world, leaf));
            Assert.Contains(lines, l => l.StartsWith("PZA's Minigames: found", StringComparison.Ordinal));

            var lookout = new Lookout();
            lookout.Look(world, talk, data);
            Assert.DoesNotContain(lines, l => l.StartsWith("lookout: ", StringComparison.Ordinal));   // the only squadmate is dealt in

            PZA.CatCrawlers.BarGamesApi.Seated.Clear();                                               // the table closes
            Assert.False(CardTable.Busy(world, leaf));
            lookout.Look(world, talk, data);
            Assert.Single(lines, l => l.StartsWith("lookout: ", StringComparison.Ordinal));
        }
        finally
        {
            PZA.CatCrawlers.BarGamesApi.Seated.Clear();
            LwMod.Log = previous;
            RecordHost.Log = _ => { };
            LwMod.Settings.LogChanges = logChanges;
        }
    }

    [Fact]
    public void Nobody_is_at_a_table_without_the_mod_or_for_no_one()
    {
        using var world = W.World();
        var leaf = W.Spawn(world, "Leaf", W.Player, default);
        world.RunTicks(1);
        Assert.False(CardTable.Busy(world, leaf));
        Assert.False(CardTable.Busy(world, CharacterId.None));
    }
}
