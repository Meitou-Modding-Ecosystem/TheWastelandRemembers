using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Bounty crews made for real: the game's population system in a synthetic world (a race, a crewman, the crew's squad template, one town),
// so a crew is planned by the engine's SquadFactory and added as a platoon, as in play. The recipe follows MeitouClient's own population
// tests (SyntheticTown): records made in memory, no game files.
[Collection("settings")]
public class HuntersWorldTests
{
    const string Crew = "crew-t", Town = "Squin";

    // The default squad at (0, 0) starts outside the employer's town.
    static readonly Vector3 TownAt = new(5000, 150, 2000);

    static FcsReference Ref(string id, int v0 = 0, int v1 = 0, int v2 = 0) => new(id, v0, v1, v2);

    static readonly Vector3 OtherAt = new(-5000, 150, 2000);   // a second town, which hires no one

    internal static PopulationData Data(TownType townType = TownType.Town, TownType? other = null, string? townFaction = null)
    {
        var race = W.Rec("race-t", FcsRecordType.Race, "Testers");
        race.Ints["speed min skill"] = 70;
        race.Ints["speed max skill"] = 120;
        race.Floats["walk speed"] = 15;
        var man = W.Rec("man-t", FcsRecordType.Character, "Bounty hunter");
        man.References["race"] = [Ref("race-t", 100)];
        var crew = W.Rec(Crew, FcsRecordType.SquadTemplate, "Bounty crew");
        crew.References["leader"] = [Ref("man-t", 1)];
        crew.References["squad"] = [Ref("man-t", 3)];
        crew.References["faction"] = [Ref("60-t")];
        var town = W.Rec("town-t", FcsRecordType.Town, Town);
        town.Ints["type"] = (int)townType;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [Ref("60-t")];
        if (townFaction is not null)
        {
            town.References["faction"] = [Ref("62-t")];
            return W.Data([race, man, crew, town, W.Rec("62-t", FcsRecordType.Faction, townFaction)],
                [new TownPlacement("i-squin", "town-t", TownAt, null)]);
        }
        if (other is not { } otherType)
            return W.Data([race, man, crew, town], [new TownPlacement("i-squin", "town-t", TownAt, null)]);
        var second = W.Rec("town-o", FcsRecordType.Town, "Mongrel");
        second.Ints["type"] = (int)otherType;
        second.Floats["size radius"] = 300;
        second.Floats["town radius mult"] = 1;
        second.References["faction"] = [Ref("61-t")];
        return W.Data([race, man, crew, town, second, W.Rec("61-t", FcsRecordType.Faction, "Townsfolk")],
            [new TownPlacement("i-squin", "town-t", TownAt, null), new TownPlacement("i-mongrel", "town-o", OtherAt, null)]);
    }

    static (SimWorld World, HuntersSystem Hunters) World(PopulationData data)
    {
        var pop = new PopulationSystem(data);
        var hunters = new HuntersSystem(Crew, pop, data);
        var world = W.World(pop, hunters);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        return (world, hunters);
    }

    static List<Meitou.Simulation.Factions.Platoon> Crews(SimWorld world) =>
        world.Platoons.All.Where(p => p is not null && p.TemplateId == Crew).ToList()!;

    sealed class ShippedHelperContext() : AssemblyLoadContext("Shipped TWR helper")
    {
        protected override Assembly? Load(AssemblyName name) => null;
    }

    [SkippableFact]
    public void The_shipped_helper_can_place_a_manual_crew_on_this_client()
    {
        var helper = Environment.GetEnvironmentVariable("TWR_SHIPPED_HELPER_DLL");
        if (string.IsNullOrWhiteSpace(helper)) throw new SkipException("The release check always supplies the floor build.");

        var shipped = new ShippedHelperContext().LoadFromAssemblyPath(Path.GetFullPath(helper));
        var target = shipped.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>();
        Assert.Equal(".NETCoreApp,Version=v10.0", target?.FrameworkName);

        var data = Data();
        var pop = new PopulationSystem(data);
        using var world = W.World(pop);
        var make = shipped.GetType(typeof(Pursuit).FullName!, throwOnError: true)!
            .GetMethod(nameof(Pursuit.Make), BindingFlags.Static | BindingFlags.Public)!;
        var at = (TownAt.X, TownAt.Z);
        var towards = (TownAt.X + 250, TownAt.Z - 150);

        var placed = Assert.IsType<Platoon>(make.Invoke(null, [world, pop, data, Crew, "ship-test", at, towards]));
        Assert.Same(placed, Assert.Single(Crews(world)));
        Assert.Equal(0, placed.Origin);
        Assert.Equal(new Vector2(at.X, at.Z), placed.Position);
        Assert.Equal(new Vector2(towards.Item1, towards.Item2), placed.Point);
        Assert.True(placed.Persistent);
    }

    [Fact]
    public void Matching_no_crews_reuses_the_empty_result()
    {
        var (world, hunters) = World(Data());
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), TemplateId = "unrelated", Origin = 0, Key = 1 });
        var method = typeof(HuntersSystem).GetMethod("MatchCrews", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Same(Array.Empty<Platoon?>(), method.Invoke(hunters, [world, Array.Empty<Crew>()]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Disabled_town_heat_blocks_automatic_hunters_but_not_an_explicit_request(bool requested)
    {
        var data = Data();
        var pop = new PopulationSystem(data);
        var deeds = new LwDeedsSystem([], data);
        var hunters = new HuntersSystem(Crew, pop, data);
        var world = W.World(pop, deeds, hunters);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        bool wasHeat = LwMod.Settings.Heat;
        try
        {
            LwMod.Settings.Heat = false;
            world.RunTicks(2);
            var heat = LwDeeds.For(world)!.Heat;
            heat.AddCrime(Town, "Dust Bandits", 35);
            if (requested) Assert.True(hunters.Request(Town, "unpaid loan"));
            world.RunTicks(301);
            Assert.Equal(requested ? 1 : 0, Crews(world).Count);

            if (!requested)
            {
                Assert.True(heat.Here(Town) >= HunterRules.Hunted);
                LwMod.Settings.Heat = true;
                world.RunTicks(300);
                Assert.Single(Crews(world));
            }
        }
        finally { LwMod.Settings.Heat = wasHeat; }
    }

    [Fact]
    public void A_crew_asked_for_by_another_mod_is_made_by_the_engine_and_hunts()
    {
        var (world, hunters) = World(Data());
        Assert.True(hunters.Request(Town, "unpaid loan"));
        world.RunTicks(301);                                              // one pass (tick 200 of every 300)

        var crew = Assert.Single(Crews(world));
        Assert.True(crew.Persistent);
        Assert.Equal(Town, Assert.Single(hunters.Crews).Town);
        float far = Vector2.Distance(crew.Position, Vector2.Zero);
        Assert.InRange(far, HunterRules.StartMin * 0.9f, HunterRules.StartMax * 1.1f);   // out of sight, 2.5 to 3.5 km off
        Assert.False(hunters.Request(Town, "again"));                     // one crew from a town at a time
    }

    [Fact]
    public void An_employer_defers_dispatch_and_a_live_crew_waits_when_the_squad_returns()
    {
        var data = Data();
        var (world, hunters) = World(data);
        using var close = world;
        var leaf = W.Find(world, "Leaf");
        world.Characters.Place(leaf.Slot, TownAt, 0);
        Assert.True(hunters.Request(Town, "test sanctuary"));
        world.RunTicks(300);
        Assert.Empty(Crews(world));

        var outside = TownAt + Vector3.UnitX * 4000;
        world.Characters.Place(leaf.Slot, outside, 0);
        world.RunTicks(300);
        var crew = Assert.Single(Crews(world));
        var target = new Vector2(outside.X, outside.Z);
        Assert.Equal(target, crew.Point);

        world.Characters.Place(leaf.Slot, TownAt, 0);
        world.RunTicks(300);
        Assert.Same(crew, Assert.Single(Crews(world)));
        Assert.Contains("waiting outside town", hunters.Summary());
        var waiting = crew.Point ?? crew.Position; // a stand-in at its goal can clear the point before the next pass
        Assert.NotEqual(target, waiting);
        Assert.Equal(-1, data.TownAt(new Vector3(waiting.X, TownAt.Y, waiting.Y)));

        world.Characters.Place(leaf.Slot, outside, 0);
        world.RunTicks(300);
        Assert.Equal(target, crew.Point);
    }

    // Meitou report 2048's log (cd3): a Tower of Ninjas crew followed the squad into Mongrel and fought the town's people. A crew now waits
    // outside any inhabited town the squad is in, not only its employer's; a ruin is no shelter.
    [Theory]
    [InlineData(TownType.Town, true)]
    [InlineData(TownType.Ruins, false)]
    public void A_crew_waits_outside_a_town_that_did_not_hire_it(TownType otherType, bool waits)
    {
        var data = Data(other: otherType);
        var (world, hunters) = World(data);
        using var close = world;
        var leaf = W.Find(world, "Leaf");
        var outside = OtherAt + Vector3.UnitX * 4000;
        world.Characters.Place(leaf.Slot, outside, 0);
        Assert.True(hunters.Request(Town, "test other town"));
        world.RunTicks(300);
        var crew = Assert.Single(Crews(world));
        var target = new Vector2(outside.X, outside.Z);
        Assert.Equal(target, crew.Point);

        world.Characters.Place(leaf.Slot, OtherAt, 0);
        world.RunTicks(300);
        var at = crew.Point ?? crew.Position;
        if (waits)
        {
            Assert.Contains("waiting outside town", hunters.Summary());
            Assert.NotEqual(new Vector2(OtherAt.X, OtherAt.Z), at);
            Assert.Equal(-1, data.TownAt(new Vector3(at.X, OtherAt.Y, at.Y)));
        }
        else
        {
            Assert.DoesNotContain("waiting outside town", hunters.Summary());
            Assert.Equal(new Vector2(OtherAt.X, OtherAt.Z), at);
        }
    }

    // Bric3d (Discord, 2026-12-30): a Holy Nation rival came to wait outside Sho-Battai, and its samurai had the lot of them down or jailed
    [Theory]
    [InlineData(-100, false)]
    [InlineData(0, false)]
    [InlineData(-100, true)]                                                // whoever holds it now, not who the map gave it to (review 2026-12-31)
    public void A_crew_waits_well_clear_of_a_town_whose_own_attack_them(int standing, bool taken)
    {
        var data = Data(other: TownType.Village);
        if (taken)
            for (int i = 0; i < data.Sites.Count; i++)
                if (Vector3.Distance(data.Sites[i].Position, OtherAt) < 1) typeof(TownData).GetProperty("Faction")!.SetValue(data.Sites[i].Record, null);
        var (world, hunters) = World(data);
        using var close = world;
        data.Relations.Set(data.FactionIndex("61-t"), data.FactionIndex("60-t"), standing);
        var leaf = W.Find(world, "Leaf");
        world.Characters.Place(leaf.Slot, OtherAt + Vector3.UnitX * 4000, 0);
        Assert.True(hunters.Request(Town, "test hostile wait"));
        world.RunTicks(300);
        var crew = Assert.Single(Crews(world));
        world.Characters.Place(leaf.Slot, OtherAt, 0);
        world.RunTicks(300);
        Assert.Contains("waiting outside town", hunters.Summary());
        float off = Vector2.Distance(crew.Point ?? crew.Position, new Vector2(OtherAt.X, OtherAt.Z));
        if (standing < 0) Assert.True(off >= Pursuit.HostileTown + 600, $"waits {off:0} from a town that attacks them");
        else Assert.True(off < Pursuit.HostileTown, $"waits {off:0} from a town at peace with them");
    }

    // Roadmap 2.135 item 4: Dustlife's besieging bands sit 1000 from a place's centre (Supply Lines passes its sieges on). A village's wait
    // spot was about 340 past them, so a crew waiting outside a besieged village stood among the besiegers. It now waits clear of the ring.
    // Dustlife alone (0.9.1, without Supply Lines) says so itself.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_crew_waits_clear_of_a_siege_outside_a_besieged_village(bool besieged, bool dustlife)
    {
        try
        {
            var siege = new TownHardship(true, 1, 0, 1, null);
            SupplyLinesLink.Bind(node => besieged && !dustlife && node == "town:i-mongrel" ? siege : null);
            DustlifeLink.Bind(dustlife ? () => ["town:i-mongrel"] : null);
            var data = Data(other: TownType.Village);
            var (world, hunters) = World(data);
            using var close = world;
            var leaf = W.Find(world, "Leaf");
            world.Characters.Place(leaf.Slot, OtherAt + Vector3.UnitX * 4000, 0);
            Assert.True(hunters.Request(Town, "test siege wait"));
            world.RunTicks(300);
            var crew = Assert.Single(Crews(world));

            world.Characters.Place(leaf.Slot, OtherAt, 0);
            world.RunTicks(300);
            Assert.Contains("waiting outside town", hunters.Summary());
            var at = crew.Point ?? crew.Position;
            float off = Vector2.Distance(at, new Vector2(OtherAt.X, OtherAt.Z));
            if (besieged) Assert.True(off >= Pursuit.SiegeRing, $"waits {off:0} from a besieged village");
            else Assert.True(off < Pursuit.SiegeRing, $"waits {off:0} from a village at peace");
        }
        finally
        {
            DustlifeLink.Reset();
            SupplyLinesLink.Reset();
        }
    }

    // Meitou #3077's log (cz): a crew sent while the squad was in Fishing Village stood 7 km off for 13 game hours, "waiting outside town".
    // A crew far off now comes on to the town's edge and waits there, never inside.
    [Fact]
    public void A_crew_far_off_comes_to_the_edge_of_the_town_the_squad_is_in()
    {
        var data = Data(other: TownType.Town);
        var (world, hunters) = World(data);
        using var close = world;
        var leaf = W.Find(world, "Leaf");
        world.Characters.Place(leaf.Slot, OtherAt, 0);
        Assert.True(hunters.Request(Town, "test far wait"));
        world.RunTicks(301);
        var crew = Assert.Single(Crews(world));
        var town = new Vector2(OtherAt.X, OtherAt.Z);
        float start = Vector2.Distance(crew.Position, town);
        Assert.True(start > 5000f, $"crew started {start:0} m off");
        for (int pass = 0; pass < 40; pass++) world.RunTicks(300);
        Assert.Contains("waiting outside town", hunters.Summary());
        float end = Vector2.Distance(crew.Position, town);
        Assert.True(end < start - 4000f, $"crew went from {start:0} to {end:0} m off the town");
        Assert.Equal(-1, data.TownAt(new Vector3(crew.Position.X, OtherAt.Y, crew.Position.Y)));
    }

    // Meitou #3077's log (cz): with one member always in Fishing Village, a crew waited all day while the others came and went. Like rivals
    // (Bric3d, 2026-12-14), a crew goes for members outside any town and waits only while all of them are in one.
    [Fact]
    public void A_crew_hunts_a_member_outside_town_while_another_stays_in()
    {
        var data = Data(other: TownType.Town);
        var (world, hunters) = World(data);
        using var close = world;
        var leaf = W.Find(world, "Leaf");
        world.Characters.Place(leaf.Slot, OtherAt, 0);
        var outside = OtherAt + Vector3.UnitX * 4000;
        W.Spawn(world, "Moss", W.Player, outside);
        Assert.True(hunters.Request(Town, "test split squad"));
        world.RunTicks(301);
        var crew = Assert.Single(Crews(world));
        world.RunTicks(300);
        Assert.DoesNotContain("waiting outside town", hunters.Summary());
        Assert.Equal(new Vector2(outside.X, outside.Z), crew.Point);
    }

    // a player on Discord (2026-12-08): "fish isle send mercenaries after me"; another mod's request is refused for such a town too
    [Theory]
    [InlineData("Fishmen", false)]
    [InlineData("Cannibals", false)]
    [InlineData("Painted Tribe", false)]
    [InlineData("Blood Butcher Tribe", false)]
    [InlineData("Shek Kingdom", true)]
    public void Fishmen_and_cannibals_hire_no_bounty_crews(string faction, bool hires)
    {
        var (world, hunters) = World(Data(townFaction: faction));
        using var running = world;
        LwDeeds.For(world)?.Heat.AddBlood(Town, faction, 30);
        hunters.Request(Town, "test");
        world.RunTicks(301);
        Assert.Equal(hires, hunters.Crews.Count > 0);
        Assert.Equal(hires, Crews(world).Count > 0);
        if (!hires)
        {
            var heat = new HeatMap();
            heat.AddBlood(Town, faction, 30);
            Assert.Equal(0, heat.Here(Town));
        }
    }

    [Fact]
    public void An_explicit_hunter_request_from_a_ruin_does_not_dispatch()
    {
        var (world, hunters) = World(Data(TownType.Ruins));
        using var running = world;
        hunters.Request(Town, "test ruin");
        world.RunTicks(301);
        Assert.Empty(hunters.Crews);
        Assert.Empty(Crews(world));
    }

    [Fact]
    public void Nearest_player_keeps_the_first_equal_distance()
    {
        List<(float X, float Z)> players = [(110, 190), (101, 200), (99, 200), (100, 205)];
        Assert.Equal(players[1], Pursuit.Nearest(players, 100, 200));
        players.Reverse();
        Assert.Equal((99f, 200f), Pursuit.Nearest(players, 100, 200));
        Assert.Throws<InvalidOperationException>(() => Pursuit.Nearest([], 100, 200));
    }

    [Fact]
    public void A_crew_pulled_the_wrong_way_off_screen_still_closes_in()
    {
        // seen in play (build au): crews off screen drifted away from a squad that waited two game hours. Here something moves the stand-in
        // 40 m away from the squad before every pass, as the engine's own travel did; the crew must still get nearer.
        var (world, hunters) = World(Data());
        Assert.True(hunters.Request(Town, "test"));
        world.RunTicks(301);
        var crew = Assert.Single(Crews(world));
        Assert.Equal(Meitou.Simulation.Factions.PlatoonState.Unloaded, crew.State);
        float start = Vector2.Distance(crew.Position, Vector2.Zero);
        for (int pass = 0; pass < 20; pass++)
        {
            crew.Position += Vector2.Normalize(crew.Position) * 400f;   // dragged away from the squad (at 0, 0)
            world.RunTicks(300);
        }
        float end = Vector2.Distance(crew.Position, Vector2.Zero);
        Assert.True(end < start - 3000f, $"crew went from {start:0} to {end:0}");   // 20 passes at walking pace: about 5000 nearer
    }

    [Fact]
    public void A_crew_killed_this_session_is_beaten_and_not_placed_again()
    {
        var (world, hunters) = World(Data());
        hunters.Request(Town, "unpaid loan");
        world.RunTicks(301);
        Assert.Single(Crews(world)).Dead = true;                         // the engine declares a squad dead when every member is
        world.RunTicks(300);
        Assert.Empty(hunters.Crews);
        Assert.Single(Crews(world));                                      // still the one dead platoon: no new crew made
    }

    // Meitou 0.22.2+ tells why a squad left the world. A crew the engine took out (here: removed for no fight) was not beaten by the squad:
    // it is placed again and hunts on. Before, every vanished crew was "finished", and the player was told so. Older clients keep that rule.
    [Fact]
    public void A_crew_the_engine_took_out_is_placed_again_not_counted_as_beaten()
    {
        var data = Data();
        var pop = new PopulationSystem(data);
        var hunters = new HuntersSystem(Crew, pop, data);
        var watch = PlatoonFates.BuildWatch();
        Assert.Equal(PlatoonFates.Available, watch is not null);
        var world = watch is null ? W.World(pop, hunters) : W.World(pop, hunters, (Meitou.Simulation.ITickSystem)Activator.CreateInstance(watch)!);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        hunters.Request(Town, "unpaid loan");
        world.RunTicks(301);
        var first = Assert.Single(Crews(world));
        if (typeof(Platoon).GetProperty("ModTags") is not null)
            typeof(Platoon).GetProperty("ModTag")!.SetValue(first, "other-mod:shared");
        Assert.True(world.Platoons.Remove(first.Id));                    // gone, for no fight of the squad's
        world.RunTicks(600);                                              // two passes: the engine's word comes after the first
        if (watch is null) { Assert.Empty(hunters.Crews); return; }      // an older client: counted as beaten, as before
        Assert.Single(hunters.Crews);
        Assert.NotEqual(first.Id, Assert.Single(Crews(world)).Id);       // placed again
    }

    [Fact]
    public void A_crew_killed_just_before_a_save_stays_dead_after_the_load()
    {
        // Meitou #860 (v0.20.2-nightly.20261117): squads of NPCs the player killed are saved, declared dead. A crew killed in the seconds
        // between its last pass and a save is still on our list, and is now in the save as a dead platoon: it must count as beaten,
        // not be placed again as if it had never loaded.
        var data = Data();
        var (world, hunters) = World(data);
        hunters.Request(Town, "unpaid loan");
        world.RunTicks(301);
        Assert.Single(Crews(world)).Dead = true;
        var saved = new MemoryStream();
        hunters.Write(saved);
        saved.Position = 0;

        var pop = new PopulationSystem(data);
        var loaded = new HuntersSystem(Crew, pop, data);
        loaded.Read(saved);
        var world2 = W.World(pop, loaded);
        W.Spawn(world2, "Leaf", W.Player, new Vector3(0, 150, 0));
        var dead = Crews(world).Single();
        var restored = new Platoon
        {
            Id = world2.Platoons.NextId(), Origin = dead.Origin, TemplateId = Crew, Faction = dead.Faction,
            Key = dead.Key, Size = dead.Size, Position = dead.Position, Dead = true,
        };
        if (typeof(Platoon).GetProperty("ModTag") is { } tag) tag.SetValue(restored, tag.GetValue(dead));
        world2.Platoons.Add(restored);
        world2.RunTicks(301);
        Assert.Empty(loaded.Crews);
        Assert.Single(Crews(world2));                                     // nothing placed again beside the dead one
    }

    /// <summary>A crew sent and saved before it ever loaded: missing from the reloaded world, as in play (Meitou saves a squad once it loads).</summary>
    static (SimWorld World, HuntersSystem Hunters) Reloaded()
    {
        var data = Data();
        var (world, hunters) = World(data);
        hunters.Request(Town, "test");
        world.RunTicks(301);
        Assert.Single(Crews(world));
        var saved = new MemoryStream();
        hunters.Write(saved);
        saved.Position = 0;
        var pop = new PopulationSystem(data);
        var loaded = new HuntersSystem(Crew, pop, data);
        loaded.Read(saved);
        var world2 = W.World(pop, loaded);
        world2.GameHours = world.GameHours;                               // a save brings its clock back
        W.Spawn(world2, "Leaf", W.Player, new Vector3(0, 150, 0));
        return (world2, loaded);
    }

    [Fact]
    public void Told_a_save_has_loaded_a_crew_the_save_left_out_is_placed_on_the_first_tick()
    {
        var (world, _) = Reloaded();                                      // control: no signal, nothing until the next pass (tick 200)
        world.RunTicks(30);
        Assert.Empty(Crews(world));

        var (world2, _) = Reloaded();
        WorldReady.Ready(world2, true);                                   // the engine's IWorldReady.Ready(world, fromSave: true)
        world2.RunTicks(30);
        Assert.Single(Crews(world2));
        world2.RunTicks(400);                                             // and the usual pass doesn't place a second one
        Assert.Single(Crews(world2));
    }

    [SkippableFact]
    public void The_emitted_system_forwards_the_engines_world_ready()
    {
        var observer = WorldReady.Find();
        if (observer is null) throw new SkipException("Meitou before 0.21");
        var type = ObserverEmit.Build(observer, "Ready", typeof(WorldReady).GetMethod(nameof(WorldReady.Ready))!, "WorldReadySystem");
        Assert.NotNull(type);
        var (world, _) = Reloaded();
        observer.GetMethod("Ready")!.Invoke(Activator.CreateInstance(type!), [world, true]);
        world.RunTicks(30);
        Assert.Single(Crews(world));
    }

    [Fact]
    public void Two_crews_after_a_load_each_find_their_own_platoon()
    {
        // from a review of the code: crews share one template and were matched one at a time to the nearest platoon, so a crew whose platoon
        // was missing (never loaded, not saved) could take the other crew's, and that crew was placed again beside its own
        var data = Data();
        var (world, hunters) = World(data);
        hunters.Request(Town, "test");
        world.RunTicks(301);
        var survivor = Assert.Single(Crews(world));                       // Squin's crew, saved by the engine
        var sent = Assert.Single(hunters.Crews).SentHours;
        var far = survivor.Position + new Vector2(0, 40000);              // Stack's crew, last seen 4 km further off, never loaded

        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(1); w.Write(2);
        w.Write("Stack"); w.Write(sent); w.Write(far.X); w.Write(far.Y);  // first in the list: it used to grab Squin's platoon
        w.Write(Town); w.Write(sent); w.Write(survivor.Position.X); w.Write(survivor.Position.Y);
        w.Write(0);
        w.Flush(); ms.Position = 0;

        var pop = new PopulationSystem(data);
        var loaded = new HuntersSystem(Crew, pop, data);
        loaded.Read(ms);
        var world2 = W.World(pop, loaded);
        world2.GameHours = world.GameHours;
        W.Spawn(world2, "Leaf", W.Player, new Vector3(0, 150, 0));
        world2.Platoons.Add(new Meitou.Simulation.Factions.Platoon
        {
            Id = world2.Platoons.NextId(), Origin = survivor.Origin, TemplateId = Crew, Faction = survivor.Faction, Key = survivor.Key, Size = survivor.Size,
            Position = survivor.Position,
        });
        world2.RunTicks(301);
        var crews = Crews(world2);
        Assert.Equal(2, crews.Count);
        Assert.Contains(crews, p => Vector2.Distance(p.Position, far) < 3000);            // Stack's placed again where it was
        Assert.Single(crews, p => Vector2.Distance(p.Position, survivor.Position) < 3000);  // and Squin's not doubled
    }

    [SkippableFact]
    public void A_native_crew_survives_an_engine_save_before_it_first_loads()
    {
        if (typeof(Platoon).GetProperty("ModSpawned") is not { } native ||
            !typeof(PopulationSystem).GetMethods().Any(m => m.Name == "SpawnPlatoon" && m.GetParameters().Length == 9)) throw new SkipException("can't run here: !typeof(PopulationSystem).GetMethods().Any(m => m.Name == 'SpawnPlatoon' && m.GetParameters().Length == 9))");
        string? physics = Environment.GetEnvironmentVariable("TWR_TEST_MEITOU_PHYSICS");
        if (string.IsNullOrWhiteSpace(physics)) throw new SkipException("Like the escort save test, this requires a full release DLL directory.");

        foreach (string name in new[] { "BepuUtilities", "BepuPhysics" })
            if (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
                System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(physics, name + ".dll"));

        var data = Data();
        var (before, hunters) = World(data);
        using var first = before;
        Assert.True(hunters.Request(Town, "test native pursuit"));
        before.RunTicks(301);
        var crew = Assert.Single(Crews(before));
        Assert.Equal(PlatoonState.Unloaded, crew.State);
        Assert.Null(crew.Stored);
        var save = Meitou.Simulation.Saving.SaveCapture.Capture(before, data, new Meitou.Simulation.Saving.SaveClock(1, 13, 0));

        using var state = new MemoryStream();
        hunters.Write(state);
        state.Position = 0;
        var nextPopulation = new PopulationSystem(data) { KeepRoamers = false };
        var loaded = new HuntersSystem(Crew, nextPopulation, data);
        using var next = W.World(nextPopulation, loaded);
        Meitou.Simulation.Saving.SaveLoader.Load(next, save, data);
        W.Spawn(next, "Leaf", W.Player, new Vector3(0, 150, 0)); // The fixture player was never in a saved squad.
        next.GameHours = before.GameHours;
        loaded.Read(state);
        var restored = Assert.Single(Crews(next));
        Assert.Equal(crew.Key, restored.Key);
        Assert.Equal(Pursuit.ReadTag(crew), Pursuit.ReadTag(restored));
        Assert.True((bool)native.GetValue(restored)!);

        var at = restored.Position;
        next.RunTicks(301);
        Assert.Same(restored, Assert.Single(Crews(next)));
        Assert.Single(loaded.Crews);
        Assert.NotNull(restored.Point);
        Assert.True(Vector2.Distance(restored.Position, Vector2.Zero) < Vector2.Distance(at, Vector2.Zero));
    }

    [SkippableFact]
    public void An_expired_crew_releases_its_native_keep_flag()
    {
        if (typeof(Platoon).GetProperty("ModSpawned") is not { } native ||
            !typeof(PopulationSystem).GetMethods().Any(m => m.Name == "SpawnPlatoon" && m.GetParameters().Length == 9)) throw new SkipException("can't run here: !typeof(PopulationSystem).GetMethods().Any(m => m.Name == 'SpawnPlatoon' && m.GetParameters().Length == 9))");
        var (world, hunters) = World(Data());
        using var first = world;
        Assert.True(hunters.Request(Town, "test native pursuit"));
        world.RunTicks(301);
        var crew = Assert.Single(Crews(world));
        Assert.True((bool)native.GetValue(crew)!);
        world.GameHours += HunterRules.GiveUpAfter + 1;

        world.RunTicks(200); // Stop just after the release pass at tick 500, before ordinary engine patrol resumes.

        Assert.Empty(hunters.Crews);
        Assert.False((bool)native.GetValue(crew)!);
        Assert.False(crew.Persistent);
        Assert.Null(crew.Point);
    }

    [SkippableFact]
    public void A_crew_load_finds_the_namespaced_party_after_the_shared_tag_changes()
    {
        var tags = typeof(Platoon).GetProperty("ModTags");
        var legacy = typeof(Platoon).GetProperty("ModTag");
        if (tags is null || legacy is null) throw new SkipException("can't run here: tags is null || legacy is null");
        var data = Data();
        var (first, hunters) = World(data);
        using var firstWorld = first;
        Assert.True(hunters.Request(Town, "test"));
        first.RunTicks(301);
        var original = Assert.Single(Crews(first));
        var tag = Assert.IsType<string>(legacy.GetValue(original));
        Assert.Equal(tag, ((IDictionary<string, string>)tags.GetValue(original)!)["LivingWastelandMeitou"]);

        using var save = new MemoryStream();
        hunters.Write(save);
        save.Position = 0;
        var (next, loaded) = World(data);
        using var nextWorld = next;
        next.GameHours = first.GameHours;
        loaded.Read(save);
        var restored = new Platoon { Id = next.Platoons.NextId(), Origin = original.Origin, TemplateId = Crew,
            Faction = original.Faction, Key = original.Key, Size = original.Size, Position = original.Position };
        var entries = (IDictionary<string, string>)tags.GetValue(restored)!;
        entries["LivingWastelandMeitou"] = tag;
        entries["OtherMod"] = "traveller";
        legacy.SetValue(restored, "other-mod:shared");
        next.Platoons.Add(restored);

        next.RunTicks(301);

        Assert.Same(restored, Assert.Single(Crews(next)));
        Assert.Single(loaded.Crews);
        Assert.Equal("traveller", entries["OtherMod"]);
        Assert.Equal("other-mod:shared", legacy.GetValue(restored));
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_saved_crew_is_not_confused_with_a_different_towns_missing_crew(bool survivorDied)
    {
        var tag = typeof(Platoon).GetProperty("ModTag");
        if (tag is null) throw new SkipException("Without tags, old saves continue to use the checked proximity fallback.");
        var data = Data();
        var (first, hunters) = World(data);
        hunters.Request(Town, "first test crew");
        first.RunTicks(301);
        var actualSquin = Assert.Single(Crews(first));
        hunters.Request("Stack", "second test crew");
        first.RunTicks(300);
        Assert.Equal(2, hunters.Crews.Count);
        var stack = hunters.Crews.Single(c => c.Town == "Stack");

        using var save = new MemoryStream();
        hunters.Write(save);
        save.Position = 0;
        var (next, loaded) = World(data);
        next.GameHours = first.GameHours;
        loaded.Read(save);
        // The only surviving engine record belongs to Squin even though it is now at Stack's last point.
        var restoredSquin = new Platoon { Id = next.Platoons.NextId(), Origin = actualSquin.Origin, TemplateId = Crew,
            Faction = actualSquin.Faction, Key = actualSquin.Key, Size = actualSquin.Size,
            Position = new Vector2(stack.X, stack.Z), Dead = survivorDied };
        tag.SetValue(restoredSquin, tag.GetValue(actualSquin));
        var originalTag = tag.GetValue(restoredSquin);
        next.Platoons.Add(restoredSquin);
        next.RunTicks(301);

        if (survivorDied)
            Assert.DoesNotContain(loaded.Crews, c => c.Town == Town);
        else
        {
            var row = Assert.Single(loaded.Crews, c => c.Town == Town);
            Assert.InRange(Vector2.Distance(restoredSquin.Position, new Vector2(row.X, row.Z)), 0, 150);
        }
        Assert.Contains(loaded.Crews, c => c.Town == "Stack");
        Assert.Equal(originalTag, tag.GetValue(restoredSquin));
        Assert.Single(Crews(next), p => p.Id != restoredSquin.Id);
    }
}
