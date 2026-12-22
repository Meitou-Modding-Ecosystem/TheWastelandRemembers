using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;
using World = Meitou.Simulation.World;

// 2.54: the giver of a courier errand remembers the squad, once, in the errand's own voice.
[Collection("settings")]
public sealed class KindnessErrandWorldTests
{
    static readonly PropertyInfo current = typeof(KindnessVoices).GetProperty("Current", BindingFlags.Static | BindingFlags.NonPublic)!;

    [SkippableFact]
    public void The_giver_says_the_errands_line_and_a_neighbour_of_the_same_faction_says_nothing()
    {
        if (!LastingActors.Available || !AidUseWatch.Available) throw new SkipException("can't run here: !LastingActors.Available || !AidUseWatch.Available");
        var old = current.GetValue(null);
        try
        {
            KindnessVoices.Load(AppContext.BaseDirectory, _ => { });
            var voices = KindnessVoices.Current!;
            Assert.True(voices.IsErrand("Quest cr_coin"));
            var tracker = new LwDeedsSystem([], W.Data([]));
            using var world = W.World(tracker);
            var runner = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var giver = W.Spawn(world, "Ruka", W.Bandits, Vector3.UnitX);
            var neighbour = W.Spawn(world, "Kite", W.Bandits, Vector3.UnitZ);
            world.RunTicks(2);

            ulong actor = LastingActors.Grant(world, giver);
            KindnessWatch.Errand(world, tracker.Deeds, new JobGiver("Ruka", "the wilds", "Dust Bandits", null, actor), "Quest cr_coin", runner);
            var book = tracker.Deeds.Kindness;
            var deed = Assert.Single(book.People);
            Assert.Equal(KindnessKind.Errand, deed.Kind);
            Assert.Equal("Leaf", deed.Helper);
            Assert.Equal("Quest cr_coin", deed.Captor);
            book.SetHome(actor, new KindnessHome("the wilds", 0, 0, 3500, 128, true, true));

            world.GameHours = deed.Hours + 3 * 24;
            world.RunTicks(151);
            var barks = (System.Collections.IDictionary)typeof(World).GetField("_barks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
            string said = barks[giver]!.ToString()!;
            Assert.StartsWith("(Leaf. That coin, 3 days ago. Keep your voice down.", said);
            Assert.DoesNotContain(voices.LearntTheBlade, said);
            Assert.DoesNotContain(voices.Factions.GetValueOrDefault("Dust Bandits") ?? "\0", said);
            Assert.False(barks.Contains(neighbour));
        }
        finally { current.SetValue(null, old); }
    }

    [SkippableFact]
    public void A_reused_id_under_another_name_is_not_remembered()
    {
        if (!LastingActors.Available || !AidUseWatch.Available) throw new SkipException("can't run here: !LastingActors.Available || !AidUseWatch.Available");
        var old = current.GetValue(null);
        try
        {
            KindnessVoices.Load(AppContext.BaseDirectory, _ => { });
            var tracker = new LwDeedsSystem([], W.Data([]));
            using var world = W.World(tracker);
            var runner = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var stranger = W.Spawn(world, "Kite", W.Bandits, Vector3.UnitX);
            world.RunTicks(2);

            ulong actor = LastingActors.Grant(world, stranger);
            KindnessWatch.Errand(world, tracker.Deeds, new JobGiver("Ruka", "Stack", "Dust Bandits", null, actor), "Quest cr_coin", runner);
            Assert.Empty(tracker.Deeds.Kindness.People);
        }
        finally { current.SetValue(null, old); }
    }

    [Fact]
    public void An_offer_saved_before_this_build_reads_with_no_giver_id()
    {
        var giver = System.Text.Json.JsonSerializer.Deserialize<JobGiver>("""{"Name":"Ruka","Place":"Stack","Faction":"Nomads","FactionRecord":null}""");
        Assert.Equal(0UL, giver!.Actor);
    }
}
