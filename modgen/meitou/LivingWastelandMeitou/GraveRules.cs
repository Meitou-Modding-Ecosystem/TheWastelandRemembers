using System.Numerics;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Graves (roadmap 2.98), the engine-free part: which pieces a finished grave shows and where. A Stone Grave, Cairn or Memorial is a
/// buildable record whose own part is one rock at its centre; TWR draws the rest of it (vanilla rocks, the Memorial's pillar and the
/// fallen's role piece) around it each frame. The layout is <c>content/_grave_layout.json</c> (from tools/meshpreview/tiers_tex.py),
/// handed over in lw_codes.json "graves": per tier or role, each piece's mesh and its 3x4 transform from mesh units to the grave's
/// own frame (world units, the grave's origin on the ground).
/// </summary>
public static class GraveRules
{
    /// <summary>The roles a Memorial shows a piece for (lw_codes.json "graves" layout keys).</summary>
    public static readonly string[] Roles = ["fighter", "smith", "farmer", "skeleton"];

    /// <summary>A piece to draw: the display-only BUILDING record and its transform in the grave's own frame.</summary>
    public readonly record struct Piece(string Record, Matrix4x4 Local);

    /// <summary>
    /// A layout row (row-major 3x4, column vectors: rotation and scale, then the translation in the fourth column) as a
    /// <see cref="Matrix4x4"/> for System.Numerics' row vectors.
    /// </summary>
    public static Matrix4x4 Local(IReadOnlyList<float> m)
    {
        if (m.Count != 12) throw new ArgumentException($"a grave piece needs 12 numbers, not {m.Count}");
        return new Matrix4x4(m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, m[3], m[7], m[11], 1);
    }

    /// <summary>The piece's world transform for a grave standing at <paramref name="position"/>, turned by <paramref name="rotation"/>.</summary>
    public static Matrix4x4 World(Matrix4x4 local, Vector3 position, Quaternion rotation) =>
        local * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);

    /// <summary>
    /// The layout keys a grave of <paramref name="tier"/> shows: its own, and for a Memorial its base plus the role's piece
    /// (<paramref name="role"/> null or unknown: the base alone).
    /// </summary>
    public static IEnumerable<string> Keys(string tier, string? role)
    {
        yield return tier;
        if (tier == "memorial" && role is not null && Roles.Contains(role)) yield return role;
    }

    /// <summary>
    /// The pieces to draw, resolved against the piece records; a mesh without a record is left out (and named in
    /// <paramref name="missing"/>).
    /// </summary>
    public static List<Piece> Pieces(string tier, string? role, IReadOnlyDictionary<string, List<GraveLayoutPiece>> layout,
        IReadOnlyDictionary<string, string?> records, ICollection<string>? missing = null)
    {
        var list = new List<Piece>();
        foreach (var key in Keys(tier, role))
        {
            if (!layout.TryGetValue(key, out var rows)) continue;
            foreach (var row in rows)
            {
                if (records.TryGetValue(row.Mesh, out var record) && record is { Length: > 0 }) list.Add(new Piece(record, Local(row.M)));
                else missing?.Add(row.Mesh);
            }
        }
        return list;
    }

    /// <summary>
    /// The role a Memorial shows for a fallen squadmate: a skeleton's limb for a skeleton; otherwise their best work (the highest of
    /// the fighting, building and farming skills: the blade, the tools or the harvest). Null when nothing is known of them.
    /// </summary>
    public static string? Role(bool skeleton, float fighting, float building, float farming)
    {
        if (skeleton) return "skeleton";
        if (fighting <= 0 && building <= 0 && farming <= 0) return null;
        if (building > fighting && building >= farming) return "smith";
        if (farming > fighting && farming > building) return "farmer";
        return "fighter";
    }
}

/// <summary>One row of the grave layout (lw_codes.json "graves" "layout"): the mesh's name and its 3x4 transform.</summary>
public sealed record GraveLayoutPiece(string Mesh, List<float> M);

/// <summary>lw_codes.json "graves": the three graves' records by tier, each piece's display record by mesh, and the layout.</summary>
public sealed record GraveTable(Dictionary<string, string> Tiers, Dictionary<string, string?> Pieces, Dictionary<string, List<GraveLayoutPiece>> Layout);
