using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Xunit;

[Collection("settings")]
public sealed class NightlyCustodyWorldTests
{
    static Version Engine => typeof(World).Assembly.GetName().Version!;
    static bool NewRules => Engine >= new Version(0, 26, 3);
    static readonly Vector3 At = new(10000, 150, 10000);

    [SkippableFact]
    public void An_arrest_lifts_an_awake_crawler_on_the_new_client()
    {
        if (Engine < new Version(0, 26)) throw new SkipException("can't run here: Engine < new Version(0, 26)");
        var data = W.Data([]);
        var carry = new CarrySystem(GameConstants.Default, BodyOptions.Default, liftSeconds: 0.1f);
        var arrest = new ArrestSystem(new CrimeSystem(data.Relations), GameConstants.Default,
            new ArrestSettings { RecordLog = true }) { Carry = carry };
        var ground = new OpenGroundWalkability((_, _) => 150);
        using var world = new World(new WorldSettings { Seed = 3, Threads = 1 }, ground,
            [new AiSystem(data), new MovementSystem(new PathService(ground, true)), carry, arrest]);
        world.Player.Faction = W.Player;
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "watch", Faction = W.Bandits };
        world.Squads.Add(squad);
        var guard = W.Spawn(world, "Guard", W.Bandits, At, squad: squad.Id);
        squad.Leader = guard;
        squad.Members.Add(guard);
        var captive = W.Spawn(world, "Crawler", W.Player, At + Vector3.UnitX * 4);
        var gc = world.Characters.Cold(guard.Slot)!;
        var body = world.Characters.Cold(captive.Slot)!;
        gc.Ai = new AiMind { Squad = squad, MemberIndex = 0 };
        gc.SpeedOverride = 45;
        gc.Race = body.Race = new RaceData { Carriable = true };
        body.Medical = new MedicalState([
            new HealthPart(new BodyPartTemplate { StringId = "left", Name = "Left leg", Type = BodyPartType.Leg, CollapsePart = 0x20 }, 1, 100) { Limb = LimbState.Stump },
        ]) { Blood = 150, StayingLow = true };
        body.Medical.Tick(0.01f, new MedicalContext(GameConstants.Default, BodyOptions.Default, body.Race));
        body.Medical.StayingLow = false;
        Assert.True(body.Medical.Crawling);
        Assert.False(body.Medical.Incapacitated);
        Assert.Equal(NewRules, CarrySystem.CanBeLifted(body));
        AddCage(world, "arrest-cage", W.Bandits, -1, At);
        world.RunTicks(2);
        typeof(ArrestSystem).GetMethod("OrderArrest", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(arrest, [world, guard.Slot, captive.Slot, true]);
        world.RunTicks(450);
        Assert.Contains(arrest.Log, entry => entry.Kind == ArrestEventKind.Arrest && entry.Target == captive);
        Assert.Equal(NewRules, arrest.Log.Any(entry => entry.Kind == ArrestEventKind.Lifted && entry.Target == captive));
        Assert.Equal(NewRules, gc.Carrying == captive);
        Assert.Equal(NewRules, body.CarriedBy == guard);
    }

    [SkippableFact]
    public void The_bail_desk_uses_site_ownership_even_when_another_towns_cage_is_closer()
    {
        if (Engine < new Version(0, 26)) throw new SkipException("can't run here: Engine < new Version(0, 26)");
        var faction = W.Rec("city", FcsRecordType.Faction, "City watch");
        faction.Bools["offers bounties"] = true;
        var data = W.Data([faction]);
        int owner = data.FactionIndex(faction.StringId);
        var arrest = new ArrestSystem(new CrimeSystem(data.Relations), GameConstants.Default);
        using var world = W.World();
        var hosts = new Squad { Id = world.Squads.NextId(), TemplateId = "watch", Faction = owner, Town = 1, HomeCentre = new(At.X, At.Z), HomeRadius = 150 };
        world.Squads.Add(hosts);
        var speaker = W.Spawn(world, "Bail officer", owner, At, squad: hosts.Id);
        var payer = W.Spawn(world, "Payer", W.Player, At);
        var distant = W.Spawn(world, "Distant prisoner", W.Player, At + Vector3.UnitX * 1300);
        var other = W.Spawn(world, "Other town prisoner", W.Player, At + Vector3.UnitX * 10);
        world.RunTicks(2);
        Hold(distant, "distant-bail", 1, At + Vector3.UnitX * 1300);
        Hold(other, "other-bail", 2, At + Vector3.UnitX * 10);
        var offer = Assert.Single(arrest.BailOffers(world, speaker));
        Assert.Equal(NewRules ? distant : other, offer.Prisoner);
        Assert.Equal(2000, offer.Price);
        world.Player.Money = 5000;
        Assert.True(arrest.PayBail(world, offer.Prisoner, payer));
        Assert.Equal(3000, world.Player.Money);
        Assert.False(world.Characters.Cold(offer.Prisoner.Slot)!.IsImprisoned);
        Assert.True(world.Characters.Cold((NewRules ? other : distant).Slot)!.IsImprisoned);

        void Hold(CharacterId prisoner, string id, int site, Vector3 at)
        {
            var cage = AddCage(world, id, owner, site, at);
            var cold = world.Characters.Cold(prisoner.Slot)!;
            cage.Occupant = prisoner;
            cold.InWhat = cage.Id;
            cold.InSomething = HeldState.Imprisoned;
            cold.Bounties = new BountyLedger();
            cold.Bounties.Get(owner, faction.Name).Amount = 1000;
        }
    }

    [SkippableTheory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void A_recovering_rival_survives_on_both_clients_around_the_native_blood_threshold(int offset)
    {
        if (Engine < new Version(0, 26)) throw new SkipException("can't run here: Engine < new Version(0, 26)");
        var data = W.Data([]);
        var race = new RaceData { MinBlood = 75, MaxBlood = 150, HealRate = 0 };
        var context = new MedicalContext(GameConstants.Default, BodyOptions.Default, race) { HasStats = false };
        float blood = -MedicalState.BloodCapacity(race, 0, hasStats: false) + offset;
        var standard = new MedicalState([]) { Blood = blood };
        standard.Tick(0.01f, context);
        Assert.Equal(offset < 0 || offset == 0 && !NewRules, standard.Dead);

        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        W.Spawn(world, "Squad member", W.Player, At);
        var target = W.Spawn(world, "Boundary rival", W.Bandits, At + Vector3.UnitX * 500);
        var cold = world.Characters.Cold(target.Slot)!;
        cold.Race = race;
        rivals.Read(W.SavedRival(cold.Name, "held a grudge", 0, At.X + 500, At.Z, next: 48));
        world.RunTicks(121);
        cold.Medical!.Blood = blood;
        world.RunTick(); // recovery protection runs before the engine's medical step
        cold.Medical.Tick(0.01f, context);
        Assert.False(cold.Medical.Dead);
        Assert.True(cold.Medical.Blood >= RivalRules.BloodFloor(race.MinBlood));
    }

    static Fixture AddCage(World world, string id, int owner, int site, Vector3 at)
    {
        var cage = new Fixture { Id = id, Building = id + "-building", Kind = FixtureKind.Cage, Position = at, Owner = owner, Site = site, UseRange = 20,
            Lock = new LockState { Level = 20, Locked = true } };
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        ((List<Fixture>)typeof(FixtureRegistry).GetField("_all", fields)!.GetValue(world.Fixtures)!).Add(cage);
        ((Dictionary<string, Fixture>)typeof(FixtureRegistry).GetField("_byId", fields)!.GetValue(world.Fixtures)!).Add(id, cage);
        return cage;
    }
}
