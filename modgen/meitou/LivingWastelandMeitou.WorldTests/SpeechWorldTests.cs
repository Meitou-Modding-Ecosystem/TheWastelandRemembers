using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

/// <summary>
/// Roadmap 2.56: TWR never puts a line over someone already talking (a vanilla bubble, or another mod's bark such as Reflection's fight
/// replies). The line waits until they are quiet, for up to <see cref="Speech.HoldSeconds"/>, then is dropped.
/// </summary>
[Collection("settings")]
public sealed class SpeechWorldTests
{
    static string? BarkOf(World world, CharacterId who)
    {
        var barks = (Dictionary<CharacterId, (string Text, long Until)>)typeof(World)
            .GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        return barks.TryGetValue(who, out var b) && b.Until > world.Tick ? b.Text : null;
    }

    static long Ticks(World world, double seconds) => (long)Math.Ceiling(seconds / world.TickSeconds);

    [Fact]
    public void A_quiet_character_says_the_line_at_once()
    {
        using var world = W.World();
        var who = W.Spawn(world, "Townsman", W.Bandits, default);
        Assert.True(Speech.Say(world, who, "Heard about the Bad Teeth?"));
        Assert.Equal("Heard about the Bad Teeth?", BarkOf(world, who));
        Assert.Equal(0, Speech.HeldCount(world));
    }

    [Fact]
    public void Someone_with_no_words_says_nothing()
    {
        // Fogmen only scream, and a recruited Ray still has no tongue (roadmap 1.0)
        using var world = W.World();
        foreach (string record in new[] { "41587-rebirth.mod", "51800-Dialogue.mod" })
        {
            var who = W.Spawn(world, "Wordless", W.Player, default);
            Assert.True(world.Characters.TryResolveNext(who, out int slot));
            world.Characters.Cold(slot)!.RecordId = record;
            Assert.False(Speech.Say(world, who, "Heard about the Bad Teeth?"));
            Assert.Null(BarkOf(world, who));
            Assert.Equal(0, Speech.HeldCount(world));
        }
    }

    [Fact]
    public void Someone_silent_in_the_base_game_says_nothing_until_they_join_the_player()
    {
        // The owner's rule, 2026-12-22: no line in the base game, none from us. A recruit talks from the player's own dialogue.
        const string silent = "silent-test.mod";
        var before = WorldKinds.SilentInTheBaseGame;
        WorldKinds.SilentInTheBaseGame = new HashSet<string> { silent };
        try
        {
            using var world = W.World();
            foreach (var (faction, speaks) in new[] { (W.Bandits, false), (W.Player, true) })
            {
                var who = W.Spawn(world, "Rhinobot", faction, default);
                Assert.True(world.Characters.TryResolveNext(who, out int slot));
                world.Characters.Cold(slot)!.RecordId = silent;
                Assert.Equal(speaks, Speech.Say(world, who, "Heard about the Bad Teeth?"));
            }
        }
        finally { WorldKinds.SilentInTheBaseGame = before; }
    }

    [Fact]
    public void A_line_waits_for_someone_already_talking_and_is_said_when_they_stop()
    {
        using var world = W.World();
        var who = W.Spawn(world, "Townsman", W.Bandits, default);
        world.Bark(who, "Another mod's line.");     // 2 + 0.12 x 19 = about 4.3 s
        Assert.False(Speech.Say(world, who, "Heard about the Bad Teeth?"));
        Assert.Equal("Another mod's line.", BarkOf(world, who));
        Assert.Equal(1, Speech.HeldCount(world));

        world.RunTicks((int)Ticks(world, 2));
        Speech.Flush(world);
        Assert.Equal("Another mod's line.", BarkOf(world, who));    // still talking: still held

        world.RunTicks((int)Ticks(world, 3));
        Speech.Flush(world);
        Assert.Equal("Heard about the Bad Teeth?", BarkOf(world, who));
        Assert.Equal(0, Speech.HeldCount(world));
    }

    [Fact]
    public void A_line_is_dropped_if_the_speaker_keeps_talking()
    {
        using var world = W.World();
        var who = W.Spawn(world, "Townsman", W.Bandits, default);
        world.Bark(who, "First.");
        Assert.False(Speech.Say(world, who, "Ours."));
        for (int s = 0; s <= Speech.HoldSeconds + 1; s++)
        {
            world.Bark(who, "Still going.");     // the other mod keeps them talking
            world.RunTicks((int)Ticks(world, 1));
            Speech.Flush(world);
        }
        Assert.Equal(0, Speech.HeldCount(world));
        Assert.Equal("Still going.", BarkOf(world, who));
    }

    [Fact]
    public void Only_the_busy_speaker_waits_and_only_their_newest_line_is_kept()
    {
        using var world = W.World();
        var busy = W.Spawn(world, "Townsman", W.Bandits, default);
        var free = W.Spawn(world, "Guard", W.Bandits, new System.Numerics.Vector3(10, 0, 0));
        world.Bark(busy, "Talking.");
        Assert.False(Speech.Say(world, busy, "Older line."));
        Assert.False(Speech.Say(world, busy, "Newer line."));
        Assert.True(Speech.Say(world, free, "Move along."));
        Assert.Equal("Move along.", BarkOf(world, free));
        Assert.Equal(1, Speech.HeldCount(world));
        world.RunTicks((int)Ticks(world, 4));
        Speech.Flush(world);
        Assert.Equal("Newer line.", BarkOf(world, busy));
    }
}
