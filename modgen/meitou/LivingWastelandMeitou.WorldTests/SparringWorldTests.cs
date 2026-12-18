using System.Numerics;
using System.Runtime.Loader;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Sparring for Meitou (SparringLink.cs): two squadmates sparring is training. Their blows are sport, a spar starts no fight in the record,
// and one knocked out in a spar isn't downed. The mod's API is stood in for by SparringLink.Bind; the stand-ins answer only on this
// test's own thread.
[Collection("settings")]
public class SparringWorldTests
{
    public enum ResultReason { KnockedOut, Died, Stopped }
    public sealed record Finished(CharacterId A, CharacterId B, CharacterId Winner, ResultReason Reason);
    public static event Action<Finished>? SparEnded;

    [Fact]
    public void Drillmaster_counts_only_knockout_wins_between_actual_squadmates_and_uses_the_current_world()
    {
        var rule = new TitleRule("drillmaster", "the Drillmaster", "member", "spar_wins", null, null, 10);
        var deeds = new LwDeedsSystem([rule], null);
        using var world = W.World(deeds);
        var leaf = W.Spawn(world, "Leaf", W.Player, default);
        var ruka = W.Spawn(world, "Ruka", W.Player, default);
        var npc = W.Spawn(world, "Visitor", W.Bandits, default);
        world.RunTicks(2);
        SimWorld? active = world;
        var adapter = SparringResults.Bind(typeof(SparringWorldTests).GetEvent(nameof(SparEnded))!, () => active);
        var listener = Assert.IsType<Action<Finished>>(adapter);
        SparEnded += listener;
        try
        {
            SparEnded(new(leaf, ruka, leaf, ResultReason.Stopped));
            SparEnded(new(leaf, ruka, leaf, ResultReason.Died));
            SparEnded(new(leaf, ruka, CharacterId.None, ResultReason.KnockedOut));
            SparEnded(new(leaf, npc, leaf, ResultReason.KnockedOut));
            SparEnded(new(leaf, leaf, leaf, ResultReason.KnockedOut));
            if (typeof(Meitou.Simulation.Factions.Squad).GetProperty("ModTags") is not null)
                SparEnded(new(leaf, SquadMembershipWorldTests.Resident(world), leaf, ResultReason.KnockedOut));
            Assert.Equal(0, deeds.Deeds.Record.Member("Leaf").SparWins);

            for (int i = 0; i < 9; i++) SparEnded(new(leaf, ruka, leaf, ResultReason.KnockedOut));
            Assert.False(deeds.Deeds.Record.Holds("Leaf", rule.Id));
            SparEnded(new(leaf, ruka, leaf, ResultReason.KnockedOut));
            Assert.True(deeds.Deeds.Record.Holds("Leaf", rule.Id));
            Assert.Equal(0, deeds.Deeds.Record.Member("Ruka").SparWins);
            Assert.Equal(0, deeds.Deeds.Record.Member("Leaf").Fights);
            Assert.Equal(0, deeds.Deeds.Record.Member("Leaf").Knockouts);

            active = null;
            SparEnded(new(leaf, ruka, leaf, ResultReason.KnockedOut));
            Assert.Equal(10, deeds.Deeds.Record.Member("Leaf").SparWins);
        }
        finally { SparEnded -= listener; }
    }

    [Fact]
    public void The_released_Sparring_event_binds_when_its_DLL_is_supplied()
    {
        if (Environment.GetEnvironmentVariable("TWR_SPARRING_DLL") is not { Length: > 0 } dll) return;
        var context = new AssemblyLoadContext("released-sparring", isCollectible: true);
        try
        {
            var api = context.LoadFromAssemblyPath(Path.GetFullPath(dll)).GetType(SparringLink.TypeName, throwOnError: true)!;
            Assert.NotNull(SparringResults.Bind(api.GetEvent("SparEnded")!, () => null));
        }
        finally { context.Unload(); }
    }

    [ThreadStatic] static HashSet<CharacterId>? sparring;

    static void Spar(params CharacterId[] pair)
    {
        sparring = [.. pair];
        SparringLink.Bind(id => sparring?.Contains(id) == true,
            (a, b) => sparring is { } s && a != b && s.Contains(a) && s.Contains(b));
    }

    static void NoSpar()
    {
        sparring = null;
        SparringLink.Reset();
    }

    static (SimWorld World, LwDeedsSystem Deeds, CharacterId Leaf, CharacterId Ruka) Squad()
    {
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var world = W.World(deeds);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(100, 150, 0));
        var ruka = W.Spawn(world, "Ruka", W.Player, new Vector3(120, 150, 0));
        world.RunTicks(31);
        return (world, deeds, leaf, ruka);
    }

    /// <summary>Leaf and Ruka fight each other and Ruka goes down.</summary>
    static void Bout(SimWorld world, LwDeedsSystem deeds, CharacterId leaf, CharacterId ruka)
    {
        world.Characters.Cold(leaf.Slot)!.InCombat = true;
        world.Characters.Cold(ruka.Slot)!.InCombat = true;
        world.RunTicks(31);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(ruka.Slot)!.Medical!, true);
        deeds.HitResolved(world, W.Hit(world, leaf, ruka));
        world.RunTicks(31);
    }

    [Fact]
    public void A_spar_between_squadmates_is_training_not_a_fight()
    {
        try
        {
            var (world, deeds, leaf, ruka) = Squad();                       // control: no Sparring, a squad brawl counts as one
            NoSpar();
            Bout(world, deeds, leaf, ruka);
            Assert.True(LwDeeds.For(world)!.Record.InFight);
            Assert.Equal(1, LwDeeds.For(world)!.Record.Members["Ruka"].TimesDowned);

            var (world2, deeds2, leaf2, ruka2) = Squad();
            Spar(leaf2, ruka2);
            Assert.True(ArenaLink.Sport(leaf2, ruka2));
            Bout(world2, deeds2, leaf2, ruka2);
            Assert.False(LwDeeds.For(world2)!.Record.InFight);                              // a spar starts no fight
            Assert.Equal(0, LwDeeds.For(world2)!.Record.Members.GetValueOrDefault("Ruka")?.TimesDowned ?? 0);   // and nobody was downed
        }
        finally { NoSpar(); }
    }

    [Fact]
    public void Without_Sparring_nothing_is_a_spar()
    {
        NoSpar();
        Assert.False(SparringLink.IsSparring(new CharacterId(1, 1)));
        Assert.False(SparringLink.SparHit(new CharacterId(1, 1), new CharacterId(2, 1)));
    }
}
