using System.Collections;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Graves (roadmap 2.98), the engine side: each frame, every finished Stone Grave, Cairn or Memorial in the world snapshot gets its pieces
/// drawn around it (<c>ModContext.Meshes.DrawBuilding</c>, Meitou's "Moving meshes"). Display only: nothing reaches the simulation or the
/// save. Reached by reflection: the DLL is built against Meitou 0.17.3, which has neither the frame hook nor the mesh drawing; there the
/// graves stand as their centre rock alone.
/// </summary>
internal static class Graves
{
    readonly record struct Row(string Id, string Record, Vector3 Position, Quaternion Rotation, bool Complete);
    readonly record struct GraveEntry(string Id, string Record, string Tier, Vector3 Position, Quaternion Rotation);

    static GraveTable? table;
    static Dictionary<string, string> tierOf = new(StringComparer.Ordinal);       // grave record -> tier
    static readonly Dictionary<(string Tier, string? Role), List<GraveRules.Piece>> pieces = [];
    static Func<object, IEnumerable?>? buildings;
    static Func<object, int>? countOf;
    static Func<object, long>? readRevision;
    static Action<object, Dictionary<string, string>, List<GraveEntry>>? scanTyped;
    static Func<object, Row>? read;
    static Func<string, string, Matrix4x4, bool>? draw;
    static volatile bool broken;
    static readonly HashSet<string> failed = new(StringComparer.Ordinal);
    static object? lastBuildings;
    static long lastBuildingsRevision = long.MinValue;
    static int lastBuildingsCount = -1;
    static readonly List<GraveEntry> cachedGraves = [];
    static readonly Dictionary<string, string[]> drawKeys = new(StringComparer.Ordinal);

    /// <summary>The tier ("t1", "t2", "memorial") of a grave record, or null for any other building.</summary>
    internal static string? TierOf(string record) => tierOf.GetValueOrDefault(record);

    /// <summary>True when this build has graves to build (lw_codes.json "graves").</summary>
    internal static bool Buildable => Volatile.Read(ref tierOf).Count > 0;

    /// <summary>The grave's kind in a sentence.</summary>
    internal static string Kind(string tier) => tier switch { "t1" => "stone grave", "t2" => "cairn", _ => "memorial" };

    /// <summary>The role a grave's Memorial shows (by building id): set by the grave choice (task: the fallen it is for).</summary>
    internal static Func<string, string?> RoleOf = _ => null;

    /// <summary>Whether new graves may be placed: the "Build graves" setting (off by default). Graves already built always stay.</summary>
    internal static Func<bool> Allowed = () => LwMod.Settings.BuildGraves;

    internal const string OffMessage = "Graves are off: turn on \"Build graves\" in The Wasteland Remembers' settings";

    /// <summary>Why a building may not be placed: a grave while graves are off; null for anything else.</summary>
    internal static string? Refusal(string? record) => record is not null && TierOf(record) is not null && !Allowed() ? OffMessage : null;

    /// <summary>
    /// Refuses new graves while the setting is off (<c>ModContext.AddPlacementRule</c>, reached by reflection: Meitou 0.17.3 has none).
    /// Without it the graves stay buildable whatever the setting says, and the log says so.
    /// </summary>
    internal static bool RegisterPlacementRule(object context, Action<string> log)
    {
        try
        {
            var add = context.GetType().GetMethod("AddPlacementRule", BindingFlags.Public | BindingFlags.Instance);
            var ruleType = add?.GetParameters() is [var p] ? p.ParameterType : null;
            var refuseProp = ruleType?.GetProperty("Refuse");
            var askType = refuseProp?.PropertyType is { IsGenericType: true } f ? f.GenericTypeArguments[0] : null;
            var buildingProp = askType?.GetProperty("Building");
            var idProp = buildingProp?.PropertyType.GetProperty("Id");
            if (add is null || ruleType is null || refuseProp is null || askType is null || buildingProp is null || idProp is null)
            {
                log("graves: this Meitou has no placement rules; graves stay buildable whatever the setting says");
                return false;
            }
            var ask = Expression.Parameter(askType, "ask");
            var building = Expression.Property(ask, buildingProp);
            var id = Expression.Condition(Expression.Equal(building, Expression.Constant(null, buildingProp.PropertyType)),
                Expression.Constant(null, typeof(string)), Expression.Property(building, idProp));
            var refuse = Expression.Lambda(refuseProp.PropertyType,
                Expression.Call(typeof(Graves).GetMethod(nameof(Refusal), BindingFlags.NonPublic | BindingFlags.Static)!, id), ask).Compile();
            var rule = Activator.CreateInstance(ruleType)!;
            refuseProp.SetValue(rule, refuse);
            add.Invoke(context, [rule]);
            return true;
        }
        catch (Exception e)
        {
            log($"graves: placement rule not added ({e.GetBaseException().Message}); graves stay buildable");
            return false;
        }
    }

    /// <summary>Registers the frame hook when this Meitou has the frame and mesh drawing. Returns whether it did.</summary>
    internal static bool Register(object context, GraveTable codes, Action<string> log)
    {
        table = codes;
        tierOf = codes.Tiers.Where(t => t.Value is { Length: > 0 }).ToDictionary(t => t.Value, t => t.Key, StringComparer.Ordinal);
        lastBuildings = null;
        lastBuildingsRevision = long.MinValue;
        lastBuildingsCount = -1;
        cachedGraves.Clear();
        drawKeys.Clear();
        countOf = null;
        readRevision = null;
        scanTyped = null;
        try
        {
            var meshes = context.GetType().GetProperty("Meshes")?.GetValue(context);
            var drawBuilding = meshes?.GetType().GetMethod("DrawBuilding", [typeof(string), typeof(string), typeof(Matrix4x4), typeof(string)]);
            var add = context.GetType().GetMethods().FirstOrDefault(m => m.Name == "AddFrame" && m.GetParameters() is [var p] &&
                p.ParameterType.IsGenericType && p.ParameterType.GetGenericTypeDefinition() == typeof(Action<>) &&
                p.ParameterType.GenericTypeArguments[0].GetProperty("Snapshot") is not null);
            if (meshes is null || drawBuilding is null || add is null)
            {
                log("graves: this Meitou cannot draw meshes (0.27+ can); a grave shows its centre stone alone");
                return false;
            }
            var key = Expression.Parameter(typeof(string), "key");
            var record = Expression.Parameter(typeof(string), "record");
            var transform = Expression.Parameter(typeof(Matrix4x4), "transform");
            draw = Expression.Lambda<Func<string, string, Matrix4x4, bool>>(
                Expression.Call(Expression.Constant(meshes), drawBuilding, key, record, transform, Expression.Constant(null, typeof(string))),
                key, record, transform).Compile();

            var frameType = add.GetParameters()[0].ParameterType.GenericTypeArguments[0];
            var snapshotProp = frameType.GetProperty("Snapshot")!;
            var listProp = snapshotProp.PropertyType.GetProperty("Buildings")
                ?? throw new MissingMemberException("WorldSnapshot.Buildings");
            var element = listProp.PropertyType.GetInterfaces().Append(listProp.PropertyType)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GenericTypeArguments[0]
                ?? throw new MissingMemberException("WorldSnapshot.Buildings' element");

            var any = Expression.Parameter(typeof(object), "frame");
            var snapExpr = Expression.Property(Expression.Convert(any, frameType), snapshotProp);
            buildings = Expression.Lambda<Func<object, IEnumerable?>>(Expression.TypeAs(
                Expression.Property(snapExpr, listProp), typeof(IEnumerable)), any).Compile();
            if (snapshotProp.PropertyType.GetProperty("BuildingsRevision") is { PropertyType: var rt } revProp && rt == typeof(long))
                readRevision = Expression.Lambda<Func<object, long>>(Expression.Property(snapExpr, revProp), any).Compile();

            var readOnlyListType = typeof(IReadOnlyList<>).MakeGenericType(element);
            if (readOnlyListType.IsAssignableFrom(listProp.PropertyType))
            {
                var countProp = typeof(IReadOnlyCollection<>).MakeGenericType(element).GetProperty("Count")!;
                var indexerProp = readOnlyListType.GetProperty("Item")!;
                var listObj = Expression.Parameter(typeof(object), "list");
                var typedList = Expression.Variable(readOnlyListType, "typedList");
                var tiers = Expression.Parameter(typeof(Dictionary<string, string>), "tiers");
                var target = Expression.Parameter(typeof(List<GraveEntry>), "target");
                var idx = Expression.Variable(typeof(int), "i");
                var count = Expression.Variable(typeof(int), "n");
                var item = Expression.Variable(element, "item");
                var exit = Expression.Label("exit");
                var addHelper = typeof(Graves).GetMethod(nameof(TryAddGrave), BindingFlags.NonPublic | BindingFlags.Static)!;

                countOf = Expression.Lambda<Func<object, int>>(
                    Expression.Property(Expression.Convert(listObj, readOnlyListType), countProp), listObj).Compile();
                // Index over IReadOnlyList<T> directly so BuildingSnapshot structs are not boxed every frame.
                // Skip null entries like the untyped scan does, rather than throwing and tripping broken for the session.
                var visit = new List<Expression>
                {
                    Expression.IfThen(
                        Expression.Property(item, "Complete"),
                        Expression.Call(addHelper,
                            Expression.Property(item, "Id"),
                            Expression.Property(item, "Record"),
                            Expression.Property(item, "Position"),
                            Expression.Property(item, "Rotation"),
                            tiers,
                            target)),
                };
                var step = new List<Expression>
                {
                    Expression.IfThen(Expression.GreaterThanOrEqual(idx, count), Expression.Break(exit)),
                    Expression.Assign(item, Expression.Property(typedList, indexerProp, idx)),
                };
                if (!element.IsValueType || Nullable.GetUnderlyingType(element) is not null)
                    step.Add(Expression.IfThen(Expression.NotEqual(item, Expression.Constant(null, element)), Expression.Block(visit)));
                else
                    step.AddRange(visit);
                step.Add(Expression.PostIncrementAssign(idx));
                var loopBody = Expression.Block(
                    [typedList, idx, count, item],
                    Expression.Assign(typedList, Expression.Convert(listObj, readOnlyListType)),
                    Expression.Assign(count, Expression.Property(typedList, countProp)),
                    Expression.Assign(idx, Expression.Constant(0)),
                    Expression.Loop(Expression.Block(step), exit));
                scanTyped = Expression.Lambda<Action<object, Dictionary<string, string>, List<GraveEntry>>>(loopBody, listObj, tiers, target).Compile();
            }

            var b = Expression.Parameter(typeof(object), "b");
            var typed = Expression.Convert(b, element);
            read = Expression.Lambda<Func<object, Row>>(Expression.New(typeof(Row).GetConstructors().Single(),
                Expression.Property(typed, "Id"), Expression.Property(typed, "Record"), Expression.Property(typed, "Position"),
                Expression.Property(typed, "Rotation"), Expression.Property(typed, "Complete")), b).Compile();

            var frame = Expression.Parameter(frameType, "frame");
            var body = Expression.Call(typeof(Graves).GetMethod(nameof(Frame), BindingFlags.NonPublic | BindingFlags.Static)!,
                Expression.Convert(frame, typeof(object)));
            add.Invoke(context, [Expression.Lambda(add.GetParameters()[0].ParameterType, body, frame).Compile()]);
            log($"graves: drawn around {tierOf.Count} grave kinds ({codes.Pieces.Count} pieces)");
            return true;
        }
        catch (Exception e)
        {
            log($"graves: not drawn ({e.GetBaseException().Message}); a grave shows its centre stone alone");
            return false;
        }
    }

    static void TryAddGrave(string id, string record, Vector3 position, Quaternion rotation, Dictionary<string, string> tiers, List<GraveEntry> target)
    {
        if (tiers.TryGetValue(record, out var tier))
            target.Add(new GraveEntry(id, record, tier, position, rotation));
    }

    static string[] KeysFor(string id, int count)
    {
        if (!drawKeys.TryGetValue(id, out var keys) || keys.Length < count)
        {
            if (drawKeys.Count > 512) drawKeys.Clear();
            keys = new string[count];
            for (int i = 0; i < count; i++) keys[i] = $"grave/{id}/{i}";
            drawKeys[id] = keys;
        }
        return keys;
    }

    static void Frame(object frame)
    {
        if (broken || table is null || buildings is null || read is null || draw is null) return;
        try
        {
            if (buildings(frame) is not { } list) return;
            long rev = readRevision is not null ? readRevision(frame) : long.MinValue;
            int cnt = countOf is not null ? countOf(list) : -1;
            if (!ReferenceEquals(list, lastBuildings) ||
                (readRevision is not null && rev != lastBuildingsRevision) ||
                (countOf is not null && cnt != lastBuildingsCount))
            {
                lastBuildings = list;
                lastBuildingsRevision = rev;
                lastBuildingsCount = cnt;
                cachedGraves.Clear();
                if (scanTyped is not null)
                    scanTyped(list, tierOf, cachedGraves);
                else
                {
                    foreach (var item in list)
                    {
                        if (item is null) continue;
                        var row = read(item);
                        if (row.Complete) TryAddGrave(row.Id, row.Record, row.Position, row.Rotation, tierOf, cachedGraves);
                    }
                }
            }
            if (cachedGraves.Count == 0) return;
            for (int g = 0; g < cachedGraves.Count; g++)
            {
                var grave = cachedGraves[g];
                var role = grave.Tier == "memorial" ? RoleOf(grave.Id) : null;
                if (!pieces.TryGetValue((grave.Tier, role), out var set))
                {
                    var missing = new List<string>();
                    pieces[(grave.Tier, role)] = set = GraveRules.Pieces(grave.Tier, role, table.Layout, table.Pieces, missing);
                    if (missing.Count > 0) LwMod.Log($"graves: no record for {string.Join(", ", missing.Distinct())}");
                }
                var keys = KeysFor(grave.Id, set.Count);
                for (int i = 0; i < set.Count; i++)
                {
                    if (!draw(keys[i], set[i].Record, GraveRules.World(set[i].Local, grave.Position, grave.Rotation)) && failed.Add(set[i].Record))
                        LwMod.Log($"graves: Meitou has no building {set[i].Record} to draw");
                }
            }
        }
        catch (Exception e)
        {
            broken = true;          // a frame hook that throws every frame would flood the log: stop and say why once
            LwMod.Log($"graves: drawing stopped ({e.GetBaseException().Message})");
        }
    }
}
