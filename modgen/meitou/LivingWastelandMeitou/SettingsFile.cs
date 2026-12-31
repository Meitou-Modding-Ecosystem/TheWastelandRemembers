// Our settings, changeable from our own window (the Settings tab) and kept between sessions.
//
// Meitou keeps a mod's setting values in meitou.user.json only when they are changed on its own Settings page. A change made from our window
// goes through the same ModSetting (so the page shows it at once) but Meitou would not keep it, so we keep every non-default value in a small
// file of our own (%LocalAppData%\Meitou\mods\<mod>.settings.txt, "key=value" lines) and put it back on load, after Meitou's. A change on
// Meitou's page is written there too (the group's Changed event), so the two never disagree for long.
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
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
            string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meitou");
            (path, string from) = Place(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"), home, modId, File.Exists);
            Load(from);
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings file: not read ({e.GetBaseException().Message})");
        }
        Remember();
        group.Changed += _ => Save();
    }

    /// <summary>Where the settings are kept, and the file to read now. In Meitou's data folder: a dedicated server is told which with
    /// MEITOU_DATA_DIR, and its image keeps nothing outside it. Settings saved in the usual place by an earlier build are still read.</summary>
    internal static (string Path, string From) Place(string? dataFolder, string home, string modId, Func<string, bool> exists)
    {
        string name = modId + ".settings.txt", usual = Path.Combine(home, "mods", name);
        if (string.IsNullOrWhiteSpace(dataFolder)) return (usual, usual);
        string own = Path.Combine(dataFolder, "mods", name);
        return (own, exists(own) ? own : usual);
    }

    /// <summary>Takes <paramref name="group"/> as our settings (Attach; world tests without the file).</summary>
    internal static void Use(ModSettingsGroup group)
    {
        Group = group;
        ownValues = null;
        ServerDecides = HandToServer(group);
        savedKept = 0;
        settling = 0;
        wasRuled = false;
        Remember();
        group.Changed += st =>
        {
            revision++;
            settling = SettleFrames;
            // a server's value coming or going is no choice of the player's: joining one with Heat off wiped every older choice under it (review 2026-12-31)
            bool rule = Ruled || wasRuled;
            wasRuled |= Ruled;
            if (!loading && !rule) Unfold(st.Key);
        };
    }

    /// <summary>Our file decides where there is one: what it doesn't name is at its default. Meitou keeps mods' settings too, and keeps a server's
    /// values as the player's own when they join one (seen on a real server, 2026-12-23).</summary>
    static void Load(string from)
    {
        if (!File.Exists(from) || Group is null) return;
        loading = true;
        try
        {
            TakeFolded(File.ReadAllLines(from));
            var named = File.ReadAllLines(from).Select(l => l.Split('=', 2)[0].Trim()).ToHashSet(StringComparer.Ordinal);
            foreach (var setting in Group.Settings.Where(s => !named.Contains(s.Key) && s.Text != DefaultText(s)))
                try { if (Parse(setting, DefaultText(setting)) is { } value) setting.Set(value); }
                catch (Exception e) { RecordHost.Log($"settings file: {setting.Key} not put back ({e.GetBaseException().Message})"); }
            foreach (var line in File.ReadAllLines(from))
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
        var before = File.ReadAllLines(from);
        if (FlippedOn(before) is { } off)
        {
            loading = true;
            try { foreach (var setting in Group.Settings.Where(s => off.Contains(s.Key))) setting.Set(false); }
            finally { loading = false; }
            if (off.Count > 0) RecordHost.Log("settings file: from an older build with a quiet profile, the prisoner features and nicknames stay off");
            Save();     // with the mark: asked once
        }
    }

    /// <summary>The line that says which build's defaults the file was written against. Older builds skip a name they don't know.</summary>
    internal const string DefaultsMark = "Defaults=2";

    /// <summary>The same for the build after dn, which folded 47 settings into others and turned on two that Light and Record only leave off.
    /// Written beside the older mark, which the builds before it look for.</summary>
    internal const string FoldedMark = "Defaults=3";

    /// <summary>Only what differs from the defaults is kept, so a default that changes changes under everyone who had picked it with a button.
    /// Build di turned the prisoner features and nicknames on: a file from before it that was set to Light or to Record only means them off.
    /// Null: the file is from this build or later.</summary>
    internal static IReadOnlySet<string>? FlippedOn(IReadOnlyCollection<string> lines)
    {
        if (lines.Any(l => l.Trim() == FoldedMark)) return null;
        bool sinceDi = lines.Any(l => l.Trim() == DefaultsMark);
        bool Has(string key, bool value) => lines.Any(l => l.Split('=', 2) is [var k, var v] && k.Trim() == key && bool.TryParse(v.Trim(), out bool b) && b == value);
        bool light = Has(nameof(LwSettings.LighterChecks), true) && Has(nameof(LwSettings.BarTalk), false) && Has(nameof(LwSettings.TownCriers), false) &&
            Has(nameof(LwSettings.LookoutCalls), false) && Has(nameof(LwSettings.RecordInPanels), false);
        bool recordOnly = Has(nameof(LwSettings.Jobs), false) && Has(nameof(LwSettings.Rivals), false) && Has(nameof(LwSettings.Heat), false) &&
            Has(nameof(LwSettings.Memorials), false) && Has(nameof(LwSettings.RememberOutposts), false);
        return light || recordOnly ? (sinceDi ? OnFromFolding : OnFromDi.Concat(OnFromFolding)).Where(key => !Has(key, true)).ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
    }

    static readonly string[] OnFromDi = [nameof(LwSettings.PrisonerCases), nameof(LwSettings.PrisonerRecovery)];
    static readonly string[] OnFromFolding = [nameof(LwSettings.SquadMemories), nameof(LwSettings.MapMarks)];

    // ---- settings that follow another one (LwSettings, [Folded]) ----

    static readonly (PropertyInfo Property, string Master, object? Default)[] foldedSettings = FindFolded();

    static (PropertyInfo, string, object?)[] FindFolded()
    {
        var fresh = new LwSettings();                                  // every master as a new player has it: read with them all on
        foreach (var p in typeof(LwSettings).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.GetCustomAttribute<SettingAttribute>() is not null &&
            p.Name is not (nameof(LwSettings.HudButton) or nameof(LwSettings.PlaytestDiagnostics)))) p.SetValue(fresh, true);
        return [.. typeof(LwSettings).GetProperties().Select(p => (p, p.GetCustomAttribute<FoldedAttribute>())).Where(x => x.Item2 is not null)
            .Select(x => (x.p, x.Item2!.Master, x.p.GetValue(fresh)))];
    }

    /// <summary>What the player had picked for a folded setting in an earlier build, where that isn't what it does now: still honoured, and still
    /// written to the file (an earlier build put back finds it), until they change the setting it follows or press Defaults or a profile.</summary>
    static readonly Dictionary<string, string> older = new(StringComparer.Ordinal);

    /// <summary>How many older choices still count.</summary>
    internal static int OlderChoices => older.Count;

    /// <summary>Whether part of what <paramref name="master"/> does is off by an older choice.</summary>
    internal static bool Partly(string master) => older.Count > 0 && foldedSettings.Any(f => f.Master == master && older.ContainsKey(f.Property.Name));

    static void TakeFolded(IEnumerable<string> lines)
    {
        Unfold(null);
        var said = lines.Select(l => l.Split('=', 2)).Where(l => l.Length == 2).ToLookup(l => l[0].Trim(), l => l[1].Trim(), StringComparer.Ordinal);
        foreach (var (property, _, normal) in foldedSettings)
        {
            if (said[property.Name].LastOrDefault() is not { } text) continue;
            object? value = property.PropertyType == typeof(bool) ? bool.TryParse(text, out bool on) ? on : null
                : int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : null;
            if (value is null || Equals(value, normal)) continue;
            property.SetValue(LwMod.Settings, value);
            older[property.Name] = text;
        }
        if (older.Count > 0) RecordHost.Log($"settings file: {older.Count} choices from an older build still count ({string.Join(", ", older.Select(o => $"{o.Key} {o.Value}"))})");
    }

    /// <summary>Drops the older choices under <paramref name="master"/> (null: all of them): those settings do what a new player's do.</summary>
    static bool Unfold(string? master)
    {
        bool any = false;
        foreach (var (property, under, normal) in foldedSettings)
        {
            if (master is not null && under != master || !older.Remove(property.Name)) continue;
            property.SetValue(LwMod.Settings, normal);
            any = true;
        }
        return any;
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
        nameof(LwSettings.NoticesPlace), nameof(LwSettings.NeckSlotX), nameof(LwSettings.NeckSlotY),
        nameof(LwSettings.RivalNameTags),
    };

    /// <summary>
    /// Meitou 0.53 and later: the settings the server owns are given to it (docs/modding.md, "Server-wide settings"). The server sends its values,
    /// keeps the player's own aside and gives them back, and only its host and admins can change one. Before that any player could change ours for
    /// everyone. Older versions keep our own way (NetBridge). By reflection: 0.17.3 doesn't have it.
    /// </summary>
    internal static bool ServerDecides { get; private set; }

    static bool HandToServer(ModSettingsGroup group)
    {
        if (typeof(ModSettingsGroup).GetMethod("MakeServerWide", [typeof(string[])]) is not { } give) return false;
        try
        {
            give.Invoke(group, [group.Settings.Select(st => st.Key).Where(key => !PlayersOwn.Contains(key)).ToArray()]);
            return true;
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings: not handed to the server ({e.GetBaseException().Message})");
            return false;
        }
    }

    static readonly PropertyInfo? ruled = typeof(ModSetting).GetProperty("Ruled");
    static readonly PropertyInfo? keptText = typeof(ModSetting).GetProperty("KeptText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    static readonly Func<ModSetting, bool>? getRuled = BindRuled();
    static readonly Func<ModSetting, string?>? getKeptText = BindKeptText();

    static Func<ModSetting, bool>? BindRuled()
    {
        if (ruled is null || ruled.PropertyType != typeof(bool)) return null;
        var st = Expression.Parameter(typeof(ModSetting), "st");
        return Expression.Lambda<Func<ModSetting, bool>>(Expression.Property(st, ruled), st).Compile();
    }

    static Func<ModSetting, string?>? BindKeptText()
    {
        if (keptText is null || keptText.PropertyType != typeof(string)) return null;
        var st = Expression.Parameter(typeof(ModSetting), "st");
        return Expression.Lambda<Func<ModSetting, string?>>(Expression.Property(st, keptText), st).Compile();
    }

    /// <summary>Whether a server's values stand in for the player's own now (Meitou 0.53 and later).</summary>
    internal static bool Ruled
    {
        get
        {
            if (!ServerDecides || Group is not { } group || ruled is null) return false;
            var settings = group.Settings;
            if (getRuled is not null)
            {
                for (int i = 0; i < settings.Count; i++)
                    if (getRuled(settings[i])) return true;
                return false;
            }
            for (int i = 0; i < settings.Count; i++)
                if (ruled.GetValue(settings[i]) is true) return true;
            return false;
        }
    }

    /// <summary>The player's own values while a server's stand in for them, else null: what our file is written from.</summary>
    static Dictionary<string, string>? Own() => ownValues is { } own ? Kept(own)
        : Ruled ? Group!.Settings.ToDictionary(st => st.Key, KeptText, StringComparer.Ordinal) : null;     // a host's and admins' changes on their own server are in it

    static string KeptText(ModSetting st) =>
        (getKeptText is not null ? getKeptText(st) : keptText?.GetValue(st) as string) ?? DefaultText(st);

    const int SettleFrames = 30;
    static int settling, frames, savedKept;

    static int KeptNow()
    {
        var hash = new HashCode();
        foreach (var st in Group!.Settings) hash.Add(KeptText(st), StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <summary>A server's values stood in at the last look: Meitou lets them go before it says a setting has changed.</summary>
    static bool wasRuled;

    /// <summary>
    /// The window's frame. While a server's values stand in, Meitou changes the player's own without a word: a host's click becomes theirs a frame
    /// after <c>Changed</c>, and its "Restore defaults" resets them (review 2026-12-28). So our file is written again when they differ from what it has.
    /// </summary>
    internal static void Settle()
    {
        wasRuled = Ruled;
        if (path is null || loading || !ServerDecides || Group is null) return;
        frames++;
        if (settling > 0) settling--;
        else if (frames % SettleFrames != 0) return;
        if (Ruled && KeptNow() != savedKept) Save();
    }

    // What this process last knew of the player's own window settings. A game hosted from the menu runs its server as a second process with the same
    // file: it wrote the look and the button's place it had started with over what the host had changed since (review 2026-12-28).
    static readonly Dictionary<string, string> known = new(StringComparer.Ordinal);

    static void Remember()
    {
        foreach (var st in Group?.Settings ?? []) if (PlayersOwn.Contains(st.Key)) known[st.Key] = st.Text;
    }

    /// <summary>The settings of the player's own that this process hasn't changed, as the file has them now (null: no file to read).</summary>
    static Dictionary<string, string>? Elsewhere()
    {
        if (path is null || Group is null || !File.Exists(path)) return null;
        var lines = File.ReadAllLines(path).Select(l => l.Split('=', 2)).Where(l => l.Length == 2).ToList();
        return Group.Settings.Where(st => PlayersOwn.Contains(st.Key) && known.TryGetValue(st.Key, out var was) && was == st.Text)
            .ToDictionary(st => st.Key, st => lines.LastOrDefault(l => l[0].Trim() == st.Key)?[1].Trim() ?? DefaultText(st), StringComparer.Ordinal);
    }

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
    /// settings come back when they play alone, and a change to one of their own saves theirs, not the server's (SWEEP.md F26).</summary>
    internal static void TakeServerValues(IReadOnlyDictionary<string, string> values)
    {
        if (Group is null || ServerDecides) return;         // Meitou has set them, and an admin's change on its way must not be undone
        if (ownValues is null)
        {
            if (path is not null && !File.Exists(path)) Save();     // the next start needs a file to tell the player's own values by
            ownValues = Group.Settings.ToDictionary(st => st.Key, st => st.Text, StringComparer.Ordinal);
        }
        Take(values, skipOwn: true);
    }

    static Dictionary<string, string>? ownValues;

    /// <summary>The player's own values as their file has them now. A game hosted from the menu runs its server as a second process with the same
    /// file, and saves there what the host changes for that game: the values from when they joined would undo it. <paramref name="joined"/> if the
    /// file can't be read.</summary>
    static Dictionary<string, string> Kept(Dictionary<string, string> joined)
    {
        try
        {
            if (Group is null || path is null || !File.Exists(path)) return joined;
            var lines = File.ReadAllLines(path).Select(l => l.Split('=', 2)).Where(l => l.Length == 2).ToList();
            return Group.Settings.ToDictionary(st => st.Key, st => lines.LastOrDefault(l => l[0].Trim() == st.Key)?[1].Trim() ?? DefaultText(st), StringComparer.Ordinal);
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings file: not read again ({e.GetBaseException().Message})");
            return joined;
        }
    }

    static string DefaultText(ModSetting setting) => Convert.ToString(setting.Default, CultureInfo.InvariantCulture) ?? "";

    /// <summary>A world of this game's own started (single player after a multiplayer session): the player's values come back.</summary>
    internal static void RestorePlayersValues()
    {
        if (ownValues is not { } own) return;
        own = Kept(own);
        ownValues = null;
        Take(own, skipOwn: true);                          // what's theirs was never replaced, and they may have changed it on the server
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
        if (!Ruled && Unfold(null)) Save();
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
            File.WriteAllLines(path, Lines(Group, Own(), Elsewhere()).Concat(older.Select(o => $"{o.Key}={o.Value}")).ToList().Append(DefaultsMark).Append(FoldedMark));
            foreach (var st in Group.Settings.Where(st => PlayersOwn.Contains(st.Key) && known.GetValueOrDefault(st.Key) != st.Text)) known[st.Key] = st.Text;
            if (Ruled) savedKept = KeptNow();
        }
        catch (Exception e)
        {
            RecordHost.Log($"settings file: not written ({e.GetBaseException().Message})");
        }
    }

    /// <summary>The lines of the settings file: what isn't at its default. On a server the page holds the server's values, so the settings the
    /// server owns are written as the player had them (<paramref name="kept"/>), and
    /// those another process may have changed as the file has them (<paramref name="elsewhere"/>).</summary>
    internal static IEnumerable<string> Lines(ModSettingsGroup group, IReadOnlyDictionary<string, string>? kept, IReadOnlyDictionary<string, string>? elsewhere = null) =>
        group.Settings.Select(s => (s, From: elsewhere?.ContainsKey(s.Key) == true ? elsewhere : PlayersOwn.Contains(s.Key) ? null : kept))
            .Select(p => (p.s, Text: p.From is null ? p.s.IsDefault ? null : p.s.Text
                : p.From.TryGetValue(p.s.Key, out var own) && !own.Equals(DefaultText(p.s), StringComparison.OrdinalIgnoreCase) ? own : null))
            .Where(l => l.Text is not null).Select(l => $"{l.s.Key}={l.Text}");

    /// <summary>Every setting back to its default.</summary>
    public static void Defaults()
    {
        bool server = Ruled;                                                   // the buttons are the server's there: the player's own stay as they are
        foreach (var s in Group?.Settings ?? []) if (!server || !PlayersOwn.Contains(s.Key)) s.Reset();
    }

    /// <summary>
    /// "Record only": every switch off and every amount at its lowest, except the ones that are the record itself (the window's button,
    /// logging, Recap moments): Living Wasteland as a plain squad record. Squad Record's own settings are all of that kind already.
    /// </summary>
    public static void RecordOnly()
    {
        bool server = Ruled;
        string[] keep = ["RecordButton", "HudButton", "RecordLook", "RecordHotkey", "NativeRecordHotkey", "NoticesPlace", "RecapMoments", "LogChanges", "PlaytestDiagnostics", "TitleMessages", "JobCap", "BarTalkPause", "NeckSlotX", "NeckSlotY", "ContractReach", "NewsReach"];
        foreach (var s in Group?.Settings ?? [])
        {
            if (keep.Contains(s.Key) || server && PlayersOwn.Contains(s.Key)) continue;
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
        nameof(LwSettings.OutlawCamps), nameof(LwSettings.ReputationPrices), nameof(LwSettings.HarassmentRaids), nameof(LwSettings.GuestBeds),
        nameof(LwSettings.SavedCharacterTags), nameof(LwSettings.TitlesInCharacterNames),
        // on only in Full. Valuable cargo, graves and the map's heat stay the player's own choice
    ];

    /// <summary>What a profile sets a switch to; null for a switch profiles leave alone.</summary>
    static bool? ProfileWants(string key, string name) => key switch
    {
        nameof(LwSettings.BarTalk) or nameof(LwSettings.TownCriers) or nameof(LwSettings.LookoutCalls) or nameof(LwSettings.RecordInPanels)
            or nameof(LwSettings.SquadMemories) or nameof(LwSettings.MapMarks) or nameof(LwSettings.PrisonerCases) or nameof(LwSettings.PrisonerRecovery) => name != "light",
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
                    // partly on by an older choice: the click turns the rest on, the next one turns it off
                    if (s.Get() is true && !Ruled && Unfold(key)) { revision++; Save(); break; }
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
