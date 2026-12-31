using System.Reflection;
using System.Runtime.Loader;
using LivingWasteland.MeitouMod;
using Meitou.Modding;
using Xunit;

[Collection("settings")]
public sealed class SteamRollbackWorldTests
{
    static readonly Assembly Current = typeof(LwMod).Assembly;
    static readonly Lazy<Assembly?> Previous = new(() =>
    {
        var path = Environment.GetEnvironmentVariable("TWR_PREVIOUS_STEAM_DLL");
        if (string.IsNullOrWhiteSpace(path)) return null;
        return new PreviousBuildContext().LoadFromAssemblyPath(Path.GetFullPath(path));
    });

    // Resolve the engine and Harmony in the test's normal context. Only the old TWR helper gets its own statics.
    sealed class PreviousBuildContext() : AssemblyLoadContext("Last Steam TWR")
    {
        protected override Assembly? Load(AssemblyName name) => null;
    }

    public static IEnumerable<object[]> Systems => SteamSaveSamples.Names.Select(name => new object[] { name });

    [SkippableFact]
    public void The_rollback_cache_contains_the_expected_Steam_helper()
    {
        if (Previous.Value is not { } old) throw new SkipException("can't run here: Previous.Value is not { } old");
        var expected = Environment.GetEnvironmentVariable("TWR_PREVIOUS_STEAM_BUILD") ?? "20261201cd2";
        var version = old.GetType(typeof(LwMod).FullName!, throwOnError: true)!
            .GetField(nameof(LwMod.HelperBuild), BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue();
        Assert.Equal(expected, version);
        Assert.NotEqual(Current.ManifestModule.ModuleVersionId, old.ManifestModule.ModuleVersionId);
    }

    [SkippableFact]
    public void Every_saved_system_has_a_representative_nonempty_fixture()
    {
        static string[] Savers(Assembly assembly) => assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(IModSaveData).IsAssignableFrom(t))
            .Select(t => t.Name).Order(StringComparer.Ordinal).ToArray();

        var covered = SteamSaveSamples.Names.Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(Savers(Current), covered);
        if (Previous.Value is { } old)
            Assert.Empty(Savers(old).Except(covered, StringComparer.Ordinal));
    }

    [SkippableTheory]
    [MemberData(nameof(Systems))]
    public void Save_round_trips_without_dropping_state_understood_by_either_build(string name)
    {
        var seed = SteamSaveSamples.For(name);
        var currentSample = Create(Current, name);
        Read(currentSample, seed);
        var currentSave = Write(currentSample);
        Assert.False(Write(Create(Current, name)).SequenceEqual(currentSave), "The fixture produced an empty save.");

        // Always exercise the current reader, including when the local developer does not have the release cache.
        var currentAgain = Create(Current, name);
        Read(currentAgain, currentSave);
        Assert.Equal(currentSave, Write(currentAgain));

        if (Previous.Value is not { } old || old.GetType(currentSample.GetType().FullName!) is null) throw new SkipException("checked in part: can't run here: Previous.Value is not { } old || old.GetType(currentSample.GetType().FullName!) is null");

        var previousSample = Create(old, name);
        Read(previousSample, seed);
        var previousSave = Write(previousSample);
        Assert.False(Write(Create(old, name)).SequenceEqual(previousSave), "The Steam reader discarded the fixture.");

        var rolledBack = Create(old, name);
        Read(rolledBack, currentSave);
        Assert.Equal(previousSave, Write(rolledBack));                   // branch -> last Steam release

        var upgraded = Create(Current, name);
        Read(upgraded, previousSave);                                 // last Steam release -> branch
        Assert.False(Write(Create(Current, name)).SequenceEqual(Write(upgraded)), "The branch reader discarded the Steam save.");
        var legacyRoundTrip = Create(old, name);
        Read(legacyRoundTrip, Write(upgraded));
        Assert.Equal(previousSave, Write(legacyRoundTrip));
    }

    [SkippableFact]
    public void The_Steam_reader_preserves_the_reprisal_flag()
    {
        const string name = nameof(OutlawCampsSystem);
        var extended = SteamSaveSamples.For(name, taggedReprisal: true);
        var branch = Create(Current, name);
        Read(branch, extended);
        Assert.Equal(extended, Write(branch));                          // the branch keeps the reprisal flag

        AssertPreviousPreserves(name, extended);
    }

    [SkippableFact]
    public void A_rivals_limb_and_who_fought_them_are_saved_and_the_Steam_build_keeps_what_it_knows()
    {
        const string name = nameof(RivalsSystem);
        var plain = Create(Current, name);
        Read(plain, SteamSaveSamples.For(name));
        foreach (var r in ((RivalsSystem)plain).All) r.Beaten = 0;       // the old save's beatings carry over, which would write the story part already
        byte[] without = Write(plain);
        using var story = new MemoryStream();
        using (var w = new BinaryWriter(story, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(0x4C525359); w.Write((byte)3); w.Write("100-limbs.mod"); w.Write(new LimbMark("Hollin", 0, "Beep", "Squin", 41, true).Write());
            w.Write(true); w.Write(true); w.Write((byte)2); w.Write((byte)3); w.Write(true); w.Write(6); w.Write((byte)1); w.Write(2); w.Write("Beep"); w.Write("Leaf");
        }
        byte[] with = [.. without, .. story.ToArray()];
        var branch = Create(Current, name);
        Read(branch, with);
        Assert.Equal(with, Write(branch));

        if (Previous.Value is not { } old) throw new SkipException("checked in part: Previous.Value is not { } old");
        var before = Create(old, name); Read(before, without);
        var rollback = Create(old, name); Read(rollback, with);
        // dl was the first to know this part and writes it all back; a build before it drops the part and keeps the rest
        bool knows = old.GetType("LivingWasteland.MeitouMod.RivalStoryRules") is not null;
        Assert.Equal(knows ? with : Write(before), Write(rollback));
    }

    [SkippableFact]
    public void A_rivals_count_is_saved_and_the_Steam_build_keeps_the_rest()
    {
        const string name = nameof(RivalsSystem);
        var plain = Create(Current, name);
        Read(plain, SteamSaveSamples.For(name));
        byte[] without = Write(plain);
        int rivals = ((RivalsSystem)plain).All.Count;
        using var count = new MemoryStream();
        using (var w = new BinaryWriter(count, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(0x4C524354);
            for (int i = 0; i < rivals; i++) { w.Write(2); w.Write(1); w.Write(6 + i); w.Write(i == 0); }
        }
        byte[] with = [.. without, .. count.ToArray()];
        var branch = Create(Current, name);
        Read(branch, with);
        Assert.Equal(with, Write(branch));

        if (Previous.Value is not { } old) throw new SkipException("checked in part: Previous.Value is not { } old");
        var before = Create(old, name); Read(before, without);
        var rollback = Create(old, name); Read(rollback, with);
        Assert.Equal(old.GetType("LivingWasteland.MeitouMod.TallyRules") is not null ? with : Write(before), Write(rollback));
    }

    [SkippableFact]
    public void What_the_squad_has_yet_to_talk_about_is_saved_and_the_Steam_build_carries_it_along()
    {
        const string name = nameof(LwDeedsSystem);
        var branch = new LwDeedsSystem([], null);
        Read(branch, SteamSaveSamples.For(name));
        var record = branch.Deeds.Record;
        record.AddTale(new(true, "Ruka", 140.25, 0, ["Leaf", "Bram"]));
        record.AddTale(new(false, "Leaf", 150, 4000, []));
        byte[] save = Write(branch);
        static (bool, string, double, int, string)[] All(SquadRecord r) => [.. r.Tales.Select(t => (t.Stand, t.Who, t.Hours, t.Cats, string.Join(",", t.Others)))];
        var again = new LwDeedsSystem([], null);
        Read(again, save);
        Assert.Equal(2, All(again.Deeds.Record).Length);
        Assert.Equal(All(record), All(again.Deeds.Record));

        if (Previous.Value is not { } old) throw new SkipException("checked in part: Previous.Value is not { } old");
        var rollback = Create(old, name);
        Read(rollback, save);
        var back = new LwDeedsSystem([], null);
        Read(back, Write(rollback));
        Assert.Equal(All(record), All(back.Deeds.Record));
        Assert.Equal(record.History.Count, back.Deeds.Record.History.Count);
    }

    [SkippableFact]
    public void Who_walks_a_ransomed_captive_home_is_saved_and_the_Steam_build_keeps_the_rest()
    {
        const string name = nameof(PrisonerEscorts);
        var seeded = Create(Current, name);
        Read(seeded, SteamSaveSamples.For(name));
        byte[] withGuide = [.. Write(seeded)[..^1], 6, .. "Nomads"u8];     // the last thing saved is the guide, empty in the sample
        var branch = Create(Current, name);
        Read(branch, withGuide);
        Assert.Equal(withGuide, Write(branch));

        if (Previous.Value is not { } old) throw new SkipException("checked in part: Previous.Value is not { } old");
        var rollback = Create(old, name);
        Read(rollback, withGuide);
        Assert.Equal(withGuide, Write(rollback));                        // builds from di on keep the guide too
    }

    [SkippableFact]
    public void Sparring_wins_survive_saving_with_the_previous_Steam_DLL()
    {
        var current = new LwDeedsSystem([], null);
        current.Deeds.Record.WonSpar("Leaf");
        current.Deeds.Record.WonSpar("Leaf");
        var saved = Write(current);
        if (Previous.Value is { } old)
        {
            var previous = Create(old, nameof(LwDeedsSystem));
            Read(previous, saved);
            saved = Write(previous);
        }
        var restored = new LwDeedsSystem([], null);
        Read(restored, saved);
        Assert.Equal(2, restored.Deeds.Record.Member("Leaf").SparWins);
    }

    [SkippableFact]
    public void Rollback_preserves_kindness_and_existing_squad_and_town_records()
    {
        var current = new LwDeedsSystem([], null);
        var seed = SteamSaveSamples.For(nameof(LwDeedsSystem));
        Read(current, seed);
        current.Deeds.Kindness.Add(new KindnessDeed(23, KindnessKind.Saved, "Leaf", "wanderer", "Nomads",
            "Squin", "Ruka", 150, new(4, 17, 9), true, false));
        var saved = Write(current);
        var restored = new LwDeedsSystem([], null);
        Read(restored, saved);
        Assert.Equal(23UL, Assert.Single(restored.Deeds.Kindness.People).Actor);
        Assert.Equal(27d, restored.Deeds.Heat.Here("Squin"));

        AssertPreviousPreserves(nameof(LwDeedsSystem), saved);
    }

    [SkippableFact]
    public void Rollback_preserves_which_namesake_a_History_line_is_about()
    {
        // roadmap 2.90: the keys ride in the events set, which the last Steam build writes back unchanged
        var branch = new LwDeedsSystem([], null);
        Read(branch, SteamSaveSamples.For(nameof(LwDeedsSystem)));
        var record = branch.Deeds.Record;
        record.KeyFor("17:takao-a", "Takao");
        string second = record.KeyFor("17:takao-b", "Takao");
        record.Kill(second, "Dust Bandits", false, null);
        var saved = Write(branch);
        var current = new LwDeedsSystem([], null);
        Read(current, saved);
        Assert.Equal([second], current.Deeds.Record.HistoryKeys[^1]);
        Assert.Equal(saved, Write(current));

        AssertPreviousPreserves(nameof(LwDeedsSystem), saved);
    }

    [SkippableFact]
    public void Rollback_preserves_active_fights_and_existing_squad_records()
    {
        var seed = SteamSaveSamples.For(nameof(LwDeedsSystem));
        var branch = new LwDeedsSystem([], null);
        Read(branch, seed);
        branch.Deeds.Record.FightLook(["Leaf"], []);
        branch.Deeds.Record.Knockout("Leaf");
        var saved = Write(branch);
        var current = new LwDeedsSystem([], null);
        Read(current, saved);
        Assert.True(current.Deeds.Record.InFight);
        Assert.Equal(saved, Write(current));

        AssertPreviousPreserves(nameof(LwDeedsSystem), saved);
    }

    [SkippableFact]
    public void The_Steam_quest_reader_preserves_witness_memory()
    {
        const string name = nameof(LwSystem);
        var seed = SteamSaveSamples.For(name);
        using var appended = new MemoryStream();
        appended.Write(seed);
        using (var writer = new BinaryWriter(appended, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x31544957); // WIT1
            writer.Write(1);
            writer.Write("sample-town"); writer.Write(3UL); writer.Write(7UL); writer.Write(75.0); writer.Write(true);
        }

        var current = Create(Current, name);
        Read(current, appended.ToArray());
        Assert.Equal(appended.ToArray(), Write(current));
        AssertPreviousPreserves(name, appended.ToArray());
    }

    [SkippableFact]
    public void Rollback_preserves_animal_memorials_and_witness_memory_in_the_same_save()
    {
        const string name = nameof(LwSystem);
        var seed = SteamSaveSamples.For(name);
        using var appended = new MemoryStream();
        appended.Write(seed);
        using (var writer = new BinaryWriter(appended, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x31544957); // WIT1
            writer.Write(1);
            writer.Write("sample-town"); writer.Write(3UL); writer.Write(7UL); writer.Write(75.0); writer.Write(true);
            writer.Write(0x31544550); // PET1
            writer.Write(1);
            writer.Write("Hound"); writer.Write(21.0); writer.Write("Squin"); writer.Write(true);
        }

        var current = Create(Current, name);
        Read(current, appended.ToArray());
        Assert.Equal(appended.ToArray(), Write(current));
        AssertPreviousPreserves(name, appended.ToArray());
    }

    [SkippableFact]
    public void Rollback_preserves_raid_history_and_existing_outpost_records()
    {
        const string name = nameof(OutpostMemories);
        byte[] seed = SteamSaveSamples.For(name);
        using var appended = new MemoryStream();
        appended.Write(seed);
        using (var writer = new BinaryWriter(appended, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x31415244); // DRA1
            writer.Write(1); writer.Write("outpost:house"); writer.Write(1); writer.Write(1);
            writer.Write("60-t"); writer.Write("Dust Bandits"); writer.Write("dust-assault"); writer.Write(3);
            writer.Write(140d); writer.Write(false); writer.Write(0);
        }

        var current = Create(Current, name);
        Read(current, appended.ToArray());
        Assert.Equal(appended.ToArray(), Write(current));

        AssertPreviousPreserves(name, appended.ToArray());
    }

    [SkippableFact]
    public void Rollback_preserves_last_known_locations_and_existing_atlas_entries()
    {
        const string name = nameof(AtlasSystem);
        byte[] seed = SteamSaveSamples.For(name);
        var atlas = (AtlasSystem)Create(Current, name);
        Read(atlas, seed);
        atlas.Locations.Locate("camp:Fixture", new LastKnownPlace("Fixture", 3000, 5000, "Squin", 24, true));
        byte[] appended = Write(atlas);
        Assert.True(appended.AsSpan().StartsWith(seed));
        Assert.True(appended.Length > seed.Length);
        var restored = (AtlasSystem)Create(Current, name);
        Read(restored, appended);
        Assert.Equal("Last reported near Squin, two days ago.", restored.Locations.Position("camp:Fixture", "Fixture")!.Line(74));

        AssertPreviousPreserves(name, appended);
    }

    // The baseline Steam build already understands these trailers. Require every fixture byte to survive.
    static void AssertPreviousPreserves(string name, byte[] save)
    {
        if (Previous.Value is not { } old) throw new SkipException("can't run here: (Previous.Value is not { } old)");
        var rollback = Create(old, name);
        Read(rollback, save);
        Assert.Equal(save, Write(rollback));
    }

    [SkippableTheory]
    [InlineData("Missing", 7)]
    [InlineData("SquadReleased", 8)]
    [InlineData("Released", 9)]
    [InlineData("Escaped", 10)]
    [InlineData("Bailed", 11)]
    [InlineData("Bought", 12)]
    public void The_Steam_reader_accepts_new_custody_outcomes(string name, byte value)
    {
        var outcome = typeof(PrisonerCases).GetNestedType("End", BindingFlags.NonPublic)!;
        Assert.Equal(value, Convert.ToByte(Enum.Parse(outcome, name)));
        var sample = SteamSaveSamples.For(nameof(PrisonerCases), prisonerOutcome: value);
        var current = new PrisonerCases(null, []);
        Read(current, sample);
        byte[] save = Write(current);
        Assert.Equal(sample, save);

        if (Previous.Value is not { } previous) throw new SkipException("checked in part: can't run here: Previous.Value is not { } previous");
        var rollback = Create(previous, nameof(PrisonerCases));
        Read(rollback, save);
        Assert.Equal(save, Write(rollback));
    }

    static IModSaveData Create(Assembly assembly, string name)
    {
        var type = assembly.GetType($"LivingWasteland.MeitouMod.{name}", throwOnError: true)!;
        var constructor = Assert.Single(type.GetConstructors());
        var args = constructor.GetParameters().Select(parameter =>
        {
            Type target = parameter.ParameterType;
            if (target == typeof(string)) return (object?)"rollback-sample";
            if (target.Name == nameof(AtlasTable))       // every build's table, however many parts it has (all optional)
                return Activator.CreateInstance(target, new object?[Assert.Single(target.GetConstructors()).GetParameters().Length]);
            if (!target.IsGenericType || target.GetGenericTypeDefinition() != typeof(IReadOnlyList<>)) return null;
            var element = target.GetGenericArguments()[0];
            var list = Array.CreateInstance(element, element.Name == nameof(RaidCode) ? 1 : 0);
            if (list.Length == 1)
                list.SetValue(Activator.CreateInstance(element, "Sample raid", "crew", "shek", 4, 0, ""), 0);
            return list;
        }).ToArray();
        return (IModSaveData)constructor.Invoke(args);
    }

    static void Read(IModSaveData saver, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        saver.Read(stream);
    }

    static byte[] Write(IModSaveData saver)
    {
        using var stream = new MemoryStream();
        saver.Write(stream);
        return stream.ToArray();
    }
}
