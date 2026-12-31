using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Rivalry;
using Xunit;
using ComposerApi = PZA.Composer.Meitou.ComposerApi;

// A stand-in for PZA's Composer with the names and shapes of its public class (PZAComposer 0.2.4, ComposerApi.cs): ComposerLink finds it by
// those names, as it finds the real one. Switched off unless a test here switches it on: then it always says go.
namespace PZA.Composer.Meitou
{
    public static class ComposerApi
    {
        internal static string Say = "go";
        internal static double RetryIn = 5;
        internal static readonly List<(string Id, double Intensity, double Earliest, double Now)> Asked = [];
        internal static readonly List<string> Over = [];

        public static bool Active { get; internal set; }
        public static double Cap { get; internal set; } = 85;

        public static IReadOnlyDictionary<string, object> ProposeAt(string source, string id, string kind, string arc, double intensity, bool hostile,
            double earliest, double latest, double durationHours, double closeness, int ties, string reason, string place, double now)
        {
            Asked.Add((id, intensity, earliest, now));
            var row = new Dictionary<string, object> { ["Answer"] = Say, ["Why"] = "a test" };
            if (Say == "wait") row["RetryAt"] = now + RetryIn;
            return row;
        }

        public static bool Ended(string source, string id, double now) { Over.Add(id); return true; }
    }
}

[Collection("settings")]
public sealed class ComposerLinkWorldTests : IDisposable
{
    static readonly Beat Crew = new("bounty crew", "bounty:Squin", BeatRules.Crew, 72);

    public ComposerLinkWorldTests()
    {
        (ComposerApi.Active, ComposerApi.Say, ComposerApi.RetryIn, ComposerApi.Cap) = (true, "go", 5, 85);
        ComposerApi.Asked.Clear();
        ComposerApi.Over.Clear();
        ComposerLink.Reset();
    }

    public void Dispose() { ComposerApi.Active = false; ComposerLink.Reset(); }

    [Fact]
    public void Switched_off_it_changes_nothing()
    {
        ComposerApi.Active = false;
        var world = W.World();
        Assert.True(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", 10), Crew));
        Assert.Empty(ComposerApi.Asked);
    }

    [Fact]
    public void A_party_told_to_wait_asks_when_it_was_told_to_and_goes_after_a_day_and_a_half()
    {
        var world = W.World();
        ComposerApi.Say = "wait";
        double from = world.GameHours;
        Assert.False(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", from), Crew));
        world.GameHours = from + 2;
        Assert.False(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", from + 2), Crew));
        Assert.Single(ComposerApi.Asked);                                // not before the hour it was given
        Assert.True(ComposerLink.Waits(world, PartyClaims.Crew("Squin", 0)));
        world.GameHours = from + 6;
        Assert.False(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", from + 6), Crew));
        Assert.Equal((2, from), (ComposerApi.Asked.Count, ComposerApi.Asked[1].Earliest));     // the same question, waiting since then
        world.GameHours = from + BeatRules.LongestWait;
        Assert.True(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", world.GameHours), Crew));
        Assert.False(ComposerLink.Waits(world, PartyClaims.Crew("Squin", 0)));
    }

    [Fact]
    public void A_no_calls_nothing_off()
    {
        var world = W.World();
        ComposerApi.Say = "no";
        Assert.True(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", 10), Crew));
    }

    [Fact]
    public void One_who_waits_leaves_Rivalry_Cores_slot_to_others()
    {
        var rivalry = new FakeRivalry();
        var world = W.World(rivalry);
        ComposerApi.Say = "wait";
        Assert.False(ComposerLink.MaySend(world, PartyClaims.Crew("Squin", 10), Crew));
        Assert.Empty(rivalry.Claims);
        ComposerApi.Say = "go";
        Assert.True(ComposerLink.MaySend(world, PartyClaims.Crew("Stack", 10), Crew));
        Assert.Single(rivalry.Claims);
    }

    [Fact]
    public void A_party_no_longer_out_is_reported_over_once()
    {
        var world = W.World();
        string claim = PartyClaims.Crew("Squin", 10);
        Assert.True(ComposerLink.MaySend(world, claim, Crew));
        RivalryLink.Keep(world, "crew:", [claim]);
        RivalryLink.Keep(world, "rival:", []);
        Assert.Empty(ComposerApi.Over);
        RivalryLink.Keep(world, "crew:", []);
        RivalryLink.Keep(world, "crew:", []);
        Assert.Equal(["crew:Squin"], ComposerApi.Over);
    }

    [Fact]
    public void Nothing_is_sent_stronger_than_the_Composer_ever_allows()
    {
        var world = W.World();
        ComposerApi.Cap = 60;                                            // on calm
        ComposerLink.MaySend(world, PartyClaims.Rival("Hollin"), new("rival", "rival:Hollin", BeatRules.Showdown, 96));
        Assert.Equal(60, ComposerApi.Asked.Single().Intensity);
    }

    [Fact]
    public void A_rival_waits_for_the_quiet_to_pass_then_hunts_and_is_over_when_it_is()
    {
        var rivals = new RivalsSystem(null);
        var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        W.Spawn(world, "Hollin One-Arm", W.Bandits, new Vector3(500, 150, 0));
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", phase: 0, 500, 0, next: 0));
        ComposerApi.Say = "wait";
        world.RunTicks(301);
        Assert.Equal(RivalsSystem.Phase.Recovering, rivals.All[0].Phase);
        Assert.Contains("waits its turn", rivals.Summary());
        ComposerApi.Say = "go";
        world.GameHours += 6;
        world.RunTicks(300);
        Assert.Equal(RivalsSystem.Phase.Hunting, rivals.All[0].Phase);
        Assert.Empty(ComposerApi.Over);
        world.GameHours = rivals.All[0].Next + 1;                        // lost the trail
        world.RunTicks(300);
        Assert.Contains("rival:Hollin One-Arm", ComposerApi.Over);
    }
}
