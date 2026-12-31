using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

[Collection("settings")]
public sealed class ImportMemoryWorldTests
{
    // Geotanasy (Steam, 2026-12-13; roadmap 2.94): the open jobs vanished with an import, without a word.
    [SkippableTheory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void An_import_says_which_open_jobs_it_ended(bool keep, int open)
    {
        if (typeof(World).GetProperty("Start") is not { } start) throw new SkipException("can't run here: typeof(World).GetProperty('Start') is not { } start");
        string folder = Path.Combine(Path.GetTempPath(), $"twr-import-{Guid.NewGuid():N}");
        var modData = Directory.CreateDirectory(Path.Combine(folder, "meitou-mods"));
        bool prior = LwMod.Settings.KeepImportMemory;
        var details = JobsPage.Details;
        try
        {
            LwMod.Settings.KeepImportMemory = keep;
            JobsPage.Details = new Dictionary<string, JobDetails>
            {
                ["Contract ol_morrow_contract"] = new("Hask Morrow", null, 4000, null),
                ["Quest cr_coin"] = new("A coin for Heng", null, 300, null),
                ["Quest de_name"] = new("A Name for the Kingdom", null, 600, null),
            };
            var old = new LwCore();
            old.Set("Quest de_name", 99);                                               // paid
            if (open > 0) old.Set("Contract ol_morrow_contract", 1);
            if (open > 1) { old.Set("Quest cr_coin", 2); old.RememberJobOffer("Quest cr_coin", "{}"); }
            using var state = new MemoryStream();
            using (var w = new BinaryWriter(state, System.Text.Encoding.UTF8, leaveOpen: true)) old.Write(w);
            using (var writer = new BinaryWriter(File.Create(Path.Combine(modData.FullName, "LivingWastelandMeitou.dat"))))
            {
                writer.Write(0x444D544Du); // MTMD
                writer.Write(1);
                writer.Write(1);                                                        // no squad record in it: the jobs are still told
                writer.Write("lw-state");
                writer.Write((int)state.Length);
                writer.Write(state.ToArray());
            }

            var deeds = new LwDeedsSystem([], null);
            using var world = W.World(deeds, new LwSystem(null, null, null));
            var startType = start.PropertyType;
            void Ready(string kind)
            {
                start.SetValue(world, Activator.CreateInstance(startType, Enum.Parse(startType.GetProperty("Kind")!.PropertyType, kind), folder));
                WorldReady.Ready(world, true);
            }
            Ready("Load");
            Assert.Empty(deeds.Deeds.Record.History);
            Ready("Import");
            Ready("Import");
            string[] told = [.. deeds.Deeds.Record.History.Select(h => h.Text)];
            Assert.Equal(open switch
            {
                0 => [],
                1 => ["Open jobs ended with the import: Hask Morrow."],
                _ => new[] { "Open jobs ended with the import: Hask Morrow and A coin for Heng." },
            }, told);
            world.RunTicks(2);
            Assert.Empty(LwState.For(world).Core.OpenJobs());
        }
        finally
        {
            LwMod.Settings.KeepImportMemory = prior;
            JobsPage.Details = details;
            Directory.Delete(folder, recursive: true);
        }
    }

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
