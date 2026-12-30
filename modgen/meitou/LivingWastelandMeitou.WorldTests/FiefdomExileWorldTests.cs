using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using LivingWasteland.MeitouMod;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Someone exiled from the player's Fiefdom town comes back with a grudge and men in tow (Jame, roadmap 2.165). The dismissal is the engine's own
// DismissCommand, which is what Fiefdom's exile runs.
[Collection("settings")]
public sealed class FiefdomExileWorldTests
{
    const string Dust = "200-gamedata.base", Tech = "1233-gamedata.base", DustSquad = "1302-gamedata.base", NinjaSquad = "1309-gamedata.base";
    static readonly Vector3 Home = new(0, 150, 0);

    static FcsReference Ref(string id, int a = 0) => new(id, a, 0, 0);

    internal static PopulationData Data(string roams = NinjaSquad, bool named = false)
    {
        var race = W.Rec("race-t", FcsRecordType.Race, "Testers");
        race.Floats["walk speed"] = 15;
        var man = W.Rec("man-t", FcsRecordType.Character, "Bandit");
        man.References["race"] = [Ref("race-t", 100)];
        man.Bools["named"] = named;
        FcsRecord Squad(string id, string name, string faction, int size)
        {
            var squad = W.Rec(id, FcsRecordType.SquadTemplate, name);
            squad.References["leader"] = [Ref("man-t", 1)];
            squad.References["squad"] = [Ref("man-t", size)];
            squad.References["faction"] = [Ref(faction)];
            return squad;
        }
        var town = W.Rec("town-t", FcsRecordType.Town, "Far Town");
        town.Ints["type"] = (int)TownType.Town;
        town.Floats["size radius"] = 300;
        town.Floats["town radius mult"] = 1;
        town.References["faction"] = [Ref("61-t")];
        var group = W.Rec("50-t", FcsRecordType.BiomeGroup, "Wilds");
        group.Ints["index"] = 0x123456;
        group.Ints["num nests"] = 0;
        group.Floats["homeless spawn amount"] = 0;
        group.References["homeless spawns"] = [Ref(roams, 30), Ref("reaver-t", 5000)];
        var file = new FcsFile();
        file.Records.AddRange([W.Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), W.Rec(Tech, FcsRecordType.Faction, "Tech Hunters"),
            W.Rec(Dust, FcsRecordType.Faction, "Dust Bandits"), W.Rec("1085-gamedata.base", FcsRecordType.Faction, "Sand ninjas"),
            W.Rec("61-t", FcsRecordType.Faction, "Townsfolk"), W.Rec("5006-squad.mod", FcsRecordType.SquadTemplate, "Wandering Squad"),
            Squad(DustSquad, "Dust Bandit squad", Dust, 20), Squad(NinjaSquad, "Sand ninja cell", "1085-gamedata.base", 20), Squad("reaver-t", "Townsfolk", "61-t", 3),
            race, man, town, group]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        var cells = new int[WeatherAreas.Cells * WeatherAreas.Cells];
        Array.Fill(cells, -1);
        for (int z = 30; z <= 33; z++)
            for (int x = 30; x <= 33; x++) cells[z * WeatherAreas.Cells + x] = 0;
        return PopulationData.Create(db, [new TownPlacement("i-far", "town-t", new Vector3(60000, 150, 60000), null)],
            biomes: new BiomeMap(BiomeGroupData.LoadAll(db), cells));
    }

    internal sealed class Fixture : IDisposable
    {
        readonly bool on = LwMod.Settings.Rivals;
        readonly Action<string> log = LwMod.Log;
        public readonly List<string> Logged = [];
        public readonly PopulationData Data;
        public readonly SimWorld World;
        public readonly RivalsSystem Rivals;
        public readonly CharacterId Exile;
        public readonly ulong Actor;

        /// <summary>A world where the engine has just dismissed "Tessa" from the player's faction.</summary>
        public Fixture(PopulationData? data = null, string name = "Tessa")
        {
            if (!LastingActors.Available || !Pursuit.HasTags || typeof(SimWorld).Assembly.GetName().Version < new Version(0, 27))
                throw new SkipException("Fiefdom needs Meitou 0.27");
            LwMod.Log = l => { lock (Logged) Logged.Add(l); };
            LwMod.Settings.Rivals = true;
            Data = data ?? FiefdomExileWorldTests.Data();
            var walk = new OpenGroundWalkability((_, _) => 150);
            var options = new StandardSystemOptions { Parts = StandardParts.Population | StandardParts.Movement | StandardParts.Player, Population = new PopulationSettings() };
            typeof(StandardSystemOptions).GetProperty("SynchronousPaths")?.SetValue(options, true);
            var set = StandardSystems.Build(Data, walk, options);
            Rivals = new RivalsSystem(Data) { Population = set.Population };
            World = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 4 }, walk, [.. set.Systems, Rivals]);
            World.Player.Faction = Data.FactionIndex("204-gamedata.base");
            World.Commands.Enqueue(new FocusCommand(Home) { Tick = 0 });
            var squad = new Squad { Id = World.Squads.NextId(), TemplateId = "", Name = "Squad", Faction = World.Player.Faction, Position = Home };
            World.Squads.Add(squad);
            CharacterId Add(string who, Vector3 at)
            {
                var id = W.Spawn(World, who, W.Player, at, squad: squad.Id);
                World.Characters.Cold(id.Slot)!.Faction = World.Player.Faction;
                typeof(CharacterCold).GetProperty(nameof(CharacterCold.RecordId))!.SetValue(World.Characters.Cold(id.Slot), "man-t");
                squad.Members.Add(id);
                if (squad.Leader.IsNone) squad.Leader = id;
                return id;
            }
            Add("Leaf", Home + new Vector3(20000, 0, 0));
            Exile = Add(name, Home);
            World.RunTicks(61);
            Actor = LastingActors.Grant(World, Exile);
            World.Commands.Enqueue(new DismissCommand(Exile) { Tick = World.Tick });
            World.RunTicks(2);
            Assert.False(Cold.IsPlayer, "the engine did not dismiss them");
            Assert.Equal(Data.FactionIndex(Tech), Cold.Faction);
        }

        public CharacterCold Cold => World.Characters.Cold(Exile.Slot)!;
        public IEnumerable<Platoon> Hired => World.Platoons.All.Where(p => Pursuit.ReadTag(p)?.StartsWith(RivalsSystem.HiredPrefix, StringComparison.Ordinal) == true);
        public Platoon Party => World.Platoons.Find(World.Squads.Find(Cold.SquadId)!.PlatoonId)!;
        public string Log => string.Join("\n", Logged.Where(l => l.Contains("rival") || l.Contains("Fiefdom") || l.Contains("ursuit")));

        /// <summary>Exiled from the first town whose name the seeded roll holds against the squad: the chance itself is tested apart.</summary>
        public void Hold(bool told = true)
        {
            Force();
            Rivals.Exiled(World, Actor, "Farmstead");
            Assert.Contains("will be back for it", Log);
            if (!told) return;
            World.GameHours += 9;
            World.RunTicks(301);
            Assert.Equal("recovering", Assert.Single(Rivals.Told()).Phase);
        }

        // the roll goes by the seed and the lasting id: find an id that holds it, and give it to the exile's own record
        void Force() => ExileRules.Always = true;

        public void SetOut()
        {
            World.GameHours += ExileRules.Away + ExileRules.AwaySpread;
            World.RunTicks(301);
            Assert.True("hunting" == Assert.Single(Rivals.Told()).Phase, Log);
        }

        public void Dispose()
        {
            ExileRules.Always = false;
            LwMod.Settings.Rivals = on;
            LwMod.Log = log;
            World?.Dispose();
        }
    }

    [SkippableFact]
    public void An_exile_gets_a_party_of_their_own_and_is_told_under_their_own_name()
    {
        using var f = new Fixture();
        Assert.True(f.World.Squads.Find(f.Cold.SquadId)!.PlatoonId < 0);   // the engine gives someone dismissed none
        f.World.TakeMessages();
        f.Hold();

        Assert.Equal("Tessa", f.Cold.Name);
        Assert.True(f.Party.Persistent);
        Assert.Equal("lw:rival:Tessa", Pursuit.ReadTag(f.Party));
        Assert.Contains(f.World.TakeMessages(), m => m == "Tessa was exiled from Farmstead, and left swearing you'd be sorry.");
        Assert.Contains(W.Page(f.Rivals), l => l.StartsWith("Once one of your own. Was exiled from Farmstead, day", StringComparison.Ordinal));
        Assert.Empty(f.Hired);                                             // nobody is hired before they set out
        Assert.Equal(f.Data.FactionIndex(Tech), f.Cold.Faction);
    }

    [SkippableTheory]
    [InlineData(NinjaSquad, "Sand ninjas")]     // who roams the land round the town
    [InlineData("reaver-t", "Dust Bandits")]    // nobody for hire there
    public void They_set_out_with_the_gang_nearest_the_town_and_as_one_of_it(string roams, string gang)
    {
        using var f = new Fixture(Data(roams));
        f.Hold();
        f.World.TakeMessages();
        f.SetOut();

        int index = Enumerable.Range(0, f.Data.Factions.Count).First(i => f.Data.Factions[i].Name == gang);
        Assert.True(index == f.Cold.Faction, f.Log);                        // never a Tech Hunter who fights the squad
        Assert.Equal(index, f.Party.Faction);
        var men = Assert.Single(f.Hired);
        Assert.Equal(index, men.Faction);
        Assert.InRange(men.Size, 1, ExileRules.Hands);
        float before = Vector2.Distance(At(f.World, men), new Vector2(20000, 0));
        Assert.True(Pursuit.IsHunting(Pursuit.ReadTag(men)));
        Assert.Contains(f.World.TakeMessages(), m => m == $"Word on the road: Tessa, who was exiled from Farmstead, is hunting you, with {gang} in tow.");
        f.World.RunTicks(1800);
        Assert.Same(men, Assert.Single(f.Hired));                          // hired once
        float after = Vector2.Distance(At(f.World, men), new Vector2(20000, 0));
        Assert.True(after < before - 100, $"the men did not come on: {before} to {after}, {men.State}\n{f.Log}");
        Assert.True(f.Party.Faction == index);
        Assert.DoesNotContain("stopped after an error", f.Log);
    }

    static Vector2 At(SimWorld world, Platoon p) => p.State == PlatoonState.Loaded && world.Squads.Find(p.SquadId) is { } squad
        ? Pursuit.MembersAt(world, squad) ?? p.Position : p.Position;

    [SkippableFact]
    public void The_men_go_home_when_the_hunt_ends()
    {
        using var f = new Fixture();
        f.Hold();
        f.SetOut();
        var men = Assert.Single(f.Hired);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(f.Cold.Medical, true);
        f.World.RunTicks(301);

        Assert.Equal("dead", Assert.Single(f.Rivals.Told()).Phase);
        Assert.Empty(f.Hired);
        Assert.False(men.Persistent);
        Assert.NotEqual(true, typeof(Platoon).GetProperty("ModSpawned")?.GetValue(men));
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_taken_back_forgets_the_grudge(bool told)
    {
        using var f = new Fixture();
        f.Hold(told);
        f.World.RunTicks(61);
        f.Cold.IsPlayer = true;
        f.Cold.Faction = f.World.Player.Faction;
        f.World.TakeMessages();
        f.World.GameHours += 200;
        f.World.RunTicks(601);

        Assert.Equal(told, f.World.TakeMessages().Any(m => m == "Tessa is one of your own again. The grudge is forgotten."));
        Assert.DoesNotContain(f.Rivals.Told(), r => r.Phase is "recovering" or "hunting");
        Assert.DoesNotContain("is hunting the squad", f.Log);
        Assert.Empty(f.Hired);
    }

    [SkippableFact]
    public void Nobody_becomes_a_rival_who_is_still_yours_or_dead_or_when_rivals_are_off()
    {
        using var f = new Fixture();
        ExileRules.Always = true;
        f.Cold.IsPlayer = true;
        f.Rivals.Exiled(f.World, f.Actor, "Farmstead");                    // on loan, or never put out
        f.Cold.IsPlayer = false;
        f.Rivals.Exiled(f.World, 987654, "Farmstead");                     // nobody by that id
        LwMod.Settings.Rivals = false;
        f.Rivals.Exiled(f.World, f.Actor, "Farmstead");
        LwMod.Settings.Rivals = true;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(f.Cold.Medical, true);
        f.Rivals.Exiled(f.World, f.Actor, "Farmstead");
        Assert.DoesNotContain("will be back for it", f.Log);
        Assert.StartsWith("no rival yet", f.Rivals.Summary());
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_exile_keeps_town_gang_and_men_through_a_save(bool hunting)
    {
        using var f = new Fixture();
        f.Hold();
        if (hunting) f.SetOut();
        using var save = new MemoryStream();
        f.Rivals.Write(save);
        save.Position = 0;
        var loaded = new RivalsSystem(f.Data);
        loaded.Read(save);
        Assert.Equal(save.Length, save.Position);
        Assert.Contains(W.Page(loaded), l => l.StartsWith("Once one of your own.", StringComparison.Ordinal));
        var r = Assert.Single(loaded.All);
        Assert.Equal(("Farmstead", NinjaSquad, hunting), (r.Town, r.Gang, r.Hired));
    }

    // Off screen the exile is a stored party: the change of side has to reach the party and the person in it, or the hunt is held ("in a party of
    // another faction") or a Tech Hunter turns up to fight.
    [SkippableFact]
    public void One_who_sets_out_off_screen_changes_sides_too()
    {
        using var f = new Fixture();
        f.Hold();
        var party = f.Party;
        var cold = f.Cold;
        f.World.Commands.Enqueue(new FocusCommand(new Vector3(200000, 150, 200000)) { Tick = f.World.Tick });
        var leaf = W.Find(f.World, "Leaf");
        f.World.Characters.Next[leaf.Slot].Position = new Vector3(200000, 150, 200000);
        for (int i = 0; i < 40 && party.State != PlatoonState.Unloaded; i++) f.World.RunTicks(100);
        Assert.True(party.State == PlatoonState.Unloaded, $"never left the world: {party.State}\n{f.Log}");
        Assert.Same(cold, Assert.Single(party.Stored!.Members).Cold);
        // they wander while they lie low (on the bench, 2026-12-27: the men set out 2.8 km from an exile who was already near, and came 7 hours late)
        party.Position = new Vector2(120000, 120000);
        f.SetOut();
        int ninjas = f.Data.FactionIndex("1085-gamedata.base");
        Assert.Equal((ninjas, ninjas), (party.Faction, cold.Faction));
        float apart = Vector2.Distance(At(f.World, Assert.Single(f.Hired)), party.Position);
        Assert.True(apart < 3000, $"the men set out {apart / 10:0} m from the exile\n{f.Log}");
        var from = party.Position;
        f.World.RunTicks(1200);
        var at = f.World.Characters.Next[leaf.Slot].Position;
        Assert.True(Vector2.Distance(party.Position, new(at.X, at.Z)) < Vector2.Distance(from, new(at.X, at.Z)), $"{from} to {party.Position}, after {at}\n{f.Log}");
        Assert.DoesNotContain("hunt on hold", f.Log);
    }

    // On the bench (2026-12-27) an exile had lain low 750 m from the squad: too near for the men to start beside them, so they started 2.8 km off
    // and the exile, told as coming with them in tow, walked up alone hours ahead.
    [SkippableTheory]
    [InlineData(7500)]          // nobody to be seen from there: beside them
    [InlineData(3000)]          // 300 m off, in the world: as near as can be out of sight, and the exile waits for them
    public void The_men_start_near_one_who_lay_low_close_by_and_the_two_go_together(float off)
    {
        using var f = new Fixture();
        f.Hold();
        var leaf = W.Find(f.World, "Leaf");
        void Near()
        {
            var home = f.World.Characters.Next[f.Exile.Slot].Position;
            f.World.Characters.Place(leaf.Slot, home + new Vector3(off, 0, 0), 0);
        }
        Near();
        f.SetOut();
        Vector2 Leaf() => new(f.World.Characters.Next[leaf.Slot].Position.X, f.World.Characters.Next[leaf.Slot].Position.Z);
        Vector2 Exile() => new(f.World.Characters.Next[f.Exile.Slot].Position.X, f.World.Characters.Next[f.Exile.Slot].Position.Z);
        var men = Assert.Single(f.Hired);
        var start = At(f.World, men);
        Assert.True(Vector2.Distance(start, Exile()) < 5000, $"the men set out {Vector2.Distance(start, Exile()) / 10:0} m from the exile\n{f.Log}");
        Assert.True(Vector2.Distance(start, Leaf()) >= 5500, $"the men came out of nowhere {Vector2.Distance(start, Leaf()) / 10:0} m from the squad\n{f.Log}");
        // this small world has no AI to walk them: what counts is when the exile is told to go at the squad, and where the men are by then
        var world = f.World;
        float? behind = null;
        Pursuit.Walking = (where, slot, _) =>
        {
            if (ReferenceEquals(where, world) && slot == f.Exile.Slot) behind ??= Vector2.Distance(At(world, men), Leaf()) - Vector2.Distance(Exile(), Leaf());
        };
        try { for (int i = 0; i < 200 && behind is null; i++) world.RunTicks(60); }
        finally { Pursuit.Walking = null; }
        Assert.True(behind is not null, $"never told to go\n{f.Log}");
        Assert.True(behind <= 1000, $"went at the squad with the men {behind / 10:0} m behind\n{f.Log}");
        Assert.Equal(off < 7000, f.Log.Contains("waits for the hired men"));
    }

    // The engine's own save, made while they lie low or on the way, and the load after it.
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void They_come_back_after_the_games_own_save_and_load(bool hunting)
    {
        string? physics = Environment.GetEnvironmentVariable("TWR_TEST_MEITOU_PHYSICS");
        if (string.IsNullOrWhiteSpace(physics)) throw new SkipException("needs a full release DLL directory");
        foreach (string name in new[] { "BepuUtilities", "BepuPhysics" })
            if (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
                AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(physics, name + ".dll"));
        using var f = new Fixture();
        f.Hold();
        if (hunting) f.SetOut();
        var save = Meitou.Simulation.Saving.SaveCapture.Capture(f.World, f.Data, new Meitou.Simulation.Saving.SaveClock(1, 13, 0));
        using var state = new MemoryStream();
        f.Rivals.Write(state);
        state.Position = 0;

        var walk = new OpenGroundWalkability((_, _) => 150);
        var set = StandardSystems.Build(f.Data, walk, new StandardSystemOptions
            { Parts = StandardParts.Population | StandardParts.Movement | StandardParts.Player, Population = new PopulationSettings() });
        var rivals = new RivalsSystem(f.Data) { Population = set.Population };
        using var next = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 4 }, walk, [.. set.Systems, rivals]);
        next.Player.Faction = f.World.Player.Faction;
        Meitou.Simulation.Saving.SaveLoader.Load(next, save, f.Data);
        next.GameHours = f.World.GameHours;
        rivals.Read(state);
        if (W.Find(next, "Leaf").IsNone) W.Spawn(next, "Leaf", W.Player, Home + new Vector3(20000, 0, 0));
        next.RunTicks(301);
        if (!hunting)
        {
            next.GameHours += ExileRules.Away + ExileRules.AwaySpread;
            next.RunTicks(301);
        }

        Assert.True("hunting" == Assert.Single(rivals.Told()).Phase, f.Log);
        var party = Assert.Single(next.Platoons.All, p => Pursuit.ReadTag(p) == "lw:rival:Tessa");
        Assert.Null(RivalsSystem.Holding(next, party, Assert.Single(rivals.All)));   // they are in it
        var men = Assert.Single(next.Platoons.All, p => Pursuit.ReadTag(p)?.StartsWith(RivalsSystem.HiredPrefix, StringComparison.Ordinal) == true);
        for (int i = 0; i < 60 && party.State != PlatoonState.Loaded; i++)   // the squad comes to where they are on the road
        {
            next.Commands.Enqueue(new FocusCommand(new Vector3(party.Position.X, 150, party.Position.Y)) { Tick = next.Tick });
            next.RunTicks(60);
        }
        next.RunTicks(60);
        Assert.True(party.State == PlatoonState.Loaded, $"never came into the world: {party.State} at {party.Position}, waits {Pursuit.AwaitsLeave(party)}, remade {party.Regenerate}, saved {party.Saved?.Members.Count} unmade {party.Unmade}, Leaf {next.Characters.Next[W.Find(next, "Leaf").Slot].Position}\n{f.Log}");
        Assert.Equal(men.Faction, party.Faction);
        Assert.Equal(men.Faction, next.Characters.Cold(W.Find(next, "Tessa").Slot)!.Faction);
        Assert.DoesNotContain("hunt on hold", f.Log);
        Assert.DoesNotContain("stopped after an error", f.Log);
    }

    // The real Fiefdom.dll in a load context of its own, as Meitou loads a mod, telling its towns' events the way Fiefdom does. Needs FIEFDOM_DIR.
    [SkippableFact]
    public void The_real_fiefdom_tells_an_exile()
    {
        if (Environment.GetEnvironmentVariable("FIEFDOM_DIR") is not { Length: > 0 } dir) throw new SkipException("no FIEFDOM_DIR");
        using var f = new Fixture();
        ExileRules.Always = true;
        var own = new AssemblyLoadContext("mod fiefdom");
        own.Resolving += (_, name) => AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name.Name!));
        var fiefdom = own.LoadFromAssemblyPath(Path.Combine(dir, "Fiefdom.dll"));
        Assert.True(FiefdomLink.Attach(fiefdom), f.Log);

        var api = fiefdom.GetType("Fiefdom.FiefdomApi")!;
        var told = fiefdom.GetType("Fiefdom.FiefdomTownEvent")!;
        var kinds = fiefdom.GetType("Fiefdom.FiefdomTownEventKind")!;
        void Tell(string kind, string detail)
        {
            object what = Activator.CreateInstance(told, Enum.Parse(kinds, kind), "town:1", "Farmstead", f.Actor, 0UL, detail)!;
            var listeners = (System.Collections.IEnumerable)api.GetMethod("SnapshotEventListeners", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, null)!;
            foreach (object pair in listeners)
            {
                object listener = pair.GetType().GetField("Item2")!.GetValue(pair)!;
                fiefdom.GetType("Fiefdom.ITownEventListener")!.GetMethod("OnTownEvent")!.Invoke(listener, [f.World, what]);
            }
        }
        Tell("CrimeSentenced", "fined");
        Tell("ResidentEvicted", "");
        Assert.DoesNotContain("will be back for it", f.Log);
        Tell("CrimeSentenced", "exiled");
        Assert.Contains("Tessa, exiled from Farmstead, will be back for it", f.Log);
    }
}
