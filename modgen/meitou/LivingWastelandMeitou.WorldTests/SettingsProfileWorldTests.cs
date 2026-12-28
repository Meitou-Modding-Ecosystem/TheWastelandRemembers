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
    [InlineData("LighterChecks=True|BarTalk=False|TownCriers=False|LookoutCalls=False|RecordInPanels=False|Defaults=2", false)]            // chosen in this build
    public void A_quiet_profile_from_an_earlier_build_stays_quiet(string file, bool quiet)
    {
        string[] news = ["SquadNicknames", "PrisonerCases", "PrisonerDeals", "HiveEnvoys", "PrisonerRecovery", "ShekGateRecovery", "CovertRecovery", "PrisonerEscorts"];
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
                Assert.Contains("Defaults=2", File.ReadAllLines(at));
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
        Assert.False(settings.OwnBar || settings.BuildingStyleRemarks || settings.BuildGraves || settings.OutlawCamps ||
            settings.OutlawCampGround || settings.HarassmentRaids || settings.CaravanCulprits);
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
        var keys = typeof(LwSettings).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m is FieldInfo or PropertyInfo { CanWrite: true }).Select(m => m.Name).Order();
        Assert.Equal(keys, StatsUi.SettingSections.SelectMany(s => s.Keys).Order());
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
        Assert.True(settings.OutpostCouriers && settings.RememberOutposts && settings.PrisonerRecovery && settings.VisibleNeckCharms);
        Assert.True(settings.BarTalk && settings.GuestBeds);
        Assert.False(settings.EntrustedCargo);       // review 2026-12-04: an explicit opt-in, never set by a profile
        Assert.False(settings.LighterChecks);

        apply.Invoke(null, [group, "light"]);
        Assert.True(settings.LighterChecks);
        Assert.False(settings.OutpostCouriers || settings.PrisonerRecovery || settings.BarTalk || settings.OutlawCamps || settings.GuestBeds || settings.SquadNicknames);
        Assert.True(settings.Jobs && settings.Atlas && settings.Trophies);
        var bar = Assert.Single(group.Settings, s => s.Key == nameof(LwSettings.BarTalk));
        bar.Set(true);
        Assert.True(settings.BarTalk);

        apply.Invoke(null, [group, "standard"]);
        Assert.True(settings.BarTalk && settings.TownCriers);
        Assert.False(settings.LighterChecks || settings.OutpostCouriers || settings.OwnBar);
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
        Assert.Single(group.Settings, s => s.Key == nameof(LwSettings.OutpostCouriers)).Set(true);   // one switch by hand: no profile
        Assert.Null(inUse.Invoke(null, [group]));
    }
}
