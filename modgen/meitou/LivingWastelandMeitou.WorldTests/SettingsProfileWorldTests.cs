using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Content;
using Meitou.Modding;
using Meitou.Simulation;
using Xunit;

[Collection("settings")]
public sealed class SettingsProfileWorldTests
{
    [Fact]
    public void New_settings_default_to_less_ambient_talk()
    {
        var settings = new LwSettings();

        Assert.Equal(25, settings.Talk);
        Assert.Equal(25, settings.Gossip);
    }

    // review of di: the file keeps only what differs from the defaults, so a player on Light or Record only got every prisoner feature switched on
    [Theory]
    [InlineData("LighterChecks=True|BarTalk=False|TownCriers=False|LookoutCalls=False|RecordInPanels=False", true)]
    [InlineData("LighterChecks=True|BarTalk=False|TownCriers=False|LookoutCalls=False|RecordInPanels=False|PrisonerCases=True", true)]     // turned on by hand: stays
    [InlineData("Talk=0|Jobs=False|Rivals=False|Heat=False|Memorials=False|RememberOutposts=False", true)]
    [InlineData("Talk=40", false)]
    [InlineData("", false)]
    [InlineData("LighterChecks=True|BarTalk=False|TownCriers=False|LookoutCalls=False|RecordInPanels=False|Defaults=2|Defaults=3", false)] // chosen in this build
    public void A_quiet_profile_from_an_earlier_build_stays_quiet(string file, bool quiet)
    {
        string[] news = ["PrisonerCases", "PrisonerRecovery", "SquadMemories", "MapMarks"];
        var group = Group("twr-profile-test3");
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        FieldInfo field(string name) => typeof(SettingsFile).GetField(name, flags)!;
        var groupProperty = typeof(SettingsFile).GetProperty("Group", flags | BindingFlags.Public);
        var (oldGroup, oldPath) = (groupProperty?.GetValue(null) ?? field("Group")?.GetValue(null), field("path").GetValue(null));
        string at = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(at, file.Split('|', StringSplitOptions.RemoveEmptyEntries));
            void put(object? g) { if (groupProperty is not null) groupProperty.SetValue(null, g); else field("Group").SetValue(null, g); }
            put(group);
            field("path").SetValue(null, at);
            for (int start = 0; start < 2; start++)                      // and at the next start as well
            {
                typeof(SettingsFile).GetMethod("Load", flags, [typeof(string)])!.Invoke(null, [at]);
                foreach (string key in news)
                    Assert.Equal(quiet && !file.Contains(key) ? "false" : "true", group.Settings.Single(s => s.Key == key).Text);
                Assert.Contains("Defaults=2", File.ReadAllLines(at));                   // what the builds before look for
                Assert.Contains("Defaults=3", File.ReadAllLines(at));
            }
            put(oldGroup);
        }
        finally
        {
            field("path").SetValue(null, oldPath);
            File.Delete(at);
        }
    }

    static ModSettingsGroup Group(string id)
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var data = W.Data([]);
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([new ModInfo(id, id + ".mod", default), new CodeModManifest(id, 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!)]);
        var ctx = W.NewContext(ctor, mod, Activator.CreateInstance(args[1].ParameterType, nonPublic: true), data.Db, data, (Func<World?>)(() => null), null);
        return ctx.AddSettings(new LwSettings());
    }

    // the user, 2026-12-23: prisoners and nicknames on for everyone; the squad's own bar, graves and camps stay the player's choice
    [Fact]
    public void A_new_player_gets_the_Standard_profile()
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var settings = new LwSettings();
        Assert.True(settings.PrisonerCases && settings.PrisonerDeals && settings.HiveEnvoys && settings.PrisonerRecovery && settings.ShekGateRecovery &&
            settings.CovertRecovery && settings.PrisonerEscorts && settings.SquadNicknames);
        if (PlayTest.On) return;
        Assert.True(settings.HuntersRob && settings.CrewsBandage);      // on for everyone, each its own switch (the user, 2026-12-28)
        Assert.False(settings.BuildGraves || settings.OutlawCamps || settings.OutlawCampGround || settings.HarassmentRaids ||
            settings.ReputationPrices || settings.GuestBeds || settings.EntrustedCargo || settings.MapHeat || settings.TitlesInCharacterNames);
        // hidden behind "(test)" and off for players until the build after dn (the user, 2026-12-31)
        Assert.True(settings.OwnBar && settings.BuildingStyleRemarks && settings.CaravanCulprits && settings.SquadMemories && settings.MapMarks &&
            settings.LastKnownPlaces && settings.GraveRemembrance && settings.AnimalCompanions && settings.OutpostDefenceRecord && settings.OutpostCouriers);
        var data = W.Data([]);
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var manifest = new CodeModManifest("twr-profile-test3", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([new ModInfo("twr-profile-test3", "profile-fixture3.mod", default), manifest]);
        var ctx = W.NewContext(ctor, mod, Activator.CreateInstance(args[1].ParameterType, nonPublic: true), data.Db, data, (Func<World?>)(() => null), null);
        Assert.Equal("standard", SettingsFile.ProfileIn(ctx.AddSettings(settings)));
    }

    [Fact]
    public void Every_setting_has_one_place_on_the_Settings_tab()
    {
        var all = typeof(LwSettings).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m is FieldInfo or PropertyInfo { CanWrite: true }).ToList();
        var folded = all.Where(m => m.GetCustomAttribute<FoldedAttribute>() is not null).ToList();
        var keys = all.Except(folded).Select(m => m.Name).Order().ToList();
        Assert.Equal(keys, StatsUi.SettingSections.SelectMany(s => s.Keys).Order());
        Assert.True(keys.Count <= 54, $"{keys.Count} settings: fold a new one into another (there were 101 in dn)");
        Assert.All(folded, m => Assert.Contains(m.GetCustomAttribute<FoldedAttribute>()!.Master, keys));
    }

    [Fact]
    public void Profiles_change_only_switches_and_the_player_can_still_edit_them()
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var data = W.Data([]);
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var manifest = new CodeModManifest("twr-profile-test", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!);
        var info = new ModInfo("twr-profile-test", "profile-fixture.mod", default);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([info, manifest]);
        var registry = Activator.CreateInstance(args[1].ParameterType, nonPublic: true);
        var ctx = W.NewContext(ctor, mod, registry, data.Db, data, (Func<World?>)(() => null), null);
        var settings = new LwSettings { JobCap = 11, NewsReach = 9, Talk = 20, PlaytestDiagnostics = true };
        var group = ctx.AddSettings(settings);
        var apply = typeof(SettingsFile).GetMethod("ApplyProfile", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(apply);

        apply.Invoke(null, [group, "full"]);
        Assert.True(settings.OutpostCouriers && settings.RememberOutposts && settings.PrisonerRecovery && !settings.VisibleNeckCharms);
        Assert.True(settings.BarTalk && settings.GuestBeds);
        Assert.False(settings.EntrustedCargo);       // review 2026-12-04: an explicit opt-in, never set by a profile
        Assert.False(settings.LighterChecks);

        apply.Invoke(null, [group, "light"]);
        Assert.True(settings.LighterChecks);
        Assert.False(settings.PrisonerRecovery || settings.CovertRecovery || settings.BarTalk || settings.OwnBar || settings.OutlawCamps || settings.GuestBeds || settings.SquadNicknames);
        Assert.True(settings.Jobs && settings.Atlas && settings.Trophies);
        var bar = Assert.Single(group.Settings, s => s.Key == nameof(LwSettings.BarTalk));
        bar.Set(true);
        Assert.True(settings.BarTalk);

        apply.Invoke(null, [group, "standard"]);
        Assert.True(settings.BarTalk && settings.TownCriers);
        Assert.False(settings.LighterChecks || settings.OutlawCamps || settings.GuestBeds);
        Assert.True(settings.HuntersRob && settings.CrewsBandage);
        Assert.True(settings.PrisonerRecovery && settings.PrisonerDeals && settings.HiveEnvoys && settings.SquadNicknames);
        Assert.Equal((11, 9, 20, true), (settings.JobCap, settings.NewsReach, settings.Talk, settings.PlaytestDiagnostics));
    }

    [Fact]
    public void The_profile_in_use_is_the_one_every_switch_matches()
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var data = W.Data([]);
        var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
        var args = ctor.GetParameters();
        var manifest = new CodeModManifest("twr-profile-test2", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!);
        var info = new ModInfo("twr-profile-test2", "profile-fixture2.mod", default);
        var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([info, manifest]);
        var registry = Activator.CreateInstance(args[1].ParameterType, nonPublic: true);
        var ctx = W.NewContext(ctor, mod, registry, data.Db, data, (Func<World?>)(() => null), null);
        var group = ctx.AddSettings(new LwSettings());
        var apply = typeof(SettingsFile).GetMethod("ApplyProfile", BindingFlags.NonPublic | BindingFlags.Static)!;
        var inUse = typeof(SettingsFile).GetMethod("ProfileIn", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(inUse);

        foreach (string name in new[] { "light", "full", "standard" })
        {
            apply.Invoke(null, [group, name]);
            Assert.Equal(name, inUse.Invoke(null, [group]));
        }
        Assert.Single(group.Settings, s => s.Key == nameof(LwSettings.GuestBeds)).Set(true);   // one switch by hand: no profile
        Assert.Null(inUse.Invoke(null, [group]));
    }

    /// <summary>LwMod.Settings read from a settings file with these lines, as at a start; what the file holds after <paramref name="then"/>.</summary>
    static string[] FromFile(string[] lines, Action<ModSettingsGroup, LwSettings> then)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var path = typeof(SettingsFile).GetField("path", flags)!;
        var group = typeof(SettingsFile).GetProperty("Group", flags | BindingFlags.Public)!;
        var (oldPath, oldGroup, oldSettings) = (path.GetValue(null), group.GetValue(null), LwMod.Settings);
        string at = Path.GetTempFileName();
        try
        {
            LwMod.Settings = new LwSettings();
            const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var data = W.Data([]);
            var ctor = Assert.Single(typeof(ModContext).GetConstructors(instance));
            var args = ctor.GetParameters();
            var mod = Assert.Single(args[0].ParameterType.GetConstructors(instance)).Invoke([new ModInfo("twr-folded", "twr-folded.mod", default), new CodeModManifest("twr-folded", 2, ["LivingWastelandMeitou.dll"], typeof(LwMod).FullName!)]);
            var ctx = W.NewContext(ctor, mod, Activator.CreateInstance(args[1].ParameterType, nonPublic: true), data.Db, data, (Func<World?>)(() => null), null);
            var made = ctx.AddSettings(LwMod.Settings);
            SettingsFile.Use(made);
            File.WriteAllLines(at, lines);
            path.SetValue(null, at);
            typeof(SettingsFile).GetMethod("Load", flags, [typeof(string)])!.Invoke(null, [at]);
            then(made, LwMod.Settings);
            typeof(SettingsFile).GetMethod("Save", flags)!.Invoke(null, null);
            return File.ReadAllLines(at);
        }
        finally
        {
            typeof(SettingsFile).GetMethod("TakeFolded", flags)!.Invoke(null, [Array.Empty<string>()]);
            (LwMod.Settings, _) = (oldSettings, 0);
            path.SetValue(null, null);
            if (oldGroup is ModSettingsGroup g) SettingsFile.Use(g);
            path.SetValue(null, oldPath);
            File.Delete(at);
        }
    }

    // 47 settings follow others from the build after dn: whoever had turned one off, or moved a slider, keeps that
    [Fact]
    public void A_choice_made_for_a_setting_that_is_gone_still_counts_and_stays_in_the_file()
    {
        var kept = FromFile(["TheftHeat=False", "NewsReach=9", "OwnBar=True", "JobCap=7", "Defaults=2"], (group, settings) =>
        {
            Assert.True(settings.Heat);
            Assert.False(settings.TheftHeat);
            Assert.Equal((9, 7), (settings.NewsReach, settings.JobCap));
            Assert.True(SettingsFile.Partly("Heat") && !SettingsFile.Partly("Rivals"));
            Assert.Equal(2, SettingsFile.OlderChoices);               // OwnBar is on for everyone now: nothing older about it
        });
        Assert.Contains("TheftHeat=False", kept);
        Assert.Contains("NewsReach=9", kept);
        Assert.DoesNotContain(kept, l => l.StartsWith("OwnBar", StringComparison.Ordinal));
    }

    // review 2026-12-31: Light had marks on the jobs and anniversaries before the settings were folded
    [Fact]
    public void Light_keeps_the_job_marks_and_the_anniversaries_it_had() =>
        FromFile(["LighterChecks=True", "BarTalk=False", "TownCriers=False", "LookoutCalls=False", "RecordInPanels=False"], (group, settings) =>
        {
            Assert.False(settings.MapMarks);
            Assert.True(settings.JobMarks && settings.Anniversaries);
            Assert.Equal("light", SettingsFile.ProfileIn(group));
        });

    // review 2026-12-31: joining a server with town heat off wiped what the player had chosen under it, for good
    [SkippableFact]
    public void A_servers_value_coming_and_going_leaves_an_older_choice_alone()
    {
        var tell = typeof(ModSetting).GetMethod("Rule", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Skip.If(tell is null, "before Meitou 0.53");
        var kept = FromFile(["TheftHeat=False", "Defaults=2"], (group, settings) =>
        {
            var heat = group.Settings.Single(s => s.Key == "Heat");
            tell.Invoke(heat, ["False"]);
            Assert.False(settings.Heat);
            typeof(ModSetting).GetMethod("Unrule", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(heat, []);
            Assert.True(settings.Heat);
            Assert.False(settings.TheftHeat);
            Assert.True(SettingsFile.Partly("Heat"));
        });
        Assert.Contains("TheftHeat=False", kept);
    }

    [Fact]
    public void Clicking_the_setting_it_follows_or_a_profile_ends_an_older_choice()
    {
        var kept = FromFile(["TheftHeat=False", "CovertRecovery=False", "Defaults=2"], (group, settings) =>
        {
            SettingsFile.Step("Heat", 1);                               // partly on: the rest comes on
            Assert.True(settings.Heat && settings.TheftHeat);
            Assert.False(settings.CovertRecovery);
            SettingsFile.Step("Heat", 1);                               // then off, with all that follows it
            Assert.False(settings.Heat || settings.TheftHeat || settings.WitnessesRememberFaces);
            SettingsFile.Preset("defaults");
            Assert.True(settings.Heat && settings.TheftHeat && settings.CovertRecovery);
            Assert.Equal(0, SettingsFile.OlderChoices);
        });
        Assert.DoesNotContain(kept, l => l.StartsWith("TheftHeat", StringComparison.Ordinal) || l.StartsWith("Covert", StringComparison.Ordinal));
    }
}
