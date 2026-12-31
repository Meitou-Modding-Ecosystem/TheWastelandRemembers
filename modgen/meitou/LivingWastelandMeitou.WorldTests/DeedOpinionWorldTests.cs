using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Xunit;

/// <summary>SWEEP.md F27: a faction's opinion of a deed counts the first time one of its people says so. It used to count every time anyone looked
/// at the squad, so relation 0 was -34 after a stay in town.</summary>
public sealed class DeedOpinionWorldTests
{
    [Fact]
    public void A_deed_counts_once_for_each_faction_and_stays_counted_after_a_load()
    {
        var data = W.Data([W.Rec("others", FcsRecordType.Faction, "Others")]);
        int others = data.FactionIndex("others");
        using var world = W.World(new LwSystem(null, null, data));
        var first = W.Spawn(world, "First", W.Bandits, new(0, 150, 0));
        var second = W.Spawn(world, "Second", W.Bandits, new(20, 150, 0));
        var other = W.Spawn(world, "Other", others, new(40, 150, 0));
        world.RunTicks(2);
        float start = data.Relations.Get(W.Bandits, W.Player), theirs = data.Relations.Get(others, W.Player);

        for (int look = 0; look < 5; look++)
        {
            LwMod.DeedOpinion(world, first, "Eyegore killed by player", -3);
            LwMod.DeedOpinion(world, second, "Eyegore killed by player", -2);
        }
        Assert.Equal(start - 3, data.Relations.Get(W.Bandits, W.Player));
        Assert.Equal(theirs, data.Relations.Get(others, W.Player));

        LwMod.DeedOpinion(world, other, "Eyegore killed by player", 2);
        LwMod.DeedOpinion(world, first, "Longen killed by player", -2);
        Assert.Equal(theirs + 2, data.Relations.Get(others, W.Player));
        Assert.Equal(start - 5, data.Relations.Get(W.Bandits, W.Player));

        using var saved = new MemoryStream();
        using (var w = new BinaryWriter(saved, System.Text.Encoding.UTF8, leaveOpen: true)) LwState.For(world).Write(w);
        using var loaded = W.World(new LwSystem(null, null, data));
        var again = W.Spawn(loaded, "First", W.Bandits, new(0, 150, 0));
        loaded.RunTicks(2);
        saved.Position = 0;
        using (var r = new BinaryReader(saved)) LwState.For(loaded).Read(r);
        LwMod.DeedOpinion(loaded, again, "Eyegore killed by player", -3);
        Assert.Equal(start - 5, data.Relations.Get(W.Bandits, W.Player));
    }
}
