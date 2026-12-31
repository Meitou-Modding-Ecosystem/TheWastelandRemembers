using LivingWasteland.MeitouMod;
using Xunit;

// WastelandApi version 10: a squad member's titles by lasting id, best first (Unintrusive Character Titles; Eddie's idea, Jame: "some of my
// characters have like 10+ titles").
[Collection("settings")]
public class ApiV10WorldTests
{
    static readonly TitleRule[] Rules =
    [
        new("hardhand", "the Hard Hand", "member", "kills", null, null, 75),
        new("bonepicker", "Bonepicker", "member", "kills", null, null, 250),
        new("shadow", "the Long Shadow", "member", "kills", null, null, 600),
        new("walker", "the Walker", "member", "distance", null, null, 9),
        new("rider", "the Rider", "member", "ridden", null, null, 9),
        new("fist", "the Fist", "member", "knockouts", null, null, 150),
        new("breaker", "the Breaker", "member", "knockouts", null, null, 500),
        new("kingslayer", "Kingslayer", "member", "named", null, ["Dust King"], 1),
        new("narko", "Lordslayer", "member", "named", null, ["Holy Lord Phoenix"], 1, Legendary: true),
        new("headtakers", "the Headtakers", "squad", "leaders", null, null, 1),
    ];

    [Fact]
    public void Titles_by_lasting_id_come_best_first_and_ready_to_put_after_a_name()
    {
        Assert.True(WastelandApi.Version >= 10);
        using var world = W.World();
        var deeds = new LwDeeds(Rules, W.Data([]));
        LwDeeds.Register(world, deeds);
        var r = deeds.Record;
        r.RememberIdentity($"{SquadRecord.LastingKeyPrefix}7", "Moo");
        r.Member("Moo").Titles.AddRange(["hardhand", "walker", "fist", "narko", "bonepicker", "kingslayer", "rider"]);
        r.Kill("Moo", "Dust Bandits", true, null);
        r.Award("Moo");

        var rows = WastelandApi.TitlesOf(7);
        Assert.Equal(["narko", "kingslayer", "bonepicker", "fist", "rider", "walker", "hardhand", "headtakers"], rows.Select(t => (string)t["Id"]));
        Assert.Equal([1, 2, 3, 3, 4, 4, 5, 4], rows.Select(t => (int)t["Rank"]));
        Assert.Equal([", Lordslayer", ", Kingslayer", ", Bonepicker", " the Fist"], rows.Take(4).Select(t => (string)t["Suffix"]));
        Assert.True((bool)rows[^1]["Squad"]);
        Assert.Empty(WastelandApi.TitlesOf(8));
        Assert.Empty(WastelandApi.TitlesOf(0));
    }

    public sealed record Rule(string Suffix);
    public sealed record Snapshot(IReadOnlyDictionary<ulong, Rule> Rules);
    public static class Editor { public static volatile Snapshot View = new(new Dictionary<ulong, Rule> { [7] = new(" the Brave") }); }
    public static class Other { public static int View = 3; }

    [Fact]
    public void Somebody_titled_in_the_other_mod_is_known_and_another_shape_of_it_does_no_harm()
    {
        var titled = CharacterTitleDisplay.Titled(typeof(Editor))!;
        Assert.True(titled(7));
        Assert.False(titled(8));
        Editor.View = new(new Dictionary<ulong, Rule>());
        Assert.False(titled(7));
        Assert.Null(CharacterTitleDisplay.Titled(typeof(Other)));
        Assert.Null(CharacterTitleDisplay.Titled(null));
    }
}
