using System.Linq.Expressions;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;

public class LwCoreSpanLookupTests
{
    delegate int SpanReader(LwCore core, ReadOnlySpan<char> key);

    static SpanReader Bind()
    {
        var method = typeof(LwCore).GetMethod("GetSpan", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotNull(method);
        var core = Expression.Parameter(typeof(LwCore), "core");
        var key = Expression.Parameter(typeof(ReadOnlySpan<char>), "key");
        return Expression.Lambda<SpanReader>(Expression.Call(core, method, key), core, key).Compile();
    }

    [Fact]
    public void GetSpan_reads_values_then_initial_and_missing_without_mutating_state()
    {
        var read = Bind();
        var core = new LwCore(new Dictionary<string, int> { ["initial only"] = 5, ["both"] = 1 });
        core.Set("both", 9);
        core.Set("@escort 42", 13);
        core.Set("unicode キー", -7);

        foreach (string key in new[] { "initial only", "both", "@escort 42", "unicode キー", "never set", "" })
            Assert.Equal(core.Get(key), read(core, key.AsSpan()));

        core.Set("initial only", 22);
        Assert.Equal(22, read(core, "initial only".AsSpan()));

        using var beforeStream = new MemoryStream();
        using (var w = new BinaryWriter(beforeStream, System.Text.Encoding.UTF8, leaveOpen: true)) core.Write(w);
        for (int i = 0; i < 50; i++) _ = read(core, "both".AsSpan());
        using var afterStream = new MemoryStream();
        using (var w = new BinaryWriter(afterStream, System.Text.Encoding.UTF8, leaveOpen: true)) core.Write(w);
        Assert.Equal(beforeStream.ToArray(), afterStream.ToArray());
    }

    [Fact]
    public void GetSpan_allocates_nothing_in_steady_state()
    {
        var read = Bind();
        var core = new LwCore();
        core.Set("@escort 42", 99);

        for (int i = 0; i < 500; i++) _ = read(core, "@escort 42".AsSpan());
        Span<char> key = stackalloc char[16];
        "@escort 42".AsSpan().CopyTo(key);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int sum = 0;
        for (int i = 0; i < 20_000; i++) sum += read(core, key[..10]);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(20_000 * 99, sum);
        Assert.InRange(allocated, 0, 19_999);      // under a byte a call: the runtime allocates a little of its own when it recompiles the loop
    }
}
