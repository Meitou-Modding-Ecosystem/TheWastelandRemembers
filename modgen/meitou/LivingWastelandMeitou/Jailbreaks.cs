// Squadmates who break out of a lawful jail, or are broken out by the squad (roadmap 2.196). One who serves the time, is bailed or pays gets
// a History line (CrimeEndings.cs); one who got out by the back way got nothing, and Takings.cs leaves arrests out.
// Meitou says how somebody left a cage and who did it since 0.26 (HeldStateChange.Cause and By, read by LifecycleWatch); on older ones nothing
// happens. It counts when the cage's owner has a bounty on them and the sentence isn't served. It's told once they've been out an hour:
// one caught again before that never got away. Until then it's kept as an entry of the record's events, which earlier builds carry along.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Locks;

namespace LivingWasteland.MeitouMod;

internal sealed class Jailbreaks(LwDeeds deeds)
{
    // who of the squad last worked on the lock of a cage with a squadmate in it, and when: one whose lock another picked walks out by themselves
    readonly Dictionary<string, (string Key, double Hours)> worked = new(StringComparer.Ordinal);

    internal void Clear() => worked.Clear();

    internal void Look(World world)
    {
        var table = world.Characters;
        double now = world.GameHours;
        bool waiting = deeds.Record.AnyBrokeOut;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null } cold) continue;
            var id = table.IdOf(s);
            if ((cold.PickingLock ?? cold.ForcingLock) is { } fixture && world.Fixtures.Find(fixture) is { Kind: FixtureKind.Cage } cage &&
                table.TryResolveNext(cage.Occupant, out int held) && table.Cold(held) is { IsPlayer: true } && !OtherModsPeople.Runs(world, cold))
                worked[fixture] = (deeds.Who(world, id, cold), now);
            if (waiting && deeds.Record.BrokeOutOf(deeds.Who(world, id, cold)) is { } broke) Look(world, id, cold, broke);
        }
    }

    /// <summary>A squadmate has left a cage: <paramref name="cause"/> is Meitou's word for how, <paramref name="by"/> who opened it or lifted them out.</summary>
    internal void Left(World world, CharacterId prisoner, string cause, CharacterId by, string? fixture)
    {
        var table = world.Characters;
        if (cause is not ("GotOut" or "Released" or "Lifted") || fixture is null || world.Fixtures.Find(fixture) is not { Kind: FixtureKind.Cage, Owner: >= 0 } cage ||
            cage.Owner == world.Player.Faction || !table.TryResolveNext(prisoner, out int p) ||
            table.Cold(p) is not { IsPlayer: true, Animal: null, SlaveState: 0, Medical.Dead: false } cold || OtherModsPeople.Runs(world, cold)) return;
        string key = deeds.Who(world, prisoner, cold);
        worked.Remove(fixture, out var hand);
        // whoever isn't the law's prisoner was carried off, and Takings.cs tells that (gangs keep no bounties: Meitou files theirs under no faction)
        if (deeds.Data is not { } data || cold.Bounties?.BookedFor(data.Relations, cage.Owner) is not { Amount: > 0, Faction: >= 0 } ||
            FixtureRegistry.SentenceServed(cold, world.GameHours) || deeds.Record.TakenBy(key) is not null) return;
        string? helper = null;
        if (cause != "GotOut")
        {
            // let out or moved by a guard, or by a stranger: not the squad's doing
            if (!table.TryResolveNext(by, out int b) || table.Cold(b) is not { IsPlayer: true } opener || OtherModsPeople.Runs(world, opener)) return;
            helper = deeds.Who(world, by, opener);
        }
        else if (hand.Key is not null && world.GameHours - hand.Hours <= JailbreakRules.WorkedHours) helper = hand.Key;
        if (helper == key) helper = null;
        deeds.Record.SetBrokeOut(key, new(helper, world.GameHours, cage.Site >= 0 && cage.Site < data.Sites.Count ? data.Sites[cage.Site].InstanceId ?? "" : "",
            (deeds.SiteName(cage.Site) ?? deeds.TownAt(cage.Position).Town) ?? ""));
        LwMod.Log($"jailbreak: {cold.Name} is out of a cage of {deeds.FactionName(cage.Owner)} ({cause}{(helper is null ? "" : $", {deeds.Record.Display(helper)} opened it")})");
    }

    void Look(World world, CharacterId id, CharacterCold cold, BrokeOut broke)
    {
        string key = deeds.Who(world, id, cold);
        var table = world.Characters;
        bool caught = cold.IsImprisoned || cold.SlaveState != 0 || table.TryResolveNext(cold.CarriedBy, out int c) && table.Cold(c) is { IsPlayer: false };
        if (caught || cold.Medical is { Dead: true } || world.GameHours < broke.Hours - 0.01)
        {
            deeds.Record.SetBrokeOut(key, null);
            LwMod.Log($"jailbreak: {cold.Name} {(caught ? "was caught again" : "is not told of")}");
            return;
        }
        if (world.GameHours - broke.Hours < JailbreakRules.AwayHours || cold.InCombat || !cold.CarriedBy.IsNone || cold.Medical is { Incapacitated: true }) return;
        deeds.Record.SetBrokeOut(key, null);
        string who = deeds.Record.Display(key);
        string? by = broke.By is { } b ? deeds.Record.Display(b) : null, place = broke.Place.Length > 0 ? broke.Place : null;
        string line = JailbreakRules.Line(who, by, place);
        if (deeds.Record.SaidLately(line, world.GameHours, JailbreakRules.AgainHours)) return;
        deeds.Record.Note(line, broke.Hours, broke.Place, broke.By is { } hero ? [key, hero] : [key]);
        RecapLink.Moment(line, broke.Place, 50);
        LwMod.Log($"jailbreak: {line}");
        LogTally.Add("jailbreaks");
        if (!TownRemarks.Enabled) return;
        ulong roll = (ulong)SquadRecord.StableHash(key) + (ulong)broke.Hours;
        if (LwMod.Settings.Talk > 0 && !Sleep.Is(world, id)) Speech.Say(world, id, JailbreakRules.Clear(by is not null, roll));
        int site = deeds.Data is { } data && broke.Site.Length > 0 ? data.Sites.ToList().FindIndex(t => t.InstanceId == broke.Site) : -1;
        if (site < 0 || place is null) return;
        TownRemarks.Add(world, site, id, self: false, faction => JailbreakRules.Remark(faction, roll), JailbreakRules.RemarkFrom, JailbreakRules.RemarkUntil, "broke out");
        NewsSystem.For(world)?.ReportJailbreak(world, site, key, JailbreakRules.Rumour(who, by, TownNames.Clean(place)));
    }
}
