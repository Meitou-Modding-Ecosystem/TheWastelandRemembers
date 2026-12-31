using System.Numerics;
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

// The test bench's round of all 40 camps (2026-12-23): the region's own draw of wandering squads made Isolde Marr's gang first, with her in it,
// and her camp stood there without her. Seven camps had no leader.
[Collection("settings")]
public sealed class OutlawWildDrawWorldTests
{
    static readonly CampCode Isolde = new(0, "Isolde Marr", "isolde-t", "gang-t", []);

    static FcsReference Ref(string id, int a = 0) => new(id, a, 0, 0);

    /// <summary>The four zones round the origin, whose list holds a wanderers' squad and, far likelier, the outlaw's gang.</summary>
    static PopulationData Wilds()
    {
        var race = W.Rec("race-t", FcsRecordType.Race, "Testers");
        race.Floats["walk speed"] = 15;
        var man = W.Rec("man-t", FcsRecordType.Character, "Wanderer");
        man.References["race"] = [Ref("race-t", 100)];
        var isolde = W.Rec("isolde-t", FcsRecordType.Character, "Isolde Marr");
        isolde.References["race"] = [Ref("race-t", 100)];
        isolde.Bools["unique"] = true;
        FcsRecord squad(string id, string leader)
        {
            var s = W.Rec(id, FcsRecordType.SquadTemplate, id);
            s.References["leader"] = [Ref(leader, 1)];
            s.References["squad"] = [Ref("man-t", 2)];
            s.References["faction"] = [Ref("60-t")];
            return s;
        }
        var group = W.Rec("50-t", FcsRecordType.BiomeGroup, "Wilds");
        group.Ints["index"] = 0x123456;
        group.Floats["homeless spawn amount"] = 1.5f;
        group.References["homeless spawns"] = [Ref("gang-t", 900), Ref("wild-t", 1)];
        var file = new FcsFile();
        file.Records.AddRange([W.Rec("204-gamedata.base", FcsRecordType.Faction, "Nameless"), W.Rec("60-t", FcsRecordType.Faction, "Dust Bandits"),
            race, man, isolde, squad("gang-t", "isolde-t"), squad("wild-t", "man-t"), group]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        var cells = new int[WeatherAreas.Cells * WeatherAreas.Cells];
        Array.Fill(cells, -1);
        for (int z = 31; z <= 32; z++)
            for (int x = 31; x <= 32; x++) cells[z * WeatherAreas.Cells + x] = 0;
        return PopulationData.Create(db, [], biomes: new BiomeMap(BiomeGroupData.LoadAll(db), cells));
    }

    static void Set(object target, string name, object value) => target.GetType().GetProperty(name)?.SetValue(target, value);

    static SimWorld Play(PopulationData data, bool camps)
    {
        LwMod.Settings.OutlawCamps = camps;
        var walk = new OpenGroundWalkability((_, _) => 150);
        var settings = new PopulationSettings();
        Set(settings, "CheckEveryTicks", 15);
        var options = new StandardSystemOptions { Parts = StandardParts.Population | StandardParts.Movement, Population = settings };
        Set(options, "SynchronousPaths", true);
        var set = StandardSystems.Build(data, walk, options);
        var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 4 }, walk,
            [.. set.Systems, new OutlawCampsSystem([Isolde], null, data).SetWildDraw(null)]);
        world.Player.Faction = W.Player;
        world.Commands.Enqueue(new FocusCommand(new Vector3(0, 150, 0)) { Tick = 0 });
        world.RunTicks(200);
        return world;
    }

    [Fact]
    public void The_regions_draw_leaves_an_outlaw_with_a_camp_out()
    {
        bool before = LwMod.Settings.OutlawCamps;
        var data = Wilds();
        try
        {
            using (var world = Play(data, camps: true))
            {
                Assert.True(W.Find(world, "Wanderer") != CharacterId.None, "the region still draws its other squads");
                Assert.Equal(CharacterId.None, W.Find(world, "Isolde Marr"));
            }
            using (var world = Play(data, camps: false))            // with camps off, the draw is the game's own again
                Assert.NotEqual(CharacterId.None, W.Find(world, "Isolde Marr"));
        }
        finally { LwMod.Settings.OutlawCamps = before; }
    }

    [Theory]
    [InlineData(false, false, true)]     // made without them, and nobody has them
    [InlineData(true, false, false)]     // they're in it
    [InlineData(false, true, false)]     // someone else's squad has them: wait for the game to let them go
    public void A_gang_left_without_its_outlaw_is_made_again(bool leads, bool claimed, bool lost)
    {
        using var world = W.World(new LwSystem(null, null, W.Data([])));
        var stored = new StoredSquad { Name = "camp" };
        stored.Members.Add(new StoredMember(new CharacterCold { Name = "Outlaw", RecordId = "man-t" }, Vector3.One, 0, true));
        if (leads) stored.Members.Add(new StoredMember(new CharacterCold { Name = "Isolde Marr", RecordId = "isolde-t" }, Vector3.One, 0, true));
        var camp = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "gang-t", State = PlatoonState.Unloaded, Stored = stored };
        world.Platoons.Add(camp);
        if (leads || claimed) world.Uniques.TryClaim("isolde-t");
        Assert.Equal(lost, OutlawCampsSystem.LostItsLeader(world, Isolde, camp));
    }

    // 2026-12-29, the bench on Meitou 0.57.0: a Dust Bandit out of Rennik Salt's own band became the rival Vance, and that band Vance's party.
    [SkippableTheory]
    [InlineData(false, false)]     // the outlaw isn't in it: not their camp, so never removed, held or moved
    [InlineData(true, true)]       // the outlaw is in it: it is theirs, but free to hunt
    [InlineData(true, false)]      // the hunt is over: held in camp again
    public void A_band_that_follows_a_rival_is_not_held_as_the_outlaws_camp(bool leads, bool hunting)
    {
        if (!Pursuit.HasTags) throw new SkipException("Meitou without marks on parties");
        const string rival = "Merrow the Unbowed";
        bool camps = LwMod.Settings.OutlawCamps, on = LwMod.Settings.Rivals;
        try
        {
            LwMod.Settings.OutlawCamps = LwMod.Settings.Rivals = true;
            var data = Wilds();
            var set = StandardSystems.Build(data, new OpenGroundWalkability((_, _) => 150), new StandardSystemOptions { Parts = StandardParts.Population | StandardParts.Movement });
            var rivals = new RivalsSystem(data) { Population = set.Population };
            using var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false, MinPartitionSize = 4 }, new OpenGroundWalkability((_, _) => 150),
                [rivals, new OutlawCampsSystem([Isolde], set.Population, data)]);
            world.Player.Faction = W.Player;
            W.Spawn(world, "Leaf", W.Player, new Vector3(100000, 150, 100000));
            var stored = new StoredSquad { Name = "band" };
            stored.Members.Add(new StoredMember(new CharacterCold { Name = rival, RecordId = "man-t", Faction = W.Bandits }, Vector3.One, 0, true));
            if (leads) stored.Members.Add(new StoredMember(new CharacterCold { Name = "Isolde Marr", RecordId = "isolde-t", Faction = W.Bandits }, Vector3.One, 0, true));
            var band = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "gang-t", Faction = W.Bandits, State = PlatoonState.Unloaded, Stored = stored, Persistent = true };
            world.Platoons.Add(band);
            Pursuit.Mark(band, "lw:rival:" + rival);
            if (leads) world.Uniques.TryClaim("isolde-t");
            rivals.Read(W.SavedRival(rival, "lost an arm to your squad", hunting ? 1 : 0, 0, 0, next: world.GameHours + 48));
            band.WaitLeft = 0;

            world.RunTicks(700);

            Assert.Same(band, world.Platoons.Find(band.Id));
            Assert.Equal(leads && !hunting, band.WaitLeft > 1000);
        }
        finally { (LwMod.Settings.OutlawCamps, LwMod.Settings.Rivals) = (camps, on); }
    }
}
