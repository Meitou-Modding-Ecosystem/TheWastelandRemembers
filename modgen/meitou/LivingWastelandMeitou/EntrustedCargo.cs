using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace LivingWasteland.MeitouMod;

internal sealed record CargoTerms(int Code, string Item, string Issuer, string IssuerName, string Recipient,
    int Reimbursement, int StandingLoss);

internal static class EntrustedCargo
{
    internal const int Owed = 100;  // closed job, still owes the issuer
    const int Assigned = 1, Settled = 99;
    internal enum Action { Accept = 1, Deliver, Return, Repay }

    internal static void Register(ModContext context)
    {
        foreach (var id in JobsPage.CargoJobs)
        {
            var job = JobsPage.Details[id];
            if (job.Cargo is not { Code: > 0 } cargo) continue;
            context.AddDialogueCondition(cargo.Code, check => check.Matches(Eligible(check.World, LwState.For(check.World),
                check.Speaker, check.Subject, id, job, (Action)check.Condition.Value, out _, out _)));
            context.AddDialogueEffect(cargo.Code, act => Apply(act.World, LwState.For(act.World), act.Speaker,
                act.Target, id, job, (Action)act.Effect.Value));
        }
    }

    static string LossKey(string id) => "@cargo standing " + id;

    static bool Eligible(World world, LwState state, CharacterId speaker, CharacterId target, string id,
        JobDetails job, Action action, out Inventory? bag, out ItemInstance? item)
    {
        bag = null;
        item = null;
        var table = world.Characters;
        if (job.Cargo is not { Reimbursement: > 0, StandingLoss: > 0 } cargo || state.Data is not { } data ||
            !table.TryResolveNext(speaker, out int s) || table.Cold(s) is not { IsPlayer: false, Medical.Dead: false } giver ||
            !table.TryResolveNext(target, out int t) || table.Cold(t) is not { IsPlayer: true, Medical.Dead: false } player ||
            OtherModsPeople.Runs(world, player) || giver.Faction < 0 || giver.Faction >= data.Factions.Count ||
            giver.Faction == world.Player.Faction || data.Factions[giver.Faction].Id != (action == Action.Deliver ? cargo.Recipient : cargo.Issuer))
            return false;

        int stage = state.Get(id);
        if (action == Action.Accept) return stage == 0 && LwMod.Settings.Jobs && LwMod.Settings.EntrustedCargo &&
            player.Inventory is not null && state.Get(LwMod.JobVariable) < LwMod.Settings.JobCap;

        bag = player.Inventory;
        item = bag?.All().FirstOrDefault(i => i.Record == cargo.Item);
        return action switch
        {
            Action.Deliver => stage == Assigned && item is not null && job.Pay > 0 && world.Player.Money <= long.MaxValue - job.Pay,
            Action.Return => stage is Assigned or Owed && item is not null,
            Action.Repay => stage is Assigned or Owed && world.Player.Money >= cargo.Reimbursement,
            _ => false,
        };
    }

    internal static bool Apply(World world, LwState state, CharacterId speaker, CharacterId target, string id, JobDetails job, Action action)
    {
        if (!Eligible(world, state, speaker, target, id, job, action, out var bag, out var item) || job.Cargo is not { } cargo) return false;
        var data = state.Data!;
        int stage = state.Get(id);
        if (action == Action.Accept)
        {
            var player = world.Characters.Cold(target.Slot)!;
            if (data.Items.Create(cargo.Item) is not { } crate || !InventoryCompat.Add(player.Inventory!, crate))
            {
                world.PostShown(UiLanguage.Text("Make room for the cargo before accepting the job."));
                return false;
            }
            state.Set(world, id, Assigned);
            state.Add(world, LwMod.JobVariable, 1);
            JobsPage.Accepted(world, state, id, speaker);
        }
        else
        {
            if ((action is Action.Deliver or Action.Return) && !bag!.RemoveOne(item!)) return false;
            if (action == Action.Deliver) world.Player.Money += job.Pay;
            if (action == Action.Repay) world.Player.Money -= cargo.Reimbursement;
            if (stage == Assigned && state.Get(LwMod.JobVariable) > 0) state.Add(world, LwMod.JobVariable, -1);
            state.Set(world, id, Settled);
            if (stage == Owed)
            {
                float loss = BitConverter.Int32BitsToSingle(state.Get(LossKey(id)));
                int issuer = data.FactionIndex(cargo.Issuer), player = world.Player.Faction;
                if (float.IsFinite(loss) && loss > 0 && issuer >= 0 && issuer != player && player >= 0 && player < data.Factions.Count)
                    data.Relations.Add(issuer, player, loss);
                state.Set(world, LossKey(id), 0);
            }
        }
        world.PostShown(action == Action.Deliver ? UiLanguage.Format("Cargo delivered. Received {0:N0} cats.", job.Pay)
            : UiLanguage.Text(action == Action.Accept ? "You accepted an entrusted delivery." : "You settled the cargo obligation."));
        LwMod.Log($"entrusted cargo: {id} {action}");
        state.PublishSummary(world);
        return true;
    }

    internal static bool Abandon(World world, LwState state, string id, int step, int revision, CargoTerms cargo)
    {
        if (step != Assigned || state.Data is not { } data ||
            !state.Core.Dismiss(id, step, revision, LwMod.JobVariable, Owed)) return false;
        int faction = data.FactionIndex(cargo.Issuer), player = world.Player.Faction;
        if (faction >= 0 && faction != player && player >= 0 && player < data.Factions.Count)
        {
            float before = data.Relations.Get(faction, player);
            // Leave enough standing to speak to the issuer and settle the debt.
            float loss = Math.Min(cargo.StandingLoss, Math.Max(0, before - Meitou.Data.Gameplay.FactionRelations.HostileThreshold - 1));
            if (loss > 0) data.Relations.Add(faction, player, -loss);
            state.Set(world, LossKey(id), BitConverter.SingleToInt32Bits(Math.Max(0, before - data.Relations.Get(faction, player))));
        }
        world.PostShown(UiLanguage.Format("Cargo job dismissed. Return the goods or repay {0:N0} cats.", cargo.Reimbursement));
        LwMod.Log($"entrusted cargo: {id} abandoned");
        state.PublishSummary(world);
        return true;
    }
}
