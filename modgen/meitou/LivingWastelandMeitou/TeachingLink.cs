// Teaching in the squad's record (WastelandApi version 8): Apprenticeship (Meitou-Modding-Ecosystem/Apprenticeship) tells TWR when one
// squadmate teaches another, when a learner has learned all a teacher can give, and when someone takes a lesson from a master. TWR keeps
// the record: hours teaching and learning (the "Time spent" row, titles by "hours:teaching"), apprentices taught through, lessons from
// masters, and History lines. The API only queues; the record's own look at the squad (once a game second, with the world in hand) turns
// Meitou lasting ids into squad members and writes it down, so the record changes at the same point in every game.
using System.Collections.Concurrent;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>What another mod has reported about teaching, waiting for the record's next look.</summary>
internal static class TeachingFeed
{
    internal enum Kind { Taught, Graduated, MasterLesson }

    internal readonly record struct Report(Kind What, ulong First, ulong Second, string Skill, double Seconds, string Master, string Place);

    static readonly ConcurrentQueue<Report> queue = new();
    const int Max = 4096;                                   // a stalled game never grows it without end

    internal static bool Add(Report r)
    {
        if (LwDeeds.Latest is null || r.First == 0 || queue.Count >= Max) return false;
        queue.Enqueue(r);
        return true;
    }

    internal static List<Report> Take()
    {
        var all = new List<Report>();
        while (queue.TryDequeue(out var r)) all.Add(r);
        return all;
    }

    /// <summary>A skill-screen name as a sentence says it ("Weapon Smith" is weapon smithing).</summary>
    internal static string Subject(string skill) => skill switch
    {
        "Weapon Smith" => "weapon smithing",
        "Armour Smith" => "armour smithing",
        "Crossbow Smith" => "crossbow smithing",
        "Bow Smith" => "bow smithing",                  // older Apprenticeship builds
        "Engineer" or "Engineering" => "engineering",   // "Engineering" from older Apprenticeship builds
        "Field Medic" => "field medicine",
        _ => skill.Trim().ToLowerInvariant(),
    };
}

public sealed partial class LwDeedsSystem
{
    /// <summary>Writes the teaching reported since the last look into the record. Reports about someone not in the squad (or no longer
    /// loaded) are dropped.</summary>
    void TakeTeaching(World world)
    {
        var reports = TeachingFeed.Take();
        if (reports.Count == 0) return;
        var record = deeds.Record;
        foreach (var r in reports)
        {
            if (Member(world, r.First) is not { } first) continue;
            switch (r.What)
            {
                case TeachingFeed.Kind.Taught when Member(world, r.Second) is { } learner && r.Seconds is > 0 and <= 3600:
                    Say(record.Spend(first, "teaching", r.Seconds, 0));
                    Say(record.Spend(learner, "learning", r.Seconds, 0));
                    break;
                case TeachingFeed.Kind.Graduated when Member(world, r.Second) is { } learner:
                    record.Note($"{record.Display(learner)} learned all the {TeachingFeed.Subject(r.Skill)} {record.Display(first)} could teach.");
                    Say(record.Graduated(first));
                    if (RecordHost.LogChanges()) RecordHost.Log($"teaching: {learner} graduated from {first} in {r.Skill}");
                    break;
                case TeachingFeed.Kind.MasterLesson:
                    record.Note($"{record.Display(first)} took a lesson in {TeachingFeed.Subject(r.Skill)} from {r.Master}" +
                        (r.Place.Length > 0 ? $" {PlaceWords.At(r.Place)}." : "."));
                    Say(record.TookMasterLesson(first));
                    if (RecordHost.LogChanges()) RecordHost.Log($"teaching: {first} took a lesson in {r.Skill} from {r.Master}");
                    break;
            }
        }
    }

    /// <summary>The record's key for the squad member with this lasting id; null for anyone else.</summary>
    string? Member(World world, ulong lasting)
    {
        var id = LastingActors.Find(world, lasting);
        var table = world.Characters;
        if (id.IsNone || !table.TryResolveNext(id, out int s) || table.Cold(s) is not { IsPlayer: true, Animal: null } cold ||
            OtherModsPeople.Runs(world, cold)) return null;
        return deeds.Who(cold);
    }
}
