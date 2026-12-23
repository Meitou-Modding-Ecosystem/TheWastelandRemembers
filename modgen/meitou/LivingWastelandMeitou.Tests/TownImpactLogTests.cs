using LivingWasteland.MeitouMod;
using Xunit;

// The list of what the squad did to towns, read by economy mods (roadmap 2.71).
public class TownImpactLogTests
{
    [Fact]
    public void Readers_get_only_what_is_newer_than_they_have_seen()
    {
        var log = new TownImpactLog();
        var game = new object();
        Assert.Equal(0, log.Latest);
        var first = log.Add(game, 10, TownImpactLog.GoodsTaken, "town:i-squin", "Squin", "Traders Guild", "sword", 2, 6000, seen: true)!;
        var second = log.Add(game, 11, TownImpactLog.TownsfolkDowned, "town:i-squin", "Squin", "The Holy Nation")!;
        Assert.Equal((1L, 2L), (first.Seq, second.Seq));
        Assert.Equal(2, log.Latest);
        Assert.Equal([first, second], log.Since(0));
        Assert.Equal([second], log.Since(1));
        Assert.Empty(log.Since(2));
        Assert.Equal(("", 1, 0.0, false), (second.Item, second.Units, second.Value, second.Seen));
    }

    [Fact]
    public void An_entry_without_a_town_node_is_not_kept()
    {
        var log = new TownImpactLog();
        Assert.Null(log.Add(new object(), 1, TownImpactLog.TownsfolkKilled, "", "Squin", "x"));
        Assert.Equal(0, log.Latest);
    }

    [Fact]
    public void Another_game_starts_an_empty_list_and_the_numbers_keep_growing()
    {
        var log = new TownImpactLog();
        var old = new object();
        var loaded = new object();
        log.Add(old, 1, TownImpactLog.GoodsTaken, "town:a", "A", "x");
        Assert.Empty(log.Since(0, loaded));                        // a newly loaded game sees nothing from the old one
        Assert.Single(log.Since(0, old));
        var e = log.Add(loaded, 2, TownImpactLog.GoodsTaken, "town:b", "B", "x")!;
        Assert.Equal(2, e.Seq);
        Assert.Equal([e], log.Since(0, loaded));
        Assert.Empty(log.Since(0, old));
        Assert.Empty(log.Since(0, null));
    }

    [Fact]
    public void Only_the_newest_entries_are_kept()
    {
        var log = new TownImpactLog();
        var game = new object();
        for (int i = 0; i < TownImpactLog.Capacity + 10; i++) log.Add(game, i, TownImpactLog.GoodsTaken, "town:a", "A", "x");
        var kept = log.Since(0);
        Assert.Equal(TownImpactLog.Capacity, kept.Count);
        Assert.Equal(11, kept[0].Seq);
        Assert.Equal(TownImpactLog.Capacity + 10, log.Latest);
    }
}
