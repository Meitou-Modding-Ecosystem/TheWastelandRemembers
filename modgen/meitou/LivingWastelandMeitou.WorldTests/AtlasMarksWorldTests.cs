using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Player;
using Xunit;

// The squad record window's Atlas marks (Atlas.cs): pins and what the player has read are kept in the save's store (LwCore), a save's
// first Atlas counts as read, and "Near you" knows the towns and people within 3 km of the squad.
[Collection("display cadence")]
public sealed class AtlasMarksWorldTests
{
    static readonly Vector3 SquinAt = new(14000, 150, 14000);

    static T WithAtlas<T>(Func<Meitou.Simulation.World, LwState, T> body, Vector3 squadAt, LwState? state = null)
    {
        var settings = LwMod.Settings;
        var previous = (settings.Atlas, settings.LighterChecks);
        var before = (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear);
        try
        {
            settings.Atlas = true;
            settings.LighterChecks = false;
            while (RecordHost.AtlasAsks.TryDequeue(out _)) { }
            var data = W.Data([W.Rec("squin", FcsRecordType.Town, "Squin")], [new("in-squin", "squin", SquinAt, null)]);
            var atlas = new AtlasSystem(new AtlasTable(new() { ["Squin"] = new("Stenn Desert", "On the trade road.") },
                new() { ["Guard"] = new(Epithet: "guard", Place: "Squin") }), null, data);
            using var world = W.World(atlas);
            state ??= new LwState();
            LwState.Register(world, state);
            world.Player.Know(0, TownKnowledge.Explored);
            W.Spawn(world, "Leaf", W.Player, squadAt);
            world.RunTicks(70);
            return body(world, state);
        }
        finally
        {
            (settings.Atlas, settings.LighterChecks) = previous;
            (RecordHost.AtlasList, RecordHost.AtlasPages, RecordHost.AtlasPortraits, RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear) = before;
        }
    }

    [Fact]
    public void Near_you_is_the_town_the_squad_is_in_and_the_people_found_there()
    {
        var near = WithAtlas((_, _) => RecordHost.AtlasNear, SquinAt + new Vector3(500, 0, 0));
        Assert.Contains("p:Squin", near);
        Assert.Contains("w:Guard", near);
        var far = WithAtlas((_, _) => RecordHost.AtlasNear, SquinAt + new Vector3(80_000, 0, 0));
        Assert.Empty(far);
    }

    [Fact]
    public void A_saves_first_Atlas_counts_as_read()
    {
        var (seen, list, pages) = WithAtlas((_, _) => (RecordHost.AtlasSeen, RecordHost.AtlasList, RecordHost.AtlasPages), SquinAt);
        Assert.NotNull(seen);
        foreach (var (key, label) in RecordView.Links(list))
            Assert.Equal(RecordView.Fingerprint(label, pages.GetValueOrDefault(key)), seen![key]);
    }

    [Fact]
    public void A_pin_is_kept_in_the_save_and_a_second_click_takes_it_off()
    {
        var state = new LwState();
        WithAtlas((world, _) =>
        {
            RecordHost.AtlasAsks.Enqueue(("pin", "p:Squin", 0));
            world.RunTicks(30);
            Assert.Contains("p:Squin", RecordHost.AtlasPins);
            return 0;
        }, SquinAt, state);
        Assert.Equal(1, state.Core.Get("@atlas pin p:Squin"));

        // the next load (a new world on the same saved store) has the pin; clicking again takes it off
        WithAtlas((world, _) =>
        {
            Assert.Contains("p:Squin", RecordHost.AtlasPins);
            RecordHost.AtlasAsks.Enqueue(("pin", "p:Squin", 0));
            world.RunTicks(30);
            Assert.DoesNotContain("p:Squin", RecordHost.AtlasPins);
            return 0;
        }, SquinAt, state);
        Assert.Equal(0, state.Core.Get("@atlas pin p:Squin"));
    }

    [Fact]
    public void A_row_read_by_the_player_is_kept_and_mark_all_read_reads_everything()
    {
        var state = new LwState();
        WithAtlas((world, core) =>
        {
            RecordHost.AtlasAsks.Enqueue(("seen", "w:Guard", 777));
            world.RunTicks(30);
            Assert.Equal(777, RecordHost.AtlasSeen!["w:Guard"]);
            RecordHost.AtlasAsks.Enqueue(("seen-all", "", 0));
            world.RunTicks(30);
            var seen = RecordHost.AtlasSeen!;
            foreach (var (key, label) in RecordView.Links(RecordHost.AtlasList))
                Assert.Equal(RecordView.Fingerprint(label, RecordHost.AtlasPages.GetValueOrDefault(key)), seen[key]);
            return 0;
        }, SquinAt, state);
        Assert.NotEqual(777, state.Core.Get("@atlas seen w:Guard"));
        Assert.Equal(1, state.Core.Get("@atlas baseline"));
    }
}
