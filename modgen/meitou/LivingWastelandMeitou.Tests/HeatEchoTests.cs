using LivingWasteland.MeitouMod;
using Xunit;

public sealed class HeatEchoTests
{
    [Fact]
    public void The_echo_follows_lowered_heat_takeover_forgiveness_decay_and_loading()
    {
        var heat = new HeatMap();
        heat.AddCrime("Stack", "Holy Nation", 24);
        heat.AddCrime("Bad Teeth", "Holy Nation", 18);
        Assert.Equal(12, heat.For(null, "Holy Nation"));
        heat.AddCrime("Stack", "Holy Nation", -16);
        Assert.Equal(9, heat.For(null, "Holy Nation"));

        heat.AddCrime("Bad Teeth", "Shek Kingdom", 0);
        Assert.Equal(4, heat.For(null, "Holy Nation"));
        Assert.Equal(9, heat.For(null, "Shek Kingdom"));
        Assert.Equal(18, heat.For("Bad Teeth", "Holy Nation")); // local heat takes precedence
        heat.Forgive("Shek Kingdom", 5);
        heat.Fade(72, new HashSet<string> { "Stack" });
        Assert.Equal(4, heat.For(null, "Holy Nation"));
        Assert.Equal(3.25, heat.For(null, "Shek Kingdom"));

        using var save = new MemoryStream();
        using (var writer = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true)) heat.Write(writer);
        save.Position = 0;
        var loaded = new HeatMap();
        loaded.AddBlood("Heft", "United Cities", 40);
        using var reader = new BinaryReader(save);
        loaded.Read(reader);
        Assert.Equal(0, loaded.For(null, "United Cities"));
        Assert.Equal(4, loaded.For(null, "Holy Nation"));
        Assert.Equal(3.25, loaded.For(null, "Shek Kingdom"));
        Assert.Equal(heat.HashParts(), loaded.HashParts());
        loaded.Forgive("Shek Kingdom", 40);
        loaded.Fade(72, new HashSet<string>());
        Assert.Equal(0, loaded.For(null, "Shek Kingdom"));
        Assert.Equal(2, loaded.For(null, "Holy Nation"));
    }

    [Fact]
    public void Repeated_dialogue_heat_queries_allocate_no_memory()
    {
        var heat = new HeatMap();
        for (int i = 0; i < 100; i++) heat.AddCrime("Town " + i, "Shek Kingdom", 24);
        _ = heat.For(null, "Shek Kingdom");
        long start = GC.GetAllocatedBytesForCurrentThread();
        double sum = 0;
        for (int i = 0; i < 1000; i++) sum += heat.For(null, "Shek Kingdom");
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(12_000, sum);
        Assert.Equal(0, bytes);
    }

    // a player on Discord (2026-12-08): "fish isle send mercenaries after me"
    [Fact]
    public void Towns_of_mindless_and_feral_factions_keep_no_heat_even_from_an_older_save()
    {
        var h = new HeatMap();
        h.AddBlood("Fish Isle", "Fishmen", 30);
        h.AddCrime("Cannibal Village", "Cannibals", 30);
        h.AddCrime("Squin", "Shek Kingdom", 30);
        Assert.Equal(0, h.Here("Fish Isle"));
        Assert.Equal(0, h.Here("Cannibal Village"));
        Assert.Equal(30, h.Here("Squin"));

        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
        {
            w.Write(1); w.Write(2);
            w.Write("Fish Isle"); w.Write("Fishmen"); w.Write(30.0); w.Write(0.0);
            w.Write("Squin"); w.Write("Shek Kingdom"); w.Write(30.0); w.Write(0.0);
        }
        ms.Position = 0;
        var back = new HeatMap();
        using (var r = new BinaryReader(ms)) back.Read(r);
        Assert.Equal(0, back.Here("Fish Isle"));
        Assert.Equal(30, back.Here("Squin"));
        Assert.DoesNotContain(back.All(), x => x.Town == "Fish Isle");
    }

    // SWEEP.md F25: a save whose town heat an earlier build booked to the guild whose shop was robbed
    [Fact]
    public void Heat_booked_to_a_guild_goes_back_to_the_towns_law_after_a_load()
    {
        var before = new HeatMap();                                                     // the earlier build: nobody asked whose law it was
        before.AddCrime("Heft", "United Cities", 20);
        before.AddCrime("Heft", "Traders Guild", 4);
        before.AddCrime("Squin", "Shek Kingdom", 10);
        Assert.Equal(0, before.Settle("Heft", "United Cities"));
        var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true)) before.Write(w);
        ms.Position = 0;

        var after = new HeatMap { Law = (town, _) => town == "Heft" ? "United Cities" : "Dust Bandits" };      // Squin has fallen since
        using (var r = new BinaryReader(ms)) after.Read(r);
        bool canHold(string town, string who) => (town, who) is ("Heft", "United Cities") or ("Squin", "Shek Kingdom") or ("Squin", "Dust Bandits");
        Assert.Equal(["Heft"], after.Rebook(canHold));
        Assert.Equal(24, after.Here("Heft"));
        Assert.Contains(after.All(), t => t is { Town: "Squin", Faction: "Shek Kingdom" });
        Assert.Equal(0, after.For(null, "Traders Guild"));
        Assert.Equal(24 * HeatMap.Echo, after.For(null, "United Cities"), 6);
        Assert.Equal(12, after.Settle("Heft", "United Cities"));                         // the fine counts again
        Assert.Empty(after.Rebook(canHold));
    }
}
