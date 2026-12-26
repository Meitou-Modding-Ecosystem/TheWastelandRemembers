// Errands run for one person ("giver_pays" in content/*.json) are reported to that person. Meitou #3428 (2026-12-22): the Undertaker in
// Mongrel gave A Name for the Kingdom, and a Shinobi Guard, the first of that kind asked, paid for it and said "I won't forget this".
// A job is never stranded: someone else of the giver's kind stands in where the giver can't (dead, jailed, joined the squad, turned
// against it), where nobody could say who it was (an older save, a Meitou without lasting ids, met out in the wilds), and once the squad
// has looked for them in their town and not found them. Someone of the same name in the same town will do too: the player can't tell two
// Farmers apart.
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static class JobGivers
{
    internal sealed record Table(int Code, List<string>? Jobs);

    /// <summary>Game hours the squad is in the giver's town without them there before someone else may stand in.</summary>
    internal const double LookedHours = 0.5;
    internal const string Wilds = "the wilds";
    const int LookEvery = 150;
    const int NotTheGiver = 1000;                                        // meitou_target.py NOT_THE_GIVER

    internal static IReadOnlyList<string> Asked = [];     // every job some line asks the giver of: they are kept by lasting id as well

    /// <summary>The errands whose giver's lasting id is kept, so they can be told apart from the others of their kind.</summary>
    internal static bool InPerson(string job) => JobsPage.Details.GetValueOrDefault(job)?.GiverPays == true;

    /// <summary>The dialogue condition: value n, the speaker may be told job n is done; value -n, they are the very one who gave it; value
    /// -(1000 + n), they aren't.</summary>
    internal static bool Answers(World world, CharacterId speaker, IReadOnlyList<string> jobs, int value)
    {
        bool another = value < -NotTheGiver;
        if (another) value += NotTheGiver;
        int index = Math.Abs(value) - 1;
        if (index < 0 || index >= jobs.Count) return false;
        var giver = JobsPage.Giver(LwState.For(world).Core, jobs[index]);
        if (another) return giver is null || SomeoneElse(world, giver, speaker);
        return value > 0 ? MayPay(world, giver, speaker) : giver is not null && Is(world, giver, speaker);
    }

    internal static bool MayPay(World world, JobGiver? giver, CharacterId speaker) =>
        giver is not { Actor: > 0 } || Is(world, giver, speaker) || !Awaited(world, giver);

    /// <summary>Whether the job waits for its giver: they can still be found and spoken to, as far as the squad knows.</summary>
    internal static bool Awaited(World world, JobGiver giver) => giver.Actor > 0 && Present(world, giver) switch
    {
        true => true,
        false => false,
        null => !giver.Gone && giver.Place != Wilds,          // not in the world now: their town is where to look
    };

    /// <summary>Whether the speaker isn't the giver themselves. Someone of the same name in the same town is someone else here: a village of
    /// Worker Drones answers but for the one who said "A worker will tell you". A job taken before ids were kept shuts nobody out.</summary>
    static bool SomeoneElse(World world, JobGiver giver, CharacterId speaker)
    {
        if (giver.Actor == 0) return LastingActors.Available || !Is(world, giver, speaker);
        return !world.Characters.TryResolveNext(speaker, out int slot) || world.Characters.Cold(slot) is not { } cold || LastingActors.Of(cold) != giver.Actor;
    }

    static bool Is(World world, JobGiver giver, CharacterId speaker)
    {
        if (!world.Characters.TryResolveNext(speaker, out int slot) || world.Characters.Cold(slot) is not { IsPlayer: false } cold ||
            cold.Name != giver.Name) return false;
        return giver.Actor > 0 && LastingActors.Of(cold) == giver.Actor ||
            giver.Place != Wilds && LwDeeds.For(world)?.TownAt(world.Characters.Next[slot].Position).Town == giver.Place;
    }

    /// <summary>True: the giver is in the world and can be spoken to. False: they are, and can't be. Null: not in the world now.</summary>
    static bool? Present(World world, JobGiver giver)
    {
        if (!world.Characters.TryResolveNext(LastingActors.Find(world, giver.Actor), out int slot) || world.Characters.Cold(slot) is not { } cold) return null;
        if (cold.IsPlayer || cold.Name != giver.Name || cold.Medical is { Dead: true } || cold.IsImprisoned || cold.SlaveState == 1) return false;
        var data = LwDeeds.For(world)?.Data;
        return data is null || cold.Faction < 0 || cold.Faction >= data.Factions.Count || data.Relations.Get(cold.Faction, world.Player.Faction) > -30;
    }

    /// <summary>Keeps up with givers who died or left while their errand was run. The answer is saved with the job.</summary>
    internal static void Look(World world, LwCore core)
    {
        if (world.Tick % LookEvery != 60) return;
        foreach (var (job, _) in core.OpenJobs())
        {
            if (!InPerson(job) || JobsPage.Giver(core, job) is not { Actor: > 0 } giver) continue;
            var now = giver;
            switch (Present(world, giver))
            {
                case true: now = giver with { Gone = false, Missed = null }; break;
                case false: now = giver with { Gone = true, Missed = null }; break;
                case null when !giver.Gone && giver.Place != Wilds:
                    now = !SquadIn(world, giver.Place) ? giver with { Missed = null }
                        : giver.Missed is not { } since ? giver with { Missed = world.GameHours }
                        : world.GameHours - since >= LookedHours ? giver with { Gone = true, Missed = null } : giver;
                    break;
            }
            if (now == giver) continue;
            JobsPage.Remember(core, job, now);
            if (now.Gone != giver.Gone)
                LwMod.Log(now.Gone ? $"jobs: {giver.Name} of {giver.Place}, who gave {job}, can't be told it's done: anyone of their kind may be"
                    : $"jobs: {giver.Name} of {giver.Place}, who gave {job}, is back");
        }
    }

    static bool SquadIn(World world, string town)
    {
        var table = world.Characters;
        if (LwDeeds.For(world) is not { } deeds) return false;
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { IsPlayer: true, Animal: null } cold && cold.Medical is not { Incapacitated: true } &&
                !OtherModsPeople.Runs(world, cold) && deeds.TownAt(table.Next[s].Position).Town == town) return true;
        return false;
    }
}
