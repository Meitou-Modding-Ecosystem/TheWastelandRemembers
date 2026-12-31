using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace LivingWasteland.MeitouMod;

internal static class KindnessWatch
{
    static readonly System.Reflection.PropertyInfo? probablyDying = typeof(MedicalState).GetProperty("ProbablyDying");

    internal static bool Available => LastingActors.Available && AidUseWatch.Available;
    internal static bool Enabled => Available && LwMod.Settings.KindnessRemembered;

    internal static void Aid(World world, LwDeeds deeds, CharacterId medic, CharacterCold helper)
    {
        if (!Enabled || helper.Animal is not null || helper.TreatSplint || OtherModsPeople.Runs(world, helper)) return;
        var patient = helper.TreatTarget;
        var table = world.Characters;
        if (patient == medic || !table.TryResolveNext(patient, out int slot) || !table.Next[slot].Alive ||
            table.Cold(slot) is not { IsPlayer: false, Animal: null, Medical: { Dead: false } health } actor) return;
        ulong actorId = LastingActors.Of(actor);
        double now = world.GameHours;
        if (deeds.Kindness.WasRecorded(actorId, KindnessKind.Saved, now) || deeds.Kindness.DownedBySquad(actorId, now)) return;
        if (!KindnessRules.InDanger(health.Blood, health.Bleeding, health.Unconscious, false) && probablyDying?.GetValue(health) is not true) return;
        Remember(world, deeds, patient, actor, KindnessKind.Saved, helper.Name, critical: true, helperId: medic);
    }

    internal static void Remember(World world, LwDeeds deeds, CharacterId who, CharacterCold actor, KindnessKind kind,
        string helper, bool critical = false, double heldHours = 0, bool alone = false, string captor = "", CharacterId? helperId = null)
    {
        ulong id = LastingActors.Of(actor);
        if (id == 0) id = LastingActors.Grant(world, who);
        if (id == 0) return;
        var skills = actor.Stats is { } stats
            ? new KindnessSkills(stats[StatsEnumerated.Strength], stats[StatsEnumerated.Toughness], stats[StatsEnumerated.MeleeAttack])
            : default;
        string? named = world.Uniques.RecordOf(who);
        string place = deeds.TownAt(world.Characters.Next[who.Slot].Position).Town ?? "the wilds";
        var memory = new KindnessDeed(id, kind, actor.Name, named ?? actor.RecordId ?? "", deeds.FactionName(actor.Faction),
            place, helper, world.GameHours, skills, critical, named is not null, heldHours, alone, captor);
        if (!deeds.Kindness.Add(memory)) return;
        if (helperId is { } by && actor.Animal is null) LivingVoicesLink.Rescue(world, who, by, kind, place);
        // the chronicle (seen in bv: five people freed from Rebirth's cages, not one line in History)
        string? story = kind switch
        {
            KindnessKind.Freed => $"{helper} freed {actor.Name}.",
            KindnessKind.Saved => $"{helper} kept {actor.Name} from bleeding out.",
            _ => null,
        };
        // "Cafrune kept Escaped Servant from bleeding out." four times in an hour (Meitou #3428): one line a day for people with the same name,
        // and one for a rescue however many hands were on it (#4182)
        bool told = kind == KindnessKind.Saved ? deeds.Record.RescueTold(helper, actor.Name, world.GameHours)
            : story is not null && deeds.Record.SaidLately(story, world.GameHours, 24);
        if (story is not null && !told) deeds.Record.Note(story, world.GameHours, place);
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "kindness", FormattableString.Invariant($"person:{id}"), kind.ToString(), $"{helper} helped {actor.Name} at {place}");
        LogTally.Add("kindness deeds");
    }

    /// <summary>A courier errand was handed in: its giver remembers the squad (2.54). The hand-in can be to anyone of the giver's kind,
    /// far from the giver, so an unloaded giver is remembered from the offer. A loaded character under the id with another name means the
    /// id was reused: nothing is remembered.</summary>
    internal static void Errand(World world, LwDeeds deeds, JobGiver giver, string quest, CharacterId runner)
    {
        if (!Enabled || giver.Actor == 0) return;
        var table = world.Characters;
        var id = LastingActors.Find(world, giver.Actor);
        string record = "";
        if (table.TryResolveNext(id, out int slot))
        {
            if (table.Cold(slot) is not { IsPlayer: false, Animal: null, Medical.Dead: false } actor || actor.Name != giver.Name) return;
            record = world.Uniques.RecordOf(id) ?? actor.RecordId ?? "";
        }
        string helper = table.TryResolveNext(runner, out int r) && table.Cold(r) is { IsPlayer: true } squadmate ? squadmate.Name : "";
        if (helper.Length == 0) return;
        var memory = new KindnessDeed(giver.Actor, KindnessKind.Errand, giver.Name, record, giver.Faction ?? "", giver.Place, helper,
            world.GameHours, default, false, false, Captor: quest);
        if (!deeds.Kindness.Add(memory)) return;
        string title = JobsPage.Details.GetValueOrDefault(quest)?.Title ?? "an errand";
        deeds.Record.Note(PlaceWords.Tidy($"{helper} ran {title} for {giver.Name} of {giver.Place}."), world.GameHours, giver.Place);
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "kindness", FormattableString.Invariant($"person:{giver.Actor}"), "Errand", $"{helper} ran {quest} for {giver.Name}");
        LogTally.Add("kindness deeds");
    }

    /// <summary>The squad did them wrong: turned them in for a bounty, put them in a cage or in chains, or beat them down. Whatever it did for them
    /// before is no kindness now, and bandaging them in the cage is none either. (Jame, 2026-12-29: Shade was bandaged, sold to the Shek Kingdom's
    /// cage, and still thought she owed the squad.)</summary>
    internal static void Wronged(World world, LwDeeds deeds, CharacterId who, CharacterCold actor, string how)
    {
        if (actor.IsPlayer || actor.Animal is not null || actor.Medical is not { Dead: false }) return;      // a death closes it with a line of its own
        RivalsSystem.For(world)?.HandedOver(world, who, how);
        if (!Enabled) return;
        ulong id = LastingActors.Of(actor);
        if (id == 0) id = LastingActors.Grant(world, who);
        deeds.Kindness.NoteSquadDown(id, world.GameHours);
        if (deeds.Kindness.Close(id) is null) return;
        LwMod.Log($"kindness: {actor.Name} owes the squad nothing now ({how})");
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "kindness", FormattableString.Invariant($"person:{id}"), "wronged", $"{actor.Name}: {how}");
        LogTally.Add("kindness undone");
    }

    /// <summary>Somebody was put in a cage. By one of the squad: see <see cref="Wronged"/>.</summary>
    internal static void Caged(World world, CharacterId who)
    {
        if (OutlawCampsSystem.CageCarrier(world, who) is { IsPlayer: true } carrier) CagedBy(world, carrier, who);
    }

    internal static void CagedBy(World world, CharacterCold carrier, CharacterId who)
    {
        if (OtherModsPeople.Runs(world, carrier) || LwDeeds.For(world) is not { } deeds ||
            !world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot) is not { } captive) return;
        Wronged(world, deeds, who, captive, "the squad put them in a cage");
    }

    internal static string What(KindnessDeed deed) => deed.Kind switch
    {
        KindnessKind.Freed => $"whom {deed.Helper} freed in {deed.Place}",
        KindnessKind.EscapedTogether => "who escaped Rebirth with the squad",
        KindnessKind.Errand => $"for whom {deed.Helper} ran an errand",
        _ => $"whom {deed.Helper} tended in {deed.Place}",
    };

    internal static void Death(World world, LwDeeds deeds, CharacterId id, CharacterCold actor, int killerFaction)
    {
        if (!Enabled || deeds.Kindness.People.Count == 0 || LastingActors.Of(actor) is not (> 0 and var stable) ||
            deeds.Kindness.Close(stable) is not { } memory) return;
        var at = world.Characters.Next[id.Slot].Position;
        string place = deeds.TownAt(at).Town ?? "the wilds";
        string faction = deeds.FactionName(killerFaction);
        string ending = faction.Length == 0 ? "died" : killerFaction == world.Player.Faction ? "was killed by the squad" : $"was killed by {faction}";
        string line = $"{actor.Name}, {What(memory)}, {ending} in {place}.";
        deeds.Record.Note(line, world.GameHours, place);
        RecapLink.Moment(line, place, 45, at);
        if (PlaytestLog.Enabled)
            PlaytestLog.Event(world, "kindness", FormattableString.Invariant($"person:{stable}"), "died", line);
    }
}
