using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Roadmap 2.204: a growing child of Repopulate The Wasteland has its parents' race and a grown-up's record, so only that mod can say it is
/// one. Each test runs without that mod first (what we did before) and then with it.</summary>
[Collection("settings")]
public sealed class ChildrenWorldTests : IDisposable
{
    readonly Action<string> log = LwMod.Log;
    readonly (bool Rob, bool Bandage, int Talk, bool Crews) old = (LwMod.Settings.HuntersRob, LwMod.Settings.CrewsBandage, LwMod.Settings.Talk, LwMod.Settings.BountyHunters);
    readonly List<string> lines = [];
    static readonly HashSet<CharacterId> growing = [];

    public ChildrenWorldTests()
    {
        LwMod.Log = lines.Add;
        growing.Clear();
        (LwMod.Settings.HuntersRob, LwMod.Settings.CrewsBandage, LwMod.Settings.Talk, LwMod.Settings.BountyHunters) = (true, true, 100, true);
        RepopulateLink.Bind(null);
    }

    public void Dispose()
    {
        RepopulateLink.Bind(null);
        LwMod.Log = log;
        (LwMod.Settings.HuntersRob, LwMod.Settings.CrewsBandage, LwMod.Settings.Talk, LwMod.Settings.BountyHunters) = old;
    }

    /// <summary>That mod's API as it stands in 0.38.0.</summary>
    static class Api
    {
        public static bool IsChild(World world, CharacterId child) => growing.Contains(child);
    }
    static class OldApi { public static double? ChildAgeDays(World world, CharacterId child) => null; }

    static void Grows(SimWorld world, params CharacterId[] who)
    {
        RepopulateLink.Bind(RepopulateLink.Read(typeof(Api)));
        growing.UnionWith(who);
        Children.Refresh(world);
    }

    /// <summary>From a review of the code: a child was asked for news, the news was spent and nothing was said; and a gang could send one to speak for it.</summary>
    [Fact]
    public void Nobody_asks_a_child_for_news_and_no_gang_sends_one_to_talk()
    {
        using var world = W.World(new ChildrenSystem());
        var band = new Squad { Id = world.Squads.NextId(), TemplateId = "band", Faction = W.Bandits };
        world.Squads.Add(band);
        var fern = W.Spawn(world, "Fern", W.Bandits, Vector3.Zero, squad: band.Id);
        var oak = W.Spawn(world, "Oak", W.Bandits, Vector3.UnitX * 20, squad: band.Id);
        band.Members.AddRange([fern, oak]);
        band.Leader = fern;
        var news = new NewsSystem(W.Data([]));
        bool answers(CharacterId who) => typeof(NewsSystem).GetMethod("AskSpeaker", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(news, [world, who]) is not null;
        Assert.True(answers(fern));
        Assert.Equal(fern, Pursuit.Speaker(world, band, null));
        Grows(world, fern);
        Assert.False(answers(fern));
        Assert.True(answers(oak));
        Assert.Equal(oak, Pursuit.Speaker(world, band, null));
    }

    [Fact]
    public void The_link_reads_that_mods_answer_and_goes_quiet_when_it_throws()
    {
        Assert.NotNull(RepopulateLink.Read(typeof(Api)));
        Assert.Null(RepopulateLink.Read(typeof(OldApi)));
        Assert.Null(RepopulateLink.Read(null));
        int asked = 0;
        RepopulateLink.Bind((_, _) => { asked++; throw new InvalidOperationException("no"); });
        using var world = W.World(new ChildrenSystem());
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        W.Spawn(world, "Fern", W.Player, Vector3.UnitX * 20);
        world.RunTicks(100);
        Assert.Equal(1, asked);
        Assert.False(RepopulateLink.Loaded);
    }

    [Fact]
    public void Somebody_is_a_child_until_that_mod_says_they_have_grown()
    {
        RepopulateLink.Bind(RepopulateLink.Read(typeof(Api)));
        using var world = W.World(new ChildrenSystem());
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var pip = W.Spawn(world, "Pip", W.Player, Vector3.UnitX * 20);
        growing.Add(pip);
        world.RunTicks(2);
        Assert.True(Children.Is(world, pip));
        Assert.False(Children.Is(world, leaf));
        Assert.False(Children.Is(world, CharacterId.None));
        Assert.False(LwMod.MayOfferWork(world, pip));
        growing.Clear();
        world.RunTicks(35);
        Assert.False(Children.Is(world, pip));
        // Children of Kenshi's, by race, with neither mod asked
        RepopulateLink.Bind(null);
        world.Characters.Cold(pip.Slot)!.Race = new RaceData { Name = "Greenlander Child" };
        Assert.True(Children.Is(world, pip));
    }

    [Fact]
    public void A_child_says_none_of_our_lines_and_is_not_spoken_to()
    {
        var (world, talk, _) = OwnVoiceWorldTests.Gate(asksListener: true);
        using var closing = world;
        var guard = W.Spawn(world, "Guard", W.Bandits, Vector3.UnitX * 30);
        OwnVoiceWorldTests.Warm(world, talk, guard);
        world.GameHours = 100;
        Assert.True(OwnVoiceWorldTests.Says(world, talk, guard, OwnVoiceWorldTests.Told));
        var leaf = world.Characters.IdOf(0);
        Grows(world, leaf);
        Assert.False(OwnVoiceWorldTests.Says(world, talk, guard, OwnVoiceWorldTests.Told));          // to a child
        growing.Clear();
        Grows(world, guard);
        Assert.False(OwnVoiceWorldTests.Says(world, talk, guard, OwnVoiceWorldTests.Told));          // by one
        world.RunTicks(300);
        Assert.False(Speech.Say(world, guard, "Drink up."));
        growing.Clear();
        Grows(world);
        Assert.True(OwnVoiceWorldTests.Says(world, talk, guard, OwnVoiceWorldTests.Told));           // grown
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_child_is_given_a_nickname_or_gives_one(bool child)
    {
        bool on = LwMod.Settings.SquadNicknames;
        LwMod.Settings.SquadNicknames = true;
        try
        {
            var (world, _, _, ruka) = NicknamesWorldTests.Scene();
            using var closing = world;
            if (child) Grows(world, ruka);
            world.GameHours = 400;
            world.RunTicks(1801);
            Assert.Equal(!child, lines.Any(l => l.StartsWith("nicknames: ", StringComparison.Ordinal)));
        }
        finally { LwMod.Settings.SquadNicknames = on; }
    }

    [Fact]
    public void A_crew_goes_for_no_child()
    {
        using var world = W.World();
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var pip = W.Spawn(world, "Pip", W.Player, Vector3.UnitX * 200);
        world.RunTicks(1);
        Assert.Equal(pip, Pursuit.NearestPlayer(world, new Vector2(300, 0)));
        Grows(world, pip);
        Assert.Equal(world.Characters.IdOf(0), Pursuit.NearestPlayer(world, new Vector2(300, 0)));
        growing.Add(world.Characters.IdOf(0));
        Children.Refresh(world);
        Assert.Null(Pursuit.NearestPlayer(world, new Vector2(300, 0)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_crew_that_beat_the_grown_ups_leaves_with_a_child_still_standing(bool child)
    {
        using var f = new PursuitWinWorldTests.Fixture(crew: true);
        if (child) Grows(f.World, f.Fern);
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Leaf);
        f.World.RunTicks(300);
        Assert.Equal(child ? 450 : 900, f.World.Player.Money);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_child_awake_beside_the_hurt_is_nobody_to_see_to_them(bool child)
    {
        using var f = new PursuitWinWorldTests.Fixture(crew: true);
        LwMod.Settings.HuntersRob = false;
        f.Cut(f.Leaf, 20, 100000);
        f.Kit(f.Blades[1]);
        if (child) Grows(f.World, f.Fern);
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Leaf);
        f.World.RunTicks(600);
        Assert.Equal(child, f.Orders.Given.Any(o => o.Patient == f.Leaf));
    }
}
