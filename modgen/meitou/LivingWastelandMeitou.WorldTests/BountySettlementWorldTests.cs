using LivingWasteland.MeitouMod;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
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
