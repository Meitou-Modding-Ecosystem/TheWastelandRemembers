using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Xunit;

// #3031 (a player's log, Meitou 0.36): Sabine Crutch's camp squad lost so many in the fight that the game marked it to be made afresh, which
// makes new people and drops the survivors. Her hunt was announced with nobody to send, and she was given up as lost twelve hours later.
// While the roster still holds the rival, the mark is taken off and the squad comes back as it is (RivalsSystem.Spare).
[Collection("settings")]
public class RivalCampRemakeWorldTests
{
    const int Recovering = 0;
    const string Name = "Sabine Crutch";

    static (Meitou.Simulation.World World, RivalsSystem Rivals, Platoon Camp, List<string> Lines) Camp(double next)
    {
        var rivals = new RivalsSystem(null);
        var world = W.World(rivals);
        W.Spawn(world, "Leaf", W.Player, new Vector3(0, 150, 0));
        var camp = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 4, TemplateId = "camp", Faction = W.Bandits,
            Position = new Vector2(6000, 0), Stored = new StoredSquad { Name = "camp" } };
        camp.Stored.Members.Add(new StoredMember(new CharacterCold { Name = Name, Faction = W.Bandits, Medical = new MedicalState([]) },
            new Vector3(6000, 150, 0), 0, true));
        camp.Regenerate = true;                                           // the camp lost most of its people in the fight
        world.Platoons.Add(camp);
        rivals.Read(W.SavedRival(Name, "was beaten by your squad", Recovering, 6000, 0, next: next, platoonId: camp.Id));
        return (world, rivals, camp, []);
    }

    static void Run(Action test)
    {
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        try { LwMod.Settings.Rivals = true; test(); }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    [Fact]
    public void A_recovering_rivals_camp_is_not_made_afresh_while_they_are_in_it() => Run(() =>
    {
        var (world, rivals, camp, lines) = Camp(1e6);
        using var w = world;
        LwMod.Log = lines.Add;
        world.RunTicks(301);
        Assert.False(camp.Regenerate);                                    // the old code left the mark, and the game remade the camp without her
        Assert.Single(lines, l => l.Contains("kept as it is"));
        Assert.Equal("recovering", Assert.Single(rivals.Told()).Phase);
    });

    [Fact]
    public void The_hunt_sets_out_from_the_camp_with_the_rival_in_it() => Run(() =>
    {
        var (world, rivals, camp, lines) = Camp(0);
        using var w = world;
        LwMod.Log = lines.Add;
        world.RunTicks(301);
        Assert.False(camp.Regenerate);
        Assert.Contains(lines, l => l.Contains("is hunting the squad") && l.Contains("actor stored"));
        Assert.DoesNotContain(lines, l => l.Contains("no party holds them"));
        Assert.Equal("hunting", Assert.Single(rivals.Told()).Phase);
    });

    [Fact]
    public void A_camp_to_be_made_afresh_without_the_rival_keeps_its_mark() => Run(() =>
    {
        var (world, _, camp, lines) = Camp(1e6);
        using var w = world;
        camp.Stored!.Members.Clear();
        LwMod.Log = lines.Add;
        world.RunTicks(301);
        Assert.True(camp.Regenerate);
        Assert.DoesNotContain(lines, l => l.Contains("kept as it is"));
    });

    // #4 of the owner's list (2026-12-20): Meitou 0.24+ sets "wait till the squad leaves" with the remake and clears it only once the squad
    // has gone, so a spared camp near the squad never loaded and was not walked on (bv: a rival 25 m off, nobody there). The hold comes off
    // with the remake. Fails on dc's code (the hold stays).
    [SkippableFact]
    public void The_game_hold_till_the_squad_leaves_comes_off_with_the_remake() => Run(() =>
    {
        var hold = typeof(Platoon).GetProperty("AwaitsLeave");
        if (hold is not { CanWrite: true }) throw new SkipException("Meitou before 0.24 has no such hold");
        var (world, rivals, camp, lines) = Camp(1e6);
        using var w = world;
        hold.SetValue(camp, true);
        LwMod.Log = lines.Add;
        world.RunTicks(301);
        Assert.False(camp.Regenerate);
        Assert.Equal(false, hold.GetValue(camp));
        Assert.Contains(lines, l => l.Contains("no longer held till the squad leaves"));
    });
}
