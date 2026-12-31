using System.Numerics;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;

public sealed class GraveScanItem
{
    public string Id { get; set; } = "";
    public string Record { get; set; } = "";
    public Vector3 Position { get; set; } = new(100, 150, 200);
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public bool Complete { get; set; }
}

public readonly record struct GraveScanValueItem(string Id, string Record, Vector3 Position, Quaternion Rotation, bool Complete);

public sealed class GraveScanFakeSnapshot<T>
{
    public IReadOnlyList<T> Buildings { get; set; } = [];
    public long BuildingsRevision { get; set; }
}

public sealed class GraveScanFakeFrame<T>
{
    public GraveScanFakeSnapshot<T> Snapshot { get; set; } = new();
}

public sealed class GraveScanFakeMeshes
{
    public List<string> Drawn { get; } = [];
    public bool DrawBuilding(string key, string record, Matrix4x4 transform, string? owner)
    {
        Drawn.Add(key + "|" + record);
        return true;
    }
}

public sealed class GraveScanFakeContext<T>
{
    public GraveScanFakeMeshes Meshes { get; } = new();
    public Action<GraveScanFakeFrame<T>>? FrameAction;
    public void AddFrame(Action<GraveScanFakeFrame<T>> action) => FrameAction = action;
}

/// <summary>Graves.scanTyped must skip null entries just like the untyped baseline loop instead of setting broken permanently.</summary>
[Collection("settings")]
public sealed class GravesScanWorldTests
{
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static readonly string[] StateFields =
    [
        "table", "tierOf", "buildings", "countOf", "readRevision", "scanTyped", "read", "draw",
        "broken", "lastBuildings", "lastBuildingsRevision", "lastBuildingsCount",
    ];

    static IDisposable SnapshotGravesState()
    {
        var fields = StateFields.Select(n => typeof(Graves).GetField(n, StaticAny)).ToArray();
        var values = fields.Select(f => f?.GetValue(null)).ToArray();
        return new Restore(() =>
        {
            for (int i = 0; i < fields.Length; i++) fields[i]?.SetValue(null, values[i]);
            if (typeof(Graves).GetField("cachedGraves", StaticAny)?.GetValue(null) is System.Collections.IList list) list.Clear();
            if (typeof(Graves).GetField("drawKeys", StaticAny)?.GetValue(null) is System.Collections.IDictionary keys) keys.Clear();
        });
    }

    sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    [Fact]
    public void Typed_scan_skips_null_entries_on_every_pass_and_keeps_drawing_valid_graves()
    {
        using var guard = SnapshotGravesState();
        typeof(Graves).GetField("broken", StaticAny)!.SetValue(null, false);
        var ctx = new GraveScanFakeContext<GraveScanItem>();
        Assert.True(Graves.Register(ctx, GraveWorldTests.Table, _ => { }));
        Assert.NotNull(ctx.FrameAction);

        var frame = new GraveScanFakeFrame<GraveScanItem>();
        List<string> RunOnce(List<GraveScanItem> items, long revision)
        {
            frame.Snapshot.Buildings = items;
            frame.Snapshot.BuildingsRevision = revision;
            ctx.Meshes.Drawn.Clear();
            ctx.FrameAction!(frame);
            Assert.False((bool)typeof(Graves).GetField("broken", StaticAny)!.GetValue(null)!,
                "a null entry in the snapshot must not permanently trip Graves.broken");
            Assert.NotNull(typeof(Graves).GetField("scanTyped", StaticAny)!.GetValue(null));
            return ctx.Meshes.Drawn.ToList();
        }

        static GraveScanItem Item(string id) => new() { Id = id, Record = "grave-cairn", Complete = true };
        static GraveScanItem Other(string id, bool complete, string record) => new() { Id = id, Record = record, Complete = complete };

        // Baseline expectation: only complete graves with known tier records are drawn; nulls and unfinished/other buildings are ignored.
        var clean = new List<GraveScanItem> { Item("g1"), Other("house1", true, "house"), Other("unfinished", false, "grave-cairn"), Item("g2") };
        var expected = RunOnce(clean, 1);
        Assert.Equal(new[] { "grave/g1/0|piece-boulder", "grave/g2/0|piece-boulder" }, expected);

        // Mixed with null entries across multiple changed-list / changed-revision passes.
        for (int pass = 2; pass <= 5; pass++)
        {
            var mixed = new List<GraveScanItem>
            {
                null!, Item("g1"), Other("house1", true, "house"), null!,
                Other("unfinished", false, "grave-cairn"), Item("g2"), null!, null!,
            };
            if (pass % 2 == 1) mixed.Reverse();
            var drawn = RunOnce(mixed, pass);
            Assert.Equal(2, drawn.Count);
            Assert.Equal(expected.OrderBy(x => x, StringComparer.Ordinal), drawn.OrderBy(x => x, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void Typed_scan_for_struct_elements_still_compiles_and_draws()
    {
        using var guard = SnapshotGravesState();
        typeof(Graves).GetField("broken", StaticAny)!.SetValue(null, false);
        var ctx = new GraveScanFakeContext<GraveScanValueItem>();
        Assert.True(Graves.Register(ctx, GraveWorldTests.Table, _ => { }));
        Assert.NotNull(ctx.FrameAction);

        ctx.FrameAction!(new GraveScanFakeFrame<GraveScanValueItem>
        {
            Snapshot =
            {
                Buildings =
                [
                    new GraveScanValueItem("c1", "grave-cairn", new Vector3(1, 2, 3), Quaternion.Identity, true),
                    new GraveScanValueItem("inc", "grave-cairn", new Vector3(4, 5, 6), Quaternion.Identity, false),
                ],
                BuildingsRevision = 1,
            },
        });

        Assert.False((bool)typeof(Graves).GetField("broken", StaticAny)!.GetValue(null)!);
        Assert.Equal(new[] { "grave/c1/0|piece-boulder" }, ctx.Meshes.Drawn);
    }
}
