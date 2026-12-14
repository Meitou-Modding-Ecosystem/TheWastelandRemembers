// Our settings, changeable from our own window (the Settings tab) and kept between sessions.
//
// Meitou keeps a mod's setting values in meitou.user.json only when they are changed on its own Settings page. A change made from our window
// goes through the same ModSetting (so the page shows it at once) but Meitou would not keep it, so we keep every non-default value in a small
// file of our own (%LocalAppData%\Meitou\mods\<mod>.settings.txt, "key=value" lines) and put it back on load, after Meitou's. A change on
// Meitou's page is written there too (the group's Changed event), so the two never disagree for long.
using System.Globalization;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

public static class SettingsFile
{
    public static ModSettingsGroup? Group { get; private set; }
    static string? path;
    static bool loading;

    public static void Attach(ModSettingsGroup group, string modId)
    {
        Use(group);
        try
        {
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meitou", "mods", modId + ".settings.txt");
            Load();
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings file: not read ({e.GetBaseException().Message})");
        }
        group.Changed += _ => Save();
    }

    /// <summary>Takes <paramref name="group"/> as our settings (Attach; world tests without the file).</summary>
    internal static void Use(ModSettingsGroup group)
    {
        Group = group;
        ownValues = null;
        group.Changed += _ => revision++;
    }

    static void Load()
    {
        if (path is null || !File.Exists(path) || Group is null) return;
        loading = true;
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0 || Group.Settings.FirstOrDefault(s => s.Key == line[..eq].Trim()) is not { } setting) continue;
                string text = line[(eq + 1)..].Trim();
                try
                {
                    if (Parse(setting, text) is { } value) setting.Set(value);
                }
                catch (Exception e)
                {
                    RecordHost.Log($"settings file: {setting.Key} not set ({e.GetBaseException().Message})");
                }
            }
        }
        finally
        {
            loading = false;
        }
    }

    static object? Parse(ModSetting setting, string text) => setting.Kind switch
    {
        ModSettingKind.Switch => bool.TryParse(text, out bool b) ? b : null,
        ModSettingKind.List => text,
        _ => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null,
    };

    // ---- multiplayer (NetBridge) ----

    /// <summary>
    /// The settings that stay each player's own in a multiplayer game: how their window looks and opens, where their notices sit. The rest
    /// are the server's: it runs the systems they steer, so a player's change goes to the server and everyone gets the server's values.
    /// </summary>
    internal static readonly IReadOnlySet<string> PlayersOwn = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(LwSettings.RecordButton), nameof(LwSettings.HudButton), nameof(LwSettings.RecordLook), nameof(LwSettings.RecordHotkey),
        nameof(LwSettings.NativeRecordHotkey), nameof(LwSettings.NoticesPlace), nameof(LwSettings.NeckSlotX), nameof(LwSettings.NeckSlotY),
    };

    static int revision;
    static IReadOnlyDictionary<string, string>? published;
    static int publishedRevision = -1;

    /// <summary>The server's values of the settings it owns, the same object until one changes (a server's world, NetBridge).</summary>
    internal static IReadOnlyDictionary<string, string>? ServerValues()
    {
        if (Group is null) return null;
        if (published is not null && publishedRevision == revision) return published;
        publishedRevision = revision;
        return published = Group.Settings.Where(st => !PlayersOwn.Contains(st.Key)).ToDictionary(st => st.Key, st => st.Text, StringComparer.Ordinal);
    }

    /// <summary>Takes the server's values on a player's game. Not written to the player's own settings file: their single-player
    /// settings come back when they play alone.</summary>
    internal static void TakeServerValues(IReadOnlyDictionary<string, string> values)
    {
        if (Group is null) return;
        ownValues ??= Group.Settings.ToDictionary(st => st.Key, st => st.Text, StringComparer.Ordinal);
        Take(values, skipOwn: true);
    }

    static Dictionary<string, string>? ownValues;

    /// <summary>A world of this game's own started (single player after a multiplayer session): the player's values come back.</summary>
    internal static void RestorePlayersValues()
    {
        if (ownValues is not { } own) return;
        ownValues = null;
        Take(own, skipOwn: false);
    }

    static void Take(IReadOnlyDictionary<string, string> values, bool skipOwn)
    {
        if (Group is null) return;
        bool wasLoading = loading;
        loading = true;
        try
        {
            foreach (var setting in Group.Settings)
            {
                if (skipOwn && PlayersOwn.Contains(setting.Key) || !values.TryGetValue(setting.Key, out var text) || text == setting.Text) continue;
                try { if (Parse(setting, text) is { } value) setting.Set(value); }
                catch (Exception e) { RecordHost.Log($"settings: the server's {setting.Key} not taken ({e.GetBaseException().Message})"); }
            }
        }
        finally
        {
            loading = wasLoading;
        }
    }

    /// <summary>A preset button: "record" (Record only), "defaults", or a profile ("light", "standard", "full").</summary>
    internal static void Preset(string name)
    {
        if (name == "record") RecordOnly();
        else if (name == "defaults") Defaults();
        else if (Group is { } group) ApplyProfile(group, name);
    }

    static void Save()
    {
        if (loading || path is null || Group is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, Group.Settings.Where(s => !s.IsDefault).Select(s => $"{s.Key}={s.Text}"));
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings file: not written ({e.GetBaseException().Message})");
        }
    }

    /// <summary>Every setting back to its default.</summary>
    public static void Defaults()
    {
        foreach (var s in Group?.Settings ?? []) s.Reset();
    }

    /// <summary>
    /// "Record only": every switch off and every amount at its lowest, except the ones that are the record itself (the window's button,
    /// logging, Recap moments): Living Wasteland as a plain squad record. Squad Record's own settings are all of that kind already.
    /// </summary>
    public static void RecordOnly()
    {
        string[] keep = ["RecordButton", "HudButton", "RecordLook", "RecordHotkey", "NativeRecordHotkey", "NoticesPlace", "RecapMoments", "LogChanges", "PlaytestDiagnostics", "TitleMessages", "JobCap", "BarTalkPause", "NeckSlotX", "NeckSlotY", "ContractReach", "NewsReach"];
        foreach (var s in Group?.Settings ?? [])
        {
            if (keep.Contains(s.Key)) continue;
            try
            {
                if (s.Kind == ModSettingKind.Switch) s.Set(false);
                else if (s.Kind == ModSettingKind.Slider) s.Set(s.Min);
            }
            catch (Exception e)
            {
                RecordHost.Log($"settings: {s.Key} not changed ({e.GetBaseException().Message})");
            }
        }
    }

    static readonly HashSet<string> PreviewSwitches =
    [
        nameof(LwSettings.SavedCharacterTags), nameof(LwSettings.PanelIcons),
        nameof(LwSettings.AnimalCompanions), nameof(LwSettings.WitnessesRememberFaces), nameof(LwSettings.SquadMemories), nameof(LwSettings.FallenLeaderStories), nameof(LwSettings.OutlawCamps), nameof(LwSettings.OutpostDefenceRecord), nameof(LwSettings.OutpostCouriers),
        nameof(LwSettings.TownHandovers), nameof(LwSettings.MapMarks), nameof(LwSettings.LastKnownPlaces),
        nameof(LwSettings.ReputationPrices), nameof(LwSettings.HarassmentRaids),
        nameof(LwSettings.KeepsakeProvenance), nameof(LwSettings.PrisonerCases), nameof(LwSettings.PrisonerDeals),
        nameof(LwSettings.HiveEnvoys), nameof(LwSettings.PrisonerRecovery), nameof(LwSettings.ShekGateRecovery),
        nameof(LwSettings.CovertRecovery), nameof(LwSettings.PrisonerEscorts), nameof(LwSettings.VisibleNeckCharms), nameof(LwSettings.TitlesInCharacterNames),
        nameof(LwSettings.GuestBeds),   // review 2026-12-04: Light and Standard left it as it was; on only in Full. Entrusted cargo stays opt-in
    ];

    /// <summary>What a profile sets a switch to; null for a switch profiles leave alone.</summary>
    static bool? ProfileWants(string key, string name) => key switch
    {
        nameof(LwSettings.BarTalk) or nameof(LwSettings.TownCriers) or nameof(LwSettings.LookoutCalls)
            or nameof(LwSettings.RecordInPanels) => name != "light",
        nameof(LwSettings.LighterChecks) => name == "light",
        _ => PreviewSwitches.Contains(key) ? name == "full" : null,
    };

    /// <summary>The profile the switches match now ("light", "standard" or "full"), or null once the player has changed one by hand.</summary>
    internal static string? ProfileIn(ModSettingsGroup group)
    {
        foreach (string name in (string[])["light", "standard", "full"])
            if (group.Settings.All(st => st.Kind != ModSettingKind.Switch || ProfileWants(st.Key, name) is not { } want || st.Get() is bool on && on == want))
                return name;
        return null;
    }

    internal static void ApplyProfile(ModSettingsGroup group, string name)
    {
        if (name is not ("light" or "standard" or "full")) return;
        bool wasLoading = loading;
        loading = true; // ModSetting still updates its listeners, but write the settings file once.
        try
        {
            foreach (var setting in group.Settings)
            {
                if (setting.Kind != ModSettingKind.Switch) continue;
                bool? value = ProfileWants(setting.Key, name);
                if (value is { } desired && setting.Get() is bool current && current != desired) setting.Set(desired);
            }
        }
        finally
        {
            loading = wasLoading;
            if (ReferenceEquals(Group, group)) Save();
        }
    }

    /// <summary>One click on a setting's control: a switch flips, a slider moves one step (dir -1 or +1), a list goes to its next choice.</summary>
    public static void Step(string key, int dir)
    {
        if (Group?.Settings.FirstOrDefault(s => s.Key == key) is not { } s) return;
        try
        {
            switch (s.Kind)
            {
                case ModSettingKind.Switch:
                    s.Set(!(bool)(s.Get() ?? false));
                    break;
                case ModSettingKind.List:
                    var options = s.Options;
                    if (options.Count > 0) s.Set(options[(Math.Max(0, s.Choice) + (dir < 0 ? options.Count - 1 : 1)) % options.Count]);
                    break;
                default:
                    double step = s.Step > 0 ? s.Step : s.Whole ? 1 : (s.Max - s.Min) / 100;
                    s.Set(System.Convert.ToDouble(s.Get(), CultureInfo.InvariantCulture) + dir * step);
                    break;
            }
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings: {key} not changed ({e.GetBaseException().Message})");
        }
    }
}
