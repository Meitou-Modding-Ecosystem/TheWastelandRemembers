
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Crime;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// How a squadmate's bounty ended (Meitou 0.26.3, VlcekM/MeitouClient#1987: <c>CrimeEvent.EndReason</c> and <c>EndTown</c>). A fine paid,
/// bail or a sentence served settles the debt in the town where it ended, if that town's heat is with the same law: its crime heat
/// halves (blood stays). A debt settled elsewhere leaves the original town's heat alone. The History records it either way. Read by
/// reflection: the shipped DLL builds against older Meitou, where the crime notice has neither member and nothing happens.
/// </summary>
static class CrimeEndings
{
    static readonly Type? noticeType = typeof(World).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent");
    static readonly PropertyInfo? kind = noticeType?.GetProperty("Kind"), culprit = noticeType?.GetProperty("Culprit"),
        faction = noticeType?.GetProperty("Faction"), reason = noticeType?.GetProperty("EndReason"), endTown = noticeType?.GetProperty("EndTown");
    static readonly PropertyInfo? site = endTown?.PropertyType.GetProperty("Site");

    internal static bool Available => reason is not null && site is not null;

    internal static void Crime(World world, object notice)
    {
        if (!Available || kind!.GetValue(notice)?.ToString() != "Cleared" || culprit!.GetValue(notice) is not CharacterId who) return;
        string why = reason!.GetValue(notice)?.ToString() ?? "";
        if (why is not ("PaidFine" or "Bailed" or "SentenceServed")) return;
        int at = endTown!.GetValue(notice) is { } town && site!.GetValue(town) is int s ? s : -1;
        int booked = faction!.GetValue(notice) is int f ? f : -1;
        var table = world.Characters;
        if (!table.TryResolveNext(who, out int c) || table.Cold(c) is not { IsPlayer: true, Animal: null } member ||
            OtherModsPeople.Runs(world, member) || LwDeeds.For(world) is not { } deeds) return;
        string? place = deeds.SiteName(at);
        string lawName = KeepsakeText.Faction(deeds.FactionName(booked));
        double off = place is not null && LwMod.Settings.Heat ? deeds.Heat.Settle(place, deeds.FactionName(booked)) : 0;
        LwMod.Log($"crime ending: {member.Name}'s bounty with {(lawName.Length > 0 ? lawName : "faction " + booked)} cleared ({why})" +
                  (place is null ? "" : $" at {place}") + (off > 0 ? $"; crime heat there {-off:0.0} ({deeds.Heat.Here(place!):0.0})" : ""));
        if (Line(why, member.Name, place) is { } line)
            deeds.Record.Note(line, world.GameHours, place ?? "");
    }

    internal static string? Line(string why, string name, string? place) => why switch
    {
        "PaidFine" => place is null ? $"{name} paid a fine and the bounty was dropped." : $"{name} paid a fine at {place} and the bounty was dropped.",
        "Bailed" => place is null ? $"{name} was bailed out of the cells." : $"{name} was bailed out of the cells at {place}.",
        "SentenceServed" => place is null ? $"{name} served their sentence and was let go."
            : $"{name} served their sentence at {place} and was let go.",
        _ => null,
    };
}

