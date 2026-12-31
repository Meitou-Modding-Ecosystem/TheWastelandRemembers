using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>"Ask for news" with nothing on the board passes on town talk (News.RumourReply). Seen in the cv test in Stoat: the town had heard
/// one rumour, so every townsman asked passed on the same Tchik line, and asking one again gave "As I told you" with it.</summary>
[Collection("settings")]
public sealed class AskForNewsRelayWorldTests
{
    [Fact]
    public void Someone_with_no_lines_in_the_base_game_is_not_offered_and_tells_nothing()
    {
        // Mask, 2026-12-23: "if i click ask for news and nothing happens". Scraphouse's Soldierbot Guards had the row, and said nothing.
        const string silent = "silent-asked.mod";
        var at = new Vector3(2000, 150, 2000);
        var data = W.Data([W.Rec("town-scrap", FcsRecordType.Town, "Scraphouse")], [new TownPlacement("i-scrap", "town-scrap", at, null)]);
        var news = new NewsSystem(data);
        using var world = W.World(news);
        var registration = new FakeRegistration();
        NightlyHooks.RegisterUi(registration, _ => { });
        var before = (WorldKinds.SilentInTheBaseGame, LwMod.Settings.AskForNews, LwMod.Settings.OtherModsNews, NightlyHooks.CurrentAsks);
        try
        {
            WorldKinds.SilentInTheBaseGame = new HashSet<string> { silent };
            LwMod.Settings.AskForNews = LwMod.Settings.OtherModsNews = true;
            var guard = W.Spawn(world, "Soldierbot Guard", W.Bandits, at);
            var trader = W.Spawn(world, "Trader", W.Bandits, at + new Vector3(30, 0, 0));
            Assert.True(world.Characters.TryResolveNext(guard, out int slot));
            world.Characters.Cold(slot)!.RecordId = silent;
            world.RunTicks(61);
            Assert.Empty(registration.Verbs!(new(new FakeSnapshot { Id = guard, Position = at })));
            Assert.Single(registration.Verbs(new(new FakeSnapshot { Id = trader, Position = at })));

            // a click from before the row went: the squad hasn't heard news nobody told them
            Assert.True(news.Report("caravan-lost", "Scraphouse", "", "", 70, "war.mod"));
            news.AnswerAsk(world, guard);
            Assert.DoesNotContain(news.Live(0), n => n.Heard);
            news.AnswerAsk(world, trader);
            Assert.Contains(news.Live(0), n => n.Heard);
        }
        finally { (WorldKinds.SilentInTheBaseGame, LwMod.Settings.AskForNews, LwMod.Settings.OtherModsNews, NightlyHooks.CurrentAsks) = before; }
    }

    [Fact]
    public void Town_talk_is_passed_on_once_then_not_again_by_anyone_there_for_half_a_day()
    {
        var town = W.Rec("town-t", FcsRecordType.Town, "Stoat");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 3000;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var at = new Vector3(2000, 150, 2000);
        var data = W.Data([town], [new TownPlacement("i-town", town.StringId, at, null)]);
        using var world = W.World(new PopulationSystem(data));
        var first = W.Spawn(world, "Citizen", W.Bandits, at);
        var second = W.Spawn(world, "Guard", W.Bandits, at + new Vector3(30, 0, 0));
        const string tchik = "The clicking stops when Tchik's about to strike. It's like the world holding its breath.";
        GossipLink.For(world).Told("a patron", "Stoat", tchik, world.GameHours);

        var news = new NewsSystem(data);
        var reply = typeof(NewsSystem).GetMethod("RumourReply", BindingFlags.NonPublic | BindingFlags.Instance)!;
        string? asFirstSaid = null;
        string? Ask(Meitou.Simulation.CharacterId who)
        {
            object?[] given = [world, who, at, who.Slot, null];
            var line = (string?)reply.Invoke(news, given);
            asFirstSaid = (string?)given[4];
            return line;
        }

        Assert.EndsWith("the clicking stops when Tchik's about to strike. It's like the world holding its breath.", Ask(first));
        Assert.Equal(tchik, asFirstSaid);     // what the Atlas keeps: the same rumour in other opening words isn't a second one
        Assert.Null(Ask(first));      // asked again: not "As I told you" with the same line
        Assert.Null(Ask(second));     // someone else in town: not the same line again
        world.GameHours += GossipMemory.RelayAgainHours + 1;
        Assert.NotNull(Ask(second));
    }
}
