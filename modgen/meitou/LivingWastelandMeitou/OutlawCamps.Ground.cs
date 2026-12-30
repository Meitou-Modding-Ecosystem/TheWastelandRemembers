// Trampled ground at outlaw camps (roadmap 2.144; the user, 2026-12-22). A camp's ground is bare dirt with the grass thinned, and stays so for
// three days after the camp has moved on, so an old camp can be found. Drawn with Meitou's map patches (0.27+, reached by reflection: the DLL is
// built against 0.17.3); older versions show nothing.
//
// Meitou keeps patches in the save, even when the mod is gone, so only spots within 3 km of the squad have one (a handful), and turning the
// setting off takes every one back. Nothing changes within sight: the same distance a camp needs to move. The spots themselves are in our own
// variables. What is painted, and why trees and roads aren't touched: GroundRules.cs.
using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    const string GroundPrefix = "LivingWastelandMeitou/camp ";
    static string HereKey(int outlaw) => "@ground here " + outlaw;
    static string BeforeKey(int outlaw) => "@ground before " + outlaw;
    static string LeftKey(int outlaw) => "@ground left " + outlaw;

    static readonly MapPaint? paint = MapPaint.Find();
    internal static bool GroundAvailable => paint is not null;

    /// <summary>Tests stand in for the game's files: a pixel of the ground paint, by column and row.</summary>
    internal Func<int, int, uint?>? GroundUnder;
    readonly GroundTiles tiles = new();
    bool groundOff;

    /// <summary>One look at the camps' ground (every ten seconds). <paramref name="arriving"/>: a spot the squad is about to be put down at.</summary>
    internal void TreadGround(World world, List<(float X, float Z)> players, (float X, float Z)? arriving = null)
    {
        if (paint is null || groundOff) return;
        try
        {
            var painted = paint.Ids(world).Where(id => id.StartsWith(GroundPrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
            if (!LwMod.Settings.OutlawCamps || !LwMod.Settings.OutlawCampGround)
            {
                foreach (string id in painted) paint.Remove(world, id);
                if (painted.Count > 0) LwMod.Log($"camp ground: off, {painted.Count} spots given back");
                return;
            }
            if (LwState.RegisteredIn(world)?.Core is not { } core) return;

            var bare = new Dictionary<string, (int Spot, string Who)>(StringComparer.Ordinal);
            foreach (var o in outlaws)
            {
                if (o.Cave) continue;
                var was = new GroundRules.Ground(core.Get(HereKey(o.Index)), core.Get(BeforeKey(o.Index)), core.Get(LeftKey(o.Index)));
                var now = was.At(book.Get(o.Index) is { } camp ? GroundRules.Pack(camp.X, camp.Z) : 0, world.GameHours);
                if (now != was)
                {
                    core.Set(HereKey(o.Index), now.Here);
                    core.Set(BeforeKey(o.Index), now.Before);
                    core.Set(LeftKey(o.Index), now.Left);
                }
                if (now.Here != 0) bare[GroundPrefix + now.Here] = (now.Here, $"{o.Name}'s camp");
                if (now.StillBare(world.GameHours)) bare.TryAdd(GroundPrefix + now.Before, (now.Before, $"{o.Name}'s old camp"));
            }

            foreach (string id in painted)
            {
                if (!int.TryParse(id.AsSpan(GroundPrefix.Length), out int spot)) continue;
                var at = GroundRules.Middle(spot);
                if (players.Count == 0 || !CampRules.MayMove(at, at, players) || bare.ContainsKey(id) && Distance(at, players) < GroundRules.Drop) continue;
                paint.Remove(world, id);
                if (!bare.ContainsKey(id)) LwMod.Log($"camp ground: grown over at {at.X:0} {at.Z:0}");
            }

            foreach (var (id, (spot, who)) in bare)
            {
                if (painted.Contains(id)) continue;
                var at = GroundRules.Middle(spot);
                bool here = arriving is { } to && Distance(at, [to]) < 100;
                if (!here && (players.Count == 0 || Distance(at, players) > GroundRules.Show || !CampRules.MayMove(at, at, players))) continue;
                if (GroundUnder is null && !tiles.Ready(spot, wait: here)) continue;             // read by the next look
                if (GroundRules.Patch(spot, (c, r) => paint.Painted(world, c, r) ?? (GroundUnder ?? tiles.Pixel)(c, r)) is not { } patch)
                {
                    LwMod.Log($"camp ground: the game's ground paint can't be read ({tiles.Problem}); camps leave no mark");
                    groundOff = true;
                    return;
                }
                paint.Set(world, id, patch.Column, patch.Row, GroundRules.Side, patch.Pixels, patch.Applies);
                LwMod.Log($"camp ground: bare at {who}, {at.X:0} {at.Z:0}");
            }
        }
        catch (Exception e)
        {
            groundOff = true;
            LwMod.Log($"camp ground: off after an error: {Trouble.Of(e)}");
        }
    }

    static float Distance((float X, float Z) at, List<(float X, float Z)> players)
    {
        var near = Pursuit.Nearest(players, at.X, at.Z);
        return MathF.Sqrt((near.X - at.X) * (near.X - at.X) + (near.Z - at.Z) * (near.Z - at.Z));
    }

    /// <summary>
    /// The game's ground paint files (64 tiles of 1024 pixels a side). Unpacking one takes a moment, so it is asked for at one look and used at
    /// the next, off the game's thread; the wait then is over long before, and it falls on the same tick whatever the machine.
    /// </summary>
    sealed class GroundTiles
    {
        const int TileSide = 1024, Kept = 4;
        readonly Lazy<Func<int, int, byte[]>?> read = new(Reader);
        readonly Dictionary<(int, int), Task<byte[]?>> tiles = [];
        volatile string? problem;
        internal string Problem => problem ?? "no game folder or no reader";

        internal bool Ready(int spot, bool wait)
        {
            var (column, row) = GroundRules.Unpack(spot);
            bool asked = true;
            foreach (int c in (int[])[column - GroundRules.Reach, column + GroundRules.Reach])
                foreach (int r in (int[])[row - GroundRules.Reach, row + GroundRules.Reach])
                {
                    var tile = (c / TileSide, r / TileSide);
                    if (tiles.ContainsKey(tile)) continue;
                    asked = false;
                    if (tiles.Count >= Kept + 4) tiles.Clear();
                    tiles[tile] = Task.Run(() => { try { return read.Value?.Invoke(tile.Item1, tile.Item2); } catch (Exception e) { problem = e.GetBaseException().Message; return null; } });
                }
            return asked || wait;
        }

        internal uint? Pixel(int column, int row)
        {
            if (!tiles.TryGetValue((column / TileSide, row / TileSide), out var tile) || tile.GetAwaiter().GetResult() is not { } rgba) return null;
            int at = (row % TileSide * TileSide + column % TileSide) * 4;
            return at + 4 > rgba.Length ? null : BitConverter.ToUInt32(rgba, at);
        }

        // FoliageOverlay.ReadTile(GameInstall.Locate(), a zone of the tile): Meitou's own reading, so a map mod's tiles count too
        static Func<int, int, byte[]>? Reader()
        {
            var tile = Known("Meitou.Data.World.FoliageOverlay")?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "ReadTile" && m.GetParameters().Length == 2 && m.ReturnType == typeof(byte[]));
            var locate = tile?.GetParameters()[0].ParameterType.GetMethod("Locate", Type.EmptyTypes);
            var zone = tile?.GetParameters()[1].ParameterType.GetConstructor([typeof(int), typeof(int)]);
            if (locate is null || tile is null || zone is null || locate.Invoke(null, null) is not { } install) return null;
            const int zones = TileSide / 128;
            return (x, z) => (byte[])tile.Invoke(null, [install, zone.Invoke([x * zones, z * zones])])!;
        }
    }

    static Type? Known(string name) => AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name?.StartsWith("Meitou", StringComparison.Ordinal) == true)
        .Select(a => a.GetType(name)).FirstOrDefault(t => t is not null);

    /// <summary>Meitou's paint patches, for a DLL built before there were any.</summary>
    sealed class MapPaint
    {
        delegate SimCommand Make(string id, int column, int row, int side, uint[] pixels, bool[] applies);

        Make set = null!;
        Func<string, SimCommand> remove = null!;
        Func<World, IEnumerable> all = null!;
        Func<object, string> idOf = null!;
        Func<World, int, int, uint?> painted = null!;

        internal static MapPaint? Find()
        {
            try
            {
                if (Known("Meitou.Data.World.MapPatch") is not { } patch || Known("Meitou.Data.World.MapKind") is not { } kind ||
                    typeof(World).GetProperty("Maps") is not { } maps || maps.PropertyType.GetProperty("Patches") is not { } patches ||
                    patches.PropertyType.GetProperty("Paint") is not { } paints || paints.PropertyType.GetProperty("All") is not { } list ||
                    paints.PropertyType.GetMethod("TryGet", [typeof(int), typeof(int), typeof(uint).MakeByRefType()]) is not { } tryGet ||
                    maps.PropertyType.Assembly.GetTypes().Where(t => t.Name is "SetMapPatch" or "RemoveMapPatch").ToDictionary(t => t.Name) is not { Count: 2 } commands)
                    return null;
                var build = patch.GetConstructor([kind, typeof(string), typeof(int), typeof(int), typeof(int), typeof(int), typeof(ReadOnlySpan<uint>), typeof(ReadOnlySpan<bool>), typeof(string)]);
                var setNew = commands["SetMapPatch"].GetConstructor([patch]);
                var removeNew = commands["RemoveMapPatch"].GetConstructor([kind, typeof(string)]);
                if (build is null || setNew is null || removeNew is null) return null;

                var paintKind = Expression.Constant(Enum.Parse(kind, "Paint"), kind);
                ParameterExpression id = Expression.Parameter(typeof(string)), column = Expression.Parameter(typeof(int)), row = Expression.Parameter(typeof(int)),
                    side = Expression.Parameter(typeof(int)), pixels = Expression.Parameter(typeof(uint[])), applies = Expression.Parameter(typeof(bool[])),
                    world = Expression.Parameter(typeof(World)), one = Expression.Parameter(typeof(object)), value = Expression.Variable(typeof(uint));
                var ground = Expression.Property(Expression.Property(Expression.Property(world, maps), patches), paints);
                return new MapPaint
                {
                    set = Expression.Lambda<Make>(Expression.Convert(Expression.New(setNew, Expression.New(build, paintKind, id, column, row, side, side,
                        Expression.Convert(pixels, typeof(ReadOnlySpan<uint>)), Expression.Convert(applies, typeof(ReadOnlySpan<bool>)),
                        Expression.Constant(null, typeof(string)))), typeof(SimCommand)), id, column, row, side, pixels, applies).Compile(),
                    remove = Expression.Lambda<Func<string, SimCommand>>(Expression.Convert(Expression.New(removeNew, paintKind, id), typeof(SimCommand)), id).Compile(),
                    all = Expression.Lambda<Func<World, IEnumerable>>(Expression.Convert(Expression.Property(ground, list), typeof(IEnumerable)), world).Compile(),
                    idOf = Expression.Lambda<Func<object, string>>(Expression.Property(Expression.Convert(one, patch), "Id"), one).Compile(),
                    painted = Expression.Lambda<Func<World, int, int, uint?>>(Expression.Block([value], Expression.Condition(Expression.Call(ground, tryGet, column, row, value),
                        Expression.Convert(value, typeof(uint?)), Expression.Constant(null, typeof(uint?)))), world, column, row).Compile(),
                };
            }
            catch (Exception e)
            {
                LwMod.Log($"camp ground: this Meitou can't be asked to paint ({e.GetBaseException().Message})");
                return null;
            }
        }

        internal List<string> Ids(World world) => [.. all(world).Cast<object>().Select(idOf)];
        internal uint? Painted(World world, int column, int row) => painted(world, column, row);
        internal void Set(World world, string id, int column, int row, int side, uint[] pixels, bool[] applies) =>
            world.Commands.Enqueue(set(id, column, row, side, pixels, applies) with { Tick = world.Tick });
        internal void Remove(World world, string id) => world.Commands.Enqueue(remove(id) with { Tick = world.Tick });
    }
}
