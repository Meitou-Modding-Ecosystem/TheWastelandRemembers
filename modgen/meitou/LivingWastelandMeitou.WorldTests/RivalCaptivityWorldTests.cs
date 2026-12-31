using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Simulation;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Xunit;

[Collection("settings")]
public sealed class RivalCaptivityWorldTests
{
    [Fact]
    public void Atlas_distinguishes_escape_from_recovery_and_prison()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var id = W.Spawn(world, "Rival", W.Bandits, Vector3.One);
        var cold = world.Characters.Cold(id.Slot)!;
        rivals.Read(W.SavedRival("Rival", "grudge", 0, 1, 0, next: 100));
        cold.SlaveState = 2;
        world.RunTicks(121);
        var escaped = Assert.Single(rivals.AtlasRows(new AtlasBook(), 0));
        Assert.Contains("on the run", escaped.Row);
        Assert.Contains("whereabouts unknown", escaped.Row);
        cold.SlaveState = 3;
        world.RunTicks(300);
        Assert.Contains("Licking their wounds.", Assert.Single(rivals.AtlasRows(null, 0)).Page);
        Assert.False(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        cold.InSomething = HeldState.Imprisoned;
        world.RunTicks(300);
        Assert.Contains("In chains.", Assert.Single(rivals.AtlasRows(null, 0)).Page);
        Assert.False(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void Only_current_slavery_blocks_a_new_grudge(int state, bool eligible)
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        var player = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var foe = W.Spawn(world, "Opponent", W.Bandits, Vector3.One);
        var cold = world.Characters.Cold(foe.Slot)!;
        rivals.Hit(world, W.Hit(world, player, foe), cold, world.Characters.Cold(player.Slot), "Leaf", leader: true);
        cold.SlaveState = (byte)state;
        rivals.FightEnded(world, won: true);
        Assert.Equal(eligible, cold.Name != "Opponent");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void A_captive_rival_resumes_after_release_and_reload(int phase, bool caged)
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var id = W.Spawn(world, "Rival", W.Bandits, Vector3.One);
        var cold = world.Characters.Cold(id.Slot)!;
        cold.SlaveState = 1;
        if (caged) cold.InSomething = HeldState.Imprisoned;
        rivals.Read(W.SavedRival("Rival", "grudge", phase, 1, 0, next: phase == 1 ? 96 : 0));
        world.RunTicks(121);
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Contains("Enslaved.", Assert.Single(rivals.AtlasRows(new AtlasBook(), 0)).Page);
        Assert.True(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        using var saved = new MemoryStream();
        rivals.Write(saved);
        saved.Position = 0;
        var restored = new RivalsSystem(null);
        restored.Read(saved);
        using var next = W.World(restored);
        W.Spawn(next, "Leaf", W.Player, Vector3.Zero);
        var free = W.Spawn(next, "Rival", W.Bandits, Vector3.One);
        next.Characters.Cold(free.Slot)!.SlaveState = 2;
        next.GameHours = 100;
        next.RunTicks(121);
        // an escaped slave lies low while on the run (grizz, Discord 2026-12-19: rivals set out still in shackles)
        Assert.Equal("recovering", Assert.Single(restored.Told()).Phase);
        Assert.Contains("On the run.", Assert.Single(restored.AtlasRows(null, 100)).Page);
        next.Characters.Cold(free.Slot)!.SlaveState = 3;                    // an ex-slave now: the hunt resumes
        next.GameHours += 2;
        next.RunTicks(300);
        Assert.Equal("hunting", Assert.Single(restored.Told()).Phase);
        var escaped = Assert.Single(restored.AtlasRows(null, next.GameHours));
        Assert.False(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        Assert.Contains("out looking for your squad", escaped.Row);
    }

    [Fact]
    public void An_offscreen_party_cannot_carry_a_slave_into_a_hunt()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var stored = new StoredSquad { Name = "Heroes" };
        stored.Members.Add(new StoredMember(new CharacterCold { Name = "Rival", SlaveState = 1 }, Vector3.One, 0, true));
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "heroes",
            Faction = W.Bandits, Position = new Vector2(1500, 0), State = PlatoonState.Unloaded, Stored = stored };
        world.Platoons.Add(party);
        rivals.Read(W.SavedRival("Rival", "grudge", 0, 1500, 0, next: 0));
        world.RunTicks(241);
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Contains("Enslaved.", Assert.Single(rivals.AtlasRows(null, 10)).Page);
        Assert.True(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        Assert.Null(party.Point);
    }

    [Fact]
    public void Nyla_does_not_take_her_captive_party_hunting()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(4500, 0, 0));
        var heroes = new Squad { Id = world.Squads.NextId(), TemplateId = "heroes", Faction = W.Bandits };
        world.Squads.Add(heroes);
        for (int i = 0; i < 8; i++)
        {
            var id = W.Spawn(world, i == 7 ? "Nyla" : "Hero", W.Bandits, Vector3.One, squad: heroes.Id);
            heroes.Members.Add(id);
            if (i == 0) heroes.Leader = id;
            if (i is 0 or 1 or 2 or 5 or 6) world.Characters.Cold(id.Slot)!.SlaveState = 1;
        }
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = heroes.TemplateId,
            Faction = W.Bandits, Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = heroes.Id };
        world.Platoons.Add(party);
        rivals.Read(W.SavedRival("Nyla", "grudge", 0, 1, 0, next: 0));
        world.RunTicks(721);
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Contains("Some of their crew were taken.", Assert.Single(rivals.AtlasRows(new AtlasBook(), 0)).Page);
        Assert.Equal("recovering", Assert.Single(WastelandApi.Rivals())["Phase"]);
        Assert.True(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("is hunting"));
        Assert.Equal(Pursuit.Steering.None, Pursuit.Steer(world, party, [(4500, 0)], null, "Nyla", true));
        Pursuit.WaitOutside(world, party, Vector2.Zero, 500);
        Assert.Null(party.Point);
        Assert.All(heroes.Members, id => Assert.Null(world.Characters.Cold(id.Slot)!.Running));

        foreach (var id in heroes.Members) world.Characters.Cold(id.Slot)!.SlaveState = 0;
        world.GameHours += 2;
        world.RunTicks(300);
        Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);
        Assert.DoesNotContain("taken", Assert.Single(rivals.AtlasRows(null, 2)).Row);
        Assert.False(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        Assert.Single(world.TakeMessages(), m => m.Contains("Nyla, who ") && m.Contains("is hunting you"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_saved_party_before_first_spawn_uses_its_current_slave_state(bool announced)
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var source = new SavePlatoon(W.Rec("heroes", FcsRecordType.SquadTemplate, "Heroes"), null);
        var state = W.Rec("state", FcsRecordType.Character, "Fixture");
        state.Strings["name"] = "Rival";
        state.Ints["slavestate"] = 1;
        var saved = new SavedPlatoon { Pinned = false, Source = source };
        var member = new SavedMember { Source = new SaveCharacter(source, new FcsInstance()) { GameState = state } };
        saved.Members.Add(member);
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "heroes",
            Faction = W.Bandits, Position = new Vector2(1500, 0), State = PlatoonState.Unloaded, Saved = saved };
        world.Platoons.Add(party);
        rivals.Read(W.SavedRival("Rival", "grudge", announced ? 1 : 0, 1500, 0, told: announced));
        world.GameHours = 10;
        world.RunTicks(121);
        if (!announced)
        {
            Assert.Empty(rivals.Told());
            Assert.Equal("Dust Bandit", member.Source.Name);
            return;
        }
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
        Assert.Contains("Enslaved.", Assert.Single(rivals.AtlasRows(null, 10)).Page);
        Assert.True(Assert.IsType<bool>(Assert.Single(WastelandApi.Rivals())["PursuitPaused"]));
        Assert.Null(party.Point);
        if (typeof(SavedMember).GetProperty("Cold") is { } retained)
        {
            retained.SetValue(member, new CharacterCold { Name = "Rival", SlaveState = 3 });
            world.GameHours += 2;
            world.RunTicks(300);
            Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);
            Assert.DoesNotContain("on the run", Assert.Single(rivals.AtlasRows(null, 12)).Row);
        }
    }

    // review 2026-12-31: after a load a rival whose party hadn't come up yet set out with the friends of the last hunt, "beaten" in the same breath
    [Fact]
    public void One_out_of_sight_since_the_load_sets_out_without_the_last_hunts_friends()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var source = new SavePlatoon(W.Rec("heroes", FcsRecordType.SquadTemplate, "Heroes"), null);
        var state = W.Rec("state", FcsRecordType.Character, "Fixture");
        state.Strings["name"] = "Rival";
        var saved = new SavedPlatoon { Pinned = false, Source = source };
        saved.Members.Add(new SavedMember { Source = new SaveCharacter(source, new FcsInstance()) { GameState = state } });
        world.Platoons.Add(new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "heroes",
            Faction = W.Bandits, Position = new Vector2(1500, 0), State = PlatoonState.Unloaded, Saved = saved });
        rivals.Read(W.SavedRival("Rival", "grudge", 0, 1500, 0, next: 5));
        var r = Assert.Single(rivals.All);
        (r.Able, r.Friends, r.Hired) = (ProstheticRules.Able.NoLegs, "heroes", true);
        int returns = r.Returns;
        world.GameHours = 10;
        world.RunTicks(301);
        Assert.Equal((RivalsSystem.Phase.Hunting, returns, 0), (r.Phase, r.Returns, r.FriendsBeaten));
        Assert.Equal((ProstheticRules.Able.Fights, null, false), (r.Able, r.Friends, r.Hired));
        Assert.DoesNotContain(world.TakeMessages(), m => m.Contains("friends"));
    }

    [Fact]
    public void Taken_before_the_first_notice_restores_the_original_name()
    {
        var rivals = new RivalsSystem(null);
        using var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        var id = W.Spawn(world, "Rival", W.Bandits, Vector3.One);
        var cold = world.Characters.Cold(id.Slot)!;
        cold.SlaveState = 1;
        rivals.Read(W.SavedRival("Rival", "grudge", 0, 1, 0, told: false));
        world.GameHours = 10;
        world.RunTicks(121);
        Assert.Empty(rivals.Told());
        Assert.Equal("Dust Bandit", cold.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Capture_drops_only_the_hunts_own_road_destination(bool redirected)
    {
        using var world = W.World();
        var rival = new CharacterCold { Name = "Rival" };
        var stored = new StoredSquad { Name = "Heroes" };
        stored.Members.Add(new StoredMember(rival, Vector3.One, 0, true));
        var p = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "heroes",
            Faction = W.Bandits, Position = new Vector2(1500, 0), State = PlatoonState.Unloaded, Stored = stored };
        world.Platoons.Add(p);
        Assert.Equal(Pursuit.Steering.Road, Pursuit.Steer(world, p, [(0, 0)], null, "Rival", true));
        var redirect = new Vector2(9000, 0);
        if (redirected) p.Point = redirect;
        rival.SlaveState = 1;
        Assert.Equal(Pursuit.Steering.None, Pursuit.Steer(world, p, [(0, 0)], null, "Rival", true));
        Assert.Equal(redirected ? redirect : (Vector2?)null, p.Point);
        rival.SlaveState = 0;
        p.Position = redirect;
        Pursuit.Steer(world, p, [(0, 0)], null, "Rival", true);
        Assert.Equal(redirect, p.Position);
    }

    /// <summary>The user, 2026-12-30: only somebody of significance; a rival is.</summary>
    [Fact]
    public void A_jailed_rival_led_off_by_slavers_goes_into_History_once()
    {
        var data = W.Data([]);
        var rivals = new RivalsSystem(data);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(deeds, rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var who = W.Spawn(world, "Hollin One-Arm", W.Bandits, new Vector3(150, 150, 0));
        rivals.Read(W.SavedRival("Hollin One-Arm", "lost an arm to your squad", phase: 3, 150, 0, next: 0));
        int noted() => deeds.Deeds.Record.HistoryLines().Count(l => l.Contains("Hollin One-Arm was sold on as a slave."));
        world.RunTicks(301);
        Assert.Equal(0, noted());
        var cold = world.Characters.Cold(who.Slot)!;
        (cold.SlaveState, cold.SlaveOwner) = (1, W.Bandits);
        world.RunTicks(601);
        Assert.Equal(1, noted());
    }
}
