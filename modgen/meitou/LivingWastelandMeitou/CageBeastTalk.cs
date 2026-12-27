// Cage Beast - Roaming Fortress (Friorianf's mod; read to fit with it, nothing of it copied): its slavers', Guild and noble hunt caravans
// and wild herds get a word when the squad comes close, and a town notices the squad's own cage beast. Lines in CageBeastRules.cs. Read
// only: nothing of the other mod's is changed. Without that mod there is nothing to find, and this does nothing.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed class CageBeastTalk(PopulationData? data) : ITickSystem
{
    const int LookEvery = 150;
    readonly Dictionary<ulong, double> caravans = [];
    readonly Dictionary<int, double> towns = [];

    public static readonly System.Collections.Concurrent.ConcurrentQueue<(CageBeastRules.Kind Kind, string Line)> TestSaid = new();

    void ITickSystem.Schedule(World world)
    {
        if (world.Tick % LookEvery != 77 || !LwMod.Settings.CageBeastTalk || LwMod.Settings.Talk <= 0) return;
        try { Look(world); }
        catch (Exception e) { LwMod.Log($"cage beast talk: {e.GetBaseException().Message}"); }
    }

    void Look(World world)
    {
        var table = world.Characters;
        var squad = new List<(CharacterId Id, Vector3 At)>();
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s] is { Alive: true, Dormant: false } next && table.Cold(s) is { IsPlayer: true, Animal: null, IsImprisoned: false,
                    Medical.Incapacitated: false } c && !OtherModsPeople.Runs(world, c))
                squad.Add((table.IdOf(s), next.Position));
        if (squad.Count == 0) return;
        double now = world.GameHours;
        int roll = (int)(world.Tick / LookEvery);

        foreach (var p in world.Platoons.All)
        {
            if (p is null || p.Dead || p.SquadId < 0) continue;
            var kind = CageBeastRules.Of(p.TemplateId);
            if (kind == CageBeastRules.Kind.None) continue;
            if (!CageBeastRules.Due(caravans.TryGetValue(p.Key, out var last) ? last : -1, now)) continue;
            var crew = new List<(int Slot, Vector3 At)>();
            for (int s = 0; s < table.HighWater; s++)
                if (table.Next[s] is { Alive: true, Dormant: false } next && table.Cold(s) is { SquadId: var sq } && sq == p.SquadId)
                    crew.Add((s, next.Position));
            if (crew.Count == 0) continue;
            var (closest, gap) = Closest(squad, crew);
            if (gap > CageBeastRules.Near) continue;

            CharacterId? speaker = null;
            var said = kind;
            if (kind == CageBeastRules.Kind.Herd) { if (!Sleep.Is(world, closest.Id)) speaker = closest.Id; }
            else
            {
                if ((roll + p.SquadId) % 2 == 0 && Caged(world, crew) is { } prisoner) { speaker = prisoner; said = CageBeastRules.Caged(kind); }
                speaker ??= Speaker(world, crew, closest.At);
            }
            if (speaker is not { } who) continue;
            caravans[p.Key] = now;
            Say(world, who, said, roll);
            return;
        }

        if (data is null) return;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s] is not { Alive: true, Dormant: false } next || table.Cold(s) is not { IsPlayer: true, RecordId: CageBeastRules.Beast }) continue;
            int town = data.TownAt(next.Position);
            if (town < 0 || !CageBeastRules.Due(towns.TryGetValue(town, out var last) ? last : -1, now)) continue;
            if (TownRemarks.Witness(world, data, town, next.Position) is not { } local) continue;
            towns[town] = now;
            Say(world, local, CageBeastRules.Kind.OwnBeast, roll);
            return;
        }
    }

    static ((CharacterId Id, Vector3 At) Who, float Gap) Closest(List<(CharacterId Id, Vector3 At)> squad, List<(int Slot, Vector3 At)> crew)
    {
        (CharacterId, Vector3) best = squad[0];
        float gap = float.MaxValue;
        foreach (var m in squad)
            foreach (var c in crew)
            {
                float d = Vector3.Distance(m.At, c.At);
                if (d < gap) { gap = d; best = m; }
            }
        return (best, gap);
    }

    // an awake prisoner in one of the mod's cages, near this caravan, of a faction that talks
    CharacterId? Caged(World world, List<(int Slot, Vector3 At)> crew)
    {
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s] is not { Alive: true, Dormant: false } next || table.Cold(s) is not { IsPlayer: false, Animal: null, IsImprisoned: true,
                    Medical.Incapacitated: false } c || !CageBeastRules.IsCage(c.InWhat) || Silent(c.Faction)) continue;
            foreach (var m in crew)
                if (Vector3.Distance(m.At, next.Position) < CageBeastRules.CageNear) return table.IdOf(s);
        }
        return null;
    }

    // the crew member nearest the squad who is awake, free, a person and of a faction that talks
    CharacterId? Speaker(World world, List<(int Slot, Vector3 At)> crew, Vector3 squadAt)
    {
        var table = world.Characters;
        CharacterId? best = null;
        float gap = float.MaxValue;
        foreach (var (s, at) in crew)
        {
            if (table.Cold(s) is not { IsPlayer: false, Animal: null, IsImprisoned: false, InCombat: false, Medical.Incapacitated: false } c ||
                Silent(c.Faction)) continue;
            var id = table.IdOf(s);
            float d = Vector3.Distance(at, squadAt);
            if (d < gap && !Sleep.Is(world, id)) { gap = d; best = id; }
        }
        return best;
    }

    bool Silent(int faction) => data is not null && faction >= 0 && faction < data.Factions.Count &&
        !WorldKinds.CanShareNews(data.Factions[faction].Name, data.Factions[faction].Id);

    static void Say(World world, CharacterId who, CageBeastRules.Kind kind, int roll)
    {
        string line = CageBeastRules.Line(kind, roll);
        if (line.Length == 0) return;
        Speech.Say(world, who, line);
        string name = world.Characters.Cold(who.Slot)?.Name ?? "someone";
        LwMod.Log($"cage beast talk ({kind}): {name}: \"{line}\"");
        if (PlaytestLog.Enabled) PlaytestLog.Event(world, "cage beast talk", kind.ToString(), name, line);
        TestSaid.Enqueue((kind, line));
    }
}
