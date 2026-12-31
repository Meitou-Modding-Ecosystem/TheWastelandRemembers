using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Crime;

namespace LivingWasteland.MeitouMod;

internal static class BountyReceipts
{
    internal static IReadOnlyList<CampCode> Camps = [];
    static readonly ArrestEventKind? claimed = Enum.TryParse<ArrestEventKind>("Claimed", out var kind) ? kind : null;
    internal static void Register(Harmony harmony)
    {
        var note = typeof(ArrestSystem).GetMethod("Note", BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(World), typeof(ArrestEventKind), typeof(CharacterId), typeof(CharacterId), typeof(int), typeof(int)], null);
        if (LifecycleWatch.HasBountyPayments)
        {
            LwMod.Log("bounty receipts: read from Meitou's bounty payment notices");
            return;
        }
        if (note is null || claimed is null || Harmony.GetPatchInfo(note)?.Owners.Contains(harmony.Id) == true) return;
        try { harmony.Patch(note, postfix: new HarmonyMethod(typeof(BountyReceipts), nameof(Claimed))); }
        catch (Exception error) { LwMod.Log($"bounty receipts: unavailable ({error.GetBaseException().Message})"); }
    }

    // The live engine writes this event even when its in-memory test log is disabled. Read the typed receipt at the source.
    static void Claimed(World __0, ArrestEventKind __1, CharacterId __2, CharacterId __3, int __4, int __5)
    {
        if (__1 != claimed) return;
        try { Report(__0, __2, __3, __4, __5); }
        catch (Exception error) { LwMod.Log($"bounty receipts: could not read a claim ({error.GetBaseException().Message})"); }
    }

    /// <summary>Meitou 0.26.3's own notice of a native payout (replaces the patch on newer clients).</summary>
    internal static void Paid(World world, CharacterId claimant, CharacterId target, int payer, int amount)
    {
        if (amount <= 0) return;
        Report(world, claimant, target, payer, amount);
        Remark(world, claimant, target, amount);
    }

    // townsfolk notice the payout: a remark at the handover, and for someone known, word around town for two days
    static void Remark(World world, CharacterId claimant, CharacterId target, int amount)
    {
        var table = world.Characters;
        if (!TownRemarks.Enabled || LwState.For(world)?.Data is not { } data || !table.TryResolveNext(claimant, out int from) ||
            table.Cold(from) is not { IsPlayer: true } || !table.TryResolveNext(target, out int slot) || table.Cold(slot) is not { } captive) return;
        int site = data.TownAt(table.Next[from].Position);
        if (site < 0) return;
        string? name = world.Uniques.RecordOf(target) is not null && captive.Name is { Length: > 0 } n ? n : null;
        bool dead = captive.Medical?.Dead == true;
        ulong roll = (ulong)SquadRecord.StableHash(captive.Name + "#" + world.Tick);
        TownRemarks.Add(world, site, claimant, self: false, faction => TownRemarkRules.BountyPaid(faction, name, dead, amount, roll), 0, 3, "bounty paid");
        if (name is not null)
            TownRemarks.Add(world, site, claimant, self: false, _ => TownRemarkRules.BroughtInLater(name, roll >> 2), 6, 48, "brought in");
    }

    static void Report(World world, CharacterId carrier, CharacterId target, int payer, int amount)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(carrier, out int from) || table.Cold(from) is not { } claimant ||
            !(claimant.IsPlayer || world.Player.Faction >= 0 && claimant.Faction == world.Player.Faction) ||
            OtherModsPeople.Runs(world, claimant) || !table.TryResolveNext(target, out int slot) || table.Cold(slot) is not { } captive) return;
        if (amount > 0 && LwDeeds.For(world) is { } deeds)
        {
            deeds.Tracker?.PaidCapture(world, from, target, claimant, captive);
            KindnessWatch.Wronged(world, deeds, target, captive, "turned in for the bounty");
        }
        var state = LwState.For(world);
        var factions = state.Data?.Factions;
        string faction = factions is not null && payer >= 0 && payer < factions.Count ? factions[payer].Name : $"faction {payer}";
        string record = world.Uniques.RecordOf(target) ?? captive.RecordId;
        // Earlier data tables have the target's name only. Resolve it from the exact camp record.
        var camp = Camps.FirstOrDefault(c => c.Character == record || c.Successor?.Character == record);
        string? legacyName = camp is null ? null : camp.Character == record ? camp.Name : camp.Successor?.Name;
        var about = JobsPage.Details.Where(job => record.Length > 0 &&
                (job.Value.TargetRecord == record || job.Value.TargetRecord is null && legacyName is not null && job.Value.Target == legacyName))
            .ToList();
        var matching = about.Select(job => $"{job.Key}={ContractState(state.Get(job.Key))}{(job.Value.Payers?.Contains(EnglishNames.Faction(faction)) == true ? "" : " (other payer)")}");
        string jobs = string.Join(", ", matching);
        LwMod.Log(FormattableString.Invariant($"bounty receipt: {captive.Name} [{record}], payer {faction}, {amount} cats, tick {world.Tick}; TWR {((jobs.Length == 0) ? "no matching contract" : jobs)}"));
        if (amount > 0)
            foreach (var (id, job) in about)
                if (Settles(world, state, id, job, record, captive)) waiting.GetOrCreateValue(world).Add((world.Tick, id, faction, job.Target!));
    }

    // Contracts whose outlaw a desk just paid for, until the paying line has done everything it does.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, List<(long Tick, string Contract, string Payer, string Outlaw)>> waiting = new();

    /// <summary>
    /// Whether a desk's payment for this outlaw should close the contract. It used to stay open for good when the desk wasn't the contract's
    /// own, since a live outlaw in someone's cell can't be brought to the giver or reported dead (SWEEP.md F43). A target the squad killed is
    /// left alone: that is still reported to the giver. The other jobs have their own ending for "taken alive".
    /// </summary>
    static bool Settles(World world, LwState state, string id, JobDetails job, string record, CharacterCold captive) =>
        job.Target is not null && state.Get(id) == 1 &&
        (captive.Medical?.Dead != true || world.Uniques.Find(record) is { State: Meitou.Simulation.Factions.UniqueState.Dead, Player: false });

    /// <summary>
    /// Closes the contracts still open a tick after their outlaw was paid for. The contract's own hand-in line pays the bounty first and closes
    /// the contract itself right after, in the same line: closing it on the payment as well took two jobs off the count.
    /// </summary>
    internal static void SettleWaiting(World world)
    {
        if (!waiting.TryGetValue(world, out var paid) || paid.Count == 0) return;
        var state = LwState.For(world);
        foreach (var (_, id, payer, outlaw) in paid.Where(p => p.Tick < world.Tick).ToList())
        {
            if (state.Get(id) != 1) continue;                   // the line that paid was the contract's own
            state.Set(world, id, 2);
            state.Add(world, LwMod.JobVariable, -1);
            world.PostShown(UiLanguage.Format("{0} paid you for {1}. That settles the contract too.", UiLanguage.Text(payer), outlaw));
            LwMod.Log($"bounty receipt: {id} is settled, {payer} has {outlaw}");
        }
        paid.RemoveAll(p => p.Tick != world.Tick);
    }

    static string ContractState(int stage) => stage switch { 0 => "unaccepted", 1 => "open", 2 => "completed", _ => $"stage {stage}" };
}
