using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>
/// Roadmap 2.90 (Bric3d's two squadmates named Takao): History lines keep the keys of the squadmates they are about, in a block of their own
/// before the fight trailer, so a save keeps them and the fight trailer is still found from the end.
/// </summary>
[Collection("settings")]
public sealed class HistoryKeysWorldTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void History_keys_survive_a_save_with_or_without_a_fight_in_progress(bool fighting)
    {
        var tracker = new LwDeedsSystem([], null);
        using var world = W.World(tracker);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var record = tracker.Deeds.Record;
        string first = record.KeyFor("17:a", "Takao"), second = record.KeyFor("17:b", "Takao");
        record.Kill(second, "Dust Bandits", false, null);
        record.Kill(first, "Dust Bandits", false, null);
        if (fighting) { record.FightLook([first, second], []); record.Knockout(first); }
        var keys = record.HistoryKeys.Select(k => string.Join(",", k)).ToList();

        using var stream = new MemoryStream();
        tracker.Write(stream);
        stream.Position = 0;
        var loaded = new LwDeedsSystem([], null);
        loaded.Read(stream);

        Assert.Equal(keys, loaded.Deeds.Record.HistoryKeys.Select(k => string.Join(",", k)));
        Assert.Contains(second, loaded.Deeds.Record.HistoryKeys[0]);
        Assert.Equal(fighting, loaded.Deeds.Record.InFight);              // the fight trailer is still found
    }
}
