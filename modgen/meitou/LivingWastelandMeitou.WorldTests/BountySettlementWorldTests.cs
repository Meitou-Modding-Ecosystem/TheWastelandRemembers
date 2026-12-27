using LivingWasteland.MeitouMod;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Dialogue;
using Xunit;

[Collection("settings")]
public sealed class BountySettlementWorldTests
{
    const string Contract = "Contract test_outlaw", Outlaw = "test-outlaw";
    const int Posted = 2000, GiveMoney = 9, SetContract = 14000, ChangeJobs = 16000, OpenContract = 12000;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_single_dead_outlaw_can_currently_pay_both_ways(bool deskFirst)
    {
        var harmony = new Harmony("livingwasteland.tests.bountyreceipts");
        var previousLog = LwMod.Log;
        var previousDetails = JobsPage.Details;
        var lines = new List<string>();
        try
        {
            JobsPage.Details = new Dictionary<string, JobDetails> { [Contract] = new("Wanted outlaw", "Wanted outlaw", Posted, ["United Cities"], TargetRecord: Outlaw) };
            LwMod.Log = lines.Add;
            BountyReceipts.Register(harmony);
            BothPayments(deskFirst);
            var receipt = Assert.Single(lines, line => line.StartsWith("bounty receipt:", StringComparison.Ordinal));
            Assert.Contains("Wanted outlaw [test-outlaw], payer United Cities, 1000 cats", receipt);
            Assert.Contains(deskFirst ? "Contract test_outlaw=open" : "Contract test_outlaw=completed", receipt);
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            JobsPage.Details = previousDetails;
            LwMod.Log = previousLog;
        }
    }

    // SWEEP.md F43: the desk had them, the giver wanted them, and the contract stayed open for good
    [Theory]
    [InlineData(false, false, 1, 2)]     // alive: settled
    [InlineData(true, false, 1, 2)]      // dead by someone else's hand: nobody could ever report it
    [InlineData(true, true, 1, 1)]       // the squad's own kill still pays at the giver
    [InlineData(false, false, 0, 0)]     // not our contract
    public void Another_desks_payment_settles_a_contract_that_could_not_be_reported(bool dead, bool byPlayer, int before, int after)
    {
        var previousDetails = JobsPage.Details;
        try
        {
            const string quest = "Quest test_outlaw";
            JobsPage.Details = new Dictionary<string, JobDetails>
            {
                [Contract] = new("Wanted outlaw", "Wanted outlaw", Posted, ["Traders Guild"], TargetRecord: Outlaw),
                [quest] = new("A long job", null, Posted, ["Traders Guild"], Steps: [], TargetRecord: Outlaw),
            };
            var data = W.Data([W.Rec("empire-t", FcsRecordType.Faction, "United Cities"), W.Rec(Outlaw, FcsRecordType.Character, "Wanted outlaw")]);
            using var world = W.World(new LwSystem(null, null, data));
            var carrier = W.Spawn(world, "Courier", W.Player, default);
            var outlaw = W.Spawn(world, "Wanted outlaw", W.Bandits, default);
            world.Uniques.Bind(Outlaw, outlaw);
            world.RunTicks(2);
            if (dead)
            {
                typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(world.Characters.Cold(outlaw.Slot)!.Medical, true);
                world.Uniques.Died(Outlaw, byPlayer);
            }
            var state = LwState.For(world);
            state.Set(world, Contract, before);
            state.Set(world, quest, 1);
            state.Set(world, LwMod.JobVariable, 1 + before);

            BountyReceipts.Paid(world, carrier, outlaw, data.FactionIndex("empire-t"), 1000);
            BountyReceipts.Paid(world, carrier, outlaw, data.FactionIndex("empire-t"), 1000);
            Assert.Equal(before, state.Get(Contract));                              // the line that paid may still close it itself
            world.RunTicks(3);

            Assert.Equal(after, state.Get(Contract));
            Assert.Equal(1, state.Get(quest));                                      // it has an ending of its own for "taken alive"
            Assert.Equal(1 + (after == 1 ? 1 : 0), state.Get(LwMod.JobVariable));   // and the slot is free again, once
        }
        finally { JobsPage.Details = previousDetails; }
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    public void Paid_named_captures_credit_the_knockout_or_the_member_who_handed_them_in(
        bool alive, bool reload, bool squadKnockout)
    {
        const string boss = "capture-boss";
        var rules = new[]
        {
            new TitleRule("bugcatcher", "Bug-Catcher", "member", "named_capture", null, ["Bugmaster"], 1),
            new TitleRule("bountytakers", "the Bounty Takers", "squad", "named_bounty", null, null, 2),
        };
        var data = W.Data([W.Rec(boss, FcsRecordType.Character, "Bugmaster")]);
        var tracker = new LwDeedsSystem(rules, data);
        using var world = W.World(tracker);
        var claimant = W.Spawn(world, "Ruka", W.Player, default);
        var hired = new Blackboard([]);
        var mercenaries = new Squad { Id = world.Squads.NextId(), TemplateId = "bodyguards", Faction = W.Bandits, Ai = hired };
        world.Squads.Add(mercenaries);
        hired.StartContract(new AiPackage { Id = "escort", Name = "Escort", Signal = 12, Roles = [[], [], [], [], []] },
            world.GameHours, 24, target: claimant);
        var striker = squadKnockout ? W.Spawn(world, "Leaf", W.Player, default)
            : W.Spawn(world, "Hired blade", W.Bandits, default, squad: mercenaries.Id);
        var prisoner = W.Spawn(world, "Renamed captive", W.Bandits, default);
        world.Uniques.Bind(boss, prisoner);
        world.RunTicks(31);
        if (!squadKnockout) Assert.True(LwDeedsSystem.IsHired(world, world.Characters.Cold(striker.Slot)!));
        var body = world.Characters.Cold(prisoner.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(body.Medical, !alive);
        typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(body.Medical, true);
        if (alive) tracker.HitResolved(world, W.Hit(world, striker, prisoner));
        if (reload)
        {
            using var bytes = new MemoryStream();
            tracker.Write(bytes);
            bytes.Position = 0;
            tracker.Read(bytes);
        }

        BountyReceipts.Paid(world, claimant, prisoner, W.Bandits, 1000);
        var record = tracker.Deeds.Record;
        string credited = squadKnockout ? "Leaf" : "Ruka";
        if (!alive)
        {
            Assert.False(record.AnyHolds("bugcatcher"));
            return;
        }

        Assert.True(record.HoldsTop(credited, "bugcatcher"));
        Assert.False(record.HoldsTop(squadKnockout ? "Ruka" : "Leaf", "bugcatcher"));
        Assert.False(record.KilledNamed("Bugmaster"));
        using var saved = new MemoryStream();
        using var writer = new BinaryWriter(saved);
        record.Write(writer);
        saved.Position = 0;
        var loaded = new SquadRecord(rules);
        using var reader = new BinaryReader(saved);
        Assert.True(loaded.Read(reader));
        BountyReceipts.Paid(world, claimant, prisoner, W.Bandits, 1000);
        Assert.Single(record.History, row => row.Text.Contains("brought in Bugmaster alive"));
        loaded.Kill("Ruka", "Bandits", true, "Bugmaster");
        Assert.DoesNotContain("bountytakers", loaded.CrewTitles);
        loaded.Kill("Ruka", "Bandits", true, "Dust King");
        Assert.Contains("bountytakers", loaded.CrewTitles);
        Assert.True(loaded.HoldsTop(credited, "bugcatcher"));
    }

    static void BothPayments(bool deskFirst)
    {
        var city = W.Rec("empire-t", FcsRecordType.Faction, "United Cities");
        city.Bools["offers bounties"] = true;
        var data = W.Data([city,
            W.Rec(Outlaw, FcsRecordType.Character, "Wanted outlaw"), .. ReportDialogue()]);
        int empire = data.FactionIndex("empire-t");
        var dialogue = new DialogueSystem(data, new DialogueSettings { AmbientEvents = true }) { Extensions = new SimulationExtensions() };
        dialogue.Extensions.DialogueConditions.Add(OpenContract, check => check.Compare(LwState.For(check.World).Get(Contract)));
        dialogue.Extensions.DialogueEffects.Add(SetContract, act => LwState.For(act.World).Set(act.World, Contract, act.Effect.Value));
        dialogue.Extensions.DialogueEffects.Add(ChangeJobs, act => LwState.For(act.World).Add(act.World, LwMod.JobVariable, act.Effect.Value));
        var desk = new ArrestSystem(new CrimeSystem(data.Relations), GameConstants.Default);
        // Meitou 0.26.3 reports the payout itself (IBountyPaymentObserver) and the Harmony patch stays off
        ITickSystem[] systems = LifecycleWatch.BuildWatches().TryGetValue("BountyPaid", out var watch)
            ? [dialogue, new LwSystem(null, dialogue, data), (ITickSystem)Activator.CreateInstance(watch)!]
            : [dialogue, new LwSystem(null, dialogue, data)];
        using var world = W.World(systems);
        var carrier = W.Spawn(world, "Courier", W.Player, default);
        var officer = W.Spawn(world, "Officer", empire, default);
        var giver = W.Spawn(world, "Giver", empire, default);
        var outlaw = W.Spawn(world, "Wanted outlaw", W.Bandits, default);
        world.Uniques.Bind(Outlaw, outlaw);
        world.RunTicks(2);
        var body = world.Characters.Cold(outlaw.Slot)!;
        typeof(MedicalState).GetProperty(nameof(MedicalState.Dead))!.SetValue(body.Medical, true);
        body.Bounties = new BountyLedger();
        var posted = body.Bounties.Get(empire, "United Cities");
        posted.Amount = Posted;
        world.Characters.Cold(carrier.Slot)!.Carrying = outlaw;
        body.CarriedBy = carrier;
        var state = LwState.For(world);
        state.Set(world, Contract, 1);
        state.Set(world, LwMod.JobVariable, 1);
        long purse = world.Player.Money;

        if (deskFirst)
        {
            Desk();
            Assert.Equal(1, state.Get(Contract));
            Assert.Equal(1, state.Get(LwMod.JobVariable));
            Report();
        }
        else
        {
            Report();
            Assert.False(posted.Claimed);
            Desk();
        }

        Assert.Equal(purse + Posted + Posted / 2, world.Player.Money);
        Assert.Equal(2, state.Get(Contract));
        Assert.Equal(0, state.Get(LwMod.JobVariable));
        Assert.True(posted.Claimed);
        Assert.Equal(0, desk.PayBounty(world, officer, carrier));

        void Desk() => Assert.Equal(Posted / 2, desk.PayBounty(world, officer, carrier));

        void Report()
        {
            // Stage the compiled report-back after the verified kill. Its payout and variable effects
            // run through real Meitou dialogue. An ordinary report does not require carrying the corpse.
            world.Characters.Cold(carrier.Slot)!.Carrying = CharacterId.None;
            body.CarriedBy = CharacterId.None;
            long before = world.Player.Money;
            Assert.True(dialogue.FireEvent(world, giver, carrier, 1));
            world.RunTicks(12);
            Assert.Equal(before + Posted, world.Player.Money);
            world.Characters.Cold(carrier.Slot)!.Carrying = outlaw;
            body.CarriedBy = carrier;
        }
    }

    static IEnumerable<FcsRecord> ReportDialogue()
    {
        var giver = W.Rec("r-Giver", FcsRecordType.Character, "Contract giver");
        var pack = W.Rec("bounty-report-package", (FcsRecordType)73, "Bounty package");
        giver.References["dialogue package"] = [new(pack.StringId, 0, 0, 0)];
        var root = W.Rec("bounty-report-root", (FcsRecordType)18, "Report back");
        pack.References["dialogs"] = [new(root.StringId, 1, 0, 0)];
        root.Bools["monologue"] = true;
        var line = W.Rec("bounty-report-line", (FcsRecordType)19, "Report payment");
        line.Strings["text0"] = "Here is your pay.";
        foreach (var speech in new[] { root, line })
            speech.Floats["chance permanent"] = speech.Floats["chance temporary"] = 100;
        root.References["lines"] = [new(line.StringId, 0, 0, 0)];
        var accepted = W.Rec("bounty-open-contract", (FcsRecordType)30, "Contract is active");
        accepted.Ints["condition name"] = OpenContract;
        root.References["conditions"] = [new(accepted.StringId, 1, 0, 0)];
        line.References["effects"] = [];
        yield return giver;
        yield return pack;
        yield return root;
        yield return line;
        yield return accepted;
        foreach (var (code, value) in new[] { (GiveMoney, Posted), (SetContract, 2), (ChangeJobs, -1) })
        {
            var effect = W.Rec($"bounty-effect-{code}", (FcsRecordType)31, "Contract report effect");
            effect.Ints["action name"] = code;
            line.References["effects"].Add(new(effect.StringId, value, 0, 0));
            yield return effect;
        }
    }
}
