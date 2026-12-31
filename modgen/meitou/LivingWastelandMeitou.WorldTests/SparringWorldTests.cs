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

    [SkippableFact]
    public void The_released_Sparring_event_binds_when_its_DLL_is_supplied()
    {
        if (Environment.GetEnvironmentVariable("TWR_SPARRING_DLL") is not { Length: > 0 } dll) throw new SkipException("can't run here: Environment.GetEnvironmentVariable('TWR_SPARRING_DLL') is not { Length: > 0 } dll");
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

    [ThreadStatic] static Dictionary<CharacterId, CharacterId>? bouts;

    /// <summary>A prisoner bout (Sparring API 2): the pair fight, but neither is in a spar, so IsSparHit says no.</summary>
    static void PrisonerBout(CharacterId a, CharacterId b)
    {
        sparring = null;
        bouts = new() { [a] = b, [b] = a };
        SparringLink.Bind(id => sparring?.Contains(id) == true, (_, _) => false,
            id => bouts is { } m && m.TryGetValue(id, out var other) ? other : CharacterId.None);
    }

    static void NoBout()
    {
        bouts = null;
        NoSpar();
    }

    // a squad member beats a prisoner (a Shek, say) in a prisoner bout: training, so the prisoner is no rival (Gegionek's report, Dec 19)
    [Fact]
    public void A_prisoner_beaten_in_a_prisoner_bout_is_made_no_rival()
    {
        static string After(bool bout)
        {
            var deeds = new LwDeedsSystem([], null);
            var rivals = new RivalsSystem(null);
            using var world = W.World(rivals, deeds);
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            var prisoner = W.Spawn(world, "Zokaa the Scarred", W.Bandits, new Vector3(50, 150, 0));
            world.RunTicks(301);
            if (bout) PrisonerBout(leaf, prisoner); else NoBout();
            Assert.Equal(bout, ArenaLink.Sport(leaf, prisoner));
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(prisoner.Slot)!.Medical!, true);
            deeds.HitResolved(world, W.Hit(world, leaf, prisoner));             // knocked out in the bout
            rivals.FightEnded(world, won: true);
            return world.Characters.Cold(prisoner.Slot)!.Name;
        }
        bool wasRivals = LwMod.Settings.Rivals;
        try
        {
            LwMod.Settings.Rivals = true;
            Assert.NotEqual("Zokaa the Scarred", After(bout: false));    // control: a beaten foe becomes a rival (renamed)
            Assert.Equal("Zokaa the Scarred", After(bout: true));
        }
        finally { LwMod.Settings.Rivals = wasRivals; NoBout(); }
    }

    static readonly Vector3 Town = new(10000, 150, 10000);

    /// <summary>A town, a squad member and one of its guards standing next to each other.</summary>
    static (SimWorld World, LwDeedsSystem Deeds, CharacterId Leaf, CharacterId Ruka, CharacterId Guard) InTown()
    {
        var town = W.Rec("town-sq", Meitou.Data.Fcs.FcsRecordType.Town, "Squin");
        town.Ints["type"] = (int)Meitou.Data.Gameplay.TownType.Town;
        town.References["faction"] = [new Meitou.Data.Fcs.FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new Meitou.Data.World.TownPlacement("i-sq", "town-sq", Town, null)]);
        var deeds = new LwDeedsSystem([], data);
        var world = W.World(deeds);
        var leaf = W.Spawn(world, "Leaf", W.Player, Town + new Vector3(100, 0, 0));
        var ruka = W.Spawn(world, "Ruka", W.Player, Town + new Vector3(110, 0, 0));
        var guard = W.Spawn(world, "Guard", W.Bandits, Town + new Vector3(120, 0, 0));
        world.RunTicks(31);
        return (world, deeds, leaf, ruka, guard);
    }

    // a guard who saw the blow says a crime line at the squad member (the game's witness event, our heat effect): no heat for a spar or a
    // prisoner bout, nor a moment after one ends (the line comes later than the blow); a real assault still heats the town
    [Fact]
    public void A_witness_line_at_a_sparring_squad_member_heats_no_town()
    {
        try
        {
            var (world, deeds, leaf, ruka, guard) = InTown();
            NoBout();
            var game = LwDeeds.For(world)!;
            game.HeatEffect(world, guard, 2, leaf);                              // control: no spar, the town minds
            Assert.True(game.Heat.Here("Squin") > 0);

            (world, deeds, leaf, ruka, guard) = InTown();
            game = LwDeeds.For(world)!;
            Spar(leaf, ruka);
            game.HeatEffect(world, guard, 2, leaf);
            Assert.Equal(0, game.Heat.Here("Squin"));

            PrisonerBout(leaf, guard);                                          // a bout with a prisoner
            game.HeatEffect(world, guard, 2, leaf);
            Assert.Equal(0, game.Heat.Here("Squin"));

            deeds.HitResolved(world, W.Hit(world, leaf, guard));                // a blow in the bout, then the bout ends
            NoBout();
            game.HeatEffect(world, guard, 2, leaf);
            Assert.Equal(0, game.Heat.Here("Squin"));

            world.GameHours += LwDeeds.SportGraceHours * 2;                     // long after: a blow now is no sport
            game.HeatEffect(world, guard, 2, leaf);
            Assert.True(game.Heat.Here("Squin") > 0);
        }
        finally { NoBout(); }
    }

    [Fact]
    public void Without_Sparring_nothing_is_a_spar()
    {
        NoSpar();
        Assert.False(SparringLink.IsSparring(new CharacterId(1, 1)));
        Assert.False(SparringLink.SparHit(new CharacterId(1, 1), new CharacterId(2, 1)));
    }
}

// Meitou 0.38's own clan duels (ClanSpar.cs): a duel between two clans' fighters in a hosted game is sport, like a Sparring-mod spar. The
// engine's match is stood in for by ClanSpar.Bind; on an engine that has clan sparring, the reflection must find it.
[Collection("settings")]
public class ClanSparWorldTests
{
    [Fact]
    public void A_fighter_beaten_in_a_clan_duel_is_sport_and_made_no_rival()
    {
        static (string Name, bool Sport) After(bool duel)
        {
            var deeds = new LwDeedsSystem([], null);
            var rivals = new RivalsSystem(null);
            using var world = W.World(rivals, deeds);
            var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
            var other = W.Spawn(world, "Zokaa the Scarred", W.Bandits, new Vector3(50, 150, 0));
            world.RunTicks(301);
            ClanSpar.Bind(duel ? (_, slot) => slot == leaf.Slot ? other.Slot : slot == other.Slot ? leaf.Slot : null : (_, _) => null);
            bool sport = ArenaLink.Sport(world, leaf, other);
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(other.Slot)!.Medical!, true);
            deeds.HitResolved(world, W.Hit(world, leaf, other));
            rivals.FightEnded(world, won: true);
            return (world.Characters.Cold(other.Slot)!.Name, sport);
        }
        bool wasRivals = LwMod.Settings.Rivals;
        try
        {
            LwMod.Settings.Rivals = true;
            var control = After(duel: false);
            Assert.False(control.Sport);
            Assert.NotEqual("Zokaa the Scarred", control.Name);              // control: a beaten foe becomes a rival (renamed)
            var duel = After(duel: true);
            Assert.True(duel.Sport);
            Assert.Equal("Zokaa the Scarred", duel.Name);
        }
        finally { LwMod.Settings.Rivals = wasRivals; ClanSpar.Bind(null); }
    }

    [Fact]
    public void On_an_engine_with_clan_sparring_the_duel_is_found_and_nobody_is_in_one_by_default()
    {
        ClanSpar.Bind(null);
        bool engineHasIt = typeof(SimWorld).Assembly.GetType("Meitou.Simulation.Combat.Sparring") is not null;
        Assert.Equal(engineHasIt, ClanSpar.Available);
        using var world = W.World();
        var a = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var b = W.Spawn(world, "Ruka", W.Player, new Vector3(20, 150, 0));
        world.RunTicks(3);
        Assert.False(ClanSpar.Pair(world, a, b));
        Assert.False(ClanSpar.InSpar(world, a));
    }
}
