using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Production;
using Meitou.Simulation.Items;
using Meitou.Simulation.Aggro;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>Cave outlaws (OutlawCamps.Caves.cs) with a stand-in for Excavation's list of caves.</summary>
[Collection("settings")]
public sealed class CaveOutlawWorldTests
{
    const string Contract = "Contract fixture_cave";
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>Excavation's rules for a claim: not on a cave somebody lives in, nor another mod's; it runs out after three days.</summary>
    sealed class Diggings
    {
        public readonly List<CaveRow> Rows = [];
        public readonly Dictionary<string, double> Ours = [];
        public Func<double> Now = () => 0;
        public ExcavationLink.Calls Calls => new(() => [.. Rows.Select(r => r with { Taken = r.Taken || Ours.GetValueOrDefault(r.Id) > Now() })],
            id => { if (Rows.FirstOrDefault(r => r.Id == id) is not { Occupied: false, Taken: false }) return false; Ours[id] = Now() + 72; return true; },
            id => Ours.Remove(id));
    }

    /// <summary>Moves people inside a tick: a position written between ticks is lost.</summary>
    sealed class Put : ITickSystem
    {
        public readonly List<(CharacterId Who, Vector3 To)> Moves = [];

        public void SlowWorld(World world)
        {
            foreach (var (who, to) in Moves)
                if (world.Characters.TryResolveNext(who, out int slot)) world.Characters.Next[slot].Position = to;
            Moves.Clear();
        }
    }

    sealed class Fixture : IDisposable
    {
        public readonly PopulationData Data;
        public readonly PopulationSystem Pop;
        public readonly World World;
        public OutlawCampsSystem Camps;
        public readonly CampCode Code;
        public readonly Diggings Mod = new();
        public readonly LwState State = new();
        public readonly List<string> Lines = [];
        readonly Action<string> previousLog = LwMod.Log;
        readonly IReadOnlyDictionary<string, JobDetails> previousDetails = JobsPage.Details;

        public Fixture(bool excavation = true, bool dressed = false, bool talks = false, bool stocked = false, bool guests = false)
        {
            var outlaw = W.Rec("outlaw-t", FcsRecordType.Character, "Fixture outlaw");
            outlaw.Bools["unique"] = true;
            var camp = W.Rec("camp-t", FcsRecordType.SquadTemplate, "Fixture band");
            camp.References["leader"] = [new FcsReference(outlaw.StringId, 1, 0, 0)];
            camp.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var town = W.Rec("town-t", FcsRecordType.Town, "Fixture town");
            town.Ints["type"] = 2;
            town.Floats["size radius"] = 300;
            town.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var cage = W.Rec("cage-t", FcsRecordType.Building, "Fixture cage");
            var bars = W.Rec("bars-t", FcsRecordType.BuildingFunctionality, "Fixture cage work");
            bars.Ints["function"] = 8;
            if (guests) cage.References["functionality"] = [new FcsReference(bars.StringId, 0, 0, 0)];
            var runaway = W.Rec("runaway-t", FcsRecordType.Character, "Fixture runaway");
            var held = W.Rec("held-t", FcsRecordType.SquadTemplate, "Fixture runaways");
            held.References["leader"] = [new FcsReference(runaway.StringId, 1, 0, 0)];
            held.References["squad"] = [new FcsReference(runaway.StringId, 2, 2, 0)];
            held.References["faction"] = [new FcsReference("60-t", 0, 0, 0)];
            var box = W.Rec("box-t", FcsRecordType.Building, "Fixture box");
            (box.Bools["has inventory"], box.Ints["storage size width"], box.Ints["storage size height"], box.Ints["itemtype limit"]) = (true, 18, 18, (int)FcsRecordType.Item);
            var works = W.Rec("store-t", FcsRecordType.BuildingFunctionality, "Fixture storage");
            works.Ints["function"] = 13;
            box.References["functionality"] = [new FcsReference(works.StringId, 0, 0, 0)];
            var lamp = W.Rec("lamp-t", FcsRecordType.Building, "Fixture lamp");
            var note = W.Rec("note-t", FcsRecordType.Item, "Fixture note");
            var ham = W.Rec("ham-t", FcsRecordType.Item, "Fixture ham");
            var words = new List<FcsRecord>();
            if (talks)
            {
                var pack = W.Rec("words-t", (FcsRecordType)73, "Fixture talk");
                var root = W.Rec("root-t", (FcsRecordType)18, "Fixture taunt");
                var line = W.Rec("line-t", (FcsRecordType)19, "Fixture line");
                outlaw.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
                pack.References["dialogs"] = [new(root.StringId, 66, 0, 0)];
                root.References["lines"] = [new(line.StringId, 0, 0, 0)];
                root.Bools["monologue"] = true;
                foreach (var r in new[] { root, line }) r.Floats["chance temporary"] = r.Floats["chance permanent"] = 100;
                line.Strings["text0"] = "Who let you in?";
                var heard = W.Rec("heard-t", (FcsRecordType)31, "Fixture heard");
                heard.Ints["action name"] = Heard;
                line.References["effects"] = [new(heard.StringId, 1, 0, 0)];
                words.AddRange([pack, root, line, heard]);
            }
            Data = W.Data([outlaw, camp, town, cage, bars, runaway, held, box, works, lamp, note, ham, .. words], [new TownPlacement("i-town", town.StringId, new Vector3(2000, 150, 2300), null)]);
            Pop = new PopulationSystem(Data);
            World = dressed ? W.World(Pop, new ConstructionSystem(Data), new ProductionSystem(Data))
                : talks ? W.World(Pop, new AggroSystem(Data.Relations), Talking(), put) : W.World(Pop);
            LwState.Register(World, State);
            Code = new CampCode(0, outlaw.Name, outlaw.StringId, camp.StringId, [], Cave: true,
                Furniture: dressed ? [cage.StringId, cage.StringId] : null, Lamp: dressed ? lamp.StringId : null,
                Note: dressed ? note.StringId : null, Goods: dressed ? [new(ham.StringId, 2)] : null);
            if (guests) Code = Code with { Guests = held.StringId };
            if (stocked) Code = Code with { Furniture = [cage.StringId, box.StringId, box.StringId], Stores = [new(ham.StringId, 3), new(note.StringId, 2)] };
            Camps = Fresh();
            JobsPage.Details = new Dictionary<string, JobDetails>
            {
                [Contract] = new("Fixture outlaw", "Fixture outlaw", 3000, ["United Cities"], TargetRecord: outlaw.StringId),
            };
            LwMod.Log = Lines.Add;
            Mod.Now = () => World.GameHours;
            ExcavationLink.Bind(excavation ? Mod.Calls : null);
            W.Spawn(World, "Leaf", W.Player, new Vector3(-60000, 150, -60000));
            World.GameHours = 80;
        }

        readonly Put put = new();
        const int Heard = 31999;
        public int Said;

        DialogueSystem Talking()
        {
            var talk = new DialogueSystem(Data, new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
            talk.Extensions.DialogueEffects.Add(Heard, _ => Said++);
            return talk;
        }

        /// <summary>The outlaw in the world, standing at the cave's deep spot.</summary>
        public CharacterId Appear(CaveRow cave)
        {
            var band = Bands().Single();
            var squad = new Squad { Id = World.Squads.NextId(), TemplateId = Code.Squad, Faction = band.Faction };
            World.Squads.Add(squad);
            var who = World.Characters.Spawn(new CharacterHot { Alive = true, Position = new Vector3(cave.InsideX, 150, cave.InsideZ) },
                new CharacterCold { Name = Code.Name, Faction = band.Faction, RecordId = Code.Character, Medical = new MedicalState([]), SquadId = squad.Id }, World.Tick);
            squad.Members.Add(who);
            (band.State, band.SquadId) = (PlatoonState.Loaded, squad.Id);
            World.ViewPosition = new Vector3(cave.InsideX, 150, cave.InsideZ);
            return who;
        }

        public void Move(CharacterId who, Vector3 to)
        {
            put.Moves.Add((who, to));
        }

        public void Settle() => World.RunTicks(400);

        OutlawCampsSystem Fresh()
        {
            var camps = new OutlawCampsSystem([Code], Pop, Data);
            // the outlaw's region is map cell (33, 32); see CampRules.CellCentre
            ((Dictionary<int, List<(int X, int Z)>>)typeof(OutlawCampsSystem).GetField("cellsOf", Instance)!.GetValue(camps)!)[0] = [(33, 32)];
            return camps;
        }

        public CaveRow Cave(string id, int cell = 33, string kind = "Empty", bool occupied = false)
        {
            var (x, z) = CampRules.CellCentre(cell, 32);
            var row = new CaveRow(id, kind, x, z, x + 400, z, occupied, false);
            Mod.Rows.Add(row);
            return row;
        }

        public void Pass() => typeof(OutlawCampsSystem).GetMethod("CavePass", Instance)!.Invoke(Camps, [World, Pop, Data]);
        public void GiveBackStores() => typeof(OutlawCampsSystem).GetMethod("GiveBackStores", Instance)!.Invoke(Camps, [World]);
        public void CageGuests() => typeof(OutlawCampsSystem).GetMethod("CageGuests", Instance)!.Invoke(Camps, [World]);
        public void Greet() => typeof(OutlawCampsSystem).GetMethod("Greet", Instance)!.Invoke(Camps, [World, Pursuit.Players(World)]);
        public void Contracts() => typeof(OutlawCampsSystem).GetMethod("ContractTargets", Instance)!.Invoke(Camps, [World, Pop, Data]);
        public List<Platoon> Bands() => World.Platoons.All.Where(p => p is not null && !p.Dead && p.TemplateId == Code.Squad).Select(p => p!).ToList();
        public CaveHome? Home => Camps.HomeOf(Code.Character);

        /// <summary>A world whose ground can be read, as the game gives it: flat, with rock where the test says so. False before Meitou 0.46.</summary>
        public bool Ground(float floor = 100)
        {
            if (typeof(World).GetProperty("Terrain")?.GetValue(World) is not { } terrain || terrain.GetType().GetProperty("Ground") is not { } ground) return false;
            var p = ground.PropertyType.GetGenericArguments().Select((t, i) => System.Linq.Expressions.Expression.Parameter(t, "p" + i)).Take(3).ToArray();
            ground.SetValue(terrain, System.Linq.Expressions.Expression.Lambda(ground.PropertyType, System.Linq.Expressions.Expression.Constant(floor), p).Compile());
            return true;
        }

        public int Standing => World.Buildings.All.Count(b => b.Record is "cage-t" or "lamp-t");
        public int Lying(string record) => World.GroundItems.All.Count(g => g.Item.Record == record);

        public void SaveAndLoad()
        {
            var stream = new MemoryStream();
            typeof(OutlawCampsSystem).GetField("dressed", Instance)!.SetValue(Camps, World);     // set each tick
            Camps.Write(stream);
            stream.Position = 0;
            Camps = Fresh();
            Camps.Read(stream);
        }

        public void Dispose()
        {
            ExcavationLink.Reset();
            LwMod.Log = previousLog;
            JobsPage.Details = previousDetails;
            World.Dispose();
        }
    }

    [Fact]
    public void They_settle_in_an_empty_cave_of_their_region_and_are_held_at_its_deep_spot()
    {
        using var f = new Fixture();
        f.Cave("elsewhere", cell: 40);
        f.Cave("lived in", occupied: true);
        var cave = f.Cave("theirs");
        f.Pass();
        Assert.Equal("theirs", f.Home?.Cave);
        Assert.Contains("theirs", f.Mod.Ours.Keys);
        var band = Assert.Single(f.Bands());
        Assert.Equal(new Vector2(cave.InsideX, cave.InsideZ), band.Position);
        Assert.True(band.Persistent);
        f.Pass();
        f.Pass();
        Assert.Single(f.Bands());
    }

    [Fact]
    public void Not_before_the_fourth_day()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.World.GameHours = 71;
        f.Pass();
        Assert.Null(f.Home);
        Assert.Empty(f.Bands());
        f.World.GameHours = 72;
        f.Pass();
        Assert.Single(f.Bands());
    }

    [Fact]
    public void Not_while_the_squad_is_near_the_cave()
    {
        using var f = new Fixture();
        var cave = f.Cave("theirs");
        W.Spawn(f.World, "Bo", W.Player, new Vector3(cave.X + 2000, 150, cave.Z));
        f.Pass();
        Assert.Null(f.Home);
        Assert.Empty(f.Bands());
    }

    // without a cave they aren't in the world: no talk, no job, no row for other mods, nothing placed
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_cave_nothing_of_them_shows(bool excavation)
    {
        using var f = new Fixture(excavation);
        if (excavation) f.Cave("elsewhere", cell: 40);
        f.State.Core.Set(Contract, 1);
        f.Pass();
        f.Contracts();
        Assert.Empty(f.Bands());
        Assert.Equal(float.MaxValue, f.Camps.DistanceToGround(0, 2000, 2300));
        Assert.Equal(float.MaxValue, f.Camps.DistanceToOffer(f.World, 0, 2000, 2300));
        Assert.False(f.Camps.StillWanted(f.World, f.Code.Character));
        Assert.Empty(f.Camps.ApiRows(f.World));
        Assert.Equal("", f.Camps.OutlawAt(f.World, 2000, 2300, 1e9f));
        Assert.Equal("unknown", f.Camps.StrikeRules(f.World, f.Code.Name).Answer);
        Assert.Empty(f.Lines);
    }

    [Fact]
    public void With_a_cave_they_are_talked_of_and_wanted_and_a_job_says_where()
    {
        using var f = new Fixture();
        var cave = f.Cave("theirs");
        f.Pass();
        Assert.Equal(500f, f.Camps.DistanceToGround(0, cave.X, cave.Z + 500), 1f);
        Assert.True(f.Camps.StillWanted(f.World, f.Code.Character));
        Assert.Single(f.Camps.ApiRows(f.World));
        f.State.Core.Set(Contract, 1);
        f.Pass();
        f.Pass();
        f.Contracts();
        Assert.Single(f.Lines, l => l.StartsWith("contract targets: word on Fixture outlaw", StringComparison.Ordinal));
        f.State.Core.Set(Contract, 2);                      // paid or dropped: they stay at home, unlike a roaming outlaw's stand-in
        f.Contracts();
        Assert.True(Assert.Single(f.Bands()).Persistent);
    }

    [Fact]
    public void The_claim_is_made_again_every_day()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.Pass();
        for (int day = 0; day < 6; day++)
        {
            f.World.GameHours += 24;
            f.Pass();
            Assert.True(f.Mod.Ours["theirs"] > f.World.GameHours + 48);
        }
        Assert.Single(f.Lines, l => l.Contains("moved into", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lost_cave_sends_them_to_another()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.State.Core.Set(Contract, 1);
        f.Pass();
        f.Mod.Rows.Clear();
        f.World.GameHours += 25;
        f.Pass();
        Assert.Equal("theirs", f.Home?.Cave);               // an empty list says nothing: the mod's world may not be up yet
        f.Cave("theirs", occupied: true);
        var next = f.Cave("another");
        f.Pass();
        Assert.Equal("another", f.Home?.Cave);
        Assert.Equal(new Vector2(next.InsideX, next.InsideZ), Assert.Single(f.Bands()).Position);
        // the job says where they are now too (from a review of the code: the map kept pointing at the empty cave)
        Assert.Equal(2, f.Lines.Count(l => l.StartsWith("contract targets: word on Fixture outlaw", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_cave_is_furnished_once_and_cleared_when_they_are_gone()
    {
        using var f = new Fixture(dressed: true);
        if (!f.Ground()) return;                             // Excavation needs a Meitou that cuts into the ground
        f.Cave("theirs");
        f.Pass();
        Assert.True(f.Standing == 3, string.Join("\n", f.Lines));
        Assert.Equal(3, f.Home!.Pieces.Count);
        Assert.All(f.World.Buildings.All, b => Assert.Equal(100, b.Position.Y));
        Assert.All(f.World.Buildings.All, b => Assert.True(b.Complete));
        f.Pass();
        f.SaveAndLoad();
        f.Pass();
        Assert.Equal(3, f.Standing);
        foreach (var p in f.Bands()) f.World.Platoons.Remove(p.Id);
        f.World.Uniques.Died(f.Code.Character, byPlayer: true, faction: W.Bandits);
        var here = W.Spawn(f.World, "Bo", W.Player, new Vector3(f.Home!.InsideX + 50, 100, f.Home.InsideZ));
        f.Pass();
        Assert.Null(f.Home);
        f.SaveAndLoad();
        f.Pass();
        Assert.Equal(3, f.Standing);                         // the squad is still looking round
        f.World.Characters.Remove(here);
        f.Pass();
        Assert.Equal(0, f.Standing);
    }

    [Fact]
    public void Their_stores_lie_in_the_boxes_and_go_with_them_not_onto_the_floor()
    {
        using var f = new Fixture(dressed: true, stocked: true);
        if (!f.Ground()) return;
        f.Cave("theirs");
        f.Pass();
        List<List<ItemInstance>> Held() => [.. f.Home!.Pieces.Select(p => f.World.Machines.Find(p)?.Storage?.Items).OfType<List<ItemInstance>>()];
        Assert.True(Held().Count == 2, string.Join("\n", f.Lines));
        Assert.Equal([2, 3], Held().Select(b => b.Sum(i => i.Quantity)).Order());        // each box has something in it
        f.Pass();
        f.World.RunTicks(5);
        Assert.Equal(5, Held().Sum(b => b.Sum(i => i.Quantity)));                        // put in once, and still there

        Held()[0].RemoveAt(0);                                                           // the squad helps itself
        int left = Held().Sum(b => b.Sum(i => i.Quantity));
        Assert.InRange(left, 1, 4);
        f.SaveAndLoad();
        var forget = f.World.Machines.GetType().GetMethod("Remove", Instance | BindingFlags.Public, [typeof(string)])!;
        foreach (string p in f.Home!.Pieces) forget.Invoke(f.World.Machines, [p]);                 // Meitou gives only a player's own boxes back
        f.SaveAndLoad();                                                                 // saved again before they were
        f.GiveBackStores();
        Assert.True(Held().Sum(b => b.Sum(i => i.Quantity)) == left, string.Join("\n", f.Lines));
        Assert.Empty(f.Home!.Kept);
        f.GiveBackStores();
        Assert.Equal(left, Held().Sum(b => b.Sum(i => i.Quantity)));                     // once, and no more than was left

        foreach (var p in f.Bands()) f.World.Platoons.Remove(p.Id);
        f.World.Uniques.Died(f.Code.Character, byPlayer: true, faction: W.Bandits);
        f.Pass();
        f.Pass();
        f.World.RunTicks(5);
        Assert.Equal(0, f.Standing);
        Assert.Empty(f.World.GroundItems.All);                                           // nothing spilt for whoever has the cave next
    }

    [Fact]
    public void The_people_they_lock_up_sit_in_the_cages_until_somebody_lets_them_out()
    {
        using var f = new Fixture(dressed: true, guests: true);
        if (!f.Ground()) return;
        var cave = f.Cave("theirs");
        f.Pass();
        var brought = Assert.Single(f.World.Platoons.All, p => p.TemplateId == f.Code.Guests);
        Assert.Equal(2, brought.Size);                                                   // three in the squad, two cages
        f.World.Platoons.Remove(brought.Id);                                             // a save drops a squad that never loaded
        f.SaveAndLoad();
        f.Pass();
        f.Pass();
        brought = Assert.Single(f.World.Platoons.All, p => p.TemplateId == f.Code.Guests);

        foreach (var site in f.World.Buildings.All) f.World.Fixtures.RegisterPlayerBuilding(f.World, f.Data, site);   // the lock system's, once the land is there
        var squad = new Squad { Id = f.World.Squads.NextId(), TemplateId = f.Code.Guests!, Faction = brought.Faction };
        f.World.Squads.Add(squad);
        var people = Enumerable.Range(0, 2).Select(i => f.World.Characters.Spawn(new CharacterHot { Alive = true, Position = new Vector3(cave.InsideX + i, 100, cave.InsideZ) },
            new CharacterCold { Name = "Runaway " + i, Faction = brought.Faction, RecordId = "runaway-t", Medical = new MedicalState([]), SquadId = squad.Id }, f.World.Tick)).ToList();
        squad.Members.AddRange(people);
        (brought.State, brought.SquadId) = (PlatoonState.Loaded, squad.Id);
        f.CageGuests();
        CharacterCold Cold(CharacterId id) => f.World.Characters.Cold(id.Slot)!;
        Assert.All(people, p => Assert.True(Cold(p) is { IsImprisoned: true, Kidnapped: true }, string.Join("\n", f.Lines)));
        Assert.Equal(2, people.Select(p => Cold(p).InWhat).Distinct().Count());
        Assert.True(f.Home!.GuestsHeld);

        var cage = f.World.Fixtures.Find(Cold(people[0]).InWhat!)!;                      // the squad opens one
        cage.Lock!.Locked = false;
        f.World.Fixtures.LiftOut(f.World, people[0], people[1].Slot);
        Assert.False(Cold(people[0]).IsImprisoned);
        f.SaveAndLoad();
        f.CageGuests();
        f.Pass();
        Assert.False(Cold(people[0]).IsImprisoned);                                      // and nobody puts them back
        // (the game may move somebody it finds in a cage to a squad of their own, so there can be two by now)
        Assert.DoesNotContain(f.World.Platoons.All, p => p.TemplateId == f.Code.Guests && p.State != PlatoonState.Loaded);
    }

    [Fact]
    public void Without_a_ground_to_read_the_cave_stays_bare_and_they_still_live_there()
    {
        using var f = new Fixture(dressed: true);
        f.Cave("theirs");
        f.Pass();
        Assert.Equal(0, f.Standing);
        Assert.Single(f.Bands());
    }

    [Fact]
    public void Their_note_lies_there_on_every_visit_until_it_is_picked_up()
    {
        using var f = new Fixture(dressed: true);
        if (!f.Ground()) return;
        f.Cave("theirs");
        f.Pass();
        f.Pass();
        Assert.Equal(0, f.Lying("note-t"));                  // nobody has come near yet
        var band = Assert.Single(f.Bands());
        band.State = PlatoonState.Loaded;
        f.Pass();
        Assert.Equal((1, 2), (f.Lying("note-t"), f.Lying("ham-t")));
        f.Pass();
        Assert.Equal((1, 2), (f.Lying("note-t"), f.Lying("ham-t")));
        // walked away: the game clears loose things with the land, a moment before the people on it (from a review of the code)
        foreach (var g in f.World.GroundItems.All.ToList()) f.World.GroundItems.Take(g.Id);
        f.Pass();
        band.State = PlatoonState.Unloaded;
        f.Pass();
        foreach (var g in f.World.GroundItems.All.ToList()) f.World.GroundItems.Take(g.Id);
        Assert.False(f.Home!.NoteTaken);
        band.State = PlatoonState.Loaded;
        f.Pass();
        Assert.Equal(1, f.Lying("note-t"));
        var bag = new Inventory(20, 20);
        W.Spawn(f.World, "Reader", W.Player, new Vector3(90000, 150, 90000), bag);
        var picked = f.World.GroundItems.All.First(g => g.Item.Record == "note-t");
        f.World.GroundItems.Take(picked.Id);
        bag.Add(picked.Item);
        f.Pass();
        f.SaveAndLoad();
        f.Pass();
        Assert.Equal(0, f.Lying("note-t"));
        Assert.True(f.Home!.NoteTaken);
    }

    [Fact]
    public void What_they_say_about_their_cave_needs_them_in_it()
    {
        using var f = new Fixture();
        var cave = f.Cave("theirs");
        Assert.False(f.Camps.InTheirCave(0, new Vector3(cave.InsideX, 0, cave.InsideZ)));
        f.Pass();
        Assert.True(f.Camps.InTheirCave(0, new Vector3(cave.InsideX, 0, cave.InsideZ)));
        Assert.False(f.Camps.InTheirCave(0, new Vector3(cave.X - 100, 0, cave.Z)));
    }

    /// <summary>Seen on the bench: a faction that robs people it isn't at war with never says "I see an enemy" by itself, so Hettie Crale fought in silence.</summary>
    [Fact]
    public void They_speak_once_when_the_squad_is_upon_them_and_once_more_if_lured_outside()
    {
        using var f = new Fixture(talks: true);
        var cave = f.Cave("theirs");
        f.Pass();
        var outlaw = f.Appear(cave);
        f.Greet();
        Assert.Equal(0, f.Said);                             // nobody there to speak to
        var visitor = W.Spawn(f.World, "Birch", W.Player, new Vector3(cave.InsideX, 150, cave.InsideZ + 60));      // they face +Z
        f.Settle();
        f.Greet();
        Assert.Equal(1, f.Said);
        f.Settle();
        f.Greet();
        Assert.Equal(1, f.Said);
        f.Move(outlaw, new Vector3(cave.X - 60, 150, cave.Z));
        f.Move(visitor, new Vector3(cave.X - 60, 150, cave.Z + 60));
        for (int i = 0; i < 8; i++) { f.Settle(); f.Greet(); }      // as in the game: tried again until it's said, and then no more
        Assert.Equal(2, f.Said);
    }

    [Fact]
    public void A_lost_cave_with_no_other_takes_them_out_of_the_world_once_nobody_is_near()
    {
        using var f = new Fixture();
        var cave = f.Cave("theirs");
        f.Pass();
        f.Mod.Rows.Clear();
        f.Cave("theirs", occupied: true);
        var here = W.Spawn(f.World, "Bo", W.Player, new Vector3(cave.InsideX + 50, 150, cave.InsideZ));
        f.World.GameHours += 25;
        f.Pass();
        Assert.Null(f.Home);
        Assert.Single(f.Bands());                            // not in front of the squad
        f.World.Characters.Remove(here);
        f.Pass();
        Assert.Empty(f.Bands());
    }

    [Fact]
    public void The_dead_give_the_cave_back()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.Pass();
        f.World.Uniques.Died(f.Code.Character, byPlayer: false, faction: W.Bandits);
        f.Pass();
        Assert.Null(f.Home);
        Assert.Empty(f.Mod.Ours);
        Assert.False(Assert.Single(f.Bands()).Persistent);
    }

    [Fact]
    public void A_save_keeps_the_cave_and_a_squad_that_never_loaded_is_placed_again()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.Pass();
        foreach (var p in f.Bands()) f.World.Platoons.Remove(p.Id);          // Meitou drops squads that never loaded from its save
        f.SaveAndLoad();
        Assert.Equal("theirs", f.Home?.Cave);
        f.Pass();
        Assert.Single(f.Bands());
        Assert.Single(f.Mod.Ours);
    }

    [Fact]
    public void Excavation_taken_out_lets_them_go_and_the_jobs_stop()
    {
        using var f = new Fixture();
        f.Cave("theirs");
        f.Pass();
        f.SaveAndLoad();
        ExcavationLink.Bind(null);
        f.Pass();
        Assert.Null(f.Home);
        Assert.Empty(f.Bands());                             // not left walking about the wasteland
        Assert.False(f.Camps.StillWanted(f.World, f.Code.Character));
    }

    [Fact]
    public void Moving_camps_leave_them_alone()
    {
        bool before = LwMod.Settings.OutlawCamps;
        using var f = new Fixture();
        try
        {
            LwMod.Settings.OutlawCamps = true;
            typeof(OutlawCampsSystem).GetMethod("Pass", Instance)!.Invoke(f.Camps, [f.World, f.Pop, f.Data]);
            Assert.Empty(f.Bands());
            f.Cave("theirs");
            f.Pass();
            var at = Assert.Single(f.Bands()).Position;
            f.World.GameHours += 24 * 9;
            typeof(OutlawCampsSystem).GetMethod("Pass", Instance)!.Invoke(f.Camps, [f.World, f.Pop, f.Data]);
            Assert.Equal(at, Assert.Single(f.Bands()).Position);
        }
        finally { LwMod.Settings.OutlawCamps = before; }
    }

    [Fact]
    public void A_row_without_a_place_is_left_out()
    {
        var row = new Dictionary<string, object> { ["Id"] = "cave-1", ["Kind"] = "Den", ["X"] = 1.0, ["Z"] = 2.0, ["InsideX"] = 3.0, ["InsideZ"] = 4.0, ["Occupied"] = false, ["Taken"] = true };
        Assert.Equal(new CaveRow("cave-1", "Den", 1, 2, 3, 4, false, true), ExcavationLink.Row(row));
        row.Remove("InsideX");
        Assert.Null(ExcavationLink.Row(row));
    }
}
