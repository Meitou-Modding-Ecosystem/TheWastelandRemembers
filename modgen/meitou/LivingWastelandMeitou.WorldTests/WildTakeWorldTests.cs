using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Merrow the Unbowed (2026-12-20): a rival from a squad of the wilds had no party of their own, so off screen nothing could send them. On a
// Meitou with PopulationSystem.TakeWildSquad (proposed in MeitouClient #3267, closed; in no Meitou yet) the rival's wild squad becomes their own party,
// tagged and sent like any other. Runs only where Meitou has the call; members the 0.17.3 floor lacks are set by reflection.
[Collection("settings")]
public sealed class WildTakeWorldTests
{
    const int Hunting = 1;
    const string Rival = "Merrow the Unbowed";
    static readonly Vector3 Origin = new(0, 150, 0);   // the corner of four zones: every sector round it loads

    static FcsReference Ref(string id, int a = 0) => new(id, a, 0, 0);

    /// <summary>A wild biome over the four zones round <see cref="Origin"/> whose homeless squads are Dust Bandits, and a town far off.</summary>
    internal static PopulationData WildData()
    {
        var race = W.Rec("race-t", FcsRecordType.Race, "Testers");
        race.Floats["walk speed"] = 15;
        var man = W.Rec("man-t", FcsRecordType.Character, "Wanderer");
        man.References["race"] = [Ref("race-t", 100)];
        var crew = W.Rec("wild-t", FcsRecordType.SquadTemplate, "Wanderers");
        crew.References["leader"] = [Ref("man-t", 1)];
        crew.References["squad"] = [Ref("man-t", 2)];
        crew.References["faction"] = [Ref("60-t")];
        var town = W.Rec("town-t", FcsRecordType.Town, "Far Town");
        town.Ints["type"] = (int)TownType.Town;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [Ref("61-t")];
        var group = W.Rec("50-t", FcsRecordType.BiomeGroup, "Wilds");
        group.Ints["index"] = 0x123456;
        group.Ints["num nests"] = 0;
        group.Floats["homeless spawn amount"] = 1.5f;
        group.References["homeless spawns"] = [Ref("wild-t", 30)];
        var file = new FcsFile();
        file.Records.AddRange([W.Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), W.Rec("60-t", FcsRecordType.Faction, "Dust Bandits"),
            W.Rec("61-t", FcsRecordType.Faction, "Townsfolk"), race, man, crew, town, group]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        var cells = new int[WeatherAreas.Cells * WeatherAreas.Cells];
        Array.Fill(cells, -1);
        for (int z = 31; z <= 32; z++)
            for (int x = 31; x <= 32; x++) cells[z * WeatherAreas.Cells + x] = 0;
        return PopulationData.Create(db, [new TownPlacement("i-far", "town-t", new Vector3(60000, 150, 60000), null)],
            biomes: new BiomeMap(BiomeGroupData.LoadAll(db), cells));
    }

    static void Set(object target, string name, object value) => target.GetType().GetProperty(name)?.SetValue(target, value);

    /// <summary>A world with the population and movement systems over <see cref="WildData"/>, and the rivals system on top.</summary>
    internal static (SimWorld World, PopulationSystem Population, RivalsSystem Rivals) WildWorld(PopulationData data, params ITickSystem[] extra)
    {
        var walk = new OpenGroundWalkability((_, _) => 150);
        var settings = new PopulationSettings();
        Set(settings, "CheckEveryTicks", 15);
        Set(settings, "UnloadGraceSeconds", 2f);
        var options = new StandardSystemOptions { Parts = StandardParts.Population | StandardParts.Movement, Population = settings };
        Set(options, "SynchronousPaths", true);
        var set = StandardSystems.Build(data, walk, options);
        var rivals = new RivalsSystem(data) { Population = set.Population };
        var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 4 }, walk,
            [.. set.Systems, rivals, .. extra]);
        world.Player.Faction = W.Player;
        world.Commands.Enqueue(new FocusCommand(Origin) { Tick = 0 });
        return (world, set.Population!, rivals);
    }

    /// <summary>A Dust Bandit squad filed in a loaded sector of the wilds (read by reflection: <c>WildSites</c> came after the floor).</summary>
    internal static Squad? LoadedWildSquad(SimWorld world, PopulationSystem population)
    {
        if (typeof(PopulationSystem).GetProperty("WildSites")?.GetValue(population) is not System.Collections.IEnumerable sites) return null;
        foreach (var site in sites)
        {
            int index = (int)site.GetType().GetProperty("Index")!.GetValue(site)!;
            if (population.WildStatusOf(index) != SiteStatus.Loaded) continue;
            foreach (int id in population.WildSquadsOf(index))
                if (world.Squads.Find(id) is { Members.Count: > 0, Faction: W.Bandits } squad) return squad;
        }
        return null;
    }

    [SkippableFact]
    public void A_rival_in_a_squad_of_the_wilds_gets_that_squad_as_their_own_party()
    {
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without TakeWildSquad");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        var logged = new List<string>();
        try
        {
            LwMod.Log = l => { lock (logged) logged.Add(l); };
            LwMod.Settings.Rivals = true;
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            W.Spawn(world, "Leaf", W.Player, Origin + new Vector3(2000, 0, 0));
            world.RunTicks(300);
            var squad = LoadedWildSquad(world, population);
            Assert.NotNull(squad);
            Assert.True(squad.PlatoonId < 0);
            world.Characters.Cold(squad.Leader.Slot)!.Name = Rival;
            LastingActors.Grant(world, squad.Leader);
            var at = world.Characters.Next[squad.Leader.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "lost an arm to your squad", Hunting, at.X, at.Z));

            world.RunTicks(602);

            Assert.True(squad.PlatoonId >= 0, "the wild squad was not taken into a party: " + string.Join(" / ", logged.Where(l => l.Contains("rival"))));
            var party = world.Platoons.Find(squad.PlatoonId);
            Assert.NotNull(party);
            Assert.StartsWith("lw:rival:", Pursuit.ReadTag(party));
            Assert.True(party.Persistent);
            Assert.DoesNotContain(squad.Id, population.WildSquadsOf(0).Concat(population.WildSquadsOf(1)).Concat(population.WildSquadsOf(2)).Concat(population.WildSquadsOf(3)));
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    // Code sweep before dg: the take builds Meitou's LastingId by reflection, and an exception other than TargetInvocationException (a
    // released TakeWildSquad or LastingId shaped differently from the owner's branch) reached the rivals' pass, which stops rivals for the
    // session. Whatever the call throws now turns only the take off.
    [SkippableFact]
    public void A_take_that_throws_turns_itself_off_and_rivals_keep_running()
    {
        if (!LastingActors.Available) throw new SkipException("the floor has no lasting ids: nothing to take");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        var logged = new List<string>();
        try
        {
            LwMod.Log = l => { lock (logged) logged.Add(l); };
            LwMod.Settings.Rivals = true;
            WildTake.Bind((_, _, _, _) => throw new MissingMethodException("LastingId", ".ctor"));
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            W.Spawn(world, "Leaf", W.Player, Origin + new Vector3(2000, 0, 0));
            world.RunTicks(300);
            var squad = LoadedWildSquad(world, population);
            Assert.NotNull(squad);
            world.Characters.Cold(squad.Leader.Slot)!.Name = Rival;
            LastingActors.Grant(world, squad.Leader);
            var at = world.Characters.Next[squad.Leader.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "lost an arm to your squad", Hunting, at.X, at.Z));

            world.RunTicks(1202);

            string all = string.Join(" / ", logged.Where(l => l.Contains("rival")));
            Assert.Contains("TakeWildSquad threw", all);
            Assert.DoesNotContain("rivals: stopped after an error", all);
            Assert.False(WildTake.Available);
            Assert.Contains(Rival, rivals.Summary());
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; WildTake.Bind(null, real: true); }
    }

    // Meitou #3428 and #3408 (2026-12-22): Kell, Edda and Arlo recovered while an unloaded sector of the wilds kept their squad, and half a
    // day later each was "never seen again". The sector still had them. Fails on dh's code (lost).
    [SkippableFact]
    public void A_rival_whose_squad_an_unloaded_sector_keeps_is_not_written_off()
    {
        if (!LastingActors.Available) throw new SkipException("read by the lasting id");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        var logged = new List<string>();
        try
        {
            LwMod.Log = l => { lock (logged) logged.Add(l); };
            LwMod.Settings.Rivals = true;
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            W.Spawn(world, "Leaf", W.Player, new Vector3(100000, 150, 100000));   // rivals wait for a squad in the world
            world.RunTicks(300);
            var squad = LoadedWildSquad(world, population);
            Assert.NotNull(squad);
            var cold = world.Characters.Cold(squad.Leader.Slot)!;
            cold.Name = Rival;
            ulong actor = LastingActors.Grant(world, squad.Leader);
            var at = world.Characters.Next[squad.Leader.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24));
            world.RunTicks(301);                                             // seen in the world: bound to this character
            Assert.False(WildTake.Keeps(population, c => LastingActors.Of(c) == actor));

            world.Commands.Enqueue(new FocusCommand(Origin + new Vector3(100000, 0, 100000)) { Tick = world.Tick });
            world.RunTicks(600);
            Assert.True(LastingActors.Find(world, actor).IsNone, "the sector never unloaded");
            Assert.True(WildTake.Keeps(population, c => LastingActors.Of(c) == actor), "the sector does not keep them");
            Assert.False(WildTake.Keeps(population, c => c.Name == "Nobody"));

            world.GameHours += 30;
            world.RunTicks(301);
            world.GameHours += 13;
            world.RunTicks(301);
            Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
            Assert.Contains(logged, l => l.Contains("their squad is kept by an unloaded sector of the wilds"));

            // back where they were: the sector makes the same people again, and the hunt starts
            world.Commands.Enqueue(new FocusCommand(Origin) { Tick = world.Tick });
            world.RunTicks(601);
            Assert.False(LastingActors.Find(world, actor).IsNone, "the sector did not bring them back");
            Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);

            // one the squad never goes back to does not hold a slot for ever
            rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24));
            world.Commands.Enqueue(new FocusCommand(Origin + new Vector3(100000, 0, 100000)) { Tick = world.Tick });
            world.RunTicks(600);
            world.GameHours += 25;
            world.RunTicks(301);
            world.GameHours += RivalsSystem.WildWait + 13;
            world.RunTicks(301);
            Assert.Contains(logged, l => l.Contains("no longer knows them: lost"));
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }
}
