using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Xunit;

[Collection("settings")]
public sealed class JobsPageWorldTests
{
    [Theory]
    [InlineData(1, "Finch at the University", "Bring 4 × Iron Plates")]
    [InlineData(2, "Report to Tech Hunters", "Kill Rhinobot. Bring 1 × CPU of Rhinobot")]
    public void A_job_shows_the_current_requirements_separately_from_the_destination(int step, string destination, string objective)
    {
        const string id = "Quest old_chain";
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("An old job", null, 3000, ["Tech Hunters"], [["Finch at the University"]],
                ReportState: "Rhinobot killed by player", RequiredItems: [[new("Iron Plates", 4)], [new("CPU of Rhinobot", 1)]]),
        };
        try
        {
            using var world = W.World();
            var row = JobsPage.Row(world, new LwCore(), id, step);
            Assert.Equal(destination, row.Destination);
            Assert.Equal(objective, row.Objective);
        }
        finally { JobsPage.Details = prior; }
    }

    [Theory]
    [InlineData(true, false, "Boss Simion is dead. Do this step first, then report to United Cities")]
    [InlineData(false, true, "Boss Simion is your prisoner. Do this step first, then report to United Cities")]
    [InlineData(false, false, null)]
    public void A_target_dealt_with_before_the_step_shows_what_is_left(bool killed, bool held, string? objective)
    {
        // Geotanasy killed Simion before asking a farmer and the job never finished (roadmap 2.109): the report needs the step
        const string id = "Quest qc_rebel_farm";
        var (prior, priorStates) = (JobsPage.Details, JobsPage.StateTrue);
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("The Rebel Farmers' Harvest", null, 18000, ["United Cities"], [["Ask the farmer at a farm shop about Simion"]],
                ReportState: "Boss Simion killed by player", ReportHeldState: "Boss Simion imprisoned by player",
                ReportStateId: "kill-state", ReportHeldStateId: "held-state"),
        };
        JobsPage.StateTrue = state => (state == "kill-state" && killed) || (state == "held-state" && held);
        try
        {
            using var world = W.World();
            var step = JobsPage.Row(world, new LwCore(), id, 1);
            Assert.Equal("Ask the farmer at a farm shop about Simion", step.Destination);
            Assert.Equal(objective, step.Objective);
            Assert.Equal("Kill or capture Boss Simion", JobsPage.Row(world, new LwCore(), id, 2).Objective);
        }
        finally { (JobsPage.Details, JobsPage.StateTrue) = (prior, priorStates); }
    }

    [Theory]
    [InlineData(false, 1, null, null)]
    [InlineData(true, 1, "Marta Cull is dead, and not by your hand. Only their body will pay now, so bring it in or dismiss the job",
        "Marta Cull is dead, and not by your hand. Nobody pays for that, so dismiss the job")]
    [InlineData(true, 2, null, "Marta Cull is dead, and not by your hand. Nobody pays for that, so dismiss the job")]
    public void A_target_someone_else_killed_says_so(bool dead, int step, string? contractSays, string? jobSays)
    {
        // SWEEP.md F1: a job already taken gave no sign that it could never be finished
        const string job = "Quest convoy", contract = "Contract cull";
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [contract] = new("Marta Cull", "Marta Cull", 3000, ["United Cities"], TargetRecord: "cull"),
            [job] = new("The Convoy", null, 13000, ["Tech Hunters"], [["A guard"]], ReportState: "Marta Cull killed by player", TargetRecord: "cull"),
        };
        try
        {
            using var world = W.World();
            var who = W.Spawn(world, "Marta Cull", W.Bandits, default);
            world.Uniques.Bind("cull", who);
            if (dead) world.Uniques.Died("cull", false);
            Assert.Equal(contractSays, JobsPage.Row(world, new LwCore(), contract, step).Objective);
            Assert.Equal(jobSays, JobsPage.Row(world, new LwCore(), job, step).Objective);
            if (!dead) return;
            world.Uniques.Died("cull", true);          // the squad's own kill: nothing is lost
            Assert.Null(JobsPage.Row(world, new LwCore(), contract, 1).Objective);
            Assert.Equal("Kill Marta Cull", JobsPage.Row(world, new LwCore(), job, 2).Objective);
        }
        finally { JobsPage.Details = prior; }
    }

    [Fact]
    public void A_target_who_is_not_unique_is_your_prisoner_in_your_own_cage()
    {
        const string id = "Quest iq_fog";
        var (prior, priorNamed) = (JobsPage.Details, JobsPage.NamedKilled);
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("Why the Fogmen Take the Living", null, 18000, ["Mongrel"], [["Ask a hive merchant"]],
                ReportState: "Fog Prince killed by player", ReportStateId: "kill-state", ReportNamed: "Fog Prince",
                ReportHeldState: "Fog Prince imprisoned by player", ReportHeldStateId: "held-state", ReportHeldNamed: "Fog Prince"),
        };
        JobsPage.NamedKilled = _ => false;
        try
        {
            var data = W.Data([W.Rec("r-Fog Prince", FcsRecordType.Character, "Fog Prince")]);
            using var world = W.World(new LwSystem(null, null, data));
            var prince = W.Spawn(world, "Fog Prince", W.Bandits, default);
            world.RunTicks(3);
            Assert.Null(JobsPage.Row(world, new LwCore(), id, 1).Objective);
            PrisonerDealsWorldTests.Hold(world, prince);
            world.RunTicks(90);
            Assert.Equal("Fog Prince is your prisoner. Do this step first, then report to Mongrel", JobsPage.Row(world, new LwCore(), id, 1).Objective);
        }
        finally { (JobsPage.Details, JobsPage.NamedKilled) = (prior, priorNamed); }
    }

    [Theory]
    [InlineData(true, "Fog Prince is dead. Do this step first, then report to Mongrel")]
    [InlineData(false, null)]
    public void A_target_who_is_not_unique_counts_as_dead_by_the_squads_own_record(bool killed, string? objective)
    {
        // Every fog nest has a Fog Prince, so Meitou keeps no world state for one (a player's log, 2026-12-21)
        const string id = "Quest iq_fog";
        var (prior, priorStates, priorNamed) = (JobsPage.Details, JobsPage.StateTrue, JobsPage.NamedKilled);
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("Why the Fogmen Take the Living", null, 18000, ["Mongrel"], [["Ask a hive merchant"]],
                ReportState: "Fog Prince killed by player", ReportStateId: "kill-state", ReportNamed: "Fog Prince"),
        };
        JobsPage.StateTrue = _ => false;
        JobsPage.NamedKilled = name => killed && name == "Fog Prince";
        try
        {
            using var world = W.World();
            Assert.Equal(objective, JobsPage.Row(world, new LwCore(), id, 1).Objective);
            Assert.Equal("Kill Fog Prince", JobsPage.Row(world, new LwCore(), id, 2).Objective);
        }
        finally { (JobsPage.Details, JobsPage.StateTrue, JobsPage.NamedKilled) = (prior, priorStates, priorNamed); }
    }

    [Fact]
    public void A_lost_note_keeps_its_destination_and_dismissal_frees_one_slot_after_reload()
    {
        const string id = "Quest cr_note";
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails>
        {
            [id] = new("The Sealed Note", null, 200, ["Empire farmers"], [["Mongrel"]], Replacement: true),
        };
        try
        {
            var data = W.Data([]);
            var system = new LwSystem(null, null, data);
            using var world = W.World(system);
            var bag = new Inventory();
            var note = new ItemInstance { Record = "test-note", Name = "Sealed Note" };
            bag.Items.Add(note);
            W.Spawn(world, "Squad member", W.Player, Vector3.Zero, bag);
            var giver = W.Spawn(world, "Courier", W.Bandits, Vector3.Zero);
            world.RunTicks(2);
            var state = LwState.For(world);
            state.Set(world, id, 1);
            state.Set(world, LwMod.JobVariable, 1);
            JobsPage.Accepted(world, state, id, giver);
            Assert.True(bag.RemoveOne(note));
            Assert.Equal(0, LwMod.SquadCarries(world, "test-note"));

            using var save = new MemoryStream();
            system.Write(save);
            save.Position = 0;
            var reloaded = new LwSystem(null, null, data);
            using var loadedWorld = W.World(reloaded);
            reloaded.Read(save);
            loadedWorld.RunTicks(2);
            var loaded = LwState.For(loadedWorld);
            loaded.PublishSummary(loadedWorld);
            var row = Assert.Single(loaded.JobRows);
            Assert.Equal("Mongrel", row.Destination);
            Assert.Contains("Courier", row.Giver);
            Assert.Equal("Empire farmers", row.Payee);
            Assert.Contains("200", row.Pay);
            Assert.NotNull(row.Replacement);
            var command = new DismissJob(loaded, row.Id, row.Step, row.Revision) { Tick = loadedWorld.Tick };
            Assert.False(JobsPage.Dismiss(world, state, command));
            reloaded.Inputs(loadedWorld, [command, command]);
            Assert.Empty(loaded.JobRows);
            Assert.Equal(0, loaded.Get(LwMod.JobVariable));
        }
        finally { JobsPage.Details = prior; }
    }

    [Fact]
    public void Dismissal_charges_the_givers_faction_only_once()
    {
        const string id = "Contract test";
        var prior = JobsPage.Details;
        JobsPage.Details = new Dictionary<string, JobDetails> { [id] = new("A dangerous job", "Target", 4000, null, StandingLoss: 2) };
        try
        {
            var data = W.Data([]);
            var system = new LwSystem(null, null, data);
            using var world = W.World(system);
            var giver = W.Spawn(world, "Giver", W.Bandits, Vector3.Zero);
            world.RunTicks(2);
            var state = LwState.For(world);
            state.Set(world, id, 1);
            state.Set(world, LwMod.JobVariable, 1);
            JobsPage.Accepted(world, state, id, giver);
            var row = JobsPage.Row(world, state.Core, id, 1);
            Assert.Equal(2, row.StandingLoss);
            var request = new DismissJob(state, row.Id, row.Step, row.Revision) { Tick = world.Tick };
            float before = data.Relations.Get(W.Bandits, W.Player);
            system.Inputs(world, [request, request]);
            Assert.Equal(before - 2, data.Relations.Get(W.Bandits, W.Player));
            Assert.Equal(0, state.Get(LwMod.JobVariable));
        }
        finally { JobsPage.Details = prior; }
    }
}
