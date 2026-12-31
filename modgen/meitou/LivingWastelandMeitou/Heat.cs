// Town heat for the Living Wasteland helper (not part of the stand-alone Squad Record mod).
namespace LivingWasteland.MeitouMod;

/// <summary>
/// Heat with a place: each town (by name) remembers what the player's people did there. Two parts: crime (assault, theft, the "I saw that"
/// lines) and blood (killing the town's people), each fading by half every <see cref="CrimeHalfLife"/> / <see cref="BloodHalfLife"/> game hours,
/// but only while none of the player's people is in that town. The scale matches the Kenshi build's reputation drop (heat 6 noticed, 14
/// wanted, 24 hunted, 40 the most). A town of the same faction hears a dimmer echo of the hottest of its sister towns.
/// </summary>
public sealed class HeatMap
{
    public const double Max = 40, Echo = 0.5;

    public static bool Lawless(string? faction) => !WorldKinds.KeepsLaw(faction);

    public double CrimeHalfLife = 72, BloodHalfLife = 288;

    sealed class Town
    {
        public string Faction = "";
        public double Crime, Blood;
    }

    readonly SortedDictionary<string, Town> towns = new(StringComparer.Ordinal);
    readonly Dictionary<string, double> factionHeat = new(StringComparer.Ordinal);
    // Trade uses the current owner's share. The original town total remains the source for heat, hunts and API v4.
    readonly SortedDictionary<string, SortedDictionary<string, Town>> owners = new(StringComparer.Ordinal);

    internal bool HasOwnedHeat => owners.Count > 0;

    internal double HereOwned(string node, string faction) =>
        owners.TryGetValue(faction, out var places) && places.TryGetValue(node, out var t) ? Total(t) : 0;

    public double Here(string town) => towns.TryGetValue(town, out var t) ? Total(t) : 0;

    internal void Forget(string? town, string node)
    {
        if (town is not null && towns.Remove(town, out var lost)) Recount(lost.Faction);
        if (node.Length > 0)
            foreach (var places in owners.Values) places.Remove(node);
    }

    /// <summary>What a speaker in <paramref name="town"/> (or outside every town: null) of <paramref name="faction"/> feels: its own town's heat,
    /// or the echo of its faction's hottest town, whichever is more.</summary>
    public double For(string? town, string faction) =>
        Math.Max(town is null ? 0 : Here(town), factionHeat.GetValueOrDefault(faction) * Echo);

    /// <summary>The faction whose law a town is under now (town, price node), "" when unknown. Its whole heat is booked to that faction: what's
    /// stolen from a guild's shop is trouble with the town, and used to hand the town's whole grudge to the guild (SWEEP.md F25).</summary>
    internal Func<string, string, string>? Law;

    string LawOf(string town, string node, string faction) =>
        Law?.Invoke(town, node) is { Length: > 0 } law && WorldKinds.KeepsLaw(law) ? law : faction;

    /// <summary>Once after a load: heat an earlier build booked to someone who never holds that town (a guild, for its shop) goes to the town's own
    /// law, so a fine, a sentence or a pardon there works again. A holder that has lost the town keeps its grudge. Returns the towns moved.</summary>
    internal List<string> Rebook(Func<string, string, bool> canHold)
    {
        var moved = new List<string>();
        foreach (var (name, town) in towns)
        {
            if (town.Faction.Length == 0 || canHold(name, town.Faction) || LawOf(name, "", town.Faction) is var law && law == town.Faction) continue;
            town.Faction = law;
            moved.Add(name);
        }
        if (moved.Count == 0) return moved;
        factionHeat.Clear();
        foreach (var town in towns.Values) NoteHeat(town);
        return moved;
    }

    static double Total(Town town) => Math.Min(Max, town.Crime + town.Blood);

    void NoteHeat(Town town)
    {
        double total = Total(town);
        if (!factionHeat.TryGetValue(town.Faction, out double hottest) || total > hottest || double.IsNaN(hottest))
            factionHeat[town.Faction] = total;
    }

    void Recount(string faction)
    {
        factionHeat.Remove(faction);
        foreach (var town in towns.Values)
            if (town.Faction == faction) NoteHeat(town);
    }

    public void AddCrime(string town, string faction, double amount) => AddCrime(town, faction, amount, "");

    public void AddBlood(string town, string faction, double amount) => AddBlood(town, faction, amount, "");

    internal void AddCrime(string town, string faction, double amount, string node) => Add(town, faction, amount, node, blood: false);

    internal void AddBlood(string town, string faction, double amount, string node) => Add(town, faction, amount, node, blood: true);

    void Add(string town, string faction, double amount, string node, bool blood)
    {
        if (!WorldKinds.KeepsLaw(faction) || faction.Length == 0 && towns.TryGetValue(town, out var known) && !WorldKinds.KeepsLaw(known.Faction)) return;
        if (!towns.TryGetValue(town, out var t)) towns[town] = t = new Town();
        string previously = t.Faction;
        double before = Total(t);
        if (faction.Length > 0) t.Faction = LawOf(town, node, faction);
        AddTo(t, amount, blood);
        if ((previously != t.Faction || !(Total(t) >= before)) &&
            factionHeat.TryGetValue(previously, out double highest) && before.Equals(highest))
            Recount(previously);
        NoteHeat(t);
        if (faction.Length == 0 || node.Length == 0) return;
        if (!owners.TryGetValue(faction, out var places)) owners[faction] = places = new(StringComparer.Ordinal);
        if (!places.TryGetValue(node, out var owned)) places[node] = owned = new Town();
        AddTo(owned, amount, blood);
    }

    static void AddTo(Town t, double amount, bool blood)
    {
        if (blood) t.Blood = Math.Min(Max, t.Blood + amount);
        else t.Crime = Math.Min(Max, t.Crime + amount);
    }

    /// <summary>A pardon or a bribe: takes <paramref name="amount"/> off every town of the faction (crime first, then blood).</summary>
    public void Forgive(string faction, double amount)
    {
        factionHeat.Remove(faction);
        foreach (var town in towns.Values)
        {
            if (town.Faction != faction) continue;
            Forgive(town, amount);
            NoteHeat(town);
        }
        if (owners.TryGetValue(faction, out var places))
            foreach (var town in places.Values) Forgive(town, amount);
    }

    /// <summary>A debt paid in one town (a fine, bail, a sentence served) to the town's own law: halves its crime heat. Blood is not settled.</summary>
    internal double Settle(string town, string faction)
    {
        if (!towns.TryGetValue(town, out var t) || t.Crime <= 0 || t.Faction != faction) return 0;
        double off = t.Crime / 2;
        t.Crime -= off;
        factionHeat.Remove(t.Faction);
        foreach (var other in towns.Values)
            if (other.Faction == t.Faction) NoteHeat(other);
        return off;
    }

    static void Forgive(Town town, double amount)
    {
        double fromCrime = Math.Min(town.Crime, amount);
        town.Crime -= fromCrime;
        town.Blood = Math.Max(0, town.Blood - (amount - fromCrime));
    }

    /// <summary>Fades every town nobody of the player's is in by <paramref name="hours"/> game hours.</summary>
    public void Fade(double hours, ISet<string> occupied) => Fade(hours, occupied, null);

    internal void Fade(double hours, ISet<string> occupied, ISet<string>? occupiedNodes)
    {
        factionHeat.Clear();
        Fade(towns, hours, occupied, recordEcho: true);
        foreach (var places in owners.Values) Fade(places, hours, occupiedNodes);
        foreach (var empty in owners.Where(group => group.Value.Count == 0).Select(group => group.Key).ToArray()) owners.Remove(empty);
    }

    void Fade(SortedDictionary<string, Town> places, double hours, ISet<string>? occupied, bool recordEcho = false)
    {
        foreach (var (name, t) in places)
        {
            if (occupied?.Contains(name) != true)
            {
                t.Crime = Decay(t.Crime, hours, CrimeHalfLife);
                t.Blood = Decay(t.Blood, hours, BloodHalfLife);
            }
            if (recordEcho && !(t.Crime + t.Blood < 0.05)) NoteHeat(t);
        }
        foreach (var k in places.Where(p => p.Value.Crime + p.Value.Blood < 0.05).Select(p => p.Key).ToList()) places.Remove(k);
    }

    static double Decay(double v, double hours, double halfLife) => v < 0.05 ? 0 : v * Math.Pow(0.5, hours / halfLife);

    /// <summary>The towns with heat, hottest first: name, faction, crime, blood.</summary>
    public IEnumerable<(string Town, string Faction, double Crime, double Blood)> All() =>
        towns.OrderByDescending(p => p.Value.Crime + p.Value.Blood).Select(p => (p.Key, p.Value.Faction, p.Value.Crime, p.Value.Blood));

    public static string Tier(double heat) => heat >= 24 ? "hunted" : heat >= 14 ? "wanted" : heat >= 6 ? "noticed" : "quiet";

    public void Write(BinaryWriter w)
    {
        w.Write(1);
        w.Write(towns.Count);
        foreach (var (name, t) in towns) { w.Write(name); w.Write(t.Faction); w.Write(t.Crime); w.Write(t.Blood); }
    }

    public void Read(BinaryReader r)
    {
        owners.Clear();
        if (r.ReadInt32() != 1) return;
        towns.Clear();
        factionHeat.Clear();
        try
        {
            for (int n = r.ReadInt32(); n > 0; n--)
                towns[r.ReadString()] = new Town { Faction = r.ReadString(), Crime = r.ReadDouble(), Blood = r.ReadDouble() };
        }
        finally
        {
            foreach (var lawless in towns.Where(t => !WorldKinds.KeepsLaw(t.Value.Faction)).Select(t => t.Key).ToList()) towns.Remove(lawless);   // older saves
            foreach (var town in towns.Values) NoteHeat(town);
        }
    }

    const int OwnersTag = 0x4C57484F;

    internal void WriteOwners(BinaryWriter writer)
    {
        if (owners.Count == 0) return;
        writer.Write(OwnersTag);
        writer.Write(owners.Count);
        foreach (var (faction, places) in owners)
        {
            writer.Write(faction);
            writer.Write(places.Count);
            foreach (var (name, heat) in places) { writer.Write(name); writer.Write(heat.Crime); writer.Write(heat.Blood); }
        }
    }

    internal void ReadOwners(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < sizeof(int) * 2) return;
        if (reader.ReadInt32() != OwnersTag)
        {
            reader.BaseStream.Position -= sizeof(int);
            return;
        }
        for (int n = reader.ReadInt32(); n > 0; n--)
        {
            string faction = reader.ReadString();
            var places = owners[faction] = new(StringComparer.Ordinal);
            for (int count = reader.ReadInt32(); count > 0; count--)
                places[reader.ReadString()] = new Town { Crime = reader.ReadDouble(), Blood = reader.ReadDouble() };
        }
    }

    public IEnumerable<long> HashParts()
    {
        yield return towns.Count;
        foreach (var (name, t) in towns)
        {
            yield return SquadRecord.StableHash(name);
            yield return (long)(t.Crime * 1000);
            yield return (long)(t.Blood * 1000);
        }
    }

    internal IEnumerable<long> OwnerHashParts()
    {
        yield return owners.Count;
        foreach (var (faction, places) in owners)
        {
            yield return SquadRecord.StableHash(faction);
            yield return places.Count;
            foreach (var (name, heat) in places)
            {
                yield return SquadRecord.StableHash(name);
                yield return (long)(heat.Crime * 1000);
                yield return (long)(heat.Blood * 1000);
            }
        }
    }
}

