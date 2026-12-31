using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal sealed record JobDetails(string? Title, string? Target, int Pay, string[]? Payers,
    string[][]? Steps = null, string[]? RewardItems = null, bool Replacement = false, int StandingLoss = 0, CargoTerms? Cargo = null,
    string? TargetRecord = null, string? ReportState = null, JobItem[][]? RequiredItems = null, string? ReportHeldState = null,
    string? ReportStateId = null, string? ReportHeldStateId = null, string? ReportNamed = null, string? ReportHeldNamed = null,
    bool GiverPays = false);

internal sealed record JobItem(string Item, int Count);

// Actor: the giver's lasting id, kept for an errand (2.54, 2.148), so the giver is the one to report to and remembers who ran it.
// Cell: the map cell a contract was taken in (CampRules.CellIndex), so its outlaw is placed on the near side of their ground.
// Gone, Missed: whether they can't be found, and since when the squad has been in their town without seeing them (JobGivers.cs).
internal sealed record JobGiver(string Name, string Place, string? Faction, string? FactionRecord, ulong Actor = 0, bool Gone = false,
    double? Missed = null, int? Cell = null);

internal sealed record JobRow(string Id, int Step, int Revision, string Title, string Giver, string Destination, string Pay,
    string Payee, string? Replacement, string? Faction, int StandingLoss, bool Debt = false, string? Objective = null,
    string? From = null);     // From: the mod that posted it (PostedJobs.cs), null for our own

internal sealed record DismissJob(LwState State, string Id, int Step, int Revision) : SimCommand;

internal static class JobsPage
{
    internal static IReadOnlyDictionary<string, JobDetails> Details = new Dictionary<string, JobDetails>();
    internal static ModContext? Context;

    /// <summary>Whether a world state (record id) is true in this world: the population's states, set where lw-state is made.</summary>
    internal static Func<string, bool>? StateTrue;

    /// <summary>Whether the squad killed someone of this name, for a target who isn't a unique character (JobDetails.ReportNamed): Meitou keeps
    /// no world state for them.</summary>
    internal static Func<string, bool>? NamedKilled;

    /// <summary>The Jobs tab's rows (LwState.PublishSummary), so a multiplayer player's window has them too (NetBridge).</summary>
    internal static volatile JobRow[] Rows = [];
    internal static string[] CargoJobs = [];

    /// <summary>The tab's list: our own jobs, then what other mods posted.</summary>
    internal static void Show(IReadOnlyList<JobRow> own) => Rows = [.. own, .. PostedJobs.All.Select(job => new JobRow(job.Id, 0, 0, job.Title,
        job.Giver, job.Place, job.Reward, "", null, null, 0, Objective: job.Objective.Length > 0 ? job.Objective : null, From: PostedJobs.Shown(job.Source)))];

    internal static void Accepted(World world, LwState state, string id, CharacterId npc)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(npc, out int slot) || table.Cold(slot) is not { IsPlayer: false } giver) return;
        string? faction = null, factionRecord = null;
        if (state.Data is { } data && giver.Faction >= 0 && giver.Faction < data.Factions.Count)
        {
            faction = data.Factions[giver.Faction].Name;
            if (giver.Faction != world.Player.Faction) factionRecord = data.Factions[giver.Faction].Id;
        }
        string place = LwDeeds.For(world)?.TownAt(table.Next[slot].Position).Town ?? "the wilds";
        ulong actor = 0;
        if (JobGivers.InPerson(id) || JobGivers.Asked.Contains(id) || KindnessWatch.Enabled && KindnessVoices.Current?.IsErrand(id) == true)
            actor = LastingActors.Of(giver) is > 0 and var known ? known : LastingActors.Grant(world, npc);
        state.Core.RememberJobOffer(id, JsonSerializer.Serialize(new JobGiver(giver.Name, place, faction, factionRecord, actor,
            Cell: CampRules.CellIndex(table.Next[slot].Position.X, table.Next[slot].Position.Z))));
    }

    internal static JobGiver? Giver(LwCore core, string id)
    {
        if (core.JobOffer(id) is not { } json) return null;
        try { return JsonSerializer.Deserialize<JobGiver>(json); }
        catch (JsonException) { return null; }
    }

    internal static void Remember(LwCore core, string id, JobGiver giver) => core.RememberJobOffer(id, JsonSerializer.Serialize(giver), replace: true);

    internal static string TitleOf(string id) => Details.GetValueOrDefault(id)?.Title ?? LwCore.Pretty(id);

    internal static JobRow Row(World world, LwCore core, string id, int step)
    {
        var detail = Details.GetValueOrDefault(id);
        var giver = Giver(core, id);
        bool awaited = detail?.GiverPays == true && giver is not null && JobGivers.Awaited(world, giver);
        string payee = awaited ? $"{giver!.Name}, {giver.Place}"
            : Describe(detail?.Payers, giver?.Faction ?? UiLanguage.Text("the original giver"));
        string destination = UiLanguage.Text("Unknown");
        string? objective = null;
        if (detail?.Target is { } target)
        {
            var position = AtlasSystem.For(world)?.Locations.Position("camp:" + target, target);
            destination = position is null ? NoWord(world, detail, target) : $"{target} · {SeenLine(world, position)}";
            if (InSquad(world, detail, target) is { } joined) objective = joined;
            else if (step == 1 && LostToOthers(world, detail, target)) objective = UiLanguage.Format(
                "{0} is dead, and not by your hand. Only their body will pay now, so bring it in or dismiss the job", target);
        }
        else if (detail is not null)
        {
            var steps = detail.Steps ?? [];
            destination = step <= steps.Length ? Describe(steps[step - 1], UiLanguage.Text("See the giver for the destination"))
                : UiLanguage.Format("Report to {0}", payee);
            bool lost = TargetName(detail) is { } wanted && LostToOthers(world, detail, wanted);
            if (InSquad(world, detail, TargetName(detail)) is { } ours) objective = ours;
            else if (lost) objective = UiLanguage.Format("{0} is dead, and not by your hand. Nobody pays for that, so dismiss the job", TargetName(detail)!);
            else if (step > steps.Length)
            {
                objective = ReportObjective(detail.ReportState, detail.ReportHeldState is not null);
                if (TargetName(detail) is { } name && AtlasSystem.For(world)?.Locations.Position("camp:" + name, name) is { } seen)
                    objective += $" · {SeenLine(world, seen)}";
            }
            else if (TargetDealtWith(detail, world) is { } done) objective = UiLanguage.Format("{0}. Do this step first, then report to {1}", done, payee);
            // the last step before the report: the target is out there already (OutlawCamps.Contracts.cs) and the word on the road said where
            else if (step == steps.Length && TargetName(detail) is { } about && AtlasSystem.For(world)?.Locations.Position("camp:" + about, about) is { } word)
                objective = $"{about} · {SeenLine(world, word).TrimEnd('.')}";
            if (!lost && detail.RequiredItems is { } requirements && step <= requirements.Length && requirements[step - 1].Length > 0)
            {
                string supplies = string.Join(", ", requirements[step - 1].Select(need => UiLanguage.Format("{0} × {1}", need.Count, need.Item)));
                objective = objective is null ? UiLanguage.Format("Bring {0}", supplies)
                    : UiLanguage.Format("{0}. Bring {1}", objective, supplies);
            }
        }
        string pay = detail is null ? UiLanguage.Text("Unknown")
            : detail.Pay > 0 ? UiLanguage.Format("{0:N0} cats (base)", detail.Pay) : UiLanguage.Text("No cash payment");
        if (detail?.RewardItems is { Length: > 0 } items) pay = string.Join(", ", detail.Pay > 0 ? [pay, ..items] : items);
        string source = giver is null ? UiLanguage.Text("Original giver unknown") : UiLanguage.Format("{0}, {1}", giver.Name, giver.Place);
        string? replacement = step == 1 && detail?.Replacement == true
            ? awaited ? UiLanguage.Format("Lost the item? Ask {0} for another.", giver!.Name)
                : UiLanguage.Text("Lost the item? Ask an eligible giver for another.") : null;
        if (detail?.Cargo is { } cargo)
        {
            if (step == EntrustedCargo.Owed)
                return new(id, step, core.JobRevision(id), detail.Title ?? LwCore.Pretty(id), cargo.IssuerName, cargo.IssuerName,
                    UiLanguage.Format("{0:N0} cats owed", cargo.Reimbursement), cargo.IssuerName,
                    UiLanguage.Text("Return the cargo or repay the issuer."), cargo.IssuerName, 0, Debt: true);
            replacement = UiLanguage.Format("Return the cargo or repay {0:N0} cats if you cannot deliver.", cargo.Reimbursement);
        }
        return new(id, step, core.JobRevision(id), detail?.Title ?? LwCore.Pretty(id), source, destination, pay, payee,
            replacement, giver?.Faction, detail?.Cargo?.StandingLoss ?? (giver?.FactionRecord is null ? 0 : detail?.StandingLoss ?? 0),
            Objective: objective);
    }

    /// <summary>Where the target was last heard of, with the side of the town to look on.</summary>
    /// <summary>No word of the target yet: the land they keep to, which whoever gave the job said once, and what to do about it (mayamuya and
    /// Artichs, 2.213: "whereabouts unknown" was all the page had, and one of them gave up other jobs over it).</summary>
    static string NoWord(World world, JobDetails detail, string target)
    {
        if (detail.TargetRecord is not { } record || OutlawCampsSystem.For(world) is not { } camps) return UiLanguage.Format("{0} · whereabouts unknown", target);
        if (camps.HeldNow(world, record))
            return UiLanguage.Format("{0} · locked up or in chains somewhere. No word will come of them until they're out", target);
        return camps.LandOf(record) is { Length: > 0 } land
            ? UiLanguage.Format("{0} · keeps to {1}. No word yet of where: head that way, and it should reach you on the road", target, land)
            : UiLanguage.Format("{0} · whereabouts unknown", target);
    }

    static string SeenLine(World world, LastKnownPlace place) =>
        place.Line(world.GameHours, OutlawCampsSystem.WhereFrom(LwState.For(world).Data, place.X, place.Z));

    const string Killed = " killed by player";

    /// <summary>The person a job's report is about ("Marta Cull killed by player"), or null.</summary>
    static string? TargetName(JobDetails detail) =>
        detail.ReportState?.EndsWith(Killed, StringComparison.Ordinal) == true ? detail.ReportState[..^Killed.Length] : null;

    /// <summary>What an open job on someone who has joined the squad since says, or null (roadmap 2.164: a mod can let you recruit your prisoners).</summary>
    static string? InSquad(World world, JobDetails detail, string? name) =>
        name is not null && detail.TargetRecord is { } record && world.Uniques.StateOf(record) != Meitou.Simulation.Factions.UniqueState.Dead &&
        !LwMod.StillAbout(world, record) ? UiLanguage.Format("{0} is in your squad now. Nobody pays for that, so dismiss the job", name) : null;

    /// <summary>The job's target is dead and the squad didn't do it, so the job can't be finished as it was given.</summary>
    static bool LostToOthers(World world, JobDetails detail, string name) =>
        detail.TargetRecord is { } record && world.Uniques.Find(record) is { State: Meitou.Simulation.Factions.UniqueState.Dead, Player: false }
        && NamedKilled?.Invoke(name) != true;

    /// <summary>
    /// The job's target already dead or held while a step before the report is still open (Geotanasy, roadmap 2.109): the report
    /// needs the steps done in order, so the row says what is left.
    /// </summary>
    internal static string? TargetDealtWith(JobDetails detail, World world)
    {
        if (detail.ReportNamed is { } name)
            return NamedKilled?.Invoke(name) == true ? UiLanguage.Format("{0} is dead", name)
                : detail.ReportHeldNamed is { } caged && HeldTruth.HeldNamed(world, LwState.For(world).Data, caged)
                    ? UiLanguage.Format("{0} is your prisoner", caged) : null;
        if (StateTrue is not { } isTrue) return null;
        const string killed = " killed by player", imprisoned = " imprisoned by player";
        if (detail.ReportStateId is { } kill && detail.ReportState?.EndsWith(killed, StringComparison.Ordinal) == true && isTrue(kill))
            return UiLanguage.Format("{0} is dead", detail.ReportState[..^killed.Length]);
        if (detail.ReportHeldStateId is { } held && detail.ReportHeldState?.EndsWith(imprisoned, StringComparison.Ordinal) == true && isTrue(held)
            && (detail.TargetRecord is not { } record || HeldTruth.Delivered(world, record)))
            return UiLanguage.Format("{0} is your prisoner", detail.ReportHeldState[..^imprisoned.Length]);
        return null;
    }

    static string Describe(string[]? names, string fallback) => names is { Length: > 0 } ? string.Join(", ", names) : fallback;

    /// <summary>What the report step needs. A job whose giver also pays for the outlaw taken alive says so (content.py, report_held).</summary>
    internal static string? ReportObjective(string? state, bool heldPays = false)
    {
        const string killed = " killed by player", imprisoned = " imprisoned by player";
        if (state?.EndsWith(killed, StringComparison.Ordinal) == true)
            return UiLanguage.Format(heldPays ? "Kill or capture {0}" : "Kill {0}", state[..^killed.Length]);
        if (state?.EndsWith(imprisoned, StringComparison.Ordinal) == true)
            return UiLanguage.Format("Take {0} prisoner", state[..^imprisoned.Length]);
        return null;
    }

    /// <summary>The Jobs tab's Dismiss: to this game's own world, or in a multiplayer player's game to the server (NetBridge).</summary>
    internal static void RequestDismiss(JobRow row)
    {
        if (row.From is not null) return;     // another mod's: only it can close it
        if (NetBridge.Replica) NetBridge.Send("job-dismiss", row.Id, row.Step, row.Revision);
        else if (Context is { } c && LwState.Latest is { } state) c.Enqueue(new DismissJob(state, row.Id, row.Step, row.Revision) { Tick = c.Tick });
    }

    internal static bool Dismiss(World world, LwState state, DismissJob job)
    {
        if (!ReferenceEquals(job.State, state)) return false;
        if (Details.GetValueOrDefault(job.Id)?.Cargo is { } cargo)
            return EntrustedCargo.Abandon(world, state, job.Id, job.Step, job.Revision, cargo);
        var giver = Giver(state.Core, job.Id);
        if (!state.Core.Dismiss(job.Id, job.Step, job.Revision, LwMod.JobVariable)) return false;
        int penalty = Details.GetValueOrDefault(job.Id)?.StandingLoss ?? 0;
        if (penalty > 0 && giver?.FactionRecord is { } faction && state.Data is { } data)
        {
            for (int i = 0; i < data.Factions.Count; i++)
            {
                if (i == world.Player.Faction || data.Factions[i].Id != faction || world.Player.Faction < 0 || world.Player.Faction >= data.Factions.Count) continue;
                data.Relations.Add(i, world.Player.Faction, -penalty);
                break;
            }
        }
        world.PostShown(UiLanguage.Format("You give up the job: {0}.", Details.GetValueOrDefault(job.Id)?.Title ?? LwCore.Pretty(job.Id)));
        state.PublishSummary(world);
        return true;
    }
}
