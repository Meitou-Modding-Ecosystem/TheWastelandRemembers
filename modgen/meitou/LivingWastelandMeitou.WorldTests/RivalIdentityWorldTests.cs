using System.Numerics;
using System.Reflection;
using System.Text.Json;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using Xunit;

[Collection("settings")]
public sealed class RivalIdentityWorldTests
{
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_second_hunt_after_disk_reload_only_steers_a_party_holding_the_rival(bool keepActor)
    {
        if (typeof(World).Assembly.GetName().Version < new Version(0, 26)) throw new SkipException("can't run here: typeof(World).Assembly.GetName().Version < new Version(0, 26)");
        Assert.True(LastingActors.Available);
        const string name = "Second hunt rival";
        const string bandits = "60-t";
        const string player = "204-gamedata.base";
        const string template = "hunt-template";
        const string record = "hunt-member";
        const ulong actorId = 258;
        var at = new Vector3(10000, 150, 10000);
        var far = at + Vector3.UnitX * 45000;
        var data = W.Data([W.Rec(template, FcsRecordType.SquadTemplate, "Hunters"), W.Rec(record, FcsRecordType.Character, "Hunter")]);
        var builder = new SaveBuilder(7);
        builder.AddFaction(player, "Nameless", true, 0);
        builder.AddFaction(bandits, "Dust Bandits", false, 0);
        var squad = builder.AddPlatoon("Nameless_0", "Nameless", player, template, at);
        builder.AddCharacter(squad, record, "Leaf", player, at, Quaternion.Identity, isLeader: true);
        var formerParty = builder.AddPlatoon("Dust Bandits_0", "Dust Bandits", bandits, template, far);
        formerParty.Record.Strings["meitou mod tag"] = $"lw:rival:{name}";
        formerParty.Record.Strings["meitou mod tag LivingWastelandMeitou"] = $"lw:rival:{name}";
        var member = builder.AddCharacter(formerParty, record, keepActor ? "Renamed hunter" : name, bandits, far, Quaternion.Identity,
            isLeader: true);
        var handle = member.Handle;
        // The engine's id sidecar records the real roster member by file handle. A name alone cannot replace it.
        byte[] ids = JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = 1, prefix = 0, next = 259,
            characters = keepActor ? new[] { new { hand = new[] { handle.Type, handle.C, handle.Cs, handle.I, handle.S }, id = actorId, record } } : [],
        });

        var before = new RivalsSystem(data);
        using var hunt = W.SavedRival(name, "held a grudge", phase: 1, far.X, far.Z, returns: 1);
        using (var writer = new BinaryWriter(hunt, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            hunt.Position = hunt.Length;
            writer.Write(0x4C414C4E); // left-alone section
            writer.Write(0);
            writer.Write(0x4C524944); // lasting actor section
            writer.Write(1);
            writer.Write(0);
            writer.Write(actorId);
        }
        hunt.Position = 0;
        before.Read(hunt);

        string folder = Path.Combine(Path.GetTempPath(), $"twr-second-hunt-{Guid.NewGuid():N}");
        var entries = new List<string>();
        var log = LwMod.Log;
        bool enabled = LwMod.Settings.Rivals;
        try
        {
            builder.Game.Write(folder);
            string sidecar = Path.Combine(folder, "meitou-mods", "character-ids.json");
            Directory.CreateDirectory(Path.GetDirectoryName(sidecar)!);
            File.WriteAllBytes(sidecar, ids);
            string rivalSave = Path.Combine(folder, "rival-fixture.dat");
            using (var write = File.Create(rivalSave)) before.Write(write);

            var rivals = new RivalsSystem(data);
            using (var read = File.OpenRead(rivalSave)) rivals.Read(read);
            var watch = Assert.IsAssignableFrom<ITickSystem>(Activator.CreateInstance(PlatoonFates.BuildWatch()!));
            using var world = W.World(rivals, watch);
            SaveLoader.Load(world, SaveGame.Load(folder), data);
            var party = Assert.Single(world.Platoons.All, p => Pursuit.ReadTag(p) == $"lw:rival:{name}");
            Assert.Equal(PlatoonState.Unloaded, party.State);
            Assert.True(LastingActors.Find(world, actorId).IsNone);
            Assert.Equal(keepActor ? actorId : 0, LastingActors.OfSaved(world, Assert.Single(party.Saved!.Members)));
            LwMod.Settings.Rivals = true;
            LwMod.Log = entries.Add;
            world.RunTicks(721);

            var row = Assert.Single(rivals.Told());
            Assert.Equal(("hunting", 1), (row.Phase, row.Returns));
            Assert.Contains(entries, text => text.Contains(keepActor ? "return 2; pursuit Road" : "return 2; pursuit waiting for a verified party"));
            Assert.Equal(!keepActor, rivals.Summary().Contains("whereabouts unknown"));

            Assert.True(W.RemovePlatoon(world, party.Id, "LostFight"));
            world.RunTicks(301);
            Assert.Equal(keepActor ? "dead" : "hunting", Assert.Single(rivals.Told()).Phase);
            Assert.Equal(keepActor ? 1 : 0, entries.Count(text => text.Contains("off screen, LostFight")));
        }
        finally
        {
            LwMod.Settings.Rivals = enabled;
            LwMod.Log = log;
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [SkippableFact]
    public void A_saved_party_with_the_exact_rival_beats_the_stored_namesake_and_dead_members()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        using var world = W.World();
        var actor = W.Spawn(world, "Hollin", W.Bandits, Vector3.Zero);
        ulong lasting = LastingActors.Grant(world, actor);
        Assert.NotEqual(0UL, lasting);
        var rival = new RivalsSystem.Rival { Name = "Hollin", ActorId = lasting };
        var real = world.Characters.Cold(actor.Slot)!;
        real.Name = "Hollin One-Arm";  // the same actor can acquire another displayed name

        var namesake = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "test", Stored = new StoredSquad { Name = "test" } };
        namesake.Stored.Members.Add(new StoredMember(new CharacterCold { Name = rival.Name, Medical = new MedicalState([]) }, Vector3.Zero, 0, true));
        world.Platoons.Add(namesake);

        var saved = new SavedPlatoon { Pinned = false, Source = new SavePlatoon(W.Rec("fixture", FcsRecordType.SquadTemplate, "Fixture"), null) };
        var member = new SavedMember { Source = new SaveCharacter(saved.Source, new FcsInstance()) };
        typeof(SavedMember).GetProperty("Cold")!.SetValue(member, real);
        saved.Members.Add(member);
        var exact = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 2, TemplateId = "test", Saved = saved };
        world.Platoons.Add(exact);

        Assert.NotNull(RivalsSystem.Holding(world, namesake, rival));
        Assert.Same(exact, RivalsSystem.FindHolding(world, rival));
        member.Dead = true;
        Assert.Null(RivalsSystem.FindHolding(world, rival));
        Assert.NotNull(RivalsSystem.Holding(world, exact, rival));
    }

    [SkippableFact]
    public void A_party_restored_from_disk_can_be_found_before_its_rival_is_materialised()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        using var world = W.World();
        const ulong actorId = 258;
        var quick = new SaveFile();
        quick.Data.Records.Add(W.Rec("camera", FcsRecordType.Camera, "camera"));
        var game = new SaveGame(quick);
        var source = new SavePlatoon(W.Rec("fixture", FcsRecordType.SquadTemplate, "Fixture"), null);
        game.Platoons.Add(source);
        var character = new SaveCharacter(source, new FcsInstance { Target = "r-hollin" })
        {
            GameState = W.Rec("state", FcsRecordType.Character, "Fixture"),
        };
        character.Handle = new Hand(1, 2, 3, 4, 5);
        character.GameState.Strings["name"] = "Renamed Hollin";
        source.Characters.Add(character);
        // Restore the engine's on-disk map without instantiating the saved character.
        var ids = typeof(World).GetProperty("LastingIds")!.GetValue(world)!;
        var load = ids.GetType().GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var contents = load.GetParameters()[0].ParameterType;
        var entryType = contents.GetProperty("Entries")!.PropertyType.GetGenericArguments()[0];
        var entries = (System.Collections.IList)Activator.CreateInstance(contents.GetProperty("Entries")!.PropertyType)!;
        entries.Add(Activator.CreateInstance(entryType, character.Handle, actorId, character.RecordId));
        load.Invoke(ids, [Activator.CreateInstance(contents, entries, 0u, 3UL), game]);
        var saved = new SavedPlatoon { Pinned = false, Source = source };
        saved.Members.Add(new SavedMember { Source = character });
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "test", Saved = saved };
        world.Platoons.Add(party);

        Assert.True(LastingActors.Find(world, actorId).IsNone);
        Assert.Same(party, RivalsSystem.FindHolding(world, new RivalsSystem.Rival { Name = "Hollin", ActorId = actorId }));
    }

    [SkippableFact]
    public void Meitou_can_split_a_living_downed_rival_when_its_mates_unload()
    {
        var keepDowned = typeof(PopulationSystem).GetProperty("KeepDowned");
        if (keepDowned is null || !LastingActors.Available) throw new SkipException("can't run here: keepDowned is null || !LastingActors.Available");
        var population = new PopulationSystem(W.Data([]));
        keepDowned.SetValue(population, true);
        using var world = W.World(population);
        var squad = new Squad { Id = world.Squads.NextId(), TemplateId = "test", Faction = W.Bandits };
        world.Squads.Add(squad);
        var at = new Vector3(2000, 150, 2000);
        var down = W.Spawn(world, "Hollin", W.Bandits, at, squad: squad.Id);
        var mate = W.Spawn(world, "Hunter", W.Bandits, at + Vector3.UnitX * 20000, squad: squad.Id);
        squad.Members.AddRange([mate, down]);
        squad.Leader = mate;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(world.Characters.Cold(down.Slot)!.Medical, true);
        var parent = new Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = squad.TemplateId, Faction = W.Bandits,
            SquadId = squad.Id, State = PlatoonState.Loaded, Persistent = true };
        world.Platoons.Add(parent);
        squad.PlatoonId = parent.Id;
        var rival = new RivalsSystem.Rival { Name = "Hollin", ActorId = LastingActors.Grant(world, down), Id = down };

        // Open just the zone where the rival was left. The engine's real unload owns the split and roster.
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var active = (ICollection<ZoneCoordinate>)typeof(PopulationSystem).GetField("_active", instance)!.GetValue(population)!;
        active.Add(WorldLayout.ZoneOf(at.X, at.Z));
        var unload = typeof(PopulationSystem).GetMethod("Unload", instance, [typeof(World), typeof(Platoon), typeof(Squad)]);
        unload!.Invoke(population, [world, parent, squad]);

        Assert.NotNull(RivalsSystem.Holding(world, parent, rival));
        var separated = Assert.Single(world.Platoons.All, p => p.Id != parent.Id);
        Assert.True(separated.Persistent);
        Assert.Equal(down, LastingActors.Find(world, rival.ActorId));
        Assert.Same(separated, RivalsSystem.FindHolding(world, rival));
    }

    [SkippableFact]
    public void A_saved_rival_uses_its_engine_id_instead_of_the_nearest_matching_name()
    {
        if (!LastingActors.Available) throw new SkipException("can't run here: !LastingActors.Available");
        bool setting = LwMod.Settings.Rivals;
        LwMod.Settings.Rivals = true;
        try
        {
            var data = W.Data([]);
            var rivals = new RivalsSystem(data);
            using var world = W.World(rivals);
            world.GameHours = 0;
            var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var trueRival = W.Spawn(world, "Hollin", W.Bandits, new Vector3(500, 150, 0));
            var cold = world.Characters.Cold(trueRival.Slot)!;
            rivals.Hit(world, W.Hit(world, leaf, trueRival), cold, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
            rivals.FightEnded(world, won: true);
            ulong identity = LastingActors.Of(cold);
            Assert.NotEqual(0UL, identity);
            string name = cold.Name;
            world.GameHours = 55;
            world.RunTicks(301);

            using var save = new MemoryStream();
            rivals.Write(save);
            save.Position = 0;
            var loaded = new RivalsSystem(data);
            loaded.Read(save);
            using var next = W.World(loaded);
            next.GameHours = world.GameHours + 13;
            var player = W.Spawn(next, "Leaf", W.Player, Vector3.Zero);
            var decoy = W.Spawn(next, name, W.Bandits, new Vector3(500, 150, 0));
            next.RunTicks(301);  // the real actor is still off screen
            Assert.Equal("recovering", Assert.Single(loaded.Told()).Phase);
            Assert.DoesNotContain(next.TakeMessages(), m => m.Contains("is hunting your squad"));
            rivals = loaded;
            void Win(CharacterId opponent)
            {
                rivals.Hit(next, W.Hit(next, player, opponent), next.Characters.Cold(opponent.Slot)!,
                    next.Characters.Cold(player.Slot), "Leaf", leader: false);
                rivals.FightEnded(next, won: true);
            }
            Win(decoy);
            Assert.DoesNotContain(W.Page(loaded), l => l.StartsWith("Has come back", StringComparison.Ordinal));
            Assert.DoesNotContain(next.TakeMessages(), m => m.Contains("got away again"));

            var back = new CharacterCold { Name = name, Faction = W.Bandits, RecordId = cold.RecordId, Medical = new MedicalState([]) };
            var slot = typeof(CharacterCold).GetProperty("LastingId")!;
            slot.SetValue(back, Activator.CreateInstance(slot.PropertyType, identity));
            var actual = next.Characters.Spawn(new CharacterHot { Alive = true, Position = new Vector3(3000, 150, 0) }, back, next.Tick);
            Assert.Equal(actual, LastingActors.Find(next, identity));
            next.RunTicks(300);
            Assert.Equal("hunting", Assert.Single(loaded.Told()).Phase);
            Assert.Single(next.TakeMessages(), m => m.Contains("is hunting your squad"));
            Win(actual);
            Assert.Contains(next.TakeMessages(), m => m.Contains("got away again"));
            Assert.Contains("Has come back for your squad once and got away.", W.Page(loaded));
        }
        finally { LwMod.Settings.Rivals = setting; }
    }

    [Fact]
    public void An_older_save_leaves_two_same_name_candidates_unbound()
    {
        var data = W.Data([]);
        var rivals = new RivalsSystem(data);
        using var world = W.World(rivals);
        var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var first = W.Spawn(world, "Hollin One-Arm", W.Bandits, new Vector3(500, 150, 0));
        W.Spawn(world, "Hollin One-Arm", W.Bandits, new Vector3(700, 150, 0));
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", 1, 500, 0));
        world.RunTicks(301);
        rivals.Hit(world, W.Hit(world, leaf, first), world.Characters.Cold(first.Slot)!,
            world.Characters.Cold(leaf.Slot), "Leaf", leader: false);
        rivals.FightEnded(world, won: true);
        Assert.DoesNotContain(W.Page(rivals), l => l.StartsWith("Has come back", StringComparison.Ordinal));
    }
}
