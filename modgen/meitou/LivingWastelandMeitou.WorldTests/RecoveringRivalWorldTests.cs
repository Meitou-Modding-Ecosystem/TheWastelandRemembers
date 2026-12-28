using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;


/// <summary>Seen in play (2026-12-04): the player could see where a recovering rival lay up and walk over to finish them. While a rival
/// recovers, the map and Atlas say only that their whereabouts are unknown, with where they were last seen; once they hunt, as before.</summary>
[Collection("settings")]
public class RecoveringRivalWorldTests
{
    [Fact]
    public void A_recovering_rival_shows_as_whereabouts_unknown_on_the_map_and_in_the_Atlas()
    {
        var rivals = new RivalsSystem(W.Data([]));
        using (var save = W.SavedRival("Hollin One-Arm", "lost an arm to your squad", 0, 30000, 40000, next: 300))
            rivals.Read(save);
        var book = new AtlasBook();
        book.Locate("rival:0", new LastKnownPlace("Hollin One-Arm|0", 30000, 40000, "the wastes", 10, false));

        var mark = Assert.Single(rivals.ObservedMarks(book, 20));
        Assert.Contains("whereabouts unknown", mark.Label);
        Assert.Contains(rivals.AtlasRows(book, 20), row => row.Row.Contains("whereabouts unknown"));
    }

    // A recovering rival gets one treatment (Stabilized), which is hashed; a load that forgot it hashed differently and treated them again.
    [Fact]
    public void A_recovering_rivals_treatment_survives_a_reload()
    {
        var rivals = new RivalsSystem(W.Data([]));
        using (var save = W.SavedRival("Hollin One-Arm", "lost an arm to your squad", 0, 30000, 40000, next: 300))
            rivals.Read(save);
        var list = (List<RivalsSystem.Rival>)typeof(RivalsSystem)
            .GetField("rivals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rivals)!;
        Assert.False(Assert.Single(list).Stabilized);
        list[0].Stabilized = true;
        var hash = new StateHasher();
        rivals.Hash(ref hash);

        using var saved = new MemoryStream();
        rivals.Write(saved);
        saved.Position = 0;
        var restored = new RivalsSystem(W.Data([]));
        restored.Read(saved);
        Assert.Equal(saved.Length, saved.Position);
        var restoredHash = new StateHasher();
        restored.Hash(ref restoredHash);
        Assert.Equal(hash.Value, restoredHash.Value);
    }

    // seen in play (2026-12-04): Pike Twice-Born "hunted" for four days with no party and no one coming
    [Theory]
    [InlineData(0, "recovering")]
    [InlineData(1, "hunting")]
    public void Missing_rivals_end_as_lost_without_starting_a_new_hunt(int phase, string expected)
    {
        bool enabled = LwMod.Settings.Rivals;
        try
        {
            LwMod.Settings.Rivals = true;
            var rivals = new RivalsSystem(W.Data([]));
            using var world = W.World([rivals]);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            world.GameHours = 10;
            using (var save = W.SavedRival("Hollin One-Arm", "lost an arm to your squad", (byte)phase, 30000, 40000, next: phase == 0 ? 0 : 100))
                rivals.Read(save);
            world.RunTicks(301);
            Assert.Equal(expected, Assert.Single(rivals.Told()).Phase);
            world.GameHours = 20;
            world.RunTicks(301);
            Assert.Equal(expected, Assert.Single(rivals.Told()).Phase);
            world.GameHours = 23;
            world.RunTicks(301);
            Assert.Equal("lost", Assert.Single(rivals.Told()).Phase);
        }
        finally { LwMod.Settings.Rivals = enabled; }
    }
}
