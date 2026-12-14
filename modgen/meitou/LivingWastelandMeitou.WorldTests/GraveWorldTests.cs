using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Graves (roadmap 2.98): a grave's button steps through the Fallen, one grave per name, and the choice survives a reload.</summary>
// Graves.Register sets a global grave table: never alongside the notice tests that swap it
[Collection("settings")]
public sealed class GraveWorldTests
{
    static readonly System.Numerics.Vector3 At = PrisonerDealsWorldTests.At;
    static readonly GraveTable Table = new(
        new() { ["t1"] = "grave-stone", ["t2"] = "grave-cairn", ["memorial"] = "grave-memorial" },
        new() { ["Boulder06"] = "piece-boulder" },
        new() { ["t2"] = [new("Boulder06", [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0])] });

    static BuildSite Grave(SimWorld world, string id, string record, int owner)
    {
        var site = new BuildSite { Id = id, Record = record, Position = At, Materials = [], Complete = true, Owner = owner };
        world.Buildings.Add(site);
        return site;
    }

    static void Press(SimWorld world, GraveBook book, string site)
    {
        book.Inputs(world, [new GraveChoice(GraveBook.Session, site) { Tick = world.Tick }]);
        world.RunTicks(31);
    }

    static string Caption(string site) => GraveBook.Rows[site].Caption;

    [Fact]
    public void A_grave_steps_through_the_fallen_and_a_name_moves_to_the_grave_chosen_last()
    {
        Graves.Register(new object(), Table, _ => { });          // no frame hook in a test: only the record table is taken
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var book = new GraveBook();
        using var world = W.World(deeds, book);
        var cairn = Grave(world, "cairn-1", "grave-cairn", W.Player);
        var memorial = Grave(world, "memorial-1", "grave-memorial", W.Player);
        Grave(world, "theirs", "grave-cairn", W.Bandits);
        world.RunTicks(31);
        Assert.Equal("No one to remember yet", Caption(cairn.Id));
        Assert.False(GraveBook.Rows.ContainsKey("theirs"));       // only the player's graves get the button

        var record = LwDeeds.For(world)!.Record;
        record.Died("Hollin", 5, "Stack", "a Dust Bandit", "Dust Bandits", null);
        record.Died("Kite", 7, "Squin", null, null, null);
        world.RunTicks(121);
        Assert.StartsWith("Kite", Caption(cairn.Id));                 // a finished grave takes the newest of the Fallen without one
        Assert.StartsWith("Hollin", Caption(memorial.Id));
        Assert.Contains("Here lies Hollin.", GraveBook.Rows[memorial.Id].Tooltip);

        Press(world, book, cairn.Id);                                 // Hollin is chosen for the cairn: the name moves there,
        Assert.StartsWith("Hollin", Caption(cairn.Id));
        Assert.StartsWith("Kite", Caption(memorial.Id));               // and the memorial takes the one left without a grave
        Press(world, book, cairn.Id);
        Assert.StartsWith("Kite", Caption(cairn.Id));                 // round again
        Assert.StartsWith("Hollin", Caption(memorial.Id));

        using var save = new MemoryStream();
        book.Write(save);
        var reloaded = new GraveBook();
        save.Position = 0;
        reloaded.Read(save);
        using var again = new MemoryStream();
        reloaded.Write(again);
        Assert.Equal(save.ToArray(), again.ToArray());

        Assert.True(world.Buildings.Remove(memorial));               // dismantled: the name is free again
        world.RunTicks(121);
        Assert.False(GraveBook.Rows.ContainsKey(memorial.Id));
        Press(world, book, cairn.Id);
        Assert.StartsWith("Hollin", Caption(cairn.Id));
        var third = Grave(world, "stone-1", "grave-stone", W.Player);
        world.RunTicks(121);
        Assert.StartsWith("Kite", Caption(third.Id));
        var fourth = Grave(world, "stone-2", "grave-stone", W.Player);
        world.RunTicks(121);
        Assert.Equal("Choose who it's for", Caption(fourth.Id));      // every one of the Fallen has a grave: it waits for a choice
    }

    [Fact]
    public void An_unfinished_grave_takes_no_name()
    {
        Graves.Register(new object(), Table, _ => { });
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var book = new GraveBook();
        using var world = W.World(deeds, book);
        var site = Grave(world, "cairn-1", "grave-cairn", W.Player);
        site.Complete = false;
        world.RunTicks(31);
        LwDeeds.For(world)!.Record.Died("Hollin", 5, "Stack", null, null, null);
        world.RunTicks(121);
        Assert.Equal("Choose who it's for", Caption(site.Id));
        site.Complete = true;
        world.RunTicks(121);
        Assert.StartsWith("Hollin", Caption(site.Id));
    }

    [Fact]
    public void A_press_from_an_old_session_or_for_another_building_does_nothing()
    {
        Graves.Register(new object(), Table, _ => { });
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var book = new GraveBook();
        using var world = W.World(deeds, book);
        var cairn = Grave(world, "cairn-1", "grave-cairn", W.Player);
        var house = Grave(world, "house-1", "house", W.Player);
        world.RunTicks(31);
        LwDeeds.For(world)!.Record.Died("Hollin", 5, "Stack", null, null, null);
        LwDeeds.For(world)!.Record.Died("Kite", 7, "Squin", null, null, null);
        world.RunTicks(121);
        Assert.StartsWith("Kite", Caption(cairn.Id));

        book.Inputs(world, [new GraveChoice(new object(), cairn.Id) { Tick = world.Tick }]);
        book.Inputs(world, [new GraveChoice(GraveBook.Session, house.Id) { Tick = world.Tick }]);
        world.RunTicks(121);
        Assert.StartsWith("Kite", Caption(cairn.Id));                 // unchanged
        Assert.False(GraveBook.Rows.ContainsKey(house.Id));
    }
}
