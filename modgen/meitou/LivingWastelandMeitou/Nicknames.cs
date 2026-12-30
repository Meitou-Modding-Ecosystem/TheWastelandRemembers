using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Locks;
using static LivingWasteland.MeitouMod.NicknameRules;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Now and then, when the squad is at ease, one of them calls another who's served as long by a nickname (<see cref="NicknameRules"/>), and
/// may get an answer. About twice a day at most, and never with a fight on or in the days after a death.
/// </summary>
internal sealed class Nicknames
{
    const string Next = "@nickname next", Told = "@nickname told ";
    static readonly HashSet<string> Thieving = ["Theft", "Burglary", "Looting", "CropTheft", "UniformTheft"];
    static readonly System.Reflection.PropertyInfo?
        kind = Notice?.GetProperty("Kind"), culprit = Notice?.GetProperty("Culprit"), code = Notice?.GetProperty("Code");
    static Type? Notice => typeof(World).Assembly.GetType("Meitou.Simulation.Crime.CrimeEvent");

    (CharacterId Who, CharacterId To, string Line, long At)? answer;
    bool failed;

    internal static bool Enabled => LwMod.Settings.SquadNicknames && LwMod.Settings.Talk > 0;

    /// <summary>Once a look at each of the squad (<paramref name="seconds"/> apart): the few things the record didn't keep yet.</summary>
    internal static void Sample(World world, SquadRecord record, string key, CharacterCold cold, float seconds)
    {
        if (!LwMod.Settings.SquadNicknames || cold.Animal is not null) return;
        var table = world.Characters;
        string? doing =
            cold.IsImprisoned ? cold.InWhat is { } at && world.Fixtures.Find(at) is { } cage && cage.Owner != cold.Faction && !Slavers(world, cage.Owner) ? Cell : null
            : cold.InSomething == HeldState.Bed ? cold.Medical?.Parts.Any(p => p.Flesh < p.MaxHp * 0.9f) == true ? Abed : null
            : table.TryResolveNext(cold.Carrying, out int c) && table.Cold(c) is { IsPlayer: true, Animal: null, Medical: { Dead: false, Incapacitated: true } } hurt &&
                !Babies.Is(hurt) ? Carrying : null;
        if (doing is not null) record.Spend(key, doing, seconds, 0);
    }

    /// <summary>A slaver's pen or a cannibal's larder is no night in the cells to be teased about.</summary>
    static bool Slavers(World world, int faction) =>
        LwState.For(world).Data is { } data && faction >= 0 && faction < data.Factions.Count && data.Factions[faction].BaseName is var who &&
        (who.Contains("Slave", StringComparison.Ordinal) || who.Contains("Cannibal", StringComparison.Ordinal) || who.Contains("Fogm", StringComparison.Ordinal));

    /// <summary>A theft booked against one of the squad (LifecycleWatch).</summary>
    internal static void Crime(World world, object notice)
    {
        if (!LwMod.Settings.SquadNicknames || kind?.GetValue(notice)?.ToString() != "Booked" ||
            !Thieving.Contains(code?.GetValue(notice)?.ToString() ?? "") || culprit?.GetValue(notice) is not CharacterId who ||
            !world.Characters.TryResolveNext(who, out int s) || world.Characters.Cold(s) is not { IsPlayer: true, Animal: null } cold ||
            OtherModsPeople.Runs(world, cold) || LwDeeds.For(world) is not { } deeds) return;
        deeds.Record.Spend(deeds.Who(world, who, cold), Caught, 1, 0);
    }

    double lastFight = double.NegativeInfinity;
    readonly Queue<string> lately = new();                            // the last few lines, so none comes twice running

    internal void Look(World world, LwDeeds deeds)
    {
        if (failed || !Enabled) return;
        try
        {
            if (deeds.Record.InFight) lastFight = world.GameHours;
            if (answer is { } a && world.Tick >= a.At)
            {
                answer = null;
                if (!deeds.Record.InFight && Near(world, a.Who, a.To)) Speech.Say(world, a.Who, a.Line);
            }
            if (world.Tick % 900 == 30) Speak(world, deeds.Record, deeds);
        }
        catch (Exception e)
        {
            failed = true;
            LwMod.Log($"nicknames: switched off for this session after an error: {Trouble.Of(e)}");
        }
    }

    static bool Near(World world, CharacterId one, CharacterId other)
    {
        var table = world.Characters;
        return table.TryResolveNext(one, out int a) && table.TryResolveNext(other, out int b) &&
            Anniversaries.CanSpeak(world, a) is not null && Anniversaries.CanSpeak(world, b) is not null &&
            Vector3.DistanceSquared(table.Next[a].Position, table.Next[b].Position) <= Reach * Reach;
    }

    void Speak(World world, SquadRecord record, LwDeeds deeds)
    {
        double now = world.GameHours;
        if (now < lastFight) lastFight = double.NegativeInfinity;                    // another game
        if (record.InFight || now - lastFight < 1 || record.AnyTaken || record.DaysSinceLoss(now) < QuietDays || record.HasCrewStat(Next) && now < record.CrewStat(Next)) return;
        var table = world.Characters;
        var squad = new List<(int Slot, Mate Mate, int Faction, bool AtEase)>();
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null, Medical: { Dead: false } med } cold ||
                Babies.Is(cold) || Children.Is(world, table.IdOf(s), cold) || OtherModsPeople.Runs(world, cold) || deeds.ServiceKey(cold) is not { } key) continue;
            // someone is lying in their blood, slung over a shoulder or behind bars: nobody jokes
            if (cold.IsImprisoned || !cold.CarriedBy.IsNone || med.Incapacitated && cold.InSomething != HeldState.Bed && !Sleep.Is(world, table.IdOf(s))) return;
            var m = record.Members.GetValueOrDefault(key);
            string race = EnglishNames.Race(cold.Race?.Name) ?? "";
            var voice = cold.Race?.IsRobot == true ? Voice.Skeleton : race.Contains("Shek", StringComparison.OrdinalIgnoreCase) ? Voice.Shek
                : race.Contains("Hive", StringComparison.OrdinalIgnoreCase) ? Voice.Hive : Voice.Human;
            int Limbs(LimbState state, BodyPartType type) => med.Parts.Count(p => p.Limb == state && p.Template.Type == type);
            squad.Add((s, new Mate(key, voice, race.Contains("Drone", StringComparison.OrdinalIgnoreCase),
                world.Squads.Find(cold.SquadId)?.Leader == table.IdOf(s), m?.TimesDowned ?? 0, m?.SecondsOf(Carrying) ?? 0, m?.SecondsOf(Cell) ?? 0,
                m?.SecondsOf(Abed) ?? 0, (int)(m?.SecondsOf(Caught) ?? 0), Limbs(LimbState.Replaced, BodyPartType.Arm),
                Limbs(LimbState.Replaced, BodyPartType.Leg), Limbs(LimbState.Stump, BodyPartType.Leg), m?.Fights ?? 0), cold.Faction,
                record.ServedBefore(key, now - ServedHours) && Anniversaries.CanSpeak(world, s) is not null &&
                !Speech.Wordless(world, table.IdOf(s))));
        }
        var pairs = new List<(int From, Mate Speaker, int To, Mate Mate, string Name)>();
        Mate[] all = [.. squad.Select(m => m.Mate)];
        foreach (var to in squad.Where(m => m.AtEase))
            foreach (var from in squad.Where(m => m.AtEase && m.Slot != to.Slot && m.Faction == to.Faction))
                if (Vector3.DistanceSquared(table.Next[from.Slot].Position, table.Next[to.Slot].Position) <= Reach * Reach &&
                    !Speech.Speaking(world, table.IdOf(from.Slot)) && For(to.Mate, from.Mate, all) is { } name)
                    pairs.Add((from.Slot, from.Mate, to.Slot, to.Mate, name));
        if (pairs.Count == 0) return;

        ulong roll = Mix((ulong)world.Seed ^ (ulong)Math.Floor(now * 4));
        var pick = pairs[(int)(roll % (ulong)pairs.Count)];
        string told = $"{Told}{pick.Mate.Key}: {pick.Name}";
        bool first = !record.HasCrewStat(told);
        string line = first ? First(pick.Name, pick.Speaker.Race) : Later(pick.Name, pick.Speaker.Race, pick.Mate.Race, roll >> 8, lately);
        if (!first)
        {
            lately.Enqueue(line);
            while (lately.Count > 3) lately.Dequeue();
        }
        _ = record.SetCrewStat(told, now);
        _ = record.SetCrewStat(Next, now + (first ? 8 : 24) + (roll >> 16) % (first ? 9ul : 25ul));    // a new name is news, a used one is only a name
        CharacterId speaker = table.IdOf(pick.From), mate = table.IdOf(pick.To);
        Speech.Say(world, speaker, line);
        if (first || (roll >> 24) % 3 == 0)
            answer = (mate, speaker, Answer(pick.Mate.Race, roll >> 32), world.Tick + (long)Math.Ceiling(6 / world.TickSeconds));
        LwMod.Log($"nicknames: {record.Display(pick.Speaker.Key)} called {record.Display(pick.Mate.Key)} {pick.Name}");
    }

    static ulong Mix(ulong x)
    {
        x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9;
        x = (x ^ x >> 27) * 0x94D049BB133111EB;
        return x ^ x >> 31;
    }
}
