// Trampled ground at outlaw camps, the pure part: which spots show one, and what is painted there. The engine side: OutlawCamps.Ground.cs.
//
// The game's ground paint is a pixel per 36 units: R and G grass, B dirt, A road. What a pixel says also decides where Meitou stands trees and
// rocks, so a camp's paint leaves two things alone or the whole map square would change with it:
// - the road (A): any at all clears every tree, ruin and ore rock over it, and painting over a road would rub it out;
// - which side of "a grass area" (R + G over 149) a pixel is on: trees that only grow on grass are drawn again elsewhere when it changes.
// So the grass is thinned as far as that line and the dirt is laid over it.
namespace LivingWasteland.MeitouMod;

public static class GroundRules
{
    /// <summary>The map's pixels a side, and world units per pixel.</summary>
    public const int Grid = 8192;
    public const float Pixel = 36;
    const float HalfWorld = Grid * Pixel / 2;

    /// <summary>Pixels from the middle to the furthest trodden one (about 29 m), and how far it is bare all over (about 13 m).</summary>
    public const int Reach = 8;
    const float Bare = 3.5f;
    public const int Side = 2 * Reach + 1;

    /// <summary>Game hours an old camp's ground stays bare.</summary>
    public const double Lingers = 72;

    /// <summary>World units (a tenth of a metre) from the squad within which the ground is painted, and past which it is taken back. Only the
    /// handful of camps near the squad are ever in the save.</summary>
    public const float Show = 30000, Drop = 45000;

    public const int GrassLine = 149;
    const int Dirt = 235;

    /// <summary>A spot as one number, for the save's variables (0 = none).</summary>
    public static int Pack(float x, float z) => Cell(z) * Grid + Cell(x) + 1;
    public static (int Column, int Row) Unpack(int spot) => ((spot - 1) % Grid, (spot - 1) / Grid);
    public static (float X, float Z) Middle(int spot)
    {
        var (column, row) = Unpack(spot);
        return ((column + 0.5f) * Pixel - HalfWorld, (row + 0.5f) * Pixel - HalfWorld);
    }

    // kept off the map's edge, so the whole patch is on it
    static int Cell(float v) => Math.Clamp((int)MathF.Floor((v + HalfWorld) / Pixel), Reach, Grid - 1 - Reach);

    /// <summary>How trodden a pixel is (0 to 1), from its distance to the middle, with a ragged edge that is the same each time.</summary>
    public static float Trodden(int spot, int dx, int dz)
    {
        float ragged = (float)((Hash(spot, dx, dz) & 0xFF) / 255.0 - 0.5) * 2.4f;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance <= Bare) return 1;
        return Math.Clamp(1 - (distance + ragged - Bare) / (Reach - Bare), 0, 1);
    }

    static ulong Hash(int spot, int dx, int dz)
    {
        ulong h = (ulong)(uint)spot * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)(dx + 64) * 0xC2B2AE3D27D4EB4FUL ^ (ulong)(uint)(dz + 64) * 0x165667B19E3779F9UL;
        h = (h ^ (h >> 31)) * 0xBF58476D1CE4E5B9UL;
        return h ^ (h >> 29);
    }

    /// <summary>A pixel (R the low byte) after people have camped on it.</summary>
    public static uint Paint(uint under, float trodden)
    {
        int r = (int)(under & 0xFF), g = (int)(under >> 8 & 0xFF), b = (int)(under >> 16 & 0xFF), grass = r + g;
        if (grass > 0)
        {
            int left = (int)(grass * (1 - trodden));
            if (grass > GrassLine) left = Math.Max(left, GrassLine + 1);
            int red = Math.Min(255, (int)((long)r * left / grass));
            (r, g) = (left - red > 255 ? left - 255 : red, Math.Min(255, left - red));
        }
        b = Math.Max(b, (int)(b + (Dirt - b) * trodden));
        return (uint)(r | g << 8 | b << 16) | under & 0xFF000000;
    }

    /// <summary>The patch over a spot: its first pixel, the pixels and which of them apply (never a road's). Null if a pixel can't be read.</summary>
    public static (int Column, int Row, uint[] Pixels, bool[] Applies)? Patch(int spot, Func<int, int, uint?> under)
    {
        var (column, row) = Unpack(spot);
        var pixels = new uint[Side * Side];
        var applies = new bool[Side * Side];
        for (int j = 0; j < Side; j++)
            for (int i = 0; i < Side; i++)
            {
                if (under(column - Reach + i, row - Reach + j) is not { } pixel) return null;
                float trodden = Trodden(spot, i - Reach, j - Reach);
                applies[j * Side + i] = trodden > 0.04f && pixel >> 24 == 0;
                pixels[j * Side + i] = Paint(pixel, trodden);
            }
        return (column - Reach, row - Reach, pixels, applies);
    }

    /// <summary>An outlaw's ground: where the camp is, where it was before and the game hour (+1) it left.</summary>
    public readonly record struct Ground(int Here, int Before, int Left)
    {
        /// <summary>The camp is at <paramref name="spot"/> now (0: there is none).</summary>
        public Ground At(int spot, double hours) => spot == Here ? this
            : Here == 0 ? this with { Here = spot, Before = spot == Before ? 0 : Before }
            : new(spot, Here, (int)hours + 1);

        /// <summary>Whether the old camp's ground is still bare (not in a save from before it was left).</summary>
        public bool StillBare(double hours) => Before != 0 && hours - (Left - 1) is >= -1 and < Lingers;
    }
}
