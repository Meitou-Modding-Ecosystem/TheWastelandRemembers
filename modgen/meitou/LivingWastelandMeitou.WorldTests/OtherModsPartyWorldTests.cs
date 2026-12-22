using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Xunit;
using SimWorld = Meitou.Simulation.World;

// Roadmap 2.135 (read in PZA's Supply Lines 0.11.0, 2026-12-20): its caravans are parties it holds, sends and despawns on arrival, marked
// "pza.supply:". A caravan guard who became a rival had that party marked persistent, tagged and steered by TWR, so both mods sent the same
// party and the rival could vanish with the caravan. Another mod's party is now left alone: the rival is treated as having no party and sent
// in person while in the world. Fails on de's code (the caravan is tagged and made persistent).
[Collection("settings")]
public class OtherModsPartyWorldTests
{
    const int Hunting = 1;

    static readonly List<string> logged = [];

    static void Run(Action test)
    {
        bool on = LwMod.Settings.Rivals;
        var log = LwMod.Log;
        logged.Clear();
        try { LwMod.Settings.Rivals = true; LwMod.Log = l => { lock (logged) logged.Add(l); }; test(); }
        finally { LwMod.Settings.Rivals = on; LwMod.Log = log; }
    }

    /// <summary>
    /// A hunting rival in a loaded party marked <paramref name="mark"/> (null: unmarked) and held without a name as Supply Lines holds its
    /// caravans (when <paramref name="hold"/>), the squad 300 m off.
    /// </summary>
    static (SimWorld World, Platoon Party) Caravan(string? mark, bool hold = true)
    {
        var data = W.Data([]);
        data.Relations.Add(W.Bandits, W.Player, -100);
        var rivals = new RivalsSystem(data);
        var world = W.World(new AiSystem(data), rivals);
        var own = new Squad { Id = world.Squads.NextId(), TemplateId = "player", Faction = W.Player };
        world.Squads.Add(own);
        var leaf = W.Spawn(world, "Leaf", W.Player, new Vector3(3000, 150, 0), squad: own.Id);
        own.Members.Add(leaf);
        own.Leader = leaf;
        var crew = new Squad { Id = world.Squads.NextId(), TemplateId = "caravan", Faction = W.Bandits };
        world.Squads.Add(crew);
        var guard = W.Spawn(world, "Tarn Two-Coin", W.Bandits, new Vector3(0, 150, 0), squad: crew.Id);
        crew.Members.Add(guard);
        crew.Leader = guard;
        var party = new Platoon { Id = world.Platoons.NextId(), Origin = 0, Key = 1, TemplateId = "caravan", Faction = W.Bandits,
            Position = Vector2.Zero, State = PlatoonState.Loaded, SquadId = crew.Id };
        if (mark is not null) typeof(Platoon).GetProperty("ModTag")!.SetValue(party, mark);
        world.Platoons.Add(party);
        if (hold) typeof(PopulationSystem).GetMethod("HoldPlatoon", [typeof(SimWorld), typeof(int), typeof(bool)])?.Invoke(null, [world, party.Id, true]);
        crew.PlatoonId = party.Id;
        rivals.Read(W.SavedRival("Tarn Two-Coin", "watched your squad rob the caravan", Hunting, 0, 0));
        return (world, party);
    }

    [SkippableFact]
    public void A_rival_in_another_mods_caravan_leaves_the_caravan_to_that_mod() => Run(() =>
    {
        if (typeof(Platoon).GetProperty("ModTag") is null || typeof(Platoon).GetProperty("Held") is null) throw new SkipException("marks and holds");
        var (world, party) = Caravan("pza.supply:7");
        using var _ = world;
        world.RunTicks(301);
        Assert.Equal("pza.supply:7", Pursuit.SharedTag(party));
        Assert.Null(Pursuit.ReadTag(party) is { } tag && Pursuit.IsTwrTag(tag) ? tag : null);
        Assert.False(party.Persistent);
        Assert.Contains(logged, l => l.Contains("Tarn Two-Coin") && l.Contains("which another mod runs"));
    });

    [SkippableTheory]
    [InlineData(null, true)]
    [InlineData("pza.supply:7", false)]
    public void A_party_unheld_or_unmarked_is_still_the_rivals_own(string? mark, bool hold) => Run(() =>
    {
        if (typeof(Platoon).GetProperty("ModTag") is null || typeof(Platoon).GetProperty("Held") is null) throw new SkipException("checked in part: can't run here: typeof(Platoon).GetProperty('ModTag') is null || typeof(Platoon).GetProperty('Held') is null");
        var (world, party) = Caravan(mark, hold);
        using var _ = world;
        world.RunTicks(301);
        Assert.True(party.Persistent);
        Assert.StartsWith("lw:rival:", Pursuit.ReadTag(party));
    });

    [SkippableTheory]
    [InlineData("pza.supply:7", true, true)]
    [InlineData("pza.supply:7", false, false)]
    [InlineData("lw:rival:Tarn Two-Coin", true, false)]
    [InlineData("", true, false)]
    public void Another_mods_held_party_is_told_from_ours(string mark, bool hold, bool theirs)
    {
        if (typeof(Platoon).GetProperty("ModTag") is null || typeof(Platoon).GetProperty("Held") is not { } held) throw new SkipException("checked in part: can't run here: typeof(Platoon).GetProperty('ModTag') is null || typeof(Platoon).GetProperty('Held') is not { } held");
        var party = new Platoon { Id = 1, Origin = 0, Key = 1, TemplateId = "caravan" };
        typeof(Platoon).GetProperty("ModTag")!.SetValue(party, mark);
        held.SetValue(party, hold);
        Assert.Equal(theirs, Pursuit.AnotherModsParty(party));
    }
}
