using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

public sealed class HudWatchFakeButton
{
    public string Id { get; set; } = "";
    public bool Faulted { get; set; }
}

public sealed class HudWatchFakeHost
{
    public List<HudWatchFakeButton> _navButtons = new();
}

public sealed class HudWatchFakeApi
{
    public readonly List<Action<HudWatchFakeHost>> Pending = new();
}

/// <summary>Hot-path hook minors: Sleep compiled delegate guarded like Invoke, live dock InSight, cross-world marker cache clearing.</summary>
[Collection("settings")]
public sealed class HooksRegressionWorldTests
{
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [SkippableFact]
    public void Sleep_Is_catches_a_throwing_compiled_delegate_like_baseline_Invoke()
    {
        var asleepField = typeof(Sleep).GetField("asleep", StaticAny);
        Skip.If(asleepField?.GetValue(null) is null, "this Meitou has no CarrySystem.Asleep");

        using var world = W.World();
        var who = W.Spawn(world, "Sleeper", W.Player, new System.Numerics.Vector3(10, 150, 10));
        var fnField = typeof(Sleep).GetField("asleepFn", StaticAny)!;
        Assert.NotNull(fnField);
        var old = fnField.GetValue(null);
        try
        {
            fnField.SetValue(null, (Func<CharacterTable, int, bool>)((_, _) => throw new InvalidOperationException("boom")));
            Assert.False(Sleep.Is(world, who));

            fnField.SetValue(null, (Func<CharacterTable, int, bool>)((_, _) => throw new NullReferenceException("boom")));
            Assert.False(Sleep.Is(world, who));

            fnField.SetValue(null, (Func<CharacterTable, int, bool>)((_, _) => true));
            Assert.True(Sleep.Is(world, who));
            fnField.SetValue(null, (Func<CharacterTable, int, bool>)((_, _) => false));
            Assert.False(Sleep.Is(world, who));

            // Null compiled delegate falls back to MethodInfo.Invoke without throwing.
            fnField.SetValue(null, null);
            _ = Sleep.Is(world, who);
        }
        finally
        {
            try { fnField.SetValue(null, old); }
            catch (FieldAccessException) { /* pre-fix readonly field could not be replaced in the first place */ }
        }
    }

    [Fact]
    public void NativeHudButton_Watch_reflects_dock_faults_and_insertions_immediately()
    {
        var watchMethod = typeof(NativeHudButton).GetMethod("Watch", StaticAny);
        Assert.NotNull(watchMethod);

        var api = new HudWatchFakeApi();
        var host = new HudWatchFakeHost();
        host._navButtons.Add(new HudWatchFakeButton { Id = "other0" });
        host._navButtons.Add(new HudWatchFakeButton { Id = "other1" });
        host._navButtons.Add(new HudWatchFakeButton { Id = "twr" });

        var watch = Assert.IsType<Func<bool>>(watchMethod.Invoke(null, [api, "twr", 2]));
        Assert.False(watch());                          // no host committed yet
        foreach (var commit in api.Pending) commit(host);
        Assert.False(watch());                          // twr is 3rd (place 2), MaxRows = 2

        // A dock button ahead of ours faults: DrawButtons removes it from Count immediately without a Pending commit.
        host._navButtons[0].Faulted = true;
        Assert.True(watch(), "InSight must not lag 500 ms behind a dock button faulting");

        // New button(s) pushed in ahead of ours without a fresh commit callback must be seen at once too.
        host._navButtons[0].Faulted = false;
        host._navButtons.Insert(0, new HudWatchFakeButton { Id = "other2" });
        Assert.False(watch(), "InSight must not return a stale in-sight answer after dock membership changes");
    }

    [Fact]
    public void Map_marker_cache_reuses_unchanged_builds_and_is_cleared_on_world_switch()
    {
        var reg = new FakeRegistration();
        NightlyHooks.RegisterUi(reg, _ => { });
        Assert.NotNull(reg.Markers);

        var prevMarks = NightlyHooks.Marks;
        var prevHeat = NightlyHooks.MapHeat;
        var prevAsks = NightlyHooks.CurrentAsks;
        bool prevMap = LwMod.Settings.MapMarks, prevJobs = LwMod.Settings.JobMarks;
        var invalidate = typeof(NightlyHooks).GetMethod("InvalidateMarkerCache", StaticAny);
        try
        {
            invalidate?.Invoke(null, null);
            var list1 = new List<MapMark> { new(MarkKind.Rival, 10, 20, "Hollin One-Arm", "Rival", 0) };
            var news = new NewsSystem(W.Data([]));
            using var w1 = W.World();
            using var w2 = W.World();

            // Publish in world 1, then cache markers for list1.
            news.SlowWorld(w1);
            LwMod.Settings.MapMarks = true;
            LwMod.Settings.JobMarks = false;
            NightlyHooks.Marks = list1;
            var ctx = new FakeMapContext(0);
            var first = Assert.IsType<FakeMarker[]>(reg.Markers!(ctx));
            Assert.Single(first);
            Assert.Equal("Hollin One-Arm", first[0].Label);
            Assert.Same(first, Assert.IsType<FakeMarker[]>(reg.Markers!(ctx)));

            for (int i = 0; i < 100; i++) GC.KeepAlive(reg.Markers!(ctx));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) GC.KeepAlive(reg.Markers!(ctx));
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

            // Switch worlds on the same NewsSystem: previous world's marker cache must be dropped immediately,
            // not kept alive until another map draw and not reused if the same source reference is published again.
            news.SlowWorld(w2);
            Assert.Empty(NightlyHooks.Marks);

            // Re-publish list1 before any intermediate marker query can evict the previous world's cache entry.
            NightlyHooks.Marks = list1;
            var afterSwitch = Assert.IsType<FakeMarker[]>(reg.Markers!(ctx));
            Assert.NotSame(first, afterSwitch);
            Assert.NotSame(first[0], afterSwitch[0]);
            Assert.Equal("Hollin One-Arm", Assert.Single(afterSwitch).Label);
        }
        finally
        {
            invalidate?.Invoke(null, null);
            NightlyHooks.Marks = prevMarks;
            NightlyHooks.MapHeat = prevHeat;
            NightlyHooks.CurrentAsks = prevAsks;
            (LwMod.Settings.MapMarks, LwMod.Settings.JobMarks) = (prevMap, prevJobs);
        }
    }
}
