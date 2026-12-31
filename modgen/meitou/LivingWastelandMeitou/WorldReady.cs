// The engine's "world ready" signal (Meitou 0.21+, IWorldReady: once between ticks before the first, after a save has loaded or a new game
// has placed the player's characters). This mod builds against 0.17.3, so ObserverEmit makes the system at load. With it, the bounty crews
// and outlaw reprisal parties a save left out (Meitou saves a squad only once it has loaded) are placed again on the first tick, not at the
// systems' next pass; Presence (first sighting per loaded world) still decides what is missing, and is all there is on older Meitou.
using System.Runtime.CompilerServices;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class WorldReady
{
    sealed class Told { public bool FromSave; public bool ImportRead; public readonly HashSet<string> Taken = []; }
    static readonly ConditionalWeakTable<World, Told> told = new();

    /// <summary>Whether this Meitou has the signal (registered at load).</summary>
    public static bool Available { get; private set; }

    /// <summary>Registers the system where the engine has the interface. Never throws; logs what happened.</summary>
    public static void Register(ModContext c)
    {
        try
        {
            var observer = Find();
            if (observer is null) { c.Log("world ready: this Meitou has no world-ready signal (0.21 and later do); squads left out of a save are placed at the next pass"); return; }
            if (ObserverEmit.Build(observer, "Ready", typeof(WorldReady).GetMethod(nameof(Ready))!, "WorldReadySystem") is not { } type)
            {
                c.Log("world ready: the engine's signal changed; not added");
                return;
            }
            c.AddSystem("lw-world-ready", _ => (ITickSystem)Activator.CreateInstance(type)!, SystemAnchor.End);
            Available = true;
            c.Log("world ready: squads a save left out are placed on the first tick");
        }
        catch (Exception e) { c.Log($"world ready: not added ({e.GetBaseException().Message})"); }
    }

    /// <summary>The engine's IWorldReady, by name in any namespace (types that fail to load, such as ones needing a native library, are skipped).</summary>
    public static Type? Find()
    {
        Type?[] types;
        try { types = typeof(World).Assembly.GetTypes(); }
        catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types; }
        return types.FirstOrDefault(t => t is { IsInterface: true, Name: "IWorldReady" });
    }

    /// <summary>The engine's call (boxed bool: from a save, or a new game).</summary>
    public static void Ready(World world, object fromSave)
    {
        bool save = fromSave is true;
        NetBridge.LocalWorld();
        ActiveFeatures.Clear();
        RecapLink.ForgetSquadPlace();
        OutpostMemories.ResetPresentation();
        GuestBedPanel.Clear();
        AtlasLiveFaces.Publish(null);
        CharacterTitleDisplay.Clear();
        RivalNameTags.Clear();
        PanelLines.Reset();
        RecordHost.Panel = RecordHost.CatalogText = RecordHost.HistoryText = RecordHost.FallenText = "No world yet.";
        RecordHost.LocalPanel = null;
        RecordHost.Chronicle = [];
        HuntersSystem.Latest = null;
        RivalsSystem.Latest = null;
        NewsSystem.Latest = null;
        PostedJobs.Close();
        var ready = told.GetOrCreateValue(world);
        ready.FromSave = save;
        ready.Taken.Clear();
        if (save && !ready.ImportRead &&
            typeof(World).GetProperty("Start")?.GetValue(world) is { } start &&
            start.GetType().GetProperty("Kind")?.GetValue(start)?.ToString() == "Import")
        {
            ready.ImportRead = true;
            Imported(world, start.GetType().GetProperty("SaveFolder")?.GetValue(start) as string);
        }
        if (save) RoadParties.Gather(world);
        PlaytestLog.Event(world, "world", "", save ? "save loaded" : "new game");
        LwMod.Log($"world ready: {(save ? "a save has loaded" : "a new game")}");
    }

    static void Imported(World world, string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return;
        try
        {
            string path = Path.Combine(folder, "meitou-mods", "LivingWastelandMeitou.dat");
            var read = typeof(ModContext).Assembly.GetType("Meitou.Modding.ModSaveFile")?.GetMethod("Read", [typeof(byte[])]);
            if (!File.Exists(path) || read is null ||
                read.Invoke(null, [File.ReadAllBytes(path)]) is not Dictionary<string, byte[]> entries)
                return;
            // read apart: a record this build can't read still leaves the jobs to tell, and the other way round
            try { if (LwMod.Settings.KeepImportMemory) ImportMemory(world, entries); }
            finally { TellEndedJobs(world, entries); }
        }
        catch (Exception e)
        {
            // File exceptions can include the player's save path.
            LwMod.Log($"import: could not finish reading the old squad memories ({e.GetBaseException().GetType().Name})");
        }
    }

    static void ImportMemory(World world, Dictionary<string, byte[]> entries)
    {
        if (!entries.TryGetValue("lw-deeds", out byte[]? record) ||
            world.Systems.OfType<LwDeedsSystem>().FirstOrDefault()?.ImportRecord(record, world.GameHours) != true)
            return;

        if (entries.TryGetValue("lw-keepsakes", out byte[]? saved) &&
            world.Systems.OfType<KeepsakeBook>().FirstOrDefault() is { } keepsakes)
        {
            using var stream = new MemoryStream(saved, writable: false);
            keepsakes.Read(stream);
        }
        LwMod.Log("import: kept squad memories. Town heat, factions and active stories start fresh.");
    }

    /// <summary>
    /// An import starts every job over, as it does the rest of the world's state, and the open ones went without a word (Geotanasy, Steam,
    /// 2026-12-13; roadmap 2.94). Names them on screen and in the History, whether or not the squad's memories came along.
    /// </summary>
    static void TellEndedJobs(World world, Dictionary<string, byte[]> entries)
    {
        if (!entries.TryGetValue("lw-state", out byte[]? saved)) return;
        var old = new LwCore();
        using (var reader = new BinaryReader(new MemoryStream(saved, writable: false))) old.Read(reader);
        var titles = old.OpenJobs().Select(job => JobsPage.TitleOf(job.Name)).Distinct(StringComparer.Ordinal).ToArray();
        if (titles.Length == 0) return;
        string jobs = titles.Length == 1 ? titles[0] : string.Join(", ", titles[..^1]) + " and " + titles[^1];
        world.PostShown(UiLanguage.Format("Importing the save ended your open jobs: {0}.", jobs));
        world.Systems.OfType<LwDeedsSystem>().FirstOrDefault()?.Deeds.Record.Note($"Open jobs ended with the import: {jobs}.", world.GameHours, "");
        LwMod.Log($"import: {titles.Length} open job(s) ended: {jobs}");
    }

    /// <summary>
    /// True once per <paramref name="who"/> for a world just loaded from a save: that system runs its placing pass now, not at its usual
    /// tick. False for a new game, a world already taken, or a Meitou without the signal.
    /// </summary>
    public static bool TakeLoaded(World world, string who) =>
        told.TryGetValue(world, out var t) && t.FromSave && t.Taken.Add(who);
}
