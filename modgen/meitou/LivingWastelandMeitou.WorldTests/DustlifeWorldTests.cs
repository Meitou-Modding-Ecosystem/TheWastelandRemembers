using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// PZA's Dustlife 0.9.1 (read and run on the bench 2026-12-23): its war is off screen and reports to our news board. A town it says fell keeps
// its owner in the game unless its takeovers are on, "siege-broken" comes for each band that gives up, and most sieges end with no word.
[Collection("settings")]
public sealed class DustlifeWorldTests : IDisposable
{
    const string Node = "town:i-stack", Source = "dustlife";
    static readonly Vector3 Here = new(10000, 150, 10000), Outside = Here + Vector3.UnitX * 6000;
    readonly bool news = LwMod.Settings.OtherModsNews;
    readonly Action<string> log = LwMod.Log;
    readonly List<string> lines = [];

    public DustlifeWorldTests()
    {
        LwMod.Settings.OtherModsNews = true;
        LwMod.Log = lines.Add;
        SupplyLinesLink.Bind(null);
    }

    public void Dispose()
    {
        (LwMod.Settings.OtherModsNews, LwMod.Log) = (news, log);
        SupplyLinesLink.Reset();
        DustlifeLink.Reset();
    }

    static PopulationData Stack()
    {
        var town = W.Rec("town-stack", FcsRecordType.Town, "Stack");
        town.Ints["type"] = (int)TownType.Town;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        return W.Data([town], [new TownPlacement("i-stack", town.StringId, Here, null)]);
    }

    [Theory]
    [InlineData(true, false)]        // in Stack, under the owner it always had
    [InlineData(false, true)]        // on the road, a rumour like any other
    public void A_fall_the_game_hasnt_seen_is_not_told_in_the_town_itself(bool inTown, bool told)
    {
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(new LwDeedsSystem([], data), system);
        var at = inTown ? Here : Outside;
        W.Spawn(world, "Leaf", W.Player, at + Vector3.UnitZ * 3);
        var local = W.Spawn(world, "Ruka", W.Bandits, at + Vector3.UnitX);
        world.RunTicks(3);
        Assert.Equal(inTown, data.TownAt(at) >= 0);
        Assert.True(system.ReportAtNode(Node, "town-fell", "Shek Kingdom", "", 80, Source));
        world.RunTicks(130);
        Assert.Equal(told, lines.Any(l => l.Contains("the squad heard \"Stack has fallen to the Shek Kingdom", StringComparison.Ordinal)));
        system.AnswerAsk(world, local);
        Assert.Equal(told, lines.Any(l => l.Contains("Ruka said", StringComparison.Ordinal) && l.Contains("fallen", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_fall_to_the_towns_holder_is_told_there()
    {
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(new LwDeedsSystem([], data), system);
        W.Spawn(world, "Leaf", W.Player, Here);
        world.RunTicks(3);
        string holder = data.Factions[data.SiteFactions[0]].Name;
        Assert.True(system.ReportAtNode(Node, "town-fell", holder, "", 80, Source));
        world.RunTicks(130);
        Assert.Contains(lines, l => l.Contains("the squad heard \"Stack has fallen", StringComparison.Ordinal));
    }

    [Fact]
    public void A_siege_stands_while_any_band_still_holds_it()
    {
        HashSet<string>? besieged = [Node];
        DustlifeLink.Bind(() => besieged);
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(system);
        W.Spawn(world, "Leaf", W.Player, -Here);
        world.RunTicks(3);
        Assert.True(system.ReportAtNode(Node, "siege-began", "Shek Kingdom", "", 60, Source));
        Assert.False(system.ReportAtNode(Node, "siege-broken", "", "", 55, Source));             // one band went home, others stay
        Assert.True(WarNews.Besieging(world, "Shek Kingdom", "Stack"));
        besieged = [];
        Assert.True(system.ReportAtNode(Node, "siege-broken", "", "", 55, Source));
        Assert.False(WarNews.Besieging(world, "Shek Kingdom", "Stack"));
    }

    [Fact]
    public void A_siege_that_ends_with_no_word_is_forgotten_on_the_next_pass()
    {
        HashSet<string>? besieged = [Node];
        DustlifeLink.Bind(() => besieged);
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(system);
        W.Spawn(world, "Leaf", W.Player, -Here);
        world.RunTicks(3);
        Assert.True(system.ReportAtNode(Node, "siege-began", "Shek Kingdom", "", 60, Source));
        world.GameHours += NewsBoard.SiegeHours + 30;
        world.RunTicks(130);
        Assert.True(WarNews.Besieging(world, "Shek Kingdom", "Stack"));                          // longer than three days, and still on
        besieged = [];
        world.RunTicks(130);
        Assert.False(WarNews.Besieging(world, "Shek Kingdom", "Stack"));
    }

    [Fact]
    public void Another_mods_broken_siege_is_taken_as_it_comes()
    {
        DustlifeLink.Bind(() => [Node]);
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(system);
        W.Spawn(world, "Leaf", W.Player, -Here);
        world.RunTicks(3);
        Assert.True(system.ReportAtNode(Node, "siege-broken", "", "", 55, "someone else"));
    }

    // a translated game reports its own names (#3465)
    [Fact]
    public void A_siege_reported_in_another_language_is_known()
    {
        EnglishNames.LearnFactions([("Reino Shek de prueba", "Shek Kingdom")]);
        var data = Stack();
        var system = new NewsSystem(data);
        using var world = W.World(system);
        W.Spawn(world, "Leaf", W.Player, -Here);
        world.RunTicks(3);
        Assert.True(system.ReportAtNode(Node, "siege-began", "Reino Shek de prueba", "", 60, "someone else"));
        Assert.True(WarNews.Besieging(world, "Shek Kingdom", "Stack"));
    }
}
