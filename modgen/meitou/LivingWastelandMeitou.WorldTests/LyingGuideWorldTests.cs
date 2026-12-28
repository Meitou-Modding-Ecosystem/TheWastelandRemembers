using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>An Excavation guide who sprang a trap on the squad and got away comes back as a rival (Rivals.Guides.cs).</summary>
[Collection("settings")]
public sealed class LyingGuideWorldTests
{
    // the exile fixture's someone who has just left the squad stands in for the guide: a stranger of a peaceful people, 2 km from the squad
    static Platoon Guide(FiefdomExileWorldTests.Fixture f, bool sprung = true)
    {
        var squad = f.World.Squads.Find(f.Cold.SquadId)!;
        var at = f.World.Characters.Next[f.Exile.Slot].Position;
        var party = Pursuit.NewPlatoon(("Id", f.World.Platoons.NextId()), ("Origin", 0), ("TemplateId", squad.TemplateId), ("Faction", squad.Faction), ("Key", 77UL),
            ("Size", 1), ("Position", new Vector2(at.X, at.Z)), ("CanRegenerate", false), ("SquadId", squad.Id), ("State", PlatoonState.Loaded));
        f.World.Platoons.Add(party);
        squad.PlatoonId = party.Id;
        Tags(party)[GuideRules.Mod] = GuideRules.Mark(f.World.Player.Faction);
        if (sprung) Wanted(f, f.World.Player.Faction);
        return party;
    }

    static IDictionary<string, string> Tags(Platoon p) => (IDictionary<string, string>)typeof(Platoon).GetProperty("ModTags")!.GetValue(p)!;

    static void Wanted(FiefdomExileWorldTests.Fixture f, int by) =>
        f.Cold.Pending = new PendingCrime { Code = CrimeCode.Theft, VictimFaction = by, Timer = 90 };

    static void Go(FiefdomExileWorldTests.Fixture f, float x)
    {
        f.World.Commands.Enqueue(new DebugTeleport([f.Exile], new Vector3(x, 150, 0)) { Tick = f.World.Tick });
        while (f.World.Tick % 60 != 1) f.World.RunTicks(1);
        Assert.Equal(x, f.World.Characters.Next[f.Exile.Slot].Position.X, 1f);
    }

    [SkippableFact]
    public void A_guide_who_led_the_squad_into_a_trap_and_got_away_comes_back_with_a_gang()
    {
        using var f = new FiefdomExileWorldTests.Fixture();
        var party = Guide(f);
        f.World.RunTicks(61);

        var r = Assert.Single(f.Rivals.All);
        Assert.Equal((true, false, "Tessa", GuideRules.Grudge), (r.Guide, r.Exile, r.OldName, r.Grudge));
        Assert.Equal(r.Name, f.Cold.Name);
        Assert.False(Tags(party).ContainsKey(GuideRules.Mod), "Excavation still has them and takes them out of the world");
        Assert.True(party.Persistent);
        Assert.Equal("lw:rival:" + r.Name, Pursuit.ReadTag(party));

        f.World.TakeMessages();
        f.World.GameHours += 9;
        f.World.RunTicks(301);
        Assert.Contains(f.World.TakeMessages(), m => m == $"{r.Name}, the guide who led you into a trap, got away. You know their face now, and they don't like that.");
        Assert.Contains(W.Page(f.Rivals), l => l.StartsWith("Once a guide. Led your squad into a trap, day", StringComparison.Ordinal));

        f.SetOut();
        Assert.NotEqual("Tech Hunters", f.Data.Factions[f.Cold.Faction].Name);   // one of the gang, never one of the peaceful people they came from
        Assert.Equal(f.Cold.Faction, Assert.Single(f.Hired).Faction);
        Assert.Contains(f.World.TakeMessages(), m => m.Contains("is hunting") && m.Contains("in tow"));
        Assert.DoesNotContain("stopped after an error", f.Log);
    }

    [SkippableFact]
    public void What_a_guide_did_is_kept_through_a_save()
    {
        using var f = new FiefdomExileWorldTests.Fixture();
        Guide(f);
        f.World.RunTicks(61);
        using var save = new MemoryStream();
        f.Rivals.Write(save);
        save.Position = 0;
        var loaded = new RivalsSystem(f.Data);
        loaded.Read(save);
        Assert.Equal(save.Length, save.Position);
        var (was, now) = (Assert.Single(f.Rivals.All), Assert.Single(loaded.All));
        Assert.True(now.Guide);
        Assert.Equal((was.Name, was.Gang, was.ActorId, was.Next), (now.Name, now.Gang, now.ActorId, now.Next));
    }

    // a drifter's record says the game draws them a name; where it drew none, "Traveller" is no name for a rival (the test bench, 2026-12-27)
    [SkippableFact]
    public void One_the_game_gave_no_name_gets_one()
    {
        using var f = new FiefdomExileWorldTests.Fixture(FiefdomExileWorldTests.Data(named: true));
        f.Cold.Name = "Bandit";
        Guide(f);
        f.World.RunTicks(61);
        Assert.False(Assert.Single(f.Rivals.All).Name.StartsWith("Bandit", StringComparison.Ordinal), f.Log);
        Assert.True(f.Rivals.All[0].Nameless);
    }

    [SkippableTheory]
    [InlineData("honest")]          // no trap
    [InlineData("near")]            // still within reach of the squad
    [InlineData("caught")]
    [InlineData("dead")]
    [InlineData("other")]           // wanted for a theft from somebody else
    [InlineData("theirs")]          // somebody else's guide
    [InlineData("off")]
    public void Any_other_guide_is_left_to_Excavation(string how)
    {
        using var f = new FiefdomExileWorldTests.Fixture();
        if (how == "near") Go(f, 19500);
        var party = Guide(f, sprung: how is not ("honest" or "other"));
        if (how == "other") Wanted(f, f.Cold.Faction);
        if (how == "theirs") Tags(party)[GuideRules.Mod] = "town-guide/999";
        if (how == "caught") f.Cold.SlaveState = 1;
        if (how == "dead") typeof(Meitou.Simulation.Bodies.MedicalState).GetProperty("Dead")!.SetValue(f.Cold.Medical, true);
        if (how == "off") LwMod.Settings.Rivals = false;
        string mark = Tags(party)[GuideRules.Mod];
        f.World.RunTicks(61);
        Assert.Empty(f.Rivals.All);
        Assert.Equal(mark, Tags(party)[GuideRules.Mod]);
    }

    [SkippableFact]
    public void Getting_clear_later_counts_once_the_theft_is_forgotten()
    {
        using var f = new FiefdomExileWorldTests.Fixture();
        Guide(f, sprung: false);
        Go(f, 19500);
        Wanted(f, f.World.Player.Faction);
        f.World.RunTicks(61);
        Assert.Empty(f.Rivals.All);
        f.Cold.Pending = null;
        Go(f, 18000);
        f.World.RunTicks(61);
        Assert.Single(f.Rivals.All);
    }
}
