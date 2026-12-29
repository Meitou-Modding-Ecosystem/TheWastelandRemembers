// Cave outlaws, the pure part (roadmap 2.132): when one may settle, which cave they get, and the book of who lives where. The engine side:
// OutlawCamps.Caves.cs.
namespace LivingWasteland.MeitouMod;

/// <summary>One of Excavation's caves: the entrance, and a spot on the floor of the room farthest from it.</summary>
public sealed record CaveRow(string Id, string Kind, float X, float Z, float InsideX, float InsideZ, bool Occupied, bool Taken);

/// <summary>An outlaw's cave: Excavation's id, the entrance, the deep spot, and when the claim was last made.</summary>
public sealed record CaveHome(string Cave, float X, float Z, float InsideX, float InsideZ, double Claimed)
{
    /// <summary>The buildings the helper put up there, by id (CaveDressing.cs).</summary>
    public IReadOnlyList<string> Pieces { get; init; } = [];

    /// <summary>Whether their note was picked up: it isn't laid out twice.</summary>
    public bool NoteTaken { get; init; }

    /// <summary>Whether the people they lock up have been put in their cages: whoever gets out isn't put back.</summary>
    public bool GuestsHeld { get; init; }

    /// <summary>What was in their boxes when the game was saved: Meitou writes that down for every box but gives it back only to the players' own.</summary>
    public IReadOnlyList<StoredGoods> Kept { get; init; } = [];
}

/// <summary>A stack in one of their boxes: the piece it is in, the item, how many, how good, and the material of a weapon or a blueprint's research.</summary>
public sealed record StoredGoods(string Piece, string Item, int Count, float Quality, string Material);

public static class CaveRules
{
    /// <summary>Nobody settles before the fourth day (the user, 2026-12-28): a new squad shouldn't meet one, and the first days' rules keep bands away.</summary>
    public const double FirstHours = 72;

    /// <summary>Excavation's claim lasts three game days; it's made again every day.</summary>
    public const double ClaimEvery = 24;

    /// <summary>How far a squad may be found from its spot before it is put back, out of everyone's sight (world units).</summary>
    public const float Strayed = 300;
    /// <summary>How near the deep spot counts as still on the same visit, and how near they speak to somebody they see.</summary>
    public const float VisitRange = 3000, SpeakRange = 400;

    public static bool MaySettle(double hours) => hours >= FirstHours;

    /// <summary>Whether the claim is due again; also when the clock reads earlier than the claim (an older save).</summary>
    public static bool ClaimDue(double claimed, double now) => now - claimed >= ClaimEvery || now < claimed;

    /// <summary>
    /// The cave an outlaw moves into: nobody lives there, no mod has it, it isn't a town's, it lies in their region and nobody is near it. One made empty
    /// comes before a den or hideout somebody was cleared out of; among equals the same outlaw always picks the same one.
    /// </summary>
    public static CaveRow? Pick(IEnumerable<CaveRow> caves, string outlaw, Func<CaveRow, bool> theirGround, Func<CaveRow, bool> clear) =>
        caves.Where(c => !c.Occupied && !c.Taken && c.Kind != "Town" && theirGround(c) && clear(c))
            .OrderBy(c => c.Kind == "Empty" ? 0 : 1).ThenBy(c => Draw(outlaw + "|" + c.Id)).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>How even the floor must be around a piece, and how high a step still counts as floor (world units; ten to the metre).</summary>
    const float Room = 26, Step = 5;

    static bool Even(float x, float z, float floor, float radius, Func<float, float, float> ground)
    {
        if (!(MathF.Abs(ground(x, z) - floor) <= Step)) return false;                   // (a height that can't be read is no floor)
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.Tau / 8;
            if (!(MathF.Abs(ground(x + MathF.Sin(a) * radius, z + MathF.Cos(a) * radius) - floor) <= Step)) return false;
        }
        return true;
    }

    /// <summary>
    /// A place for the next piece of furniture around the deep spot: as far out as the floor goes, room to walk around it, clear of the other
    /// pieces and not on the way to the entrance.
    /// </summary>
    public static (float X, float Z)? Spot(CaveHome home, IReadOnlyCollection<(float X, float Z)> used, Func<float, float, float> ground)
    {
        float floor = ground(home.InsideX, home.InsideZ), way = MathF.Atan2(home.X - home.InsideX, home.Z - home.InsideZ);
        for (float r = 110; r >= 40; r -= 14)
            for (int i = 0; i < 11; i++)
            {
                float a = way + MathF.PI + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.45f;     // from the back wall round to both sides
                float x = home.InsideX + MathF.Sin(a) * r, z = home.InsideZ + MathF.Cos(a) * r;
                if (used.All(u => (u.X - x) * (u.X - x) + (u.Z - z) * (u.Z - z) >= 4 * Room * Room * 0.7f) && Even(x, z, floor, Room, ground)) return (x, z);
            }
        return null;
    }

    /// <summary>Beside the way in, on level ground, out of the path; null where the ground is too steep.</summary>
    public static (float X, float Z)? Doorstep(CaveHome home, Func<float, float, float> ground)
    {
        float dx = home.X - home.InsideX, dz = home.Z - home.InsideZ, length = MathF.Sqrt(dx * dx + dz * dz);
        if (length < 1) return null;
        (dx, dz) = (dx / length, dz / length);
        foreach (float ahead in new[] { 30f, 50, 70 })
            foreach (float side in new[] { 45f, -45, 60, -60 })
            {
                float x = home.X + dx * ahead - dz * side, z = home.Z + dz * ahead + dx * side;
                if (Even(x, z, ground(x, z), 8, ground)) return (x, z);
            }
        return null;
    }

    /// <summary>A spot on the floor a few steps from the deep spot, for something lying there.</summary>
    public static (float X, float Z)? Beside(CaveHome home, int turn, Func<float, float, float> ground)
    {
        float floor = ground(home.InsideX, home.InsideZ);
        for (int i = 0; i < 8; i++)
        {
            float a = (turn * 3 + i) * MathF.Tau / 8, r = 18 + turn % 3 * 5;
            float x = home.InsideX + MathF.Sin(a) * r, z = home.InsideZ + MathF.Cos(a) * r;
            if (Even(x, z, floor, 4, ground)) return (x, z);
        }
        return null;
    }

    /// <summary>
    /// Whether a spot is in the cave as far as the entrance and the deep spot tell: past the entrance, and no further from the deep spot than the
    /// entrance is. What an outlaw says about their cave is said only there: chased out into the open, Dol-Ket can't swear there's no outside.
    /// </summary>
    public static bool Indoors(CaveHome home, float x, float z)
    {
        float dx = home.InsideX - home.X, dz = home.InsideZ - home.Z, px = x - home.InsideX, pz = z - home.InsideZ;
        return (x - home.X) * dx + (z - home.Z) * dz > 0 && px * px + pz * pz <= MathF.Max(dx * dx + dz * dz, 200 * 200);
    }

    static ulong Draw(string text)
    {
        ulong h = 14695981039346656037;
        foreach (char ch in text) h = (h ^ ch) * 1099511628211;
        return h;
    }

    /// <summary>"LWCV", after the knockouts of the camps' save.</summary>
    public const int Tag = 0x4C574356;

    /// <summary>Who lives where, or (<paramref name="homes"/> being the caves they left) what still stands where nobody lives.</summary>
    public static void Write(BinaryWriter w, IReadOnlyDictionary<string, CaveHome> homes)
    {
        w.Write(Tag);
        w.Write(homes.Count);
        foreach (var (who, h) in homes)
        {
            w.Write(who); w.Write(h.Cave); w.Write(h.X); w.Write(h.Z); w.Write(h.InsideX); w.Write(h.InsideZ); w.Write(h.Claimed);
            w.Write(h.NoteTaken); w.Write(h.GuestsHeld); w.Write(h.Pieces.Count);
            foreach (string id in h.Pieces) w.Write(id);
            w.Write(h.Kept.Count);
            foreach (var k in h.Kept) { w.Write(k.Piece); w.Write(k.Item); w.Write(k.Count); w.Write(k.Quality); w.Write(k.Material); }
        }
    }

    /// <summary>Reads what <see cref="Write"/> wrote; leaves the book empty for a save without it.</summary>
    public static void Read(BinaryReader r, IDictionary<string, CaveHome> homes)
    {
        homes.Clear();
        if (r.BaseStream.Length - r.BaseStream.Position < 2 * sizeof(int) || r.ReadInt32() != Tag) return;
        for (int count = r.ReadInt32(); count > 0 && r.BaseStream.Position < r.BaseStream.Length; count--)
        {
            string who = r.ReadString();
            var home = new CaveHome(r.ReadString(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadDouble()) { NoteTaken = r.ReadBoolean(), GuestsHeld = r.ReadBoolean() };
            var pieces = new List<string>();
            for (int left = r.ReadInt32(); left > 0 && r.BaseStream.Position < r.BaseStream.Length; left--) pieces.Add(r.ReadString());
            var kept = new List<StoredGoods>();
            for (int left = r.ReadInt32(); left > 0 && r.BaseStream.Position < r.BaseStream.Length; left--)
                kept.Add(new(r.ReadString(), r.ReadString(), r.ReadInt32(), r.ReadSingle(), r.ReadString()));
            homes[who] = home with { Pieces = pieces, Kept = kept };
        }
    }
}
