using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Crime;
using Xunit;
using World = Meitou.Simulation.World;

// Roadmap 2.148 (Meitou #3428): the Fogmen carried Crumblejon and Wingwang off all night, and the History had nothing of it.
[Collection("settings")]
public sealed class TakingsWorldTests
{
    sealed class Night : IDisposable
    {
        public readonly World World;
        public LwDeedsSystem Deeds = new([], W.Data([]));
        public readonly CharacterId Wingwang, Ruka, Fogman;

        public Night(int takers = W.Bandits)
        {
            World = W.World(Deeds);
            Wingwang = W.Spawn(World, "Wingwang", W.Player, Vector3.Zero);
            Ruka = W.Spawn(World, "Ruka", W.Player, new Vector3(50, 0, 0));
            Fogman = W.Spawn(World, "Fogman", takers, new Vector3(5, 0, 0));
            World.RunTicks(31);
        }

        public CharacterCold Him => World.Characters.Cold(Wingwang.Slot)!;

        /// <summary>Carried by someone from where they are to a spot that many metres off, then an in-game time later.</summary>
        public void Carry(CharacterId by, float metres, double hours = 0)
        {
            Him.CarriedBy = by;
            World.RunTicks(31);
            World.Characters.Place(Wingwang.Slot, new Vector3(metres * 10, 0, 0), 0);
            World.RunTicks(31);
            if (hours > 0) Pass(hours);
        }

        public void Pass(double hours)
        {
            World.GameHours += hours;
            World.RunTicks(31);
        }

        public void PutDown() { Him.CarriedBy = CharacterId.None; World.RunTicks(31); }

        public void Hit(CharacterId by, CharacterId who)
        {
            Deeds.HitResolved(World, HitOf(World, by, who));
        }

        public string[] Told => [.. Deeds.Deeds.Record.History.Select(h => h.Text).Where(t => t.Contains("Wingwang"))];

        public void Dispose() => World.Dispose();
    }

    static CombatHit HitOf(World world, CharacterId by, CharacterId who) =>
        new(world.Tick, CombatHitSource.Melee, by, who, 0, 0, 0,
                default, default, default, default, 0, -1, false, false, false, false);

    [Fact]
    public void Whoever_struck_the_carrier_last_got_them_back()
    {
        using var night = new Night();
        night.Carry(night.Fogman, 40);
        night.Hit(night.Ruka, night.Fogman);
        night.PutDown();
        Assert.Empty(night.Told);                                       // picked up again a moment later, as Fogmen do
        night.Carry(night.Fogman, 60);
        night.Hit(night.Ruka, night.Fogman);
        night.PutDown();
        night.Pass(0.6);
        Assert.Equal(["Ruka got Wingwang back from the Dust Bandits."], night.Told);
        night.Carry(night.Fogman, 90);                                  // and again before dawn: told once
        night.Hit(night.Ruka, night.Fogman);
        night.PutDown();
        night.Pass(0.6);
        Assert.Single(night.Told);
        Assert.Equal(2, night.Deeds.Deeds.Record.HistoryKeys[^1].Length);
    }

    [Fact]
    public void When_someone_else_put_the_carrier_down_the_squad_is_not_credited()
    {
        using var night = new Night();
        var guard = W.Spawn(night.World, "Shinobi Guard", 1, new Vector3(20, 0, 0));
        night.Carry(night.Fogman, 40);
        night.Hit(night.Ruka, night.Fogman);
        night.Hit(guard, night.Fogman);
        night.PutDown();
        night.Pass(0.6);
        Assert.Equal(["The Dust Bandits carried Wingwang off, but didn't get far."], night.Told);
    }

    [Fact]
    public void Lifted_and_dropped_in_the_middle_of_the_fight_is_nothing_to_tell()
    {
        using var night = new Night();
        night.Carry(night.Fogman, 10);
        night.PutDown();
        night.Pass(0.6);
        Assert.Empty(night.Told);
    }

    [Fact]
    public void One_who_stays_gone_is_told_at_once_and_their_way_back_after_a_load()
    {
        byte[] saved;
        using (var night = new Night())
        {
            night.Carry(night.Fogman, 40, hours: 1.1);
            Assert.Equal(["The Dust Bandits carried Wingwang off."], night.Told);
            night.Him.CarriedBy = CharacterId.None;
            night.Him.InSomething = HeldState.Imprisoned;                              // into the cage
            night.Pass(30);
            Assert.Single(night.Told);
            using var stream = new MemoryStream();
            night.Deeds.Write(stream);
            saved = stream.ToArray();
        }
        using var later = new Night();
        later.Him.InSomething = HeldState.Imprisoned;
        later.Deeds.Read(new MemoryStream(saved));
        later.Pass(40);
        Assert.Single(later.Told);
        later.Him.InSomething = HeldState.None;
        later.Carry(later.Ruka, 80);                                    // carried home
        later.PutDown();
        later.Pass(0.6);
        Assert.Equal(["The Dust Bandits carried Wingwang off.", "Ruka got Wingwang back from the Dust Bandits."], later.Told);
        Assert.False(later.Deeds.Deeds.Record.AnyTaken);
    }

    [Fact]
    public void One_who_got_loose_alone_is_not_somebody_elses_rescue()
    {
        using var night = new Night();
        night.Carry(night.Fogman, 40);
        night.Hit(night.Wingwang, night.Fogman);
        night.PutDown();
        night.Pass(0.6);
        Assert.Equal(["Wingwang got away from the Dust Bandits."], night.Told);
    }

    [Fact]
    public void An_arrest_a_death_and_the_squads_own_carrying_are_not_takings()
    {
        using (var arrest = new Night())
        {
            arrest.Him.Bounties = new BountyLedger();
            arrest.Him.Bounties.Get(W.Bandits, "Dust Bandits").Amount = 500;
            arrest.Carry(arrest.Fogman, 40, hours: 2);
            Assert.Empty(arrest.Told);
        }
        using (var own = new Night())
        {
            own.Carry(own.Ruka, 40, hours: 2);
            own.PutDown();
            own.Pass(0.6);
            Assert.Empty(own.Told);
        }
        using var dead = new Night();
        dead.Carry(dead.Fogman, 40);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(dead.Him.Medical, true);
        dead.PutDown();
        dead.Pass(2);
        Assert.DoesNotContain(dead.Told, t => t.Contains("carried", StringComparison.Ordinal) || t.Contains("back from", StringComparison.Ordinal));
    }

    [Fact]
    public void Friends_carry_the_fallen_to_safety()
    {
        using var night = new Night();
        var data = night.Deeds.Deeds.Data!;
        data.Relations.Set(W.Bandits, W.Player, 80);
        night.Carry(night.Fogman, 40, hours: 2);
        night.PutDown();
        night.Pass(0.6);
        Assert.Empty(night.Told);
    }
}
