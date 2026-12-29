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
// Meitou with PopulationSystem.DraftSquad (our second Meitou PR, roadmap 2.130; in Meitou 0.57.0) the rival's wild squad becomes their own party,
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
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without DraftSquad");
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

    // 2.130: the squad is a party from the day the rival is made, so it is still theirs to send when its sector unloads before they set out.
    [SkippableFact]
    public void A_recovering_rivals_wild_squad_is_a_party_before_its_sector_unloads()
    {
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without DraftSquad");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        try
        {
            LwMod.Log = _ => { };
            LwMod.Settings.Rivals = true;
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            W.Spawn(world, "Leaf", W.Player, new Vector3(100000, 150, 100000));
            world.RunTicks(300);
            var squad = LoadedWildSquad(world, population)!;
            world.Characters.Cold(squad.Leader.Slot)!.Name = Rival;
            ulong actor = LastingActors.Grant(world, squad.Leader);
            var at = world.Characters.Next[squad.Leader.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24));
            world.RunTicks(602);
            Assert.True(squad.PlatoonId >= 0, "not taken while recovering");
            int id = squad.PlatoonId;

            world.Commands.Enqueue(new FocusCommand(Origin + new Vector3(100000, 0, 100000)) { Tick = world.Tick });
            world.RunTicks(600);
            Assert.True(LastingActors.Find(world, actor).IsNone, "never unloaded");
            var party = world.Platoons.Find(id);
            Assert.NotNull(party);
            Assert.StartsWith("lw:rival:", Pursuit.ReadTag(party));
            var from = party.Position;

            world.GameHours += 30;                                           // recovered: they set out from off screen
            world.RunTicks(3000);
            Assert.Same(party, world.Platoons.Find(id));
            Assert.True(Vector2.Distance(party.Position, from) > 200, $"never set out: {from} to {party.Position}");
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    // On the bench (2026-12-28): Vance's crew unloaded with its sector two game hours before the player was told of Vance, and only a rival the
    // player had been told of was asked for. Asked for at once now, as the fight ends, and again while the news waits.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_untold_rivals_wild_squad_is_a_party_at_once(bool fought)
    {
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without DraftSquad");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        var logged = new List<string>();
        try
        {
            LwMod.Log = l => { lock (logged) logged.Add(l); };
            LwMod.Settings.Rivals = true;
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            var squad = LoadUp(world, population, out var leaf);
            var who = squad.Leader;
            if (fought)
            {
                rivals.Hit(world, W.Hit(world, leaf, who), world.Characters.Cold(who.Slot)!, world.Characters.Cold(leaf.Slot), "Leaf", true);
                rivals.FightEnded(world, true);
                Assert.True(squad.PlatoonId >= 0, "not taken as the fight ended");
            }
            else
            {
                world.Characters.Cold(who.Slot)!.Name = Rival;
                LastingActors.Grant(world, who);
                world.GameHours = 1;                                                 // the fight was an hour ago: too early to be told
                var at = world.Characters.Next[who.Slot].Position;
                rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24, told: false));
                world.RunTicks(301);
                Assert.DoesNotContain(logged, l => l.Contains("is told"));
            }
            Assert.True(squad.PlatoonId >= 0, "not taken while the news waits");
            Assert.StartsWith("lw:rival:", Pursuit.ReadTag(world.Platoons.Find(squad.PlatoonId)!));
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    // On the bench (2026-12-28): Hollin's crew came from a save, where every wild squad has a party already, so it was used as it was and never
    // drafted: saved half way to the player, it was back where it set out once loaded, and Meitou could still clear it.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wild_squad_a_save_brought_back_is_drafted_too(bool told)
    {
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without DraftSquad");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        try
        {
            LwMod.Log = _ => { };
            LwMod.Settings.Rivals = true;
            var (first, wilds, _) = WildWorld(WildData());
            using var __ = first;
            var leader = LoadUp(first, wilds, out CharacterId _).Leader;
            ulong actor = LastingActors.Grant(first, leader);
            var save = Meitou.Simulation.Saving.SaveCapture.Capture(first, wilds.Data, new Meitou.Simulation.Saving.SaveClock(1, 13, 0));

            var (world, population, rivals) = WildWorld(WildData());
            using var ___ = world;
            Meitou.Simulation.Saving.SaveLoader.Load(world, save, population.Data);
            W.Spawn(world, "Leaf", W.Player, new Vector3(100000, 150, 100000));
            world.RunTicks(300);
            var who = LastingActors.Find(world, actor);
            var squad = world.Squads.Find(world.Characters.Cold(who.Slot)!.SquadId)!;
            var party = world.Platoons.Find(squad.PlatoonId)!;
            Assert.True(party.Wild && !WildTake.Drafted(party));
            world.Characters.Cold(who.Slot)!.Name = Rival;
            world.GameHours = 1;
            var at = world.Characters.Next[who.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24, told: told));
            world.RunTicks(602);

            Assert.Same(party, world.Platoons.Find(squad.PlatoonId));
            Assert.True(WildTake.Drafted(party), "used as it was, not drafted");
            Assert.StartsWith("lw:rival:", Pursuit.ReadTag(party));
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    // A party a mod drafted is never cleared by Meitou, so the crew of a rival who is dead or gone is let go by us, off screen only.
    [SkippableTheory]
    [InlineData("dead")]
    [InlineData("")]
    [InlineData("settled")]                                           // from a review of the code: the tag went, and nothing knew the party for ours
    public void A_drafted_squad_is_let_go_off_screen_once_its_rival_is_gone(string how)
    {
        if (!WildTake.Available || !LastingActors.Available) throw new SkipException("Meitou without DraftSquad");
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        try
        {
            LwMod.Log = _ => { };
            LwMod.Settings.Rivals = true;
            var (world, population, rivals) = WildWorld(WildData());
            using var _ = world;
            var squad = LoadUp(world, population, out CharacterId leaf);
            world.Characters.Cold(squad.Leader.Slot)!.Name = Rival;
            LastingActors.Grant(world, squad.Leader);
            var at = world.Characters.Next[squad.Leader.Slot].Position;
            rivals.Read(W.SavedRival(Rival, "watched your squad break their crew", 0, at.X, at.Z, next: world.GameHours + 24, told: false));
            world.RunTicks(301);
            int id = squad.PlatoonId;
            Assert.True(id >= 0);
            bool gone = how.Length > 0;
            if (how == "settled") { var r = Assert.Single(rivals.All); (r.Told, r.Phase, r.Escaping) = (true, RivalsSystem.Phase.Settled, true); }
            if (how == "dead") typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Dead")!.SetValue(world.Characters.Cold(squad.Leader.Slot)!.Medical, true);   // died before the news
            world.RunTicks(601);
            Assert.False(world.Platoons.Find(id) is null or { Dead: true }, "vanished in plain sight");

            world.Commands.Enqueue(new FocusCommand(Origin + new Vector3(100000, 0, 100000)) { Tick = world.Tick });
            world.RunTicks(1200);
            Assert.Equal(gone, world.Platoons.Find(id) is null or { Dead: true });
        }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    static Squad LoadUp(SimWorld world, PopulationSystem population, out CharacterId leaf)
    {
        leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(100000, 150, 100000));   // rivals wait for a squad in the world
        world.RunTicks(300);
        return LoadedWildSquad(world, population)!;
    }

    // Code sweep before dg: Meitou's call is made by reflection, and an exception other than TargetInvocationException (a released call shaped
    // differently from ours) reached the rivals' pass, which stops rivals for the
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
            WildTake.Bind((_, _, _) => throw new MissingMethodException("PopulationSystem", "DraftSquad"));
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
            Assert.Contains("DraftSquad threw", all);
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
            WildTake.Bind(null);   // as on a Meitou without DraftSquad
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
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; WildTake.Bind(null, real: true); }
    }
}
