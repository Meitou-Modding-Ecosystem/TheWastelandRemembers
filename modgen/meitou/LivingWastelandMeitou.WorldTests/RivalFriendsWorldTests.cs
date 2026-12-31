using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Characters;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Xunit;

/// <summary>One who can't fight any more has friends do it, and a band keeps its leader's pace (the user and Jame, Discord, 2026-12-30).</summary>
[Collection("settings")]
public sealed class RivalFriendsWorldTests
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    static HashSet<string> Refusing => (HashSet<string>)typeof(ProstheticRules).GetField("refuse", Any)!.GetValue(null)!;

    /// <summary>One of the Holy Nation without a leg (the user, 2026-12-30): on a friend's shoulder he is still hunting, in the squad's hands he isn't.
    /// On the bench every one carried was "held up on the way (being carried)", and his friends went home.</summary>
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Carried_by_a_friend_the_hunt_goes_on(bool bySquad)
    {
        var before = Refusing.ToArray();
        try
        {
            var (f, r) = Crippled(ironless: true, 2);
            using (f)
            {
                Skip.If(r.Able == ProstheticRules.Able.NoLegs, "an older client lifts nobody who is awake");
                Assert.Equal(ProstheticRules.Able.Carried, r.Able);
                var by = W.Spawn(f.World, "Bearer", f.Cold.Faction, f.World.Characters.Next[f.Exile.Slot].Position);
                var bearer = f.World.Characters.Cold(by.Slot)!;
                (bearer.Medical, bearer.Race) = (new MedicalState([]), new RaceData());
                if (bySquad) bearer.Faction = f.World.Player.Faction;
                if (bySquad) typeof(CharacterCold).GetProperty(nameof(CharacterCold.IsPlayer))!.SetValue(bearer, true);
                (bearer.Carrying, f.Cold.CarriedBy) = (f.Exile, by);
                // behind a leader of his own, whom he'd follow into the fight (as after a load, on the bench)
                var fighter = W.Spawn(f.World, "Fighter", f.Cold.Faction, f.World.Characters.Next[f.Exile.Slot].Position);
                var friends = new Squad { Id = f.World.Squads.NextId(), TemplateId = "", Name = "Friends", Faction = f.Cold.Faction, Leader = fighter };
                friends.Members.AddRange([fighter, by]);
                f.World.Squads.Add(friends);
                (bearer.SquadId, f.World.Characters.Cold(fighter.Slot)!.SquadId) = (friends.Id, friends.Id);
                f.World.RunTicks(301);
                Assert.Equal(!bySquad, r.Phase == RivalsSystem.Phase.Hunting);
                Assert.Equal(bySquad, f.Log.Contains("hunt on hold: being carried"));
                Assert.Equal(!bySquad, (bearer.Orders & Meitou.Simulation.Player.CharacterOrders.Passive) != 0);     // hands full: no fighting
                Assert.Equal(bySquad ? fighter : by, friends.Leader);
            }
        }
        finally { Refusing.Clear(); Refusing.UnionWith(before); }
    }

    // review 2026-12-31: whoever lifted a rival who could fight was kept out of fights for good, and led their squad from then on
    [SkippableFact]
    public void A_mate_who_picks_up_a_rival_who_can_fight_still_fights()
    {
        var (f, r) = Crippled();
        using (f)
        {
            Assert.Equal(ProstheticRules.Able.Fights, r.Able);
            var by = W.Spawn(f.World, "Mate", f.Cold.Faction, f.World.Characters.Next[f.Exile.Slot].Position);
            var mate = f.World.Characters.Cold(by.Slot)!;
            (mate.Medical, mate.Race) = (new MedicalState([]), new RaceData());
            (mate.Carrying, f.Cold.CarriedBy) = (f.Exile, by);
            f.World.RunTicks(301);
            Assert.Equal(0, (int)(mate.Orders & Meitou.Simulation.Player.CharacterOrders.Passive));
            Assert.Contains("hunt on hold: being carried", f.Log);
            Assert.Equal("being carried", r.Condition);
        }
    }

    // review 2026-12-31: with the squad in a town the one doing the carrying walked in alone, while the rest waited outside
    [SkippableFact]
    public void Whoever_carries_them_keeps_back_only_where_the_hunt_does()
    {
        var before = Refusing.ToArray();
        try
        {
            var (f, r) = Crippled(ironless: true, 2);
            using (f)
            {
                Skip.If(r.Able == ProstheticRules.Able.NoLegs, "an older client lifts nobody who is awake");
                var at = f.World.Characters.Next[f.Exile.Slot].Position;
                var by = W.Spawn(f.World, "Bearer", f.Cold.Faction, at);
                var bearer = f.World.Characters.Cold(by.Slot)!;
                (bearer.Medical, bearer.Race) = (new MedicalState([]), new RaceData());
                (bearer.Carrying, f.Cold.CarriedBy) = (f.Exile, by);
                f.World.Characters.Place(W.Find(f.World, "Leaf").Slot, at + new Vector3(3500, 0, 0), 0);
                var kept = (HashSet<int>)typeof(RivalsSystem).GetField("keptBack", Any)!.GetValue(f.Rivals)!;
                int walked = 0;
                Pursuit.Walking = (w, s, _) => { if (ReferenceEquals(w, f.World) && s == by.Slot) walked++; };
                try
                {
                    void Look() => typeof(RivalsSystem).GetMethod("KeepBack", Any)!.Invoke(f.Rivals, [f.World]);
                    var goal = f.World.Characters.Next[by.Slot].Goal;
                    kept.Clear();
                    Look();
                    Assert.Equal(goal, f.World.Characters.Next[by.Slot].Goal);
                    kept.Add(r.Slot);
                    Look();
                    Assert.NotEqual(goal, f.World.Characters.Next[by.Slot].Goal);
                }
                finally { Pursuit.Walking = null; }
            }
        }
        finally { Refusing.Clear(); Refusing.UnionWith(before); }
    }

    // review 2026-12-31: a second rival from the same band, a leg short, was dropped from it for good
    [SkippableFact]
    public void Another_rival_in_the_band_is_not_left_out_of_it()
    {
        var (f, r) = Crippled();
        using (f)
        {
            CharacterCold Lame(string name) => new() { Name = name, Faction = f.Cold.Faction, Medical = new MedicalState([new HealthPart(new BodyPartTemplate
                { StringId = "leg", Name = "Leg", Type = BodyPartType.Leg, CollapsePart = 0x20 }, 1, 100) { Limb = LimbState.Stump }]) };
            var second = Lame("Second");
            var others = (System.Collections.IList)typeof(RivalsSystem).GetField("rivals", Any)!.GetValue(f.Rivals)!;
            others.Add(new RivalsSystem.Rival { Slot = 7, Name = "Second", Phase = RivalsSystem.Phase.Recovering, Told = true });
            var band = new StoredSquad { Name = "band" };
            foreach (var one in new[] { second, Lame("Goon") }) band.Members.Add(new StoredMember(one, Vector3.Zero, 0, false));
            var party = new Platoon { Id = 900, Origin = -1, TemplateId = "t", Key = 9, Size = 2, Faction = f.Cold.Faction, State = PlatoonState.Unloaded, Stored = band };
            typeof(RivalsSystem).GetMethod("LeaveTheMaimed", Any)!.Invoke(f.Rivals, [r, party]);
            Assert.Equal(["Second"], party.Stored!.Members.Select(m => m.Cold.Name));
        }
    }

    static int Roll(string key, int n) => (int)((ulong)SquadRecord.StableHash(key + "#" + n) % 100);

    /// <summary>Somebody who isn't stubborn and does have friends to ask.</summary>
    static readonly string Asker = Enumerable.Range(0, 500).Select(i => "Tessa" + (char)('a' + i % 26) + (char)('a' + i / 26))
        .First(n => Roll(n + ":nature", 0) >= 20 && Roll(n + ":friends", 0) < 60);

    static (FiefdomExileWorldTests.Fixture F, RivalsSystem.Rival R) Crippled(params int[] missing) => Crippled(false, missing);

    static (FiefdomExileWorldTests.Fixture F, RivalsSystem.Rival R) Crippled(bool ironless, params int[] missing)
    {
        var f = new FiefdomExileWorldTests.Fixture(name: Asker);
        f.Hold();
        var r = Assert.Single(f.Rivals.All);
        typeof(RivalsSystem).GetMethod("Turn", Any)!.Invoke(f.Rivals, [f.World, r, f.Party]);     // one of the ninjas from now on, and nobody's exile
        (r.Town, r.Gang) = ("", "");
        f.Cold.Medical = new MedicalState([.. Enumerable.Range(0, 4).Select(i => new HealthPart(new BodyPartTemplate
        {
            StringId = "limb" + i, Name = "Limb", Type = i < 2 ? BodyPartType.Arm : BodyPartType.Leg, CollapsePart = new[] { 4, 2, 0x20, 0x10 }[i],
        }, 1, 100) { Limb = missing.Contains(i) ? LimbState.Stump : LimbState.Original })]);
        if (ironless)
        {
            Refusing.Add(f.Data.Factions[f.Cold.Faction].Name);
            f.Cold.Race = new RaceData { Carriable = true };
        }
        r.LimbsHad = 15;                                                     // had what they could get
        f.SetOut();
        return (f, r);
    }

    [SkippableTheory]
    [InlineData(2)]                                                          // a leg: they stay where they are
    [InlineData(0, 1)]                                                       // both arms: they come along
    public void They_send_a_few_of_their_own_people_and_give_up_when_those_are_beaten(params int[] missing)
    {
        var (f, r) = Crippled(missing);
        using (f)
        {
            bool legs = missing.Contains(2);
            Assert.Equal(legs ? ProstheticRules.Able.NoLegs : ProstheticRules.Able.NoArms, r.Able);
            var friends = Assert.Single(f.Hired);
            Assert.Equal(f.Cold.Faction, friends.Faction);
            Assert.InRange(friends.Size, 1, ExileRules.Friends + 1);
            var home = f.World.Characters.Next[f.Exile.Slot].Position;
            if (legs)
            {
                f.World.RunTicks(1200);
                Assert.True(Vector3.Distance(home, f.World.Characters.Next[f.Exile.Slot].Position) < 100, "went after the squad");
            }

            foreach (var men in f.Hired.ToList()) men.Dead = true;
            f.World.RunTicks(301);
            Assert.Equal((RivalsSystem.Phase.Recovering, 1), (r.Phase, r.FriendsBeaten));
            f.World.GameHours = r.Next + 1;
            f.World.RunTicks(601);
            Assert.True(r.Quit is Quit.Due or Quit.Gone, f.Log);
            Assert.NotEqual(RivalsSystem.Phase.Hunting, r.Phase);
            Assert.DoesNotContain(f.Hired, p => !p.Dead);
        }
    }

    [SkippableFact]
    public void The_friends_and_the_state_behind_them_outlast_a_save()
    {
        var (f, r) = Crippled(0, 1);
        using (f)
        {
            using var saved = new MemoryStream();
            f.Rivals.Write(saved);
            saved.Position = 0;
            var again = new RivalsSystem(f.Data);
            again.Read(saved);
            var back = Assert.Single(again.All);
            Assert.Equal((r.Able, r.Friends, r.Hired, r.LimbsHad), (back.Able, back.Friends, back.Hired, back.LimbsHad));
            Assert.True(back.Hired);
        }
    }

    /// <summary>The crew ran in at 60 m while the rival limped far behind on an iron leg.</summary>
    [Theory]
    [InlineData(2000, false)]
    [InlineData(700, true)]
    public void The_crew_waits_for_the_one_whose_hunt_it_is(float leader, bool charges)
    {
        using var world = W.World();
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "", Name = "Band", Faction = W.Bandits, Position = default };
        world.Squads.Add(squad);
        CharacterId Add(string name, float x)
        {
            var id = W.Spawn(world, name, W.Bandits, new Vector3(x, 150, 0), squad: squad.Id);
            squad.Members.Add(id);
            return id;
        }
        var rival = Add("Kell", leader);
        var goon = Add("Goon", 580);
        var party = new Platoon { Id = 1, Origin = -1, TemplateId = "t", Key = 1, Size = 2, Faction = W.Bandits, Position = new Vector2(580, 0),
            State = PlatoonState.Loaded, SquadId = squad.Id };
        world.RunTicks(2);
        var walked = new List<int>();
        Pursuit.Walking = (w, s, _) => { if (ReferenceEquals(w, world)) walked.Add(s); };
        Pursuit.Steering issued;
        try { issued = Pursuit.Steer(world, party, [(0, 0)], null, "Kell", rivalCue: true, lead: rival); }
        finally { Pursuit.Walking = null; }
        Assert.Equal(charges, issued == Pursuit.Steering.Attack);
        if (!charges) Assert.Equal([rival.Slot], walked);
    }
}
