using System.Numerics;

namespace LivingWasteland.MeitouMod;

/// <summary>The pure part of CaravanRaids.cs: which ground a road crosses, and how the news puts the blame.</summary>
public static class CaravanRaidRules
{
    /// <summary>What Supply Lines calls the news (its WastelandLink), and the name it reports under.</summary>
    public const string Kind = "supply-caravan-raided", Source = "supplylines";

    /// <summary>The region-map cells the straight road between two points runs through, each once.</summary>
    public static HashSet<(int X, int Z)> Cells((float X, float Z) from, (float X, float Z) to)
    {
        float dx = to.X - from.X, dz = to.Z - from.Z;
        int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / (CampRules.CellSize / 4)));
        var cells = new HashSet<(int X, int Z)>();
        for (int i = 0; i <= steps; i++) cells.Add(CampRules.CellOf(from.X + dx * i / steps, from.Z + dz * i / steps));
        return cells;
    }

    /// <summary>How far a point is from the road.</summary>
    public static float Distance((float X, float Z) point, (float X, float Z) from, (float X, float Z) to)
    {
        var (a, b, p) = (new Vector2(from.X, from.Z), new Vector2(to.X, to.Z), new Vector2(point.X, point.Z));
        float length = Vector2.DistanceSquared(a, b);
        float along = length <= 0 ? 0 : Math.Clamp(Vector2.Dot(p - a, b - a) / length, 0, 1);
        return Vector2.Distance(p, a + (b - a) * along);
    }

    /// <summary>The news with the name people put to it.</summary>
    public static string Blame(string text, string name) =>
        $"{text.Trim().TrimEnd('.')}. Word is it was {name}{(name.EndsWith('s') ? "'" : "'s")} lot.";
}
