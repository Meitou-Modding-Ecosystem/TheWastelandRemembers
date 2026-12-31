using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// NopeGuy072 on Discord (2026-12-14): rivals who "got away again" were still lying where they fell, and wildlife or passers-by finished
// them, so none lived to be a nemesis. A rival who lost and lies down is shielded until they get away; a blow from the squad lifts the
// shield; "got away again" is told once they're up and leaving, and an off-screen party is moved to a camp of its own faction.
[Collection("settings")]
public class RivalEscapeWorldTests
{
    const int Hunting = 1;

    static (SimWorld World, RivalsSystem Rivals, CharacterId Leaf, CharacterId Wick, Platoon Party) Beaten(PopulationData? data = null, float leafX = 0)
    {
        var rivals = new RivalsSystem(data);
        var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(leafX, 150, 0));
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "dust", Faction = W.Bandits };
        world.Squads.Add(squad);
        var wick = W.Spawn(world, "Wick the Unbowed", W.Bandits, new Vector3(150, 150, 0), squad: squad.Id);
        squad.Members.Add(wick);
        var party = new Platoon { Id = world.Platoons.NextId(), Key = 9, Origin = 0, TemplateId = "dust", Faction = W.Bandits, SquadId = squad.Id,
            Position = new Vector2(150, 0), State = PlatoonState.Loaded };
        world.Platoons.Add(party);
        world.Characters.Cold(wick.Slot)!.Medical = new MedicalState([
            new HealthPart(new BodyPartTemplate { StringId = "chest", Name = "Chest", Vital = true }, 1, 100)]);
        rivals.Read(W.SavedRival("Wick the Unbowed", "was beaten by your squad", Hunting, 150, 0));
        world.RunTicks(301);                                             // a pass finds the rival again by name
        world.TakeMessages();
        // the squad beats Wick and he goes down
        rivals.Hit(world, W.Hit(world, leaf, wick), world.Characters.Cold(wick.Slot)!, world.Characters.Cold(leaf.Slot), "Leaf", false);
        Med(world, wick).KnockOut(600);
        rivals.FightEnded(world, won: true);
        return (world, rivals, leaf, wick, party);
    }

    static MedicalState Med(SimWorld world, CharacterId who) => world.Characters.Cold(who.Slot)!.Medical!;

    static void Run(Action<bool> test)
    {
        bool rivals = LwMod.Settings.Rivals;
        try { LwMod.Settings.Rivals = true; test(true); }
        finally { LwMod.Settings.Rivals = rivals; }
    }

    [Fact]
    public void A_beaten_rival_lying_down_is_shielded_and_the_news_waits() => Run(_ =>
    {
        var (world, _, _, wick, _) = Beaten();
        using var w = world;
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("got away"));
        var chest = Med(world, wick).Parts[0];
        chest.Flesh = -95;                                               // a beast at him: almost gone
        world.RunTicks(1);
        Assert.True(chest.Flesh >= RivalRules.ShieldFloor(chest.Stun, chest.MaxHp) - 1, $"flesh {chest.Flesh}");
        Assert.False(Med(world, wick).Dead);
    });

    // Bric3d (Discord, 2026-12-30): "looks like he got demoted, he's now following leader, a chosen"; and a samurai told them the man they had
    // just beaten up was looking for them
    [Fact]
    public void A_rival_leads_their_own_squad_and_the_word_about_one_just_fought_is_late() => Run(_ =>
    {
        var (world, rivals, leaf, wick, party) = Beaten();
        using var w = world;
        var squad = world.Squads.Find(party.SquadId)!;
        var chosen = W.Spawn(world, "Holy Chosen", W.Bandits, new Vector3(160, 150, 0), squad: squad.Id);
        squad.Members.Insert(0, chosen);
        squad.Leader = chosen;
        var samurai = W.Spawn(world, "Samurai", W.Bandits, new Vector3(100, 150, 0));
        world.RunTicks(301);
        Assert.Equal(wick, squad.Leader);
        Assert.Equal(3, rivals.SlotValue(world, 0, samurai));            // "Did they find you yet?"

        world.GameHours += 25;                                           // a day on, the usual news again
        Assert.Equal(1, rivals.SlotValue(world, 0, samurai));
    });

    // Bric3d (dn): a rival they had patched up "would keep ranting about not wanting to give me a job". The offers and their refusals ("No work
    // for you") were his faction's, and nothing kept them from a rival.
    [Fact]
    public void A_rival_has_no_work_for_the_squad_nor_a_refusal_of_it() => Run(_ =>
    {
        var (world, rivals, leaf, wick, party) = Beaten();
        using var w = world;
        var squad = world.Squads.Find(party.SquadId)!;
        var other = W.Spawn(world, "Guard", W.Bandits, new Vector3(100, 150, 0));
        world.RunTicks(301);
        Assert.False(LwMod.MayOfferWork(world, wick));
        Assert.True(LwMod.MayOfferWork(world, other));
        Assert.True(Pursuit.HuntsPlayer(world, squad.Id));               // and so nor has their squad (OfferGiverWorldTests)
    });

    [Fact]
    public void A_blow_from_the_squad_lifts_the_shield() => Run(_ =>
    {
        var (world, rivals, leaf, wick, _) = Beaten();
        using var w = world;
        rivals.Hit(world, W.Hit(world, leaf, wick), world.Characters.Cold(wick.Slot)!, world.Characters.Cold(leaf.Slot), "Leaf", false);
        var chest = Med(world, wick).Parts[0];
        chest.Flesh = -95;
        world.RunTicks(1);
        Assert.True(chest.Flesh < RivalRules.ShieldFloor(chest.Stun, chest.MaxHp) - 10, $"flesh {chest.Flesh}");
    });

    [Fact]
    public void A_rival_struck_once_and_then_let_be_gets_away_after_all() => Run(_ =>
    {
        var (world, rivals, leaf, wick, _) = Beaten();
        using var w = world;
        rivals.Hit(world, W.Hit(world, leaf, wick), world.Characters.Cold(wick.Slot)!, world.Characters.Cold(leaf.Slot), "Leaf", false);
        Med(world, wick).WakeUp();
        world.RunTicks(300);
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("got away"));       // the squad may still be finishing them
        world.GameHours += 1.1;
        Med(world, wick).WakeUp();
        world.RunTicks(300);
        Assert.Contains(world.TakeMessages(), m => m.Contains("Wick the Unbowed got away again"));
    });

    [Fact]
    public void Once_up_the_rival_walks_off_and_only_then_got_away_is_told() => Run(_ =>
    {
        var (world, _, _, wick, party) = Beaten();
        using var w = world;
        world.RunTicks(300);
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("got away"));       // still down
        Med(world, wick).WakeUp();
        world.RunTicks(300);
        Assert.Contains(world.TakeMessages(), m => m.Contains("Wick the Unbowed got away again"));
        Assert.NotNull(party.Point);                                                    // sent off, away from the squad
        Assert.True(Vector2.Distance(party.Point!.Value, Vector2.Zero) > 1000);
    });

    [Fact]
    public void Off_screen_the_party_is_moved_to_a_camp_of_its_own_faction() => Run(_ =>
    {
        var camp = W.Rec("camp-t", FcsRecordType.Town, "Dust Den");
        camp.Ints["type"] = 2;
        camp.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([camp], [new TownPlacement("i-camp", camp.StringId, new Vector3(20000, 150, 0), null)]);
        var (world, _, _, _, party) = Beaten(data, leafX: -60000);              // the squad is far off
        using var w = world;
        party.State = PlatoonState.Unloaded;
        var log = new List<string>();
        var keep = LwMod.Log;
        LwMod.Log = log.Add;
        try { world.RunTicks(300); }
        finally { LwMod.Log = keep; }
        Assert.True(new Vector2(20000, 0) == party.Position, string.Join(" / ", log));
        var said = world.TakeMessages();
        Assert.True(said.Any(m => m.Contains("Wick the Unbowed got away again")), string.Join("\n", said.Concat(log)));
    });

    // Bric3d (Discord, 2026-12-14): hunting rivals followed the squad into the city and the gate guards cut them down
    [SkippableFact]
    public void A_hunting_rival_waits_outside_the_town_the_squad_is_in() => Run(_ =>
    {
        var modTag = typeof(Platoon).GetProperty("ModTag");
        if (modTag is null) throw new SkipException("can't run here: (modTag is null)");
        var town = W.Rec("town-t", FcsRecordType.Town, "Stack");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-stack", "town-t", new Vector3(0, 150, 0), null)]);
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        var own = new Platoon { Id = world.Platoons.NextId(), Origin = default, Key = default, TemplateId = "rival-squad", Faction = W.Bandits, Position = new Vector2(50000, 0) };
        modTag.SetValue(own, "lw:rival:Hollin One-Arm");
        world.Platoons.Add(own);
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", Hunting, 50000, 0));
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));       // in town
        world.RunTicks(301);
        Assert.NotNull(own.Point);
        Assert.Equal(-1, data.TownAt(new Vector3(own.Point!.Value.X, 150, own.Point.Value.Y)));   // held outside the walls

        world.Characters.Place(leaf.Slot, new Vector3(-40000, 150, 0), 0);          // the squad leaves town
        world.RunTicks(300);
        Assert.Equal(new Vector2(-40000, 0), own.Point);                           // and the hunt comes on
    });

    // Meitou #3210's log (de): "Word on the road: Callum the Unbowed is waiting outside The Hub" was told on the tick the hunt began, with
    // Callum 11 km off on the road. The player hears it once the rival is at the town's edge.
    [SkippableFact]
    public void A_rival_far_off_is_not_told_as_waiting_outside_until_they_reach_the_town() => Run(_ =>
    {
        var modTag = typeof(Platoon).GetProperty("ModTag");
        if (modTag is null) throw new SkipException("can't run here: (modTag is null)");
        var town = W.Rec("town-t", FcsRecordType.Town, "Stack");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-stack", "town-t", new Vector3(0, 150, 0), null)]);
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        var own = new Platoon { Id = world.Platoons.NextId(), Origin = default, Key = default, TemplateId = "rival-squad", Faction = W.Bandits, Position = new Vector2(11000, 0) };
        modTag.SetValue(own, "lw:rival:Callum the Unbowed");
        world.Platoons.Add(own);
        rivals.Read(W.SavedRival("Callum the Unbowed", "lost an arm to your squad", Hunting, 11000, 0));
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));                  // in town
        var log = new List<string>();
        var keep = LwMod.Log;
        LwMod.Log = log.Add;
        try
        {
            world.RunTicks(301);
            Assert.NotNull(own.Point);                                              // sent to wait outside
            var said = world.TakeMessages();
            Assert.DoesNotContain(said, m => m.Contains("waiting outside"));
            Assert.Contains(log, l => l.Contains("is heading for Stack"));

            own.Position = new Vector2(own.Point!.Value.X, own.Point.Value.Y);      // arrived at the wait spot
            world.RunTicks(301);
            said = world.TakeMessages();
            Assert.Contains(said, m => m.Contains("Callum the Unbowed is waiting outside Stack"));
        }
        finally { LwMod.Log = keep; }
    });

    // Bric3d (Discord, 2026-12-14): one member in a building in town, others at the copper mines outside; the rival went for the one in town
    [SkippableFact]
    public void A_hunting_rival_goes_for_the_members_outside_town_not_the_one_in_it() => Run(_ =>
    {
        var modTag = typeof(Platoon).GetProperty("ModTag");
        if (modTag is null) throw new SkipException("can't run here: (modTag is null)");
        var town = W.Rec("town-t", FcsRecordType.Town, "Stack");
        town.Ints["type"] = 2;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
        var data = W.Data([town], [new TownPlacement("i-stack", "town-t", new Vector3(0, 150, 0), null)]);
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        var own = new Platoon { Id = world.Platoons.NextId(), Origin = default, Key = default, TemplateId = "rival-squad", Faction = W.Bandits, Position = new Vector2(50000, 0) };
        modTag.SetValue(own, "lw:rival:Hollin One-Arm");
        world.Platoons.Add(own);
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", Hunting, 50000, 0));
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));                  // in town, nearer the rival
        W.Spawn(world, "Moss", W.Player, new Vector3(-30000, 150, 0));             // at the mines outside
        world.RunTicks(301);
        Assert.Equal(new Vector2(-30000, 0), own.Point);
    });
}
