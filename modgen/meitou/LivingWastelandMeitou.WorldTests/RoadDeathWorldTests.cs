using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Xunit;

[Collection("settings")]
public sealed class RoadDeathWorldTests
{
    [SkippableFact]
    public void A_confirmed_offscreen_outlaw_death_overrides_saved_player_credit()
    {
        if (DeathNotices.BuildWatch() is not { } watch) throw new SkipException("can't run here: DeathNotices.BuildWatch() is not { } watch");
        var outlaw = W.Rec("outlaw-t", FcsRecordType.Character, "Kestrel");
        outlaw.Bools["unique"] = true;
        var data = W.Data([outlaw]);
        var deeds = new LwDeedsSystem([], data);
        using var before = W.World(deeds);
        var leaf = W.Spawn(before, "Leaf", W.Player, Vector3.Zero);
        var target = W.Spawn(before, outlaw.Name, W.Bandits, Vector3.One);
        before.Uniques.Bind(outlaw.StringId, target);
        before.RunTicks(31);
        deeds.HitResolved(before, W.Hit(before, leaf, target));
        using var save = new MemoryStream();
        deeds.Write(save);
        save.Position = 0;

        var loaded = new LwDeedsSystem([], data);
        loaded.Read(save);
        var camps = new OutlawCampsSystem([new(8, outlaw.Name, outlaw.StringId, "camp", [])], null, data);
        using var world = W.World(new LwSystem(null, null, data), loaded, camps);
        world.GameHours = before.GameHours;
        world.RunTicks(2);
        string previousAtlas = RecordHost.AtlasList;
        try
        {
            RecordHost.AtlasList = "@@w:Kestrel|";
            Report(watch, world, "OffScreenFight", CharacterId.None, outlaw.StringId, CharacterId.None, W.Bandits);
            world.Uniques.Died(outlaw.StringId, byPlayer: false, faction: W.Bandits);
            Report(watch, world, "OffScreenFight", CharacterId.None, outlaw.StringId, CharacterId.None, W.Bandits);
            world.RunTicks(31);

            Assert.Equal(0, loaded.Deeds.Record.Members.Values.Sum(m => m.Kills));
            Assert.Single(loaded.Deeds.Record.HistoryLines(), line => line.Contains("Kestrel") && line.Contains("Dust Bandits"));
        }
        finally { RecordHost.AtlasList = previousAtlas; }
    }

    [SkippableFact]
    public void A_known_rivals_death_notice_names_the_other_killers_faction_without_player_credit()
    {
        if (DeathNotices.BuildWatch() is not { } watch || !LastingActors.Available) throw new SkipException("can't run here: DeathNotices.BuildWatch() is not { } watch || !LastingActors.Available");
        bool setting = LwMod.Settings.Rivals;
        LwMod.Settings.Rivals = true;
        try
        {
            var data = W.Data([]);
            var deeds = new LwDeedsSystem([], data);
            var rivals = new RivalsSystem(data);
            using var world = W.World(rivals, deeds);
            world.GameHours = 0;
            var leaf = W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var rival = W.Spawn(world, "Hollin", W.Bandits, new Vector3(500, 150, 0));
            var killer = W.Spawn(world, "Scrapper", W.Bandits, new Vector3(510, 150, 0));
            var cold = world.Characters.Cold(rival.Slot)!;
            rivals.Hit(world, W.Hit(world, leaf, rival), cold, world.Characters.Cold(leaf.Slot), "Leaf", leader: true);
            rivals.FightEnded(world, won: true);
            world.GameHours = 10;
            world.RunTicks(301);
            Assert.Single(rivals.Told());
            deeds.HitResolved(world, W.Hit(world, leaf, rival));
            cold.Medical!.GetType().GetProperty("Dead")!.SetValue(cold.Medical, true);

            Report(watch, world, "Bolt", rival, cold.RecordId, killer, W.Bandits);
            world.RunTicks(31);

            Assert.Equal("dead", Assert.Single(rivals.Told()).Phase);
            Assert.Equal(0, deeds.Deeds.Record.Members.Values.Sum(m => m.Kills));
            Assert.Single(deeds.Deeds.Record.HistoryLines(), line => line.Contains(cold.Name) && line.Contains("killed by Dust Bandits"));
        }
        finally { LwMod.Settings.Rivals = setting; }
    }

    // Bric3d (Discord, 2026-12-30): Hask Morrow, turned in alive at Sho-Battai, "was killed by The Holy Nation on the road" the same day.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]    // carried off by the squad and put down again somewhere: nobody was paid, nobody has them
    [InlineData(true, false, false)]    // got away and seen free since
    public void An_outlaw_turned_in_does_not_walk_off_while_out_of_sight(bool paid, bool held, bool stays)
    {
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        var camps = new OutlawCampsSystem([new(8, "Kestrel", "outlaw-t", "camp", [])], null, data);
        using var world = W.World(new LwSystem(null, null, data), deeds, camps);
        world.RunTicks(2);
        world.Uniques.Captured("outlaw-t", true);
        if (paid) deeds.Deeds.Record.PaidCapture("outlaw-t", "Kestrel", "Leaf");
        if (!held) world.Uniques.Freed("outlaw-t");
        var theirs = Party(world, "outlaw-t");
        var other = Party(world, "man-t");
        world.RunTicks(31);
        Assert.Equal(stays, theirs.Imprisoned);
        Assert.False(other.Imprisoned);
    }

    // Bric3d again: "He was caged there but he was sent off as slave I think"
    [SkippableTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]     // the slavers live in a town: he stays where he was left
    public void An_outlaw_sold_on_as_a_slave_goes_with_the_slavers(bool townsfolk, bool follows)
    {
        if (typeof(Meitou.Simulation.Factions.Platoon).GetProperty("MasterPlatoon") is not { } led) throw new SkipException("this Meitou has no slaves following off screen");
        var data = W.Data([]);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(new LwSystem(null, null, data), deeds, new OutlawCampsSystem([new(8, "Kestrel", "outlaw-t", "camp", [])], null, data));
        world.RunTicks(2);
        world.Uniques.Captured("outlaw-t", true);
        deeds.Deeds.Record.PaidCapture("outlaw-t", "Kestrel", "Leaf");
        var slavers = Party(world, "man-t", townsfolk);
        typeof(Meitou.Simulation.Factions.StoredSquad).GetProperty("SquadId")!.SetValue(slavers.Stored, 77);
        var theirs = Party(world, "outlaw-t");
        var cold = theirs.Stored!.Members[0].Cold;
        cold.SlaveState = 1;
        cold.SlaveMaster = 77;
        world.RunTicks(31);
        Assert.Equal(follows ? slavers.Id : -1, (int)led.GetValue(theirs)!);
        Assert.Equal(!follows, theirs.Imprisoned);
        Assert.Equal(follows ? 1 : 0, deeds.Deeds.Record.HistoryLines().Count(l => l.Contains("Kestrel was sold on as a slave.")));
        led.SetValue(theirs, -1);                      // the slavers were wiped out
        world.Platoons.Remove(slavers.Id);
        world.RunTicks(31);
        Assert.True(theirs.Imprisoned);
    }

    static Meitou.Simulation.Factions.Platoon Party(World world, string who, bool pinned = false)
    {
        var stored = new Meitou.Simulation.Factions.StoredSquad { Name = "party", Pinned = pinned };
        stored.Members.Add(new(new CharacterCold { Name = who, RecordId = who }, Vector3.One, 0, true));
        var p = new Meitou.Simulation.Factions.Platoon { Id = world.Platoons.NextId(), Origin = -1, Key = 1, TemplateId = "camp",
            State = Meitou.Simulation.Factions.PlatoonState.Unloaded, Stored = stored };
        world.Platoons.Add(p);
        return p;
    }

    [SkippableTheory]
    [InlineData(false, "Kestrel was killed by Dust Bandits on the road.")]
    [InlineData(true, "Kestrel got loose after the squad turned them in, and was killed by Dust Bandits on the road.")]
    public void A_road_death_after_a_hand_in_says_they_got_loose(bool paid, string line)
    {
        if (DeathNotices.BuildWatch() is not { } watch) throw new SkipException("this Meitou has no death notice");
        var outlaw = W.Rec("outlaw-t", FcsRecordType.Character, "Kestrel");
        outlaw.Bools["unique"] = true;
        var data = W.Data([outlaw]);
        var deeds = new LwDeedsSystem([], data);
        using var world = W.World(new LwSystem(null, null, data), deeds, new OutlawCampsSystem([new(8, "Kestrel", "outlaw-t", "camp", [])], null, data));
        world.RunTicks(2);
        if (paid) deeds.Deeds.Record.PaidCapture("outlaw-t", "Kestrel", "Leaf");
        string before = RecordHost.AtlasList;
        try
        {
            RecordHost.AtlasList = "@@w:Kestrel|";
            Report(watch, world, "OffScreenFight", CharacterId.None, "outlaw-t", CharacterId.None, W.Bandits);
            Assert.Contains(deeds.Deeds.Record.HistoryLines(), l => l.Contains(line));
        }
        finally { RecordHost.AtlasList = before; }
    }

    static void Report(Type watch, World world, string site, CharacterId victim, string record, CharacterId killer, int killerFaction)
    {
        var receive = watch.GetInterface("ICharacterDeathObserver")!.GetMethod("Died")!;
        var payload = receive.GetParameters()[1].ParameterType.GetElementType()!;
        var cause = Enum.Parse(payload.GetProperty("Cause")!.PropertyType, "None");
        var at = Enum.Parse(payload.GetProperty("Site")!.PropertyType, site);
        var notice = payload.GetConstructors().Single(c => c.GetParameters().Length == 9)
            .Invoke([world.Tick, victim, record, W.Bandits, -1, cause, at, killer, killerFaction]);
        receive.Invoke(Activator.CreateInstance(watch)!, [world, notice]);
    }
}
