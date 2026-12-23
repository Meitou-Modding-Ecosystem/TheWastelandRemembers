using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

[Collection("settings")]
public sealed class ImportMemoryWorldTests
{
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_import_restores_squad_history_only_when_enabled(bool keep)
    {
        if (typeof(World).GetProperty("Start") is not { } start) throw new SkipException("can't run here: typeof(World).GetProperty('Start') is not { } start");
        string folder = Path.Combine(Path.GetTempPath(), $"twr-import-{Guid.NewGuid():N}");
        var modData = Directory.CreateDirectory(Path.Combine(folder, "meitou-mods"));
        bool prior = LwMod.Settings.KeepImportMemory;
        try
        {
            LwMod.Settings.KeepImportMemory = keep;
            var old = new LwDeedsSystem([], null);
            old.Deeds.Record.Note("Leaf crossed the Border Zone.", 45, "The Hub");
            old.Deeds.Record.Kill("Leaf", "Dust Bandits", false, "Dust King");
            old.Deeds.Heat.AddCrime("Squin", "Shek Kingdom", 20, "");
            using var entry = new MemoryStream();
            old.Write(entry);
            byte[] keepsakes = SteamSaveSamples.For(nameof(KeepsakeBook));
            using (var writer = new BinaryWriter(File.Create(Path.Combine(modData.FullName, "LivingWastelandMeitou.dat"))))
            {
                writer.Write(0x444D544Du); // MTMD
                writer.Write(1);
                writer.Write(2);
                writer.Write("lw-deeds");
                writer.Write((int)entry.Length);
                writer.Write(entry.ToArray());
                writer.Write("lw-keepsakes");
                writer.Write(keepsakes.Length);
                writer.Write(keepsakes);
            }

            var current = new LwDeedsSystem([], null);
            var book = new KeepsakeBook(null);
            using var world = W.World(current, book);
            var startType = start.PropertyType;
            var kindType = startType.GetProperty("Kind")!.PropertyType;
            start.SetValue(world, Activator.CreateInstance(startType, Enum.Parse(kindType, "Load"), folder));
            WorldReady.Ready(world, true);
            Assert.Empty(current.Deeds.Record.History);

            start.SetValue(world, Activator.CreateInstance(startType, Enum.Parse(kindType, "Import"), folder));
            WorldReady.Ready(world, true);
            if (!keep)
            {
                Assert.Empty(current.Deeds.Record.History);
                return;
            }
            Assert.Contains(current.Deeds.Record.History, h => h.Text == "Leaf crossed the Border Zone.");
            Assert.Equal(1, current.Deeds.Record.Members["Leaf"].Kills);
            Assert.False(current.Deeds.Record.KilledNamed("Dust King"));
            Assert.Equal(0, current.Deeds.Heat.Here("Squin"));
            using var restored = new MemoryStream();
            book.Write(restored);
            Assert.Equal(keepsakes, restored.ToArray());
            WorldReady.Ready(world, true);
            Assert.Single(current.Deeds.Record.History, h => h.Text == "The squad remembered the world it left behind.");
        }
        finally
        {
            LwMod.Settings.KeepImportMemory = prior;
            Directory.Delete(folder, recursive: true);
        }
    }
}
