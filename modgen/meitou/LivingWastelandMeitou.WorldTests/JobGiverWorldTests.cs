using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Xunit;
using World = Meitou.Simulation.World;

// Roadmap 2.148 (Meitou #3428): the Undertaker in Mongrel gave A Name for the Kingdom, and a Shinobi Guard paid for it.
[Collection("settings")]
public sealed class JobGiverWorldTests
{
    const string Job = "Quest de_name", Other = "Quest cr_coin";
    static readonly string[] jobs = [Other, Job];
    static readonly Vector3 Squin = new(5000, 150, 2000), Away = new(30000, 150, 30000);

    /// <summary>A job taken from the Undertaker in Squin (or out in the wilds), with the squad and a guard beside them.</summary>
    static void Taken(Action<World, LwState, CharacterId, CharacterId, CharacterId> check, Vector3? at = null, bool inPerson = true)
    {
        Skip.IfNot(LastingActors.Available, "no lasting ids on this Meitou: anyone of the kind pays, as before");
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [Job] = new("A Name for the Kingdom", null, 600, ["A Shek exile"], [["Someone of the Shek Kingdom"]], Replacement: true, GiverPays: inPerson),
        };
        try
        {
            var data = HuntersWorldTests.Data();
            var where = at ?? Squin;
            using var world = W.World(new LwDeedsSystem([], data), new LwSystem(null, null, data));
            var leaf = W.Spawn(world, "Leaf", W.Player, where);
            var undertaker = W.Spawn(world, "Undertaker", W.Bandits, where + Vector3.UnitX * 20);
            var guard = W.Spawn(world, "Shinobi Guard", W.Bandits, where + Vector3.UnitZ * 20);
            world.RunTicks(31);
            var state = LwState.For(world);
            state.Set(world, Job, 1);
            JobsPage.Accepted(world, state, Job, undertaker);
            state.Set(world, Job, 2);
            check(world, state, leaf, undertaker, guard);
        }
        finally { JobsPage.Details = prior; }
    }

    static bool Pays(World world, CharacterId speaker) => JobGivers.Answers(world, speaker, jobs, 2);

    static string Payee(World world, LwState state) => JobsPage.Row(world, state.Core, Job, 2).Destination;

    static string? Lost(World world, LwState state) => JobsPage.Row(world, state.Core, Job, 1).Replacement;

    static void Move(World world, CharacterId who, Vector3 to) => world.Characters.Place(who.Slot, to, 0);

    static void Wait(World world, double hours)
    {
        world.RunTicks(151);
        world.GameHours += hours;
        world.RunTicks(151);
    }

    [SkippableFact]
    public void The_giver_is_told_and_the_guard_beside_them_is_not() => Taken((world, state, _, undertaker, guard) =>
    {
        Assert.True(Pays(world, undertaker));
        Assert.False(Pays(world, guard));
        Assert.True(JobGivers.Answers(world, undertaker, jobs, -2));                     // "You have my coin"
        Assert.False(JobGivers.Answers(world, guard, jobs, -2));
        Assert.Equal("Report to Undertaker, Squin", Payee(world, state));
        Assert.Equal("Lost the item? Ask Undertaker for another.", Lost(world, state));
        Assert.False(JobGivers.Answers(world, guard, jobs, 3));                          // no such job
        Wait(world, 24);
        Assert.False(Pays(world, guard));
    });

    [SkippableFact]
    public void A_giver_who_died_or_is_jailed_leaves_it_to_the_others() => Taken((world, state, leaf, undertaker, guard) =>
    {
        world.Characters.Cold(undertaker.Slot)!.InSomething = HeldState.Imprisoned;
        Assert.True(Pays(world, guard));
        Assert.Equal("Report to A Shek exile", Payee(world, state));
        Assert.Equal("Lost the item? Ask an eligible giver for another.", Lost(world, state));
        world.Characters.Cold(undertaker.Slot)!.InSomething = HeldState.None;
        Assert.False(Pays(world, guard));

        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(undertaker.Slot)!.Medical, true);
        world.RunTicks(151);
        world.Characters.Remove(undertaker);
        Move(world, leaf, Away);
        Wait(world, 24);
        Assert.True(Pays(world, guard));                                                  // remembered, though the body is long gone
    });

    [SkippableFact]
    public void A_giver_out_of_sight_is_waited_for_until_the_squad_has_looked_in_their_town() => Taken((world, state, leaf, undertaker, guard) =>
    {
        Move(world, leaf, Away);
        world.Characters.Remove(undertaker);
        Wait(world, 48);
        Assert.False(Pays(world, guard));                                                 // unloaded, not gone: the squad hasn't been back
        Assert.Equal("Report to Undertaker, Squin", Payee(world, state));

        Move(world, leaf, Squin);
        world.RunTicks(151);
        Assert.False(Pays(world, guard));                                                 // only just back
        Wait(world, 1);
        Assert.True(Pays(world, guard));
        Assert.Equal("Report to A Shek exile", Payee(world, state));

        using var saved = new MemoryStream();
        using (var w = new BinaryWriter(saved, System.Text.Encoding.UTF8, leaveOpen: true)) state.Core.Write(w);
        saved.Position = 0;
        var loaded = new LwCore();
        loaded.Read(new BinaryReader(saved));
        Assert.True(JobsPage.Giver(loaded, Job)!.Gone);
    });

    [SkippableFact]
    public void Someone_the_player_cannot_tell_from_the_giver_will_do_in_the_same_town_only() => Taken((world, _, _, _, _) =>
    {
        Assert.True(Pays(world, W.Spawn(world, "Undertaker", W.Bandits, Squin + Vector3.UnitZ * 40)));
        Assert.False(Pays(world, W.Spawn(world, "Undertaker", W.Bandits, Away)));
    });

    /// <summary>"A worker will tell you": everyone but the one who said it, though they all share a name.</summary>
    [SkippableFact]
    public void Only_the_giver_themselves_is_shut_out_of_the_step_for_someone_else() => Taken((world, _, _, undertaker, guard) =>
    {
        Assert.False(JobGivers.Answers(world, undertaker, jobs, -1002));
        Assert.True(JobGivers.Answers(world, guard, jobs, -1002));
        Assert.True(JobGivers.Answers(world, W.Spawn(world, "Undertaker", W.Bandits, Squin + Vector3.UnitZ * 40), jobs, -1002));
    });

    [SkippableFact]
    public void A_giver_met_in_the_wilds_has_no_town_to_look_in() => Taken((world, state, _, undertaker, guard) =>
    {
        Assert.False(Pays(world, guard));
        world.Characters.Remove(undertaker);
        world.RunTicks(2);
        Assert.True(Pays(world, guard));
        Assert.Equal("Report to A Shek exile", Payee(world, state));
    }, Away);

    [SkippableFact]
    public void A_job_taken_before_this_build_is_paid_by_anyone_of_the_kind_as_it_was() => Taken((world, state, _, undertaker, guard) =>
    {
        Assert.Equal(0UL, JobsPage.Giver(state.Core, Job)!.Actor);
        Assert.True(Pays(world, guard));
        Assert.True(Pays(world, undertaker));
        Assert.False(JobGivers.Answers(world, guard, jobs, 1 * -2));
        Assert.True(JobGivers.Answers(world, guard, jobs, 1));                            // nobody on record at all
    }, inPerson: false);
}
