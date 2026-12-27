using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>SWEEP.md F7: a bounty crew or an outlaw's men who beat the squad rob it, say so and leave, instead of going for whoever gets up for
/// up to three days.</summary>
[Collection("settings")]
public sealed class PursuitWinWorldTests : IDisposable
{
    readonly bool rob = LwMod.Settings.HuntersRob;
    readonly (bool Crews, bool Outside, bool Reprisals, bool Camps) old = (LwMod.Settings.BountyHunters, LwMod.Settings.BountyCrewsWaitOutside,
        LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps);
    readonly Action<string> log = LwMod.Log;
    readonly List<string> lines = [];

    public PursuitWinWorldTests()
    {
        (LwMod.Settings.BountyHunters, LwMod.Settings.BountyCrewsWaitOutside, LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = (true, true, true, false);
        LwMod.Settings.HuntersRob = true;
        LwMod.Log = lines.Add;
    }

    public void Dispose()
    {
        (LwMod.Settings.BountyHunters, LwMod.Settings.BountyCrewsWaitOutside, LwMod.Settings.OutlawReprisals, LwMod.Settings.OutlawCamps) = old;
        LwMod.Settings.HuntersRob = rob;
        LwMod.Log = log;
    }

    sealed class Fixture : IDisposable
    {
        public readonly World World;
        public readonly LwState State;
        public readonly HuntersSystem Hunters;
        public readonly OutlawCampsSystem Camps;
        public readonly Platoon Party;
        public readonly CharacterId Leaf, Fern;
        public readonly List<CharacterId> Blades = [];

        public Fixture(bool crew, long cats = 900, Stream? state = null, Stream? hunters = null)
        {
            var data = HuntersWorldTests.Data();
            var pop = new PopulationSystem(data);
            Hunters = new HuntersSystem("crew-t", pop, data);
            Camps = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [], "crew-t")], pop, data);
            var system = new LwSystem(null, null, data);
            Deeds = new LwDeedsSystem([], data);
            Talk = new DialogueSystem(data);
            World = W.World(system, Hunters, Camps, Deeds, Talk);
            World.GameHours = 200;
            World.Player.Money = cats;
            Leaf = W.Spawn(World, "Leaf", W.Player, new Vector3(-20000, 150, 0));
            Fern = W.Spawn(World, "Fern", W.Player, new Vector3(-20040, 150, 0));
            var squad = new Squad { Id = World.Squads.NextId(), TemplateId = "crew-t", Faction = W.Bandits };
            World.Squads.Add(squad);
            foreach (string name in new[] { "Blade one", "Blade two" })
            {
                Blades.Add(W.Spawn(World, name, W.Bandits, new Vector3(-19900, 150, Blades.Count * 20), squad: squad.Id));
                squad.Members.Add(Blades[^1]);
            }
            Party = new Platoon { Id = World.Platoons.NextId(), Key = 9, Origin = 0, TemplateId = "crew-t", Faction = W.Bandits, SquadId = squad.Id,
                Position = new Vector2(-19900, 0), State = PlatoonState.Loaded, Persistent = true };
            World.Platoons.Add(Party);
            if (hunters is not null) { hunters.Position = 0; Hunters.Read(hunters); }
            else if (crew)
            {
                using var save = new MemoryStream();
                using (var w = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    w.Write(1); w.Write(1); w.Write("Squin"); w.Write(198.0); w.Write(-19900f); w.Write(0f); w.Write(0);
                }
                save.Position = 0;
                Hunters.Read(save);
            }
            else
            {
                using var save = new MemoryStream();
                using (var w = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    w.Write(3); w.Write(0); w.Write(0); w.Write(1); w.Write(8); w.Write(198.0); w.Write(-19900f); w.Write(0f); w.Write(0);
                }
                save.Position = 0;
                Camps.Read(save);
            }
            if (state is not null) { state.Position = 0; system.Read(state); }
            World.RunTicks(2);
            State = LwState.For(World);
            LwSystem = system;
        }

        public readonly LwSystem LwSystem;
        public readonly LwDeedsSystem Deeds;
        public readonly DialogueSystem Talk;
        public void Hit(CharacterId by, CharacterId victim) => Deeds.HitResolved(World, W.Hit(World, by, victim));
        /// <summary>Knocked out by someone's blow, as the fight reports it.</summary>
        public void Beat(CharacterId by, params CharacterId[] who) { foreach (var id in who) { Down(id); Hit(by, id); } }
        public bool AtPeace => Talk.Memory.HasShort(World, Party.SquadId, Leaf, MemoryTag.TempAlly);
        public void Down(params CharacterId[] who) { foreach (var id in who) World.Characters.Cold(id.Slot)!.Medical!.KnockOut(100000); }
        public void Up(CharacterId id) => typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(World.Characters.Cold(id.Slot)!.Medical, false);
        public bool Hunting(bool crew) => crew ? !Hunters.Summary().StartsWith("no crews", StringComparison.Ordinal) : Camps.ReprisalParties().Any();
        // both buffers: a tick starts from the last one's
        public void Away()
        {
            foreach (var id in Blades)
            {
                World.Characters.Next[id.Slot].Position = new Vector3(-15000, 150, 0);
                System.Runtime.CompilerServices.Unsafe.AsRef(in World.Characters.Previous[id.Slot]).Position = new Vector3(-15000, 150, 0);
            }
        }
        public void Dispose() => World.Dispose();
    }

    // Off in a release until it's been played: they beat the squad and stay on it, as before. Turned off while they walk away, they still go.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_the_setting_off_a_party_that_wins_takes_nothing(bool crew)
    {
        LwMod.Settings.HuntersRob = false;
        using var f = new Fixture(crew);
        f.World.RunTicks(300);                                                 // their fight is followed from the first look at them
        f.Beat(f.Blades[0], f.Leaf);
        f.Beat(f.Blades[1], f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
        Assert.DoesNotContain(lines, l => l.Contains(" won: took "));
        Assert.False(f.AtPeace);
        Assert.True(f.Hunting(crew));

        LwMod.Settings.HuntersRob = true;
        using var g = new Fixture(crew);
        g.World.RunTicks(300);
        g.Beat(g.Blades[0], g.Leaf);
        g.Beat(g.Blades[1], g.Fern);
        g.World.RunTicks(300);
        Assert.Equal(450, g.World.Player.Money);
        LwMod.Settings.HuntersRob = false;
        g.World.RunTicks(300);
        Assert.Equal(Truces.Available, g.AtPeace);                             // 0.17.3 has no truce to take back, so none is made
        g.Away();
        g.World.RunTicks(300);
        Assert.False(g.Hunting(crew));
        Assert.Equal(450, g.World.Player.Money);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_party_that_beats_the_squad_robs_it_once_and_leaves(bool crew)
    {
        using var f = new Fixture(crew);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);                               // the squad still stands: a hunt like any other
        Assert.Null(lines.FirstOrDefault(l => l.Contains(" won: took ")));
        f.Beat(f.Blades[0], f.Leaf);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);                               // one of the two still stands
        f.Beat(f.Blades[1], f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(450, f.World.Player.Money);
        Assert.Single(lines, l => l.Contains(" won: took 450 cats"));
        Assert.True(f.Hunting(crew));                                          // on their way out

        int orders = lines.Count(l => l.Contains("ordered to attack"));
        f.Up(f.Leaf);                                                          // one gets up while they go: let be
        f.World.RunTicks(300);
        Assert.Equal(450, f.World.Player.Money);
        Assert.Equal(orders, lines.Count(l => l.Contains("ordered to attack")));
        f.Away();
        f.World.RunTicks(300);
        Assert.False(f.Hunting(crew));
        Assert.False(f.Party.Persistent);
        Assert.Contains(f.World.TakeMessages(), m => m.Contains("took 450 cats and left"));
        Assert.Contains(LwDeeds.For(f.World)!.Record.History, h => h.Text.Contains("beat the squad, took 450 cats and left"));
        Assert.Equal((1, 0), PursuitWins.History(f.World, crew ? "Squin" : "Kestrel"));
        f.World.RunTicks(1500);
        Assert.False(f.Hunting(crew));                                         // and nobody new comes for it
        Assert.Equal(450, f.World.Player.Money);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Beaten_before_they_are_gone_the_cats_come_back(bool crew)
    {
        using var f = new Fixture(crew);
        f.World.RunTicks(300);                                                  // they have come for the squad
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(450, f.World.Player.Money);
        f.Up(f.Leaf);
        f.Beat(f.Leaf, [.. f.Blades]);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
        Assert.False(f.Hunting(crew));
        Assert.Equal((1, 1), PursuitWins.History(f.World, crew ? "Squin" : "Kestrel"));
        Assert.Contains(f.World.TakeMessages(), m => m.Contains("took back the 450 cats"));
    }

    [Fact]
    public void They_win_only_over_a_squad_lying_near_with_nobody_left_to_fight()
    {
        using var f = new Fixture(crew: true);
        Assert.False(PursuitWins.Won(f.World, f.Party, null));
        f.Down(f.Leaf, f.Fern);
        Assert.True(PursuitWins.Won(f.World, f.Party, null));
        Assert.False(PursuitWins.Won(f.World, f.Party, (_, _) => true));        // lying in a town's streets, where crews don't go
        f.World.Characters.Cold(f.Blades[1].Slot)!.InCombat = true;
        Assert.False(PursuitWins.Won(f.World, f.Party, null));                 // still busy with someone
        f.World.Characters.Cold(f.Blades[1].Slot)!.InCombat = false;
        f.Away();
        Assert.False(PursuitWins.Won(f.World, f.Party, null));                 // far from where the squad lies
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Someone_crawling_about_does_not_hold_up_the_robbery(bool crew)
    {
        // seen on the bench (2026-12-23): Corvin came round with a broken leg, and Borun Vahl's men stood round him for hours: no fight, no robbery
        using var f = new Fixture(crew);
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.Up(f.Fern);
        f.World.Characters.Cold(f.Fern.Slot)!.Medical!.StayingLow = true;
        Assert.True(f.World.Characters.Cold(f.Fern.Slot)!.Medical!.Prone);
        f.World.RunTicks(300);
        Assert.Equal(450, f.World.Player.Money);
        Assert.Single(lines, l => l.Contains(" won: took 450 cats"));
    }

    [Fact]
    public void An_empty_purse_costs_nothing()
    {
        using var f = new Fixture(crew: true, cats: 0);
        f.World.RunTicks(300);                                                  // they have come for the squad
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(0, f.World.Player.Money);
        Assert.Contains(f.World.TakeMessages(), m => m.Contains("found nothing worth taking and left"));
    }

    [Fact]
    public void A_save_made_while_they_walk_off_neither_robs_twice_nor_starts_the_hunt_again()
    {
        using var state = new MemoryStream();
        using var hunters = new MemoryStream();
        using (var f = new Fixture(crew: true))
        {
            f.World.RunTicks(300);                                                  // they have come for the squad
            f.Beat(f.Blades[0], f.Leaf, f.Fern);
            f.World.RunTicks(300);
            Assert.Equal(450, f.World.Player.Money);
            f.LwSystem.Write(state);
            f.Hunters.Write(hunters);
        }
        using var g = new Fixture(crew: true, cats: 450, state, hunters);
        Pursuit.Mark(g.Party, "lw:bounty:Squin:198");
        g.Down(g.Leaf, g.Fern);
        g.World.RunTicks(300);
        Assert.Equal(450, g.World.Player.Money);
        Assert.True(g.Hunting(true));
        g.Away();
        g.World.RunTicks(300);
        Assert.False(g.Hunting(true));
        Assert.Equal((1, 0), PursuitWins.History(g.World, "Squin"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void They_dont_rob_a_squad_somebody_else_put_down(bool crew)
    {
        using var f = new Fixture(crew);
        var dog = W.Spawn(f.World, "Bonedog", 1, new Vector3(-20020, 150, 20));
        f.World.RunTicks(300);
        f.Beat(dog, f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
        Assert.True(f.Hunting(crew));                                          // still after them, and no richer for it
    }

    [Fact]
    public void A_fight_from_half_a_day_ago_is_not_the_one_the_squad_lies_there_from()
    {
        using var f = new Fixture(crew: true);
        f.World.RunTicks(300);
        f.Hit(f.Blades[0], f.Leaf);
        f.World.GameHours += 10;
        f.Down(f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Beaten_by_somebody_else_the_cats_are_gone(bool crew)
    {
        using var f = new Fixture(crew);
        var dog = W.Spawn(f.World, "Bonedog", 1, new Vector3(-20020, 150, 20));
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(450, f.World.Player.Money);
        f.Beat(dog, [.. f.Blades]);
        f.World.RunTicks(300);
        Assert.False(f.Hunting(crew));
        Assert.Equal(450, f.World.Player.Money);
        Assert.Equal((1, 0), PursuitWins.History(f.World, crew ? "Squin" : "Kestrel"));     // and the next lot can't blame the squad for it
        Assert.DoesNotContain(f.World.TakeMessages(), m => m.Contains("took back"));
    }

    [SkippableFact]
    public void Whoever_gets_up_while_they_leave_is_let_be_until_they_strike()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var f = new Fixture(crew: true);
        f.World.RunTicks(300);
        Assert.False(f.AtPeace);
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.True(f.AtPeace);
        f.Up(f.Leaf);
        f.World.RunTicks(300);
        Assert.True(f.AtPeace);
        f.Hit(f.Leaf, f.Blades[0]);
        Assert.False(f.AtPeace);
        f.World.RunTicks(300);
        Assert.False(f.AtPeace);                                               // and it isn't made again
    }

    [SkippableFact]
    public void The_truce_is_over_once_they_are_gone()
    {
        Skip.IfNot(Truces.Available, "this Meitou can't take a truce back");
        using var f = new Fixture(crew: true);
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Leaf, f.Fern);
        f.World.RunTicks(300);
        Assert.True(f.AtPeace);
        f.Away();
        f.World.RunTicks(300);
        Assert.False(f.Hunting(true));
        Assert.False(f.AtPeace);
        Assert.DoesNotContain(f.State.Core.Ordered(), v => v.Name.StartsWith("@truce ") || v.Name.StartsWith("@fought") || v.Name.StartsWith("@leaving"));
    }

    [SkippableFact]
    public void In_co_op_the_beaten_player_pays()
    {
        var players = typeof(World).GetProperty("Players");
        var add = players?.PropertyType.GetMethod("AddFaction", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, [typeof(int)]);
        Skip.If(add is null, "this Meitou has one player side");
        using var f = new Fixture(crew: true);
        const int Friends = 1;
        var side = add!.Invoke(players!.GetValue(f.World), [Friends])!;
        var money = side.GetType().GetProperty("Money")!;
        money.SetValue(side, 2000L);
        f.World.Characters.Cold(f.Fern.Slot)!.Faction = Friends;
        // the host's own is far off, the other player's lies there
        f.World.Characters.Next[f.Leaf.Slot].Position = new Vector3(-90000, 150, 0);
        System.Runtime.CompilerServices.Unsafe.AsRef(in f.World.Characters.Previous[f.Leaf.Slot]).Position = new Vector3(-90000, 150, 0);
        f.World.RunTicks(300);
        f.Beat(f.Blades[0], f.Fern);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
        Assert.Equal(1000L, money.GetValue(side));
        f.Up(f.Fern);
        f.Beat(f.Fern, [.. f.Blades]);
        f.World.RunTicks(300);
        Assert.Equal(900, f.World.Player.Money);
        Assert.Equal(2000L, money.GetValue(side));
    }
}
