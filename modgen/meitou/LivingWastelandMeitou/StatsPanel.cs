// The squad record window: a "Squad record" button on the HUD opens a panel listing each member's numbers and titles, the crew's titles and
// the heat of the towns that remember you. The text is built in the tick (RecordHost.Panel); the interface only shows the latest copy.
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Game.Ui;
using Meitou.Simulation;
using System.Linq.Expressions;
using System.Reflection;

namespace LivingWasteland.MeitouMod;

public static class StatsPanel
{
    static readonly string[] Shown = ["fighting", "first aid", "working", "building", "hauling", "travelling", "sneak attacks", "looting", "teaching", "learning"];

    /// <summary>The panel's lines: one block per member, then the crew, then heat.</summary>
    public static string Text(LwDeeds deeds, World world, ISet<string> occupied)
    {
        var here = world.Characters;
        var present = new HashSet<string>(StringComparer.Ordinal);
        var hot = here.Previous;
        for (int s = 0; s < hot.Length; s++)
            // A body stays in the world after death. Its record belongs on the Fallen tab.
            if (hot[s].Alive && here.Cold(s) is { IsPlayer: true, Medical.Dead: false } c && !OtherModsPeople.Runs(world, c))
                present.Add(deeds.Who(c));

        return Text(deeds, occupied, present);
    }

    internal static string Text(LwDeeds deeds, ISet<string> occupied, ISet<string> present)
    {
        var record = deeds.Record;
        var lines = new List<string>();
        // a new game: what to look for (gone once the squad has a little history)
        if (record.History.Count < 4)
        {
            lines.Add("!!#The Wasteland Remembers");
            lines.Add("!!This window keeps your squad's story: what each of you has done, the titles you earn, who you lost.");
            lines.Add("!!Win a fight and leave someone alive, and they may not forget it. Rivals come back.");
            lines.Add("!!Listen in towns and bars: the talk is about what really happens, and it fills the Atlas tab.");
            lines.Add("!!Nearly everything can be turned down or off in the Settings tab.");
            lines.Add("");
        }
        foreach (var (name, m) in record.Members.Where(p => present.Contains(p.Key)))
        {
            lines.AddRange(Member(record, name, m));
            lines.Add("");
        }
        lines.Add("-- The squad --");
        lines.Add(record.CrewTitles.Count == 0 ? "Known as: no name yet" : "Known as: " + string.Join(", ", record.CrewTitles.Select(record.TitleName)));
        if (record.NamedDead.Count > 0) lines.Add("Named dead: " + string.Join(", ", record.NamedDead));
        lines.Add("");
        lines.AddRange(Heat(deeds.Heat, occupied));
        if (OutpostMemories.DefenceSummary is { Length: > 0 } defence)
        {
            lines.Add("");
            lines.Add("-- Outpost defences --");
            lines.Add(defence);
        }
        return string.Join("\n", lines);
    }

    /// <summary>The Record tab's table: one row per member here, as shown on their block.</summary>
    internal static IReadOnlyList<RecordView.MemberRow> Table(SquadRecord record, ISet<string> present) =>
        [.. record.Members.Where(p => present.Contains(p.Key)).Select(p => new RecordView.MemberRow(record.Display(p.Key), p.Value.Kills,
            p.Value.Knockouts, p.Value.Fights, p.Value.FightsWon, p.Value.TimesDowned, p.Value.DamageDealt,
            (p.Value.Distance + p.Value.Ridden + p.Value.Sailed) / 10000, p.Key))];

    static string N(long n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    /// <summary>One member's block: a header (name, titles), then labelled lines, each only when there is something to say.</summary>
    public static IEnumerable<string> Member(SquadRecord record, string name, MemberRecord m)
    {
        string titles = m.Titles.Count == 0 ? "" : ": " + string.Join(", ", m.Titles.Select(record.TitleName));
        yield return $"-- {record.Display(name)}{titles} --";

        var combat = new List<string>();
        if (m.Kills > 0)
        {
            var extra = new List<string>();
            if (m.LeadersKilled > 0) extra.Add(N(m.LeadersKilled, "leader", "leaders"));
            if (m.NamedKills > 0) extra.Add($"{m.NamedKills} named");
            combat.Add(N(m.Kills, "kill", "kills") + (extra.Count > 0 ? $" ({string.Join(", ", extra)})" : ""));
        }
        if (m.Knockouts > 0) combat.Add(N(m.Knockouts, "knockout", "knockouts"));
        if (m.LimbsCut > 0) combat.Add(N(m.LimbsCut, "limb cut off", "limbs cut off"));
        if (m.DamageDealt >= 1) combat.Add($"{m.DamageDealt:0} damage dealt");
        if (m.Fights > 0) combat.Add($"{N(m.Fights, "fight", "fights")} ({m.FightsWon} won, {N(m.LastStands, "last stand", "last stands")})");
        yield return "Combat:   " + (combat.Count > 0 ? string.Join("   ", combat) : "nothing yet");

        var wounds = new List<string>();
        if (m.DamageTaken >= 1) wounds.Add($"{m.DamageTaken:0} damage taken");
        if (m.TimesDowned > 0) wounds.Add($"downed {N(m.TimesDowned, "time", "times")}");
        if (m.LimbsLost > 0) wounds.Add(N(m.LimbsLost, "limb lost", "limbs lost"));
        if (wounds.Count > 0) yield return "Wounds:   " + string.Join("   ", wounds);

        if (m.Kills > 0) yield return "Most killed:   " + string.Join(", ", m.KillsBy.OrderByDescending(p => p.Value).Take(3).Select(p => $"{p.Key} {p.Value}"));

        var travel = new List<string> { $"walked {m.Distance / 10000:0.0} km" };
        if (m.Ridden > 0) travel.Add($"rode {m.Ridden / 10000:0.0} km");
        if (m.Sailed > 0) travel.Add($"sailed {m.Sailed / 10000:0.0} km");
        yield return "Travel:   " + string.Join("   ", travel);

        var time = Shown.Where(a => m.SecondsOf(a) >= 60).Select(a => $"{a} {Hours(m.SecondsOf(a))}").ToList();
        if (time.Count > 0) yield return "Time spent:   " + string.Join("   ", time);
        if (m.Apprentices > 0 || m.MasterLessons > 0)
        {
            var parts = new List<string>();
            if (m.Apprentices > 0) parts.Add($"taught {N(m.Apprentices, "squadmate", "squadmates")} all they know of a trade");
            if (m.MasterLessons > 0) parts.Add(N(m.MasterLessons, "lesson from a master", "lessons from masters"));
            yield return "Teaching:   " + string.Join("   ", parts);
        }
        if (m.AidCharges > 0)
            yield return $"First aid:   {m.AidCharges:0.##} kit charges used   {N(m.AidKitsFinished, "kit finished", "kits finished")}";

        if (m.Bites > 0 || m.Crafted > 0)
        {
            var parts = new List<string>();
            if (m.Bites > 0) parts.Add($"{m.Food:0} food eaten ({N(m.Bites, "bite", "bites")})");
            if (m.Crafted > 0) parts.Add($"{m.Crafted} crafted (" + string.Join(", ", m.CraftedBy.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")) + ")");
            yield return "Food and crafting:   " + string.Join("   ", parts);
        }
    }

    public static IEnumerable<string> Heat(HeatMap heat, ISet<string> occupied)
    {
        var towns = heat.All().Take(6).ToList();
        if (towns.Count == 0)
        {
            yield return "-- Heat --";
            yield return "No town remembers you.";
            yield break;
        }
        yield return "-- Heat (fades while you stay away; blood fades slower) --";
        foreach (var (town, faction, crime, blood) in towns)
        {
            double total = Math.Min(HeatMap.Max, crime + blood);
            string where = occupied.Contains(town) ? "  (you are here: not fading)" : "";
            yield return $"   {town} ({faction}): {HeatMap.Tier(total)} {total:0}  [crime {crime:0}, blood {blood:0}]{where}";
        }
    }


    static string Hours(double seconds) => seconds >= 3600 ? $"{seconds / 3600:0.0} h" : $"{seconds / 60:0} min";
}

/// <summary>
/// The HUD button and the window: two views (the record, the title catalog), each in pages that fit the window. Laid out the way the working
/// windows of other Meitou mods are (KUO's CHRONICLE): every node at an absolute position worked out from the screen (UiFrameContext.Viewport),
/// sizes and text scaled to the screen height, the game's default font, styles registered as they are first needed.
/// </summary>
public sealed class StatsUi(string id = "livingwasteland") : IUiExtension
{
    internal static volatile bool open;
    static volatile bool earnedOnly;   // the Titles page: only the titles someone holds
    static volatile int tab;   // 0 record, 1 titles, 2 history, 3 fallen
    static readonly string[] TabArgs = ["record", "titles", "history", "fallen", "atlas", "settings", "squads", "active", "jobs"];   // tab number -> its argument

    /// <summary>Where the button sits (a settings choice). "Top right, lower" sits below the FEEDBACK button and other mods' top-right buttons.</summary>
    public static readonly string[] Positions = ["Auto", "Top, by Feedback", "Top right, lower", "Top right", "Top left, lower", "Top left", "Hidden"];

    public static volatile string Position = Positions[0];

    /// <summary>A saved choice as one of today's. "Top, beside Feedback" was the default until the build after dn and did what Auto does now; whoever has
    /// it saved keeps that, not a second button (the owner, 2026-12-29: picking it did nothing while the TWR button showed).</summary>
    internal static string Place(string saved) => Positions.Contains(saved) ? saved : Positions[0];

    /// <summary>The square button above the HUD's build button (a setting; on by default).</summary>
    public static volatile bool ShowHudButton = true;

    static readonly System.Numerics.Vector4 WindowBg = new(0.07f, 0.065f, 0.055f, 0.94f), HeaderBg = new(0.13f, 0.115f, 0.09f, 1f),
        ButtonBg = new(0.16f, 0.14f, 0.11f, 0.95f), ButtonHover = new(0.26f, 0.23f, 0.17f, 1f), ButtonDown = new(0.34f, 0.29f, 0.2f, 1f),
        TabOn = new(0.36f, 0.3f, 0.19f, 1f), Ink = new(0.92f, 0.9f, 0.84f, 1f), Muted = new(0.68f, 0.65f, 0.58f, 1f), Line = new(0.4f, 0.35f, 0.26f, 1f),
        SearchBg = new(0.1f, 0.09f, 0.075f, 1f), FoldBg = new(0.1f, 0.09f, 0.07f, 0.9f), CardBg = new(0.11f, 0.1f, 0.08f, 0.85f),
        Rust = new(0.62f, 0.33f, 0.18f, 1f);

    readonly Dictionary<string, string> styles = [];
    static readonly MethodInfo? addScreenControls = typeof(UiRegistration).GetMethods().FirstOrDefault(method =>
        method.Name == "AddScreenControls" && method.GetParameters() is [_, _, _, var callback] &&
        callback.ParameterType.GenericTypeArguments is [_, var result] && result == typeof(UiNode));
    static readonly Type? screenContext = addScreenControls?.GetParameters()[3].ParameterType.GenericTypeArguments[0];
    static readonly PropertyInfo? screenAnchor = screenContext?.GetProperty("Anchor"), screenFrame = screenContext?.GetProperty("Frame");
    // Compiled once so the per-frame HUD callbacks do not box UiRect via PropertyInfo.GetValue.
    static readonly Func<object, UiRect>? getScreenAnchor =
        screenContext is not null && screenAnchor is { PropertyType: var at } && at == typeof(UiRect)
            ? CompileGetter<UiRect>(screenContext, screenAnchor) : null;
    static readonly Func<object, UiFrameContext>? getScreenFrame =
        screenContext is not null && screenFrame is { PropertyType: var ft } && ft == typeof(UiFrameContext)
            ? CompileGetter<UiFrameContext>(screenContext, screenFrame) : null;
    static Func<object, T> CompileGetter<T>(Type declaring, PropertyInfo prop)
    {
        var arg = Expression.Parameter(typeof(object), "ctx");
        return Expression.Lambda<Func<object, T>>(Expression.Property(Expression.Convert(arg, declaring), prop), arg).Compile();
    }
    UiRegistration? reg;
    string overviewOpen = "";
    // when the native overview (map, factions, research) shows our tab-row launcher, the HUD button hides: seen in play (2026-12-04), two
    // "Squad record" buttons at once with the map open
    long overviewSeen = long.MinValue / 2;
    bool OverviewShowing => Environment.TickCount64 - overviewSeen < 250;
    // play test cr (2026-12-09): the old "Squad record" button stayed on screen beside the new TWR button. It hides while either of the
    // new buttons (the one above the build button, or the one on Meitou's native HUD) was drawn in the last quarter second
    static long hudButtonSeen = long.MinValue / 2;
    static bool HudButtonShowing => Environment.TickCount64 - hudButtonSeen < 1000;

    /// <summary>The native HUD button's lit state; asking it means the native HUD is drawing the button this frame, in sight or scrolled away.</summary>
    public static bool NativeButtonActive()
    {
        if (NativeHudButton.InSight) hudButtonSeen = Environment.TickCount64;
        return open;
    }
    string toggle = "", close = "", view = "", pick = "", change = "", preset = "", export = "", earned = "", search = "", clear = "", about = "";
    string exportChronicle = "";
    string? aboutKey;
    string roleAct = "", homeAct = "", pickAct = "";
    string exportPlaytest = "", markPlaytest = "";
    string dismissJob = "", confirmDismiss = "", cancelDismiss = "";
    (int World, JobRow Row)? pendingDismiss;
    int? roleMenu;          // the squad whose role drop-down is open
    string lastQuery = "";
    string? exported;       // where the last export went (or why it did not)
    string? entry;          // the Atlas entry open, null for the list
    int ids;

    // what the window remembers while the game runs (forgotten when another world loads): each tab's page and search, the sections the
    // player opened or shut, the Atlas entries walked through by "See also"
    string empty = "", fold = "", tableAct = "", sortBy = "", showMember = "", historyWho = "", historyKind = "";
    string sortAct = "", nearAct = "", pinAct = "", markRead = "";
    readonly HashSet<string> scrolled = new(StringComparer.Ordinal);   // the lists drawn in this world, by id
    (string Id, float View, float Content)? pane;                      // the open tab's list, for the keys
    readonly Dictionary<int, string> queryOf = [];
    readonly Dictionary<int, Dictionary<string, bool>> foldsOf = [];
    readonly Stack<string> trail = new();
    int foldsVersion;
    bool tableView, nearOnly, sortFlip, wasOpen;
    int sortColumn, world = -1;
    string? memberFilter, kindFilter;   // memberFilter: the squadmate's record key (two of one name have two keys)

    /// <summary>The squadmate History is filtered to, while they are still in the squad (one who left goes back to everyone).</summary>
    RecordView.MemberChoice? Who => memberFilter is null ? null : RecordView.MemberChoices(RecordHost.Members).Find(c => c.Key == memberFilter);
    // the History member drop-down (roadmap 2.89, promised to Bric3d): open, and the first name shown when the squad is longer than the list
    bool whoOpen;
    int whoScroll;
    string historyPick = "", whoScrollAct = "";
    const int WhoRows = 10;
    RecordView.AtlasSort atlasSort;
    string? lastTop;                // the newest History line when the window last closed
    List<string>? since;            // "since you last looked", worked out as the window opens
    static volatile string? pendingKey;

    public string Id => id;

    public void Register(UiRegistration r)
    {
        reg = r;
        NightlyHooks.RegisterUi(r, LwMod.Log);
        RivalOffers.RegisterUi(r);
        PrisonerMenu.Register(r);
        OutpostTownPanel.Register(r, LwMod.Log);
        PanelLines.Register(r, LwMod.Log);
        CharacterTitleDisplay.Register(r);
        RivalNameTags.Register(r);
        RecordLanguage.Register(r, LwMod.Log);
        MissingLetters.Register(r, LwMod.Log);
        CustodyStatusPanel.Register(r);
        GuestBedPanel.Register(r);
        GravePanel.Register(r);
        toggle = r.RegisterAction("toggle", _ => open = !open);
        close = r.RegisterAction("close", _ => open = false);
        view = r.RegisterAction("view", c => ShowTab(Math.Max(0, Array.IndexOf(TabArgs, c.Argument))));
        export = r.RegisterAction("export", _ => exported = Export(chronicle: false));
        exportChronicle = r.RegisterAction("export-chronicle", _ => exported = Export(chronicle: true));
        earned = r.RegisterAction("earned", _ => { earnedOnly = !earnedOnly; ToTop(); });
        empty = r.RegisterAction("empty", _ => whoOpen = false);       // a click on the window's own space, or a list's
        fold = r.RegisterAction("fold", c =>
        {
            if (c.Argument.Length < 2) return;
            if (!foldsOf.TryGetValue(tab, out var folds)) foldsOf[tab] = folds = new(StringComparer.Ordinal);
            folds[c.Argument[1..]] = c.Argument[0] == '1';
            foldsVersion++;
        });
        tableAct = r.RegisterAction("table", _ => { tableView = !tableView; });
        sortBy = r.RegisterAction("sort-by", c =>
        {
            if (!int.TryParse(c.Argument, out int column)) return;
            sortFlip = column == sortColumn && !sortFlip;
            sortColumn = column;
        });
        showMember = r.RegisterAction("show-member", c => { tableView = false; UiInput.Query = c.Argument.ToLowerInvariant(); ToTop(); });
        historyWho = r.RegisterAction("history-who", _ =>
        {
            whoOpen = !whoOpen;
            if (whoOpen)
            {
                var names = RecordView.MemberChoices(RecordHost.Members);
                int at = memberFilter is null ? -1 : names.FindIndex(n => n.Key == memberFilter);
                whoScroll = Math.Clamp(at + 1 - WhoRows / 2, 0, Math.Max(0, names.Count + 1 - WhoRows));   // the current choice in view
            }
        });
        historyPick = r.RegisterAction("history-pick", c =>
        {
            memberFilter = c.Argument.Length == 0 ? null : c.Argument;
            whoOpen = false;
            ToTop();
        });
        whoScrollAct = r.RegisterAction("history-who-scroll", c =>
        {
            int step = WheelOf(c) is float steps && steps != 0 ? (steps > 0 ? -1 : 1) : int.TryParse(c.Argument, out int by) ? by : 0;
            whoScroll = Math.Max(0, whoScroll + step);   // the list clamps it to the squad's length
        });
        historyKind = r.RegisterAction("history-kind", _ =>
        {
            var kinds = RecordView.HistoryKinds.Select(k => k.Name).ToList();
            int at = kindFilter is null ? -1 : kinds.IndexOf(kindFilter);
            kindFilter = at + 1 < kinds.Count ? kinds[at + 1] : null;
            ToTop();
        });
        sortAct = r.RegisterAction("atlas-sort", _ => { atlasSort = (RecordView.AtlasSort)(((int)atlasSort + 1) % RecordView.SortNames.Length); ToTop(); });
        nearAct = r.RegisterAction("atlas-near", _ => { nearOnly = !nearOnly; ToTop(); });
        pinAct = r.RegisterAction("atlas-pin", c => RecordHost.AtlasAsks.Enqueue(("pin", c.Argument, 0)));
        markRead = r.RegisterAction("atlas-read", _ => RecordHost.AtlasAsks.Enqueue(("seen-all", "", 0)));
        // in a multiplayer player's game the presets and the server's settings are asked of the server (NetBridge); the window's own stay here.
        // Meitou 0.53 and later: set here, and Meitou sends it for the host or an admin and puts it back for anyone else
        preset = r.RegisterAction("preset", c => { if (!NetBridge.Replica || SettingsFile.ServerDecides || !NetBridge.Send("preset", c.Argument, 0, 0)) SettingsFile.Preset(c.Argument); });
        change = r.RegisterAction("set", c =>
        {
            int bar = c.Argument.LastIndexOf('|');
            if (bar <= 0) return;
            string key = c.Argument[..bar];
            int dir = c.Argument[(bar + 1)..] == "-" ? -1 : 1;
            if (NetBridge.Replica && !SettingsFile.ServerDecides && !SettingsFile.PlayersOwn.Contains(key) && NetBridge.Send("setting", key, dir, 0)) return;
            SettingsFile.Step(key, dir);
        });
        pick = r.RegisterAction("atlas", c => Open(c.Argument));
        // the box's text after each letter; a click on it only gives it the keys, and Enter lets them go
        search = r.RegisterAction("search", c => { if (KindOf(c) == "Text") UiInput.Query = ScrollPane.Typed(c); });
        clear = r.RegisterAction("clear", _ => UiInput.Query = "");
        about = r.RegisterAction("about", c => aboutKey = aboutKey == c.Argument ? null : c.Argument);
        dismissJob = r.RegisterAction("jobs-dismiss", c =>
        {
            pendingDismiss = null;
            if (JobsPage.Rows.FirstOrDefault(row => JobKey(row) == c.Argument) is { } row)
                pendingDismiss = (RecordHost.World, row);
        });
        confirmDismiss = r.RegisterAction("jobs-confirm-dismiss", _ =>
        {
            if (pendingDismiss is { } choice && choice.World == RecordHost.World) JobsPage.RequestDismiss(choice.Row);
            pendingDismiss = null;
        });
        cancelDismiss = r.RegisterAction("jobs-cancel-dismiss", _ => pendingDismiss = null);
        markPlaytest = r.RegisterAction("mark-playtest", _ =>
        {
            if (!PlaytestLog.Enabled) return;
            PlaytestLog.Control("", "player marked test point");
            exported = "Test point marked.";
        });
        exportPlaytest = r.RegisterAction("export-playtest", _ => exported = ExportPlaytest());
        roleAct = r.RegisterAction("role", c => { if (int.TryParse(c.Argument, out int id)) roleMenu = roleMenu == id ? null : id; });
        pickAct = r.RegisterAction("pickrole", c =>
        {
            int bar = c.Argument.IndexOf('|');
            if (bar > 0 && int.TryParse(c.Argument[..bar], out int id) && int.TryParse(c.Argument[(bar + 1)..], out int choice)) SquadRoles.SetRole(id, choice);
            roleMenu = null;
        });
        homeAct = r.RegisterAction("home", c => { if (int.TryParse(c.Argument, out int id)) SquadRoles.ToggleHome(id); });
        r.Contribute(UiSlots.Overlay, Build);
        RegisterOverview(r);
    }

    /// <summary>Another tab, where the player left it: its page and its search.</summary>
    void ShowTab(int next)
    {
        if (next == tab) { if (tab == 4 && entry is not null) Open(""); return; }
        queryOf[tab] = UiInput.Query;
        tab = next;
        entry = null;
        whoOpen = false;
        trail.Clear();
        UiInput.Query = queryOf.GetValueOrDefault(next) ?? "";
        lastQuery = UiInput.Query.Trim();
    }

    /// <summary>An Atlas entry ("" the list, "&lt;" the entry before): read, so its "new" mark goes.</summary>
    void Open(string key)
    {
        if (key == "<" && trail.Count > 0) key = trail.Pop();
        else if (key == "<") key = "";
        else if (key.Length > 0 && entry is not null) trail.Push(entry);
        if (key.Length == 0)
        {
            entry = null;
            trail.Clear();
            return;                                 // the list is where it was left: Meitou keeps each list's place
        }
        entry = key;
        ToTop();
        var label = RecordView.Links(RecordHost.AtlasList).FirstOrDefault(l => l.Key == key).Label;
        if (label is not null) RecordHost.AtlasAsks.Enqueue(("seen", key, RecordView.Fingerprint(label, RecordHost.AtlasPages.GetValueOrDefault(key))));
    }

    // Meitou 0.23+: a node asks for wheel events (UiNode.Pointer) and the action reads them (UiActionContext.Wheel). Found by name so the
    // window still loads on older Meitou, where the page buttons and keys do the same.
    static readonly PropertyInfo? PointerProp = typeof(UiNode).GetProperty("Pointer");
    static readonly object? WheelFlag = PointerProp is { PropertyType.IsEnum: true } p && Enum.GetNames(p.PropertyType).Contains("Wheel")
        ? Enum.Parse(p.PropertyType, "Wheel") : null;
    static readonly PropertyInfo? WheelSteps = typeof(UiActionContext).GetProperty("Wheel");

    static void Wheel(UiNode node)
    {
        try { if (WheelFlag is not null) PointerProp!.SetValue(node, WheelFlag); }
        catch { }
    }

    static readonly PropertyInfo? EventKind = typeof(UiActionContext).GetProperty("Kind");
    static string KindOf(UiActionContext c) => EventKind?.GetValue(c)?.ToString() ?? "";

    /// <summary>The open tab's list: each tab, and an Atlas entry, keeps its own place.</summary>
    string PaneId => reg!.Key($"list-{TabArgs[Math.Clamp(tab, 0, TabArgs.Length - 1)]}{(tab == 4 && entry is not null ? "-entry" : tab == 0 && tableView ? "-table" : "")}");

    void ToTop() { if (ScrollPane.Available) ScrollPane.To(reg!, PaneId, 0); }

    /// <summary>The open tab's scrolling list. <paramref name="from"/> and <paramref name="to"/>: the part of it to draw, a view's height more
    /// each way, so a fast scroll shows no gap.</summary>
    UiNode Pane(UiNode win, float x, float y, float w, float h, float content, float s, out float from, out float to)
    {
        string id = PaneId;
        scrolled.Add(id);
        h = Math.Max(24 * s, h);
        float at = Math.Clamp(ScrollPane.Offset(reg!, id), 0, Math.Max(0, content - h));
        (from, to) = (at - h, at + 2 * h);
        pane = (id, h, content);
        var list = ScrollPane.Make(id, id + "-end", x, y, w, h, content, 66 * s, empty);
        win.Children.Add(list);
        return list;
    }

    static float? WheelOf(UiActionContext c) => WheelSteps?.GetValue(c) as float?;

    /// <summary>A key the window takes while it is open and the search box is not (UiInput): PgUp, PgDn, Home, End, Esc.</summary>
    internal static bool TakesKey(string key) => key is "PageUp" or "PageDown" or "Home" or "End" or "Escape";

    internal static void Key(string key) => pendingKey = key;

    void Keys()
    {
        if (Interlocked.Exchange(ref pendingKey, null) is not { } key) return;
        switch (key)
        {
            case "PageUp": Scroll(at => at - pane!.Value.View * 0.9f); break;
            case "PageDown": Scroll(at => at + pane!.Value.View * 0.9f); break;
            case "Home": Scroll(_ => 0); break;
            case "End": Scroll(_ => pane!.Value.Content); break;
            case "Escape":
                if (whoOpen) whoOpen = false;
                else if (UiInput.Typing && UiInput.Query.Length > 0) UiInput.Query = "";     // the first Esc empties the search box
                else if (tab == 4 && entry is not null) Open(trail.Count > 0 ? "<" : "");
                else open = false;
                break;
        }
    }

    void Scroll(Func<float, float> to)
    {
        if (pane is not { } p || !ScrollPane.Available) return;
        ScrollPane.To(reg!, p.Id, Math.Clamp(to(ScrollPane.Offset(reg!, p.Id)), 0, Math.Max(0, p.Content - p.View)));
    }

    /// <summary>A new world forgets the last one's pages, searches and marks; the window's opening and closing set "since you last looked".</summary>
    void Remember()
    {
        if (world != RecordHost.World)
        {
            world = RecordHost.World;
            foreach (string id in scrolled) ScrollPane.To(reg!, id, 0);
            scrolled.Clear(); queryOf.Clear(); foldsOf.Clear(); trail.Clear();
            entry = null;
            memberFilter = kindFilter = null;
            lastTop = null;
            since = null;
            UiInput.Query = "";
            lastQuery = "";
            foldsVersion++;
        }
        if (open == wasOpen) return;
        if (open && !wasOpen)
        {
            var history = RecordHost.HistoryText.Split('\n');
            int fresh = RecordView.NewSince(history, lastTop);
            var seen = RecordHost.AtlasSeen;
            var pages = RecordHost.AtlasPages;
            int atlasNew = seen is null ? 0 : RecordView.Links(RecordHost.AtlasList)
                .Count(l => !seen.TryGetValue(l.Key, out int was) || was != RecordView.Fingerprint(l.Label, pages.GetValueOrDefault(l.Key)));
            since = null;
            if (fresh > 0 || atlasNew > 0)
            {
                var parts = new List<string>();
                if (fresh > 0) parts.Add(fresh == 1 ? "1 new line in History" : $"{fresh} new lines in History");
                if (atlasNew > 0) parts.Add(atlasNew == 1 ? "1 Atlas entry new or changed" : $"{atlasNew} Atlas entries new or changed");
                since = ["Since you last looked: " + string.Join(", ", parts) + "."];
                since.AddRange(history.Take(Math.Min(fresh, 3)).Select(l => "   " + l));
            }
        }
        else if (!open && wasOpen)
        {
            string text = RecordHost.HistoryText;
            int nl = text.IndexOf('\n');
            string first = nl >= 0 ? text[..nl] : text;
            if (first != "No world yet.") lastTop = first;
        }
        wasOpen = open;
    }

    void RegisterOverview(UiRegistration registration)
    {
        if (addScreenControls is null || screenAnchor is null || screenFrame is null) return;
        try
        {
            var parameters = addScreenControls.GetParameters();
            var placement = Enum.Parse(parameters[2].ParameterType, "Right");
            var callback = Delegate.CreateDelegate(parameters[3].ParameterType, this,
                typeof(StatsUi).GetMethod(nameof(BuildOverview), BindingFlags.Instance | BindingFlags.NonPublic)!);
            overviewOpen = registration.RegisterAction("overview-open", _ => open = true);
            addScreenControls.Invoke(registration, ["overview", "TabsMain", placement, callback]);
            // trial (2026-12-06): a square button the build button's size, just above it (the first try, above the floor selector, looked
            // out of place)
            var above = Enum.Parse(parameters[2].ParameterType, "Above");
            var hudCallback = Delegate.CreateDelegate(parameters[3].ParameterType, this,
                typeof(StatsUi).GetMethod(nameof(BuildShortcut), BindingFlags.Instance | BindingFlags.NonPublic)!);
            addScreenControls.Invoke(registration, ["hud", "BuildButton", above, hudCallback]);
        }
        catch (Exception error)
        {
            RecordHost.Log($"squad record: overview launcher unavailable ({error.GetBaseException().Message})");
        }
    }

    UiNode? BuildOverview(object context)
    {
        UiRect anchor;
        UiFrameContext frame;
        if (getScreenAnchor is not null && getScreenFrame is not null)
        {
            anchor = getScreenAnchor(context);
            frame = getScreenFrame(context);
        }
        else if (screenAnchor?.GetValue(context) is UiRect a && screenFrame?.GetValue(context) is UiFrameContext f)
        {
            anchor = a;
            frame = f;
        }
        else return null;

        overviewSeen = Environment.TickCount64;
        var screen = frame.Viewport;
        float scale = Math.Clamp(screen.Height / 1080f, 0.75f, 2.5f);
        float width = 130 * scale, height = 26 * scale, gap = 6 * scale;
        float right = anchor.X + anchor.Width, bottom = anchor.Y + anchor.Height;
        float screenRight = screen.X + screen.Width, screenBottom = screen.Y + screen.Height;
        if (screen.Width < width + gap * 2 || screen.Height < height + gap * 2) return null;
        float x, y = Math.Clamp(anchor.Y, screen.Y + gap, screenBottom - height - gap);
        if (right + gap + width <= screenRight) x = right + gap;
        else if (anchor.X - gap - width >= screen.X) x = anchor.X - gap - width;
        else
        {
            x = Math.Clamp(right - width, screen.X + gap, screenRight - width - gap);
            if (anchor.Y - gap - height >= screen.Y) y = anchor.Y - gap - height;
            else if (bottom + gap + height <= screenBottom) y = bottom + gap;
            else return null;
        }

        // Right placement clips to the viewport, so other clear edges can use negative offsets from the right edge.
        return new UiNode(reg!.Key("overview-record"), UiNodeKind.Button)
        {
            Placement = new UiPlacement(width, height, x - right, y - anchor.Y),
            Style = Style(open ? "tabOn" : "button", scale), Text = Shown("Squad record"), Action = overviewOpen, Pickable = true,
        };
    }

    /// <summary>The same square button in the Meitou style, whose HUD takes no mod buttons round its build button: ours is drawn over it, the
    /// build button's size, just above where the HUD last drew that.</summary>
    UiNode? ShortcutOnDock(UiRect screen)
    {
        if (!ShowHudButton || UiInput.BuildButton is not { } at || at.Height <= 0) return null;
        float gap = at.Height * 0.12f, y = at.Y - gap - at.Height;
        if (y < screen.Y) y = at.Y + at.Height * (1 + (6 + 204) / 38f) + gap;      // the dock moved to the top of the screen: under it (its strip is 38 high, the rest 6 + 204)
        if (y + at.Height > screen.Y + screen.Height || Environment.TickCount64 - OutpostMemories.LineShownAt < 500) return null;
        hudButtonSeen = Environment.TickCount64;
        return Node(at.X - screen.X, y - screen.Y, at.Width, at.Height, Style(open ? "tabOn" : "native", Math.Clamp(screen.Height / 1080f, 0.75f, 2.5f)),
            UiNodeKind.Button, ShortcutLabel, toggle);
    }

    const string ShortcutLabel = "TWR";    // it opens the whole of TWR's window (jobs, Atlas, settings), not just the record

    /// <summary>The square button just above the HUD's build button, the same size as it.</summary>
    UiNode? BuildShortcut(object context)
    {
        if (!ShowHudButton) return null;
        UiRect anchor;
        UiFrameContext frame;
        if (getScreenAnchor is not null && getScreenFrame is not null)
        {
            anchor = getScreenAnchor(context);
            frame = getScreenFrame(context);
        }
        else if (screenAnchor?.GetValue(context) is UiRect a && screenFrame?.GetValue(context) is UiFrameContext f)
        {
            anchor = a;
            frame = f;
        }
        else return null;
        float scale = Math.Clamp(frame.Viewport.Height / 1080f, 0.75f, 2.5f), gap = 3 * scale;
        if (anchor.Y - anchor.Height < frame.Viewport.Y || anchor.Height <= gap * 2) return null;
        float bw = anchor.Width, bh = anchor.Height;
        if (Environment.TickCount64 - OutpostMemories.LineShownAt < 500) return null;   // the town panel is over this spot
        hudButtonSeen = Environment.TickCount64;
        if (Look == "Plain")
            return new UiNode(reg!.Key("hud-rec"), UiNodeKind.Button)
            {
                Placement = new UiPlacement(bw, bh - gap, 0, 0), Style = Style("native", scale), Text = ShortcutLabel, Action = toggle, Pickable = true,
            };
        // the vanilla look: the button on the same rusted plate the build button sits on (Kenshi_BuildPanelSkin, 96 x 67 round a 72 x 52
        // button). Play test cr (2026-12-09): the button was shorter than the build button by the gap and its plate overlapped the build
        // button's, so it looked off centre. Now the same size as the build button, centred on its own plate, the plate resting on the
        // build button's plate (lifted by both plates' margins).
        var (px, py, pw, ph) = HudPlate(bw, bh);
        // In Faithful mode the build button can sit only a few pixels from the right edge.
        // Keep the whole plate in view so its clipped frame cannot make the button look off-centre.
        if (pw > frame.Viewport.Width) return null;
        float left = Math.Clamp(anchor.X + px, frame.Viewport.X, frame.Viewport.X + frame.Viewport.Width - pw);
        var plate = new UiNode(reg!.Key("hud-rec-plate"))
        {
            Placement = new UiPlacement(pw, ph, left - anchor.X, py), Style = Style("plate", scale), Pickable = false,
        };
        plate.Children.Add(new UiNode(reg!.Key("hud-rec"), UiNodeKind.Button)
        {
            Placement = new UiPlacement(bw, bh, (pw - bw) / 2, (ph - bh) / 2), Style = Style(open ? "tabOn" : "native", scale), Text = ShortcutLabel,
            Action = toggle, Pickable = true,
        });
        return plate;
    }

    /// <summary>
    /// The rusted plate round a <paramref name="bw"/> x <paramref name="bh"/> button placed in the box above the build button: the
    /// plate's offset from that box and its size. The button is centred on it; the plate's bottom edge meets the top of the build button's.
    /// </summary>
    internal static (float X, float Y, float W, float H) HudPlate(float bw, float bh)
    {
        float pw = bw * 96 / 72, ph = bh * 67 / 52, mx = (pw - bw) / 2, my = (ph - bh) / 2;
        return (-mx, -3 * my, pw, ph);   // plate top: its own margin, the button lifted by both plates' margins
    }

    /// <summary>The overlay for one frame. A throw here (outside the window's own guard: keys, the button, notices) would reach Meitou's
    /// `UiHost`, which logs it and drops everything we drew, every frame: 19,645 lines in one session of a de log (2026-12-21). So it is
    /// caught here, logged once, and the frame draws nothing.</summary>
    UiNode Build(UiFrameContext ctx)
    {
        try { return BuildFrame(ctx); }
        catch (Exception error)
        {
            var e = error.GetBaseException();
            if (buildFailures.Add($"{e.GetType().Name}: {e.Message}")) RecordHost.Log($"squad record: the overlay failed to draw and is left out ({e})");
            return new UiNode(reg!.Key("root")) { Pickable = false };
        }
    }

    /// <summary>The overlay failures already logged this session (by exception type and message).</summary>
    readonly HashSet<string> buildFailures = [];

    /// <summary>Runs <paramref name="build"/>; on a throw, logs it the first time its type and message are seen and returns
    /// <paramref name="fallback"/>'s node, so a fault that repeats each frame writes one line, not one a frame.</summary>
    internal static UiNode Guarded(Func<UiNode> build, Func<UiNode> fallback, HashSet<string> told)
    {
        try { return build(); }
        catch (Exception error)
        {
            var e = error.GetBaseException();
            if (told.Add($"{e.GetType().Name}: {e.Message}")) RecordHost.Log($"squad record: the overlay failed to draw and is left out ({e})");
            return fallback();
        }
    }

    UiNode BuildFrame(UiFrameContext ctx)
    {
        SettingsFile.Settle();
        frame = ctx;
        ids = 0;
        var screen = ctx.Viewport;
        float s = Math.Clamp(screen.Height / 1080f, 0.75f, 2.5f);
        var root = new UiNode(reg!.Key("root")) { Pickable = false };

        if (open) Keys();
        Remember();
        var (bx, by) = ButtonAt(screen, s);
        var square = ShortcutOnDock(screen);        // first: while it shows, the top button on Auto steps aside
        // a place the player picked always counts; the default one steps aside for the TWR button (Jame and the owner, 2026-12-26: with that
        // button up, no place in the settings did anything)
        if (!OverviewShowing && Position != "Hidden" && (!HudButtonShowing || Position != Positions[0]))
            root.Children.Add(Node(bx, by, 130 * s, 26 * s, Style(open ? "tabOn" : "native", s), UiNodeKind.Button, "Squad record", toggle));
        if (square is not null) root.Children.Add(square);
        if (open) root.Children.Add(SafeWindow(screen, s));
        if (!open) whoOpen = false;
        if (RecordHotkey.TakeNotice() is { } notice) Notices.Controls(notice);
        AddNotices(root, ctx, s);
        Sanitize(root);
        return root;
    }

    static readonly (string Name, Func<UiNode, string?> Get, Action<UiNode, string?> Set)[] NodeStrings =
        typeof(UiNode).GetProperties()
            .Where(p => p.PropertyType == typeof(string) && p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
            .Select(p =>
            {
                var node = Expression.Parameter(typeof(UiNode), "node");
                var value = Expression.Parameter(typeof(string), "value");
                var get = Expression.Lambda<Func<UiNode, string?>>(Expression.Property(node, p), node).Compile();
                var set = Expression.Lambda<Action<UiNode, string?>>(Expression.Assign(Expression.Property(node, p), value), node, value).Compile();
                return (p.Name, get, set);
            }).ToArray();
    static readonly HashSet<string> nullFixesTold = [];

    /// <summary>Meitou's layout reads every string of a node without a null check (Image, Portrait, Tooltip, Text, Style). A null one
    /// throws after our build, outside SafeWindow, and Meitou then leaves out everything we drew, each frame: the window and its button
    /// vanish (grizz, de: a null status icon on What's active). Every null string becomes empty, and each kind is logged once a session (logging
    /// only a change of kind wrote two lines every frame while two kinds were null).</summary>
    internal static int Sanitize(UiNode node)
    {
        int fixedCount = 0;
        var props = NodeStrings;
        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].Get(node) is not null) continue;
            props[i].Set(node, "");
            fixedCount++;
            if (nullFixesTold.Add($"{node.Kind} {props[i].Name}"))
            {
                RecordHost.Log($"squad record: a {node.Kind} node had no {props[i].Name}; drawn empty");
            }
        }
        var children = node.Children;
        for (int i = 0; i < children.Count; i++) fixedCount += Sanitize(children[i]);
        return fixedCount;
    }

    /// <summary>The floating notices (Notices.cs): newest on top, each fading out over its last second.</summary>
    void AddNotices(UiNode root, UiFrameContext ctx, float s)
    {
        if (!Notices.HasAny) return;
        var list = Notices.Current();
        if (list.Count == 0) return;
        var screen = ctx.Viewport;
        float lineH = 26 * s, gap = 4 * s;
        string place = Notices.Place;
        float y = place == "Top centre" ? screen.Height * 0.09f : screen.Height * 0.22f;
        foreach (var (n, age) in list)
        {
            float wNotice = NoticeWidth(ctx, n.Text, screen.Width, s);
            float x = place == "Left side" ? 12 * s : place == "Right side" ? screen.Width - wNotice - 12 * s : (screen.Width - wNotice) / 2;
            double left = Notices.Seconds(n.Kind) - age;
            int alpha = left >= Notices.FadeSeconds ? 4 : Math.Max(0, (int)(left / Notices.FadeSeconds * 4));
            root.Children.Add(Node(x, y, wNotice, lineH, NoticeStyle("bg", alpha, s)));
            root.Children.Add(Node(x, y, wNotice, lineH, NoticeStyle(n.Kind.ToString(), alpha, s), UiNodeKind.Label, n.Text));
            y += lineH + gap;
        }
    }

    /// <summary>A notice plate's width: its text as the engine draws it (at the notice's text scale) with 14 px a side, at most half the
    /// screen. A Meitou without the text measure (before 0.23), or one that draws no text, gets the old estimate from the length.</summary>
    internal static float NoticeWidth(UiFrameContext ctx, string text, float screenWidth, float s)
    {
        float measured = MeasuredWidth(ctx, text, NoticeTextScale(s));
        float textWidth = measured > 0 ? measured : text.Length * 9.5f * s;
        return Math.Min(screenWidth * 0.5f, textWidth + 28 * s);
    }

    /// <summary>The notices' text scale (NoticeStyle's).</summary>
    static float NoticeTextScale(float s) => 0.9f * s;

    static float MeasuredWidth(UiFrameContext ctx, string text, float scale)
    {
        // MethodInfo.Invoke wrapped any Measurer failure in TargetInvocationException; the compiled delegate throws it directly.
        // Either way fall back to 0 (the length estimate) rather than letting the overlay's outer guard drop the whole frame.
        try { return Measure(ctx, text, scale); }
        catch (Exception) { return 0; }
    }

    // UiFrameContext.Measure (Meitou 0.23+) is newer than this build's 0.17.3 floor: bound by reflection; 0 (the old estimate) without it.
    static readonly System.Reflection.MethodInfo? measure =
        typeof(UiFrameContext).GetMethod("Measure", [typeof(string), typeof(string), typeof(float)]) is { ReturnType: var rt } m &&
        rt == typeof(System.Numerics.Vector2) ? m : null;
    static readonly Func<UiFrameContext, string, string, float, System.Numerics.Vector2>? measureFn = BindMeasure();

    static Func<UiFrameContext, string, string, float, System.Numerics.Vector2>? BindMeasure()
    {
        if (measure is null) return null;
        try { return measure.CreateDelegate<Func<UiFrameContext, string, string, float, System.Numerics.Vector2>>(); }
        catch (Exception) { return null; }
    }

    static float Measure(UiFrameContext ctx, string text, float scale) =>
        measureFn is not null ? measureFn(ctx, text, "Kenshi_StandardFont_Medium", scale).X
        : measure?.Invoke(ctx, [text, "Kenshi_StandardFont_Medium", scale]) is System.Numerics.Vector2 v ? v.X : 0;

    static readonly System.Numerics.Vector4 SkillInk = new(0.96f, 0.83f, 0.46f, 1f), UpInk = new(0.48f, 0.86f, 0.45f, 1f), DownInk = new(0.92f, 0.42f, 0.36f, 1f),
        GraveInk = new(0.86f, 0.84f, 0.78f, 1f);

    /// <summary>A notice style: its background or its text colour (by kind) at an opacity step 0-4.</summary>
    string NoticeStyle(string role, int alpha, float s)
    {
        string key = $"notice-{role}-{alpha}-{(int)MathF.Round(s * 20)}";
        if (styles.TryGetValue(key, out var made)) return made;
        float a = alpha / 4f;
        var ink = role switch { "Up" => UpInk, "Down" => DownInk, "Grave" => GraveInk, _ => SkillInk };
        var style = role == "bg"
            ? new UiStyle { Background = WindowBg with { W = 0.82f * a } }
            : new UiStyle { Text = ink with { W = a }, TextScale = NoticeTextScale(s), TextAlign = "Center VCenter" };
        made = reg!.RegisterStyle(key, style);
        styles[key] = made;
        return made;
    }

    static (float X, float Y) ButtonAt(UiRect screen, float s)
    {
        float w = 130 * s, gap = 8 * s;
        // the default: on the top line, just left of Meitou's FEEDBACK button (about 8% of the width), out of the corner other mods use
        if (Position == Positions[0] || Position == Positions[1]) return (screen.Width - screen.Width * 0.085f - w - gap, 2 * s);
        bool left = Position.StartsWith("Top left", StringComparison.Ordinal);
        bool lower = Position.EndsWith("lower", StringComparison.Ordinal);
        float x = left ? gap : screen.Width - w - gap;
        float y = left ? gap + 34 * s : screen.Height * 0.03f + 38 * s;
        // Kenshi Ultimate Overhaul 1.0.1+ keeps a chronicle box on the top right from this same height, up to 420 wide (its default
        // place): step to its left so the button is never under it.
        if (!left && KuoBoxLikely) x = screen.Width - Math.Min(420 * s, screen.Width * 0.38f) - 8 * s - w - gap;
        return (x, lower ? y + 34 * s : y);
    }

    static bool? kuo;

    /// <summary>Whether Kenshi Ultimate Overhaul's living-world part is loaded (looked up once; its box may still be moved or hidden in its
    /// own settings, in which case our button just sits a little further left than it needs to).</summary>
    static bool KuoBoxLikely => kuo ??= AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name is { } n && (n.StartsWith("KuoLivingWorld", StringComparison.Ordinal) || n.StartsWith("KuoCode", StringComparison.Ordinal)));

    string lastFailure = "";

    /// <summary>
    /// The window, or a short note in its place when a page throws while being drawn. A throw used to take TWR's whole overlay with it each
    /// frame (Meitou leaves a failing contribution out): the window and the top button vanished until Esc closed the window, which reads as a
    /// phantom window (NopeGuy072, Discord, 2026-12-12). Each new failure is logged once with its stack.
    /// </summary>
    UiNode SafeWindow(UiRect screen, float s)
    {
        try { return Window(screen, s); }
        catch (Exception error)
        {
            var e = error.GetBaseException();
            string page = TabArgs[Math.Clamp(tab, 0, TabArgs.Length - 1)];
            if (lastFailure != page + e.Message)
            {
                lastFailure = page + e.Message;
                RecordHost.Log($"squad record: the {page} page failed to draw ({e})");
            }
            float w = Math.Min(560 * s, screen.Width - 40 * s), h = 150 * s;
            var win = new UiNode(reg!.Key("window"))
            {
                Placement = new UiPlacement(w, h, (screen.Width - w) / 2, (screen.Height - h) / 2), Style = Style("window", s), Pickable = true,
            };
            if (Framed) Frame(win, w, h, s);
            float edge = Framed ? 5 * s : 0;
            win.Children.Add(Node(edge, edge, w - 2 * edge, 38 * s - edge, Style("header", s)));
            win.Children.Add(Node(edge, edge, w - 50 * s - edge, 38 * s - edge, Style("title", s), UiNodeKind.Label, "Squad record"));
            win.Children.Add(Node(w - 44 * s, 5 * s, 36 * s, 28 * s, Style("button", s), UiNodeKind.Button, "X", close));
            win.Children.Add(Node(12 * s, 50 * s, w - 24 * s, 22 * s, Style("text", s), UiNodeKind.Label, $"The {page} page couldn't be drawn."));
            win.Children.Add(Node(12 * s, 74 * s, w - 24 * s, 22 * s, Style("muted", s), UiNodeKind.Label,
                "The error is in log.txt; please send it in."));
            if (page != "record")
                win.Children.Add(Node(12 * s, 106 * s, 160 * s, 28 * s, Style("button", s), UiNodeKind.Button, "Back to the record", view, "record"));
            return win;
        }
    }

    UiNode Window(UiRect screen, float s)
    {
        float w = Math.Min(900 * s, screen.Width - 40 * s), h = Math.Min(640 * s, screen.Height - 80 * s);
        var win = new UiNode(reg!.Key("window"))
        {
            Placement = new UiPlacement(w, h, (screen.Width - w) / 2, (screen.Height - h) / 2), Style = Style("window", s), Pickable = true,
            Action = empty,
        };
        pane = null;
        if (Framed) Frame(win, w, h, s);
        else if (!Vanilla) win.Children.Add(Node(0, 0, w, 2 * s, Style("rust", s)));

        // header: title, close, the tabs (inside the frame's edge in the framed look)
        float edge = Framed ? 5 * s : 0, headY = Framed ? edge : 2 * s, headH = 40 * s - headY, buttonY = headY + (headH - 28 * s) / 2;
        win.Children.Add(Node(edge, headY, w - 2 * edge, headH, Style("header", s)));
        string[] titles = ["Squad record", "Squad record - titles", "Squad record - history", "Squad record - the fallen", "Atlas", "Settings", "Squads - roles", "What’s active", "Jobs"];
        win.Children.Add(Node(edge, headY, w - 50 * s - edge, headH, Style("title", s), UiNodeKind.Label, (Framed ? FramedTitle(titles[tab]) : UiLanguage.Text(titles[tab])).Replace('’', '\'')));   // the painted font has no curly one
        win.Children.Add(Node(w - 44 * s, buttonY, 36 * s, 28 * s, Style("button", s), UiNodeKind.Button, "X", close));
        string[] names = ["Record", "Titles", "History", "Fallen", "Atlas", "Jobs", "Squads", "Settings", "What’s active"], args = ["record", "titles", "history", "fallen", "atlas", "jobs", "squads", "settings", "active"];
        float x = 10 * s;
        var tabWidths = TextWrap.Shares([.. names.Select(n => Room(n, 0, s))], Math.Min(112 * s * names.Length, w - 20 * s));
        for (int i = 0; i < names.Length; i++)
        {
            bool on = tab == Array.IndexOf(TabArgs, args[i]);
            win.Children.Add(Node(x, 48 * s, tabWidths[i] - 6 * s, 28 * s, Style(on ? "tabOn" : "tab", s), UiNodeKind.Button, names[i], view, args[i]));
            if (on && Look != "Plain") win.Children.Add(Node(x + 4 * s, 73 * s, tabWidths[i] - 14 * s, 3 * s, Style("rust", s)));
            x += tabWidths[i];
        }
        win.Children.Add(Node(10 * s, 82 * s, w - 20 * s, 1 * s, Style("line", s)));
        if (tab == 8) return JobsWindow(win, w, h, s);
        pendingDismiss = null;
        if (tab == 6) return SquadsPage(win, w, h, s);
        if (tab == 2)
        {
            win.Children.Add(Node(w - 214 * s, buttonY, 160 * s, 28 * s, Style("button", s), UiNodeKind.Button, "Export playtest log", exportPlaytest));
            if (PlaytestLog.Enabled)
                win.Children.Add(Node(w - 354 * s, buttonY, 132 * s, 28 * s, Style("button", s), UiNodeKind.Button, "Mark test point", markPlaytest));
        }
        if (tab == 5) return SettingsPage(win, w, h, s, (screen.Width - w) / 2, (screen.Height - h) / 2);
        if (tab == 0 && tableView) return MemberTable(win, w, h, s);
        return Lines(win, w, h, s);
    }

    // ---- the text tabs: Record, Titles, History, Fallen, the Atlas and What's active ----

    bool SearchesHere => tab is 0 or 1 or 2 or 3 or 5 or 7 || (tab == 4 && entry is null);

    /// <summary>The row under the tabs: the search box, then the tab's own buttons (right to left).</summary>
    float Toolbar(UiNode win, float w, float s, params (string Text, string Action, string Argument, bool On, float Width)[] buttons)
    {
        float y = 88 * s, right = w - 10 * s;
        foreach (var b in buttons)
        {
            float room = Room(b.Text, b.Width * s, s);
            right -= room;
            win.Children.Add(Node(right, y, room, 26 * s, Style(b.On ? "tabOn" : "button", s), UiNodeKind.Button, b.Text, b.Action, b.Argument));
            right -= 6 * s;
        }
        if (!SearchesHere) return y + 34 * s;
        string what = tab switch { 0 => "the record", 1 => "titles", 2 => "history", 3 => "the fallen", 4 => "the Atlas", 7 => "features", _ => "" };
        SearchBox(win, 10 * s, y, right - 10 * s, s, $"Search {what}");
        return y + 34 * s;
    }

    /// <summary>The search box: Meitou's own text box, with what it searches written in it while it is empty.</summary>
    void SearchBox(UiNode win, float x, float y, float w, float s, string hint)
    {
        string text = UiInput.Query, q = text.Trim();
        if (q != lastQuery) { lastQuery = q; ToTop(); }
        float boxW = w - (text.Length > 0 ? 74 * s : 0);
        win.Children.Add(ScrollPane.Box(reg!.Key("search-box"), x, y, boxW, 26 * s, Style("search", s), text, search));
        if (text.Length == 0) win.Children.Add(Node(x, y, boxW, 26 * s, Style("searchHint", s), UiNodeKind.Label, hint));
        else win.Children.Add(Node(x + boxW + 4 * s, y, 70 * s, 26 * s, Style("button", s), UiNodeKind.Button, "Clear", clear));
    }

    UiNode Lines(UiNode win, float w, float h, float s)
    {
        bool footer = tab is 2 or 3 || tab == 4 && entry is not null;
        float lineH = 22 * s, bottom = h - (footer ? 46 : 14) * s, listW = w - 20 * s, textW = listW - ScrollPane.Bar - 6 * s;
        float top = tab switch
        {
            0 => Toolbar(win, w, s, ("Table", tableAct, "", false, 110)),
            1 => Toolbar(win, w, s, (earnedOnly ? "Show all" : "Earned only", earned, "", earnedOnly, 130)),
            2 => Toolbar(win, w, s, (kindFilter ?? "All kinds", historyKind, "", kindFilter is not null, 120),
                ((Who?.Label ?? "Everyone") + (whoOpen ? "  ^" : "  v"), historyWho, "", Who is not null || whoOpen, 160)),
            4 when entry is null => Toolbar(win, w, s,
                ("Mark all read", markRead, "", false, 130),
                ("Sort: " + RecordView.SortNames[(int)atlasSort], sortAct, "", false, 150),
                ("Near you", nearAct, "", nearOnly, 100)),
            4 => Toolbar(win, w, s, (RecordHost.AtlasPins.Contains(entry!) ? "Unpin" : "Pin to top", pinAct, entry!, RecordHost.AtlasPins.Contains(entry!), 120)),
            _ => Toolbar(win, w, s),
        };

        // an Atlas person page shows the person's portrait at the top right (Meitou 0.19+ image nodes); the text wraps to the room left
        if (tab == 4 && entry is not null)
        {
            float size = Math.Min(180 * s, h * 0.3f);
            // inside the paper: its skin has a torn edge all round, which a portrait of the full size ran over
            float edge = size * PaperEdge;
            if (PortraitNode(w - size - 14 * s + edge, top + edge, size - 2 * edge, entry) is { } portrait)
            {
                win.Children.Add(Node(w - size - 16 * s, top - 2 * s, size + 4 * s, size + 4 * s, Style("line", s)));
                win.Children.Add(Node(w - size - 14 * s, top, size, size, Style("tip", s)));
                win.Children.Add(portrait);
                listW = w - size - 40 * s;
                textW = listW - ScrollPane.Bar - 6 * s;
            }
        }

        var rows = ViewRows(textW, s);
        var list = Pane(win, 10 * s, top, listW, bottom - top, rows.Count * lineH + 6 * s, s, out float above, out float below).Children;
        int from = Math.Clamp((int)(above / lineH), 0, rows.Count), to = Math.Clamp((int)(below / lineH) + 1, from, rows.Count);
        while (from > 0 && from < rows.Count && rows[from].Group >= 0 && rows[from - 1].Group == rows[from].Group) from--;   // whole cards

        // the cards behind their rows first (drawn first, so the text sits on top)
        for (int i = from, g = -1; i < to; i++)
        {
            if (rows[i].Group < 0 || rows[i].Group == g) continue;
            g = rows[i].Group;
            int last = i;
            while (last + 1 < rows.Count && rows[last + 1].Group == g) last++;
            list.Add(Node(0, 2 * s + i * lineH, textW, (last - i + 1) * lineH + 2 * s, Style("card", s)));
            if (!Vanilla) list.Add(Node(0, 2 * s + i * lineH, 3 * s, (last - i + 1) * lineH + 2 * s, Style("rust", s)));
        }

        float y = 3 * s + from * lineH;
        for (int i = from; i < to; i++, y += lineH)
        {
            var row = rows[i];
            switch (row.Kind)
            {
                case RowKind.Blank:
                    break;
                case RowKind.Fold:
                {
                    // the thin panel skin draws no button text in the vanilla look (the bars showed blank): the label goes on top,
                    // as the "new" tag does on link rows; the button keeps its text, in clear ink, so it is still named
                    string label = (row.Open ? "–  " : "+  ") + row.Text;
                    list.Add(Node(0, y + 1 * s, textW, lineH - 2 * s, Style("fold", s), UiNodeKind.Button,
                        label, fold, (row.Open ? "0" : "1") + row.Key));
                    if (Vanilla) list.Add(Node(0, y + 1 * s, textW, lineH - 2 * s, Style("foldText", s), UiNodeKind.Label, label));
                }
                    break;
                case RowKind.Link:
                    list.Add(Node(0, y + 1 * s, textW, lineH - 2 * s, Style("row", s), UiNodeKind.Button, row.Text, pick, row.Key));
                    if (row.New) list.Add(Node(textW - 56 * s, y + 1 * s, 52 * s, lineH - 2 * s, Style("new", s), UiNodeKind.Label, "new"));
                    break;
                // only with an icon to show: Meitou's layout reads the image's length, so a null one (panel icons off, players' default)
                // threw outside SafeWindow and the whole window vanished, every frame (grizz, de)
                case RowKind.Text when tab == 7 && row.New && ImageKind is not null && ImageProp is not null && PanelLines.StatusIcon is { Length: > 0 } icon:
                    var marker = Node(0, y + 3 * s, 16 * s, 16 * s, "", ImageKind!.Value);
                    ImageProp!.SetValue(marker, icon);
                    list.Add(marker);
                    list.Add(Node(18 * s, y, textW - 18 * s, lineH, Style("text", s), UiNodeKind.Label, row.Text));
                    break;
                default:
                    float indent = row.Group >= 0 ? 8 * s : 0, left = tab == 7 ? 18 * s : 0;
                    list.Add(Node(left + indent, y, textW - indent - left, lineH, Style(RoleOf(row.Kind), s), UiNodeKind.Label, row.Text));
                    break;
            }
        }
        if (rows.Count == 0)
            list.Add(Node(0, 0, textW, lineH, Style("muted", s), UiNodeKind.Label,
                lastQuery.Length > 0 ? $"Nothing matches \"{lastQuery}\"." : tab == 4 && nearOnly ? "Nothing in the Atlas within 3 km of your squad." : "Nothing here yet."));

        // footer: the tab's own buttons on the right, and where the last export went
        if (tab is 2 or 3)
        {
            win.Children.Add(Node(w - 338 * s, h - 40 * s, 156 * s, 28 * s, Style("button", s), UiNodeKind.Button, "Save chronicle", exportChronicle));
            win.Children.Add(Node(w - 170 * s, h - 40 * s, 156 * s, 28 * s, Style("button", s), UiNodeKind.Button, "Save as text", export));
            if (exported is not null)
                win.Children.Add(Node(10 * s, h - 40 * s, w - 354 * s, 28 * s, Style("muted", s), UiNodeKind.Label, exported));
        }
        if (tab == 4 && entry is not null)
        {
            win.Children.Add(Node(w - 134 * s, h - 40 * s, 120 * s, 28 * s, Style("button", s), UiNodeKind.Button, "< Atlas", pick, ""));
            if (trail.Count > 0)
                win.Children.Add(Node(w - 260 * s, h - 40 * s, 120 * s, 28 * s, Style("button", s), UiNodeKind.Button, "< Back", pick, "<"));
        }
        if (tab == 2 && whoOpen) WhoList(win, w, h, s);   // last, so it lies over the page
        return win;
    }

    /// <summary>
    /// The History member drop-down under its button (the toolbar's second from the right): Everyone, then each squadmate once by name, the
    /// current choice lit. A squad longer than <see cref="WhoRows"/> scrolls with the wheel or the arrows.
    /// </summary>
    void WhoList(UiNode win, float w, float h, float s)
    {
        var choices = new List<RecordView.MemberChoice?> { null };   // null: Everyone
        choices.AddRange(RecordView.MemberChoices(RecordHost.Members));
        var who = Who;
        int rows = Math.Min(WhoRows, choices.Count);
        bool scrolls = choices.Count > rows;
        float rowH = 24 * s, listW = 200 * s, pad = 4 * s;
        float buttonRight = w - 10 * s - 126 * s, x = Math.Max(10 * s, buttonRight - listW), y = 88 * s + 28 * s;
        rows = Math.Max(1, Math.Min(rows, (int)((h - 50 * s - y - pad * 2 - (scrolls ? 2 * rowH : 0)) / rowH)));   // a short window
        scrolls = choices.Count > rows;
        whoScroll = Math.Clamp(whoScroll, 0, choices.Count - rows);
        float listH = rows * rowH + pad * 2 + (scrolls ? 2 * rowH : 0);
        // takes the wheel, and a click on its own space (step 0) so that click doesn't reach the window and close the list
        var list = new UiNode(reg!.Key("who-list"))
        {
            Placement = new UiPlacement(listW, listH, x, y), Style = Style("window", s), Pickable = true, Action = whoScrollAct, Argument = "0",
        };
        Wheel(list);
        win.Children.Add(list);
        float ry = pad;
        if (scrolls)
        {
            list.Children.Add(Node(pad, ry, listW - pad * 2, rowH - 2 * s, Style("button", s), UiNodeKind.Button,
                whoScroll > 0 ? "^" : "", whoScroll > 0 ? whoScrollAct : "", "-1"));
            ry += rowH;
        }
        for (int i = whoScroll; i < whoScroll + rows; i++)
        {
            var choice = choices[i];
            bool on = choice?.Key == who?.Key;
            list.Children.Add(Node(pad, ry, listW - pad * 2, rowH - 2 * s, Style(on ? "tabOn" : "button", s), UiNodeKind.Button,
                choice?.Label ?? "Everyone", historyPick, choice?.Key ?? ""));
            ry += rowH;
        }
        if (scrolls)
            list.Children.Add(Node(pad, ry, listW - pad * 2, rowH - 2 * s, Style("button", s), UiNodeKind.Button,
                whoScroll + rows < choices.Count ? "v" : "", whoScroll + rows < choices.Count ? whoScrollAct : "", "1"));
    }

    static string RoleOf(RowKind kind) => kind switch
    {
        RowKind.Section => "section", RowKind.Welcome => "welcome", RowKind.WelcomeHead => "welcomeHead", RowKind.Earned => "earned",
        RowKind.CardHead => "cardHead", RowKind.CardBody => "cardBody", RowKind.CardQuote => "cardQuote", RowKind.Note => "note", _ => "text",
    };

    // the rows of the open tab, kept until something they are made from changes (the tick republishes every few seconds; a frame does not)
    object? viewKey;
    List<ViewRow> viewRows = [];

    List<ViewRow> ViewRows(float textW, float s)
    {
        int width = Math.Max(24, (int)(textW / (8.4f * s)));
        string source = tab switch
        {
            0 => !NetBridge.Replica && LwMod.Settings.HeardLately ? RecordHost.LocalPanel ?? RecordHost.Panel : RecordHost.Panel,
            1 => RecordHost.CatalogText, 2 => RecordHost.HistoryText, 3 => RecordHost.FallenText,
            4 => entry is null ? RecordHost.AtlasList : RecordHost.AtlasPages.GetValueOrDefault(entry, "Nothing more is known."),
            _ => "",
        };
        var key = (tab, entry, source, lastQuery, width, earnedOnly, memberFilter, kindFilter, foldsVersion, atlasSort, nearOnly,
            RecordHost.AtlasPins, RecordHost.AtlasSeen, RecordHost.AtlasNear, tab == 0 ? since : null, tab == 7 ? Environment.TickCount64 / 1000 : 0);
        if (Equals(key, viewKey)) return viewRows;
        viewKey = key;
        var folds = foldsOf.TryGetValue(tab, out var f) ? f : null;
        var options = new ViewOptions { Query = lastQuery, Folds = folds };
        List<ViewRow> rows;
        switch (tab)
        {
            case 0:
                rows = RecordView.Rows(RecordView.Parse(source), options);
                if (lastQuery.Length == 0 && since is { Count: > 0 } news) rows.InsertRange(0, [.. news.Select(n => new ViewRow(RowKind.Note, n)), new(RowKind.Blank, "")]);
                break;
            case 1:
                rows = RecordView.Rows(RecordView.Parse(earnedOnly ? string.Join("\n", EarnedOnly(source.Split('\n'))) : source), options);
                break;
            case 2:
                var who = Who;
                bool filtered = who is not null || kindFilter is not null;
                rows = RecordView.Rows(RecordView.HistoryByDay(RecordView.FilterHistory(source.Split('\n'), RecordHost.HistoryKeys, who, kindFilter)),
                    new ViewOptions { Query = lastQuery, Folds = folds, Foldable = true, DefaultOpen = (i, _) => filtered || i < 3 });
                break;
            case 3:
                rows = RecordView.Rows(RecordView.Parse(source, indented: true), new ViewOptions { Query = lastQuery, Cards = true });
                break;
            case 4 when entry is null:
                var seen = RecordHost.AtlasSeen;
                var pages = RecordHost.AtlasPages;
                var labels = RecordView.LinkLabels(source);
                bool IsNew(string k) => seen is not null && labels.TryGetValue(k, out var label) &&
                    (!seen.TryGetValue(k, out int was) || was != RecordView.Fingerprint(label, pages.GetValueOrDefault(k)));
                var pins = RecordHost.AtlasPins;
                var atlas = RecordView.Atlas(source, atlasSort, pins.Count > 0 ? new HashSet<string>(pins) : null,
                    nearOnly ? new HashSet<string>(RecordHost.AtlasNear) : null, IsNew);
                rows = RecordView.Rows(atlas, new ViewOptions
                {
                    Query = lastQuery, Folds = folds, Foldable = true, IsNew = IsNew, IsPinned = pins.Contains,
                    DefaultOpen = nearOnly ? (_, _) => true : RecordView.AtlasOpen,
                });
                break;
            case 4:
                rows = RecordView.Rows(RecordView.Parse(source), options);
                var also = RecordView.SeeAlso(source, RecordView.Links(RecordHost.AtlasList).Select(l => l.Key), entry!);
                if (also.Count > 0)
                {
                    rows.Add(new(RowKind.Blank, ""));
                    rows.Add(new(RowKind.Section, "-- See also --"));
                    rows.AddRange(also.Select(a => new ViewRow(RowKind.Link, $"{a.Name}  ({KindOf(a.Key)})", a.Key)));
                }
                break;
            case 7:
                rows = [];
                string on = " · " + UiLanguage.Text("On");
                var words = RecordView.Words(lastQuery);
                foreach (string feature in ActiveFeatures.Lines().Where(l => words.All(word => LineLanguage.Searched(l).Contains(word, StringComparison.OrdinalIgnoreCase))))
                {
                    var wrapped = Wrap(Shown(feature), width - 3, 3);
                    for (int i = 0; i < wrapped.Count; i++) rows.Add(new(RowKind.Text, wrapped[i], New: i == 0 && feature.EndsWith(on, StringComparison.Ordinal)));
                }
                return viewRows = rows;
            default:
                rows = [];
                break;
        }
        return viewRows = WrapRows(rows, width, hang: tab != 4);      // an Atlas page is prose, not a list
    }

    internal const float PaperEdge = 0.045f;

    static string KindOf(string key) => key[0] switch { 'p' => "place", 'w' => "person", 'f' => "faction", 'r' => "rival", _ => "entry" };

    /// <summary>Long lines wrapped to the room there is; a wrapped line's rest is indented (<paramref name="hang"/>), and stays in its card.</summary>
    static List<ViewRow> WrapRows(List<ViewRow> rows, int width, bool hang = true)
    {
        var wrapped = new List<ViewRow>(rows.Count);
        foreach (var row in rows)
        {
            var shown = row with { Text = Shown(row.Text) };
            if (shown.Kind is RowKind.Link or RowKind.Fold or RowKind.Blank || TextWrap.Width(shown.Text) <= width) { wrapped.Add(shown); continue; }
            var parts = Wrap(shown.Text, width - (row.Group >= 0 ? 2 : 0), 12);
            for (int i = 0; i < parts.Count; i++) wrapped.Add(shown with { Text = i == 0 || !hang ? parts[i] : "   " + parts[i] });
        }
        return wrapped;
    }

    // ---- the Record tab's table ----

    UiNode MemberTable(UiNode win, float w, float h, float s)
    {
        float top = Toolbar(win, w, s, ("Text", tableAct, "", true, 110));
        var columns = RecordView.Columns;
        float listW = w - 26 * s - ScrollPane.Bar, nameW = Math.Max(180 * s, listW * 0.28f), cellW = (listW - nameW) / (columns.Length - 1), rowH = 26 * s;
        float X(int c) => c == 0 ? 10 * s : 10 * s + nameW + (c - 1) * cellW;
        float Width(int c) => c == 0 ? nameW : cellW;
        for (int c = 0; c < columns.Length; c++)
        {
            string mark = c == sortColumn ? (sortFlip ? "  ^" : "  v") : "";
            win.Children.Add(Node(X(c), top, Width(c) - 4 * s, rowH - 2 * s, Style(c == sortColumn ? "tabOn" : "tab", s), UiNodeKind.Button, columns[c] + mark, sortBy, $"{c}"));
        }
        float y = top + rowH + 4 * s;
        var rows = RecordView.Sort(RecordHost.Members, sortColumn, sortFlip);
        var list = Pane(win, 10 * s, y, w - 20 * s, h - 40 * s - y, rows.Count * rowH, s, out float above, out float below).Children;
        for (int n = Math.Max(0, (int)(above / rowH)); n < rows.Count && n * rowH < below; n++)
        {
            var r = rows[n];
            float at = n * rowH;
            if (n % 2 == 1) list.Add(Node(0, at, listW, rowH, Style("stripe", s)));
            // the name opens the member's own block on the text view
            list.Add(Node(X(0) - 10 * s, at, Width(0) - 4 * s, rowH - 2 * s, Style("row", s), UiNodeKind.Button, r.Name, showMember, r.Name));
            for (int c = 1; c < columns.Length; c++)
                list.Add(Node(X(c) - 10 * s, at, Width(c) - 4 * s, rowH, Style("cell", s), UiNodeKind.Label, RecordView.Cell(r, c)));
        }
        if (rows.Count == 0) list.Add(Node(0, 0, listW, rowH, Style("muted", s), UiNodeKind.Label, "Nobody in the squad yet."));
        win.Children.Add(Node(10 * s, h - 34 * s, w - 20 * s, 22 * s, Style("muted", s), UiNodeKind.Label,
            "Click a heading to sort by it (again to turn it round); click a name for that member's record."));
        return win;
    }

    /// <summary>
    /// The Settings tab: every setting of this mod, a switch as an On/Off button, a number with - and + around its value, a choice as a button
    /// that moves to the next one. Changes apply at once and are kept (SettingsFile); they also show on Esc > Settings > Mods.
    /// </summary>
    static string JobKey(JobRow row) => $"{row.Revision}|{row.Step}|{row.Id}";

    UiNode JobsWindow(UiNode win, float w, float h, float s)
    {
        var rows = JobsPage.Rows;
        void Text(float y, string text, string style = "muted", float? width = null) =>
            win.Children.Add(Node(12 * s, y, width ?? w - 24 * s, 20 * s, Style(style, s), UiNodeKind.Label, text));
        if (pendingDismiss is { } pending && pending.World == RecordHost.World && rows.Any(row => JobKey(row) == JobKey(pending.Row)))
        {
            Text(94 * s, UiLanguage.Format("Give up {0}?", pending.Row.Title), "welcomeHead");
            Text(118 * s, JobsPage.Details.GetValueOrDefault(pending.Row.Id)?.Cargo is { } cargo
                ? UiLanguage.Format("Costs up to {0} standing until you return the cargo or pay {1:N0} cats.", cargo.StandingLoss, cargo.Reimbursement)
                : pending.Row.StandingLoss > 0
                ? UiLanguage.Format("This frees a job slot and costs {0} standing with {1}.", pending.Row.StandingLoss, pending.Row.Faction)
                : UiLanguage.Text("This frees a job slot. There is no standing loss."));
            win.Children.Add(Node(12 * s, 153 * s, 120 * s, 26 * s, Style("button", s), UiNodeKind.Button, UiLanguage.Text("Dismiss"), confirmDismiss));
            win.Children.Add(Node(140 * s, 153 * s, 120 * s, 26 * s, Style("button", s), UiNodeKind.Button, UiLanguage.Text("Keep job"), cancelDismiss));
            return win;
        }

        pendingDismiss = null;
        int open = rows.Count(row => row is { Debt: false, From: null }), posted = rows.Count(row => row.From is not null);
        Text(91 * s, rows.Length == 0 ? UiLanguage.Text("No open jobs.")
            : UiLanguage.Format("{0} open jobs (limit {1})", open, LwMod.Settings.JobCap)
                + (posted > 0 ? " · " + UiLanguage.Format("{0} from other mods", posted) : ""));
        // what the job asks, on two lines when one is too short for it (a German one ran out of the window)
        List<string> Asked(string objective) => frame is null ? [objective]
            : TextWrap.Lines(objective, TextWrap.Letters(objective, MeasuredWidth(frame, objective, 0.9f * s), w - 34 * s), 2);
        // another mod's words can be any length
        string Fit(string text, float scale, float room) => frame is null ? text
            : TextWrap.Lines(text, TextWrap.Letters(text, MeasuredWidth(frame, text, scale * s), room - 14 * s), 1).FirstOrDefault() ?? text;
        const float Line = 19;
        float listW = w - 24 * s, textW = listW - ScrollPane.Bar - 6 * s;
        // each job is a card: what it says below its title, and its last line in small print
        var cards = new List<(JobRow Row, string Title, List<string> Lines, string? Small, float Top, float Height)>();
        float end = 0;
        foreach (var row in rows)
        {
            var lines = new List<string>();
            string? small = null;
            if (row.From is { } mod)
            {
                if (row.Giver.Length > 0) lines.Add(Fit(UiLanguage.Format("Offered by {0}", row.Giver), 0.9f, textW));
                if (row.Destination.Length > 0) lines.Add(Fit(UiLanguage.Format("Place: {0}", row.Destination), 0.9f, textW));
                if (row.Objective is { } wanted) lines.AddRange(Asked(wanted));
                if (row.Pay.Length > 0) lines.Add(Fit(UiLanguage.Format("Reward: {0}", row.Pay), 0.9f, textW));
                small = Fit(UiLanguage.Format("From the mod {0}", mod), 0.9f, textW);
            }
            else
            {
                lines.Add(UiLanguage.Format("Offered by {0}", row.Giver));
                lines.Add(UiLanguage.Format("Destination: {0}", LineLanguage.Shown(row.Destination)));
                if (row.Objective is { } objective) lines.AddRange(Asked(objective));
                lines.Add(UiLanguage.Format("Pay: {0} · {1}", row.Pay, row.Payee));
                if (row.Replacement is { } replacement) lines.Add(replacement);
            }
            string title = row.From is not null ? Fit(row.Title, 1.12f, textW) : row.Debt ? UiLanguage.Format("Owed: {0}", row.Title) : row.Title;
            float height = (34 + Line * (lines.Count + (small is null ? 0 : 1))) * s;
            cards.Add((row, title, lines, small, end, height));
            end += height + 8 * s;
        }
        if (rows.Length == 0) return win;
        var list = Pane(win, 12 * s, 116 * s, listW, h - 130 * s, end, s, out float above, out float below).Children;
        foreach (var card in cards.Where(c => c.Top < below && c.Top + c.Height > above))
        {
            list.Add(Node(0, card.Top, textW, card.Height, Style("card", s)));
            if (!Vanilla) list.Add(Node(0, card.Top, 3 * s, card.Height, Style("rust", s)));
            float at = card.Top + 4 * s;
            list.Add(Node(6 * s, at, textW - (card.Row is { Debt: false, From: null } ? 120 : 12) * s, 24 * s, Style("cardHead", s), UiNodeKind.Label, card.Title));
            if (card.Row is { Debt: false, From: null })
                list.Add(Node(textW - 108 * s, at, 100 * s, 24 * s, Style("button", s), UiNodeKind.Button, UiLanguage.Text("Dismiss"), dismissJob, JobKey(card.Row)));
            at += 24 * s;
            foreach (string line in card.Lines)
            {
                list.Add(Node(6 * s, at, textW - 12 * s, Line * s, Style("cardBody", s), UiNodeKind.Label, line));
                at += Line * s;
            }
            if (card.Small is { } small) list.Add(Node(6 * s, at, textW - 12 * s, Line * s, Style("small", s), UiNodeKind.Label, small));
        }
        return win;
    }

    /// <summary>The Squads tab (SquadRoles.cs): each of the player's squads with its role (click for the next one) and its home (click to
    /// make the nearest building of yours its home, again to clear it). Needs Meitou 0.19 or later.</summary>
    UiNode SquadsPage(UiNode win, float w, float h, float s)
    {
        float y = 92 * s, rowH = 34 * s;
        void Text(string t, string style = "muted") { win.Children.Add(Node(10 * s, y, w - 20 * s, 22 * s, Style(style, s), UiNodeKind.Label, t)); y += 22 * s; }
        if (!SquadRoles.Available)
        {
            Text("Squad roles need Meitou 0.19 or later (player squads on AI packages).", "text");
            return win;
        }
        Text("Squads with a role act on their own, like NPC squads. Your orders and jobs still come first.");
        Text("Home: the building of yours nearest the squad leader.");
        y += 8 * s;
        var rows = SquadRoles.Squads;
        if (rows.Count == 0) Text(SquadRoles.Problem is { } p ? $"Could not read your squads ({p})." : "No squads yet.", "text");
        if (rows.FirstOrDefault(r => r.RunBy is not null) is { } other) Text($"Squads run by {other.RunBy} are left to it.");
        (int Id, float Y, float X, float W)? menu = null;
        float top = y, listW = w - 26 * s - ScrollPane.Bar, menuEnd = roleMenu is { } opened && rows.ToList().FindIndex(r => r.Id == opened) is >= 0 and var at
            ? at * rowH + rowH + SquadRoles.Choices(opened).Count * 26 * s : 0, listEnd = rows.Count * rowH + (SquadRoles.Roles.Count() + 1) * 22 * s + 8 * s;
        var win0 = win;
        win = Pane(win, 10 * s, top, w - 20 * s, h - 14 * s - top, Math.Max(listEnd, menuEnd), s, out _, out _);
        w = listW;
        y = 0;
        foreach (var r in rows)
        {
            string role = SquadRoles.RoleLabel(r) + "  v";
            float bw = 250 * s, hw = 230 * s;
            win.Children.Add(Node(0, y, w - bw - hw - 20 * s, rowH - 6 * s, Style("text", s), UiNodeKind.Label, $"{r.Label}  ({r.Members})"));
            win.Children.Add(Node(w - bw - hw - 10 * s, y, bw, rowH - 6 * s, Style(r.Autonomous ? "tabOn" : "button", s), UiNodeKind.Button, role, r.RunBy is null ? roleAct : "", r.Id.ToString()));
            if (roleMenu == r.Id) menu = (r.Id, y + rowH - 4 * s, w - bw - hw - 10 * s, bw);
            string home = r.Home is { } hn ? $"Home: {hn}" : r.NearName is { } nn ? $"Make home: {nn}" : "No building of yours near";
            win.Children.Add(Node(w - hw, y, hw, rowH - 6 * s, Style(r.Home is not null ? "tabOn" : "button", s), UiNodeKind.Button, home,
                r.RunBy is null && (r.Home is not null || r.NearId is not null) ? homeAct : "", r.Id.ToString()));
            y += rowH;
        }
        y += 8 * s;
        Text("Roles:");
        foreach (var role in SquadRoles.Roles.Skip(1)) Text($"  {role.Label}: {role.About}");
        Text("  Escort (another squad): follows that squad and protects it.");
        // the open drop-down, drawn last so it sits on top: every choice for that squad
        if (menu is { } m)
        {
            var choices = SquadRoles.Choices(m.Id);
            float itemH = 26 * s;
            win.Children.Add(Node(m.X - 1 * s, m.Y - 1 * s, m.W + 2 * s, choices.Count * itemH + 2 * s, Style("line", s)));
            foreach (var (index, label) in choices)
            {
                win.Children.Add(Node(m.X, m.Y, m.W, itemH, Style("row", s), UiNodeKind.Button, label, pickAct, $"{m.Id}|{index}"));
                m.Y += itemH;
            }
        }
        return win0;
    }

    /// <summary>The Settings tab's sections in the order they show, each with its settings. Every setting has a place here (a test sees to it).</summary>
    internal static readonly (string Section, string[] Keys)[] SettingSections =
    [
        ("Talk", [
            nameof(LwSettings.Talk), nameof(LwSettings.Gossip), nameof(LwSettings.BarTalk), nameof(LwSettings.VictoryLines),
            nameof(LwSettings.LookoutCalls), nameof(LwSettings.TownCriers), nameof(LwSettings.AskForNews), nameof(LwSettings.TitleReactions)]),
        ("Jobs and outlaws", [
            nameof(LwSettings.Jobs), nameof(LwSettings.JobCap), nameof(LwSettings.EntrustedCargo), nameof(LwSettings.OutlawReprisals),
            nameof(LwSettings.OutlawCamps)]),
        ("Rivals", [nameof(LwSettings.Rivals), nameof(LwSettings.RivalNameTags), nameof(LwSettings.RecruitRivals)]),
        ("The world", [
            nameof(LwSettings.Heat), nameof(LwSettings.BountyHunters), nameof(LwSettings.HuntersRob), nameof(LwSettings.CrewsBandage),
            nameof(LwSettings.OtherModsNews), nameof(LwSettings.KindnessRemembered), nameof(LwSettings.Alms), nameof(LwSettings.ReputationPrices),
            nameof(LwSettings.HarassmentRaids)]),
        ("Prisoners", [nameof(LwSettings.PrisonerCases), nameof(LwSettings.PrisonerRecovery), nameof(LwSettings.GuestBeds)]),
        ("Your squad", [
            nameof(LwSettings.Memorials), nameof(LwSettings.BuildGraves), nameof(LwSettings.SquadMemories), nameof(LwSettings.Trophies),
            nameof(LwSettings.RememberOutposts)]),
        ("Record and Atlas", [
            nameof(LwSettings.RecordLook), nameof(LwSettings.RecordHotkey), nameof(LwSettings.HudButton), nameof(LwSettings.RecordButton),
            nameof(LwSettings.Atlas), nameof(LwSettings.MapMarks), nameof(LwSettings.MapHeat), nameof(LwSettings.RecordInPanels),
            nameof(LwSettings.TitlesInCharacterNames)]),
        ("Notices", [
            nameof(LwSettings.Notices), nameof(LwSettings.NoticesPlace), nameof(LwSettings.RoadAlerts), nameof(LwSettings.RivalAlerts),
            nameof(LwSettings.StoryAlertSounds)]),
        ("Troubleshooting", [
            nameof(LwSettings.LighterChecks), nameof(LwSettings.MarkTwrLines), nameof(LwSettings.LogChanges), nameof(LwSettings.PlaytestDiagnostics),
            nameof(LwSettings.SavedCharacterTags), nameof(LwSettings.NeckSlotX), nameof(LwSettings.NeckSlotY)]),
    ];

    static readonly Dictionary<string, int> SectionOrder =
        SettingSections.SelectMany((s, i) => s.Keys.Select(key => (key, i))).ToDictionary(x => x.key, x => x.i, StringComparer.Ordinal);

    // within a section, in the order of its list: what belongs together stands together
    static readonly Dictionary<string, int> KeyOrder = SettingSections.SelectMany(s => s.Keys).Select((key, i) => (key, i)).ToDictionary(x => x.key, x => x.i, StringComparer.Ordinal);

    static string SectionOf(string key) => SectionOrder.TryGetValue(key, out int i) ? SettingSections[i].Section : "Other";

    /// <summary>A description cut into lines of about <paramref name="width"/> characters, at most <paramref name="max"/> lines.</summary>
    static List<string> Wrap(string text, int width, int max) => TextWrap.Lines(text, width, max);

    /// <summary>
    /// The Settings tab: the settings in sections that open and shut (Troubleshooting starts shut), a switch as a tick box, a number with - and +
    /// around its value, a choice as a button that moves to the next one. The box at the top searches names, descriptions and sections. What the
    /// setting under the mouse does is written at the bottom. Changes apply at once and are kept (SettingsFile); they also show on Esc > Settings
    /// > Mods. <paramref name="ox"/>, <paramref name="oy"/>: where the window sits on screen (for the mouse).
    /// </summary>
    UiNode SettingsPage(UiNode win, float w, float h, float s, float ox, float oy)
    {
        var all = SettingsFile.Group?.Settings ?? [];
        float right = w - 10 * s, head = 88 * s;
        void Preset(string text, string argument, float width, bool on = false)
        {
            float room = Room(text, width * s, s);
            right -= room;
            win.Children.Add(Node(right, head, room, 26 * s, Style(on ? "tabOn" : "button", s), UiNodeKind.Button, text, preset, argument));
            right -= 6 * s;
        }
        string? inUse = SettingsFile.Group is { } current ? SettingsFile.ProfileIn(current) : null;   // yellow, like the other chosen options
        Preset("Defaults", "defaults", 90);
        Preset("Record only", "record", 110);
        right -= 10 * s;
        foreach (string profile in (string[])["Full", "Standard", "Light"]) Preset(profile, profile.ToLowerInvariant(), 84, profile.ToLowerInvariant() == inUse);
        SearchBox(win, 10 * s, head, right - 14 * s, s, SettingsFile.Ruled ? "Host and admins only. Search settings"
            : NetBridge.Replica ? "Search the server's settings" : "Search settings");

        string[] words = lastQuery.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var folds = foldsOf.GetValueOrDefault(tab);
        const string Shut = "Troubleshooting";
        // a header, then its settings while it is open; a search opens every section it finds something in
        var rows = new List<(string? Section, bool Open, ModSetting? Setting)>();
        foreach (var section in all.OrderBy(st => KeyOrder.GetValueOrDefault(st.Key, int.MaxValue)).GroupBy(st => SectionOf(st.Key)))
        {
            var found = section.Where(st => words.Length == 0 || words.All(word =>
                $"{st.Label} {st.Hint} {section.Key} {Shown(st.Label)} {Shown(st.Hint)} {Shown(section.Key)}".Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();
            if (found.Count == 0) continue;
            bool isOpen = words.Length > 0 || (folds is not null && folds.TryGetValue(section.Key, out bool kept) ? kept : section.Key != Shut);
            rows.Add((section.Key, isOpen, null));
            if (isOpen) rows.AddRange(found.Select(st => ((string?)null, false, (ModSetting?)st)));
        }

        float rowH = 30 * s, top = 120 * s, about0 = h - 106 * s, listW = w - 20 * s, textW = listW - ScrollPane.Bar - 6 * s, valueW = 220 * s;
        var list = Pane(win, 10 * s, top, listW, about0 - 6 * s - top, rows.Count * rowH, s, out float above, out float below).Children;
        float at = ScrollPane.Offset(reg!, PaneId), view = about0 - 6 * s - top;
        var mouse = UiInput.Mouse;
        bool over = UiInput.HasMouse && mouse.X >= ox + 10 * s && mouse.X <= ox + 10 * s + textW && mouse.Y >= oy + top && mouse.Y < oy + top + view;
        ModSetting? told = null;
        for (int i = Math.Max(0, (int)(above / rowH)); i < rows.Count && i * rowH < below; i++)
        {
            float y = i * rowH;
            var (section, isOpen, setting) = rows[i];
            if (setting is not { } st)
            {
                string label = (isOpen ? "–  " : "+  ") + Shown(section!);
                list.Add(Node(0, y + 3 * s, textW, rowH - 5 * s, Style("fold", s), UiNodeKind.Button, label, fold, (isOpen ? "0" : "1") + section));
                if (Vanilla) list.Add(Node(0, y + 3 * s, textW, rowH - 5 * s, Style("foldText", s), UiNodeKind.Label, label));
                continue;
            }
            bool hovered = over && mouse.Y - oy - top + at >= y && mouse.Y - oy - top + at < y + rowH;
            if (hovered || told is null && aboutKey == st.Key) told = st;
            if (st.Kind == ModSettingKind.Switch)
            {
                bool on = st.Get() is true, partly = on && SettingsFile.Partly(st.Key);
                float box = 18 * s, by = y + (rowH - 2 * s - box) / 2;
                // the row is the button: its tick, then its name
                list.Add(Node(0, y, textW, rowH - 2 * s, Style("tickRow", s), UiNodeKind.Button, st.Label + (partly ? "  " + Shown("(partly on)") : ""), change, st.Key + "|+"));
                list.Add(Node(8 * s, by, box, box, Style("tickEdge", s)));
                list.Add(Node(8 * s + 2 * s, by + 2 * s, box - 4 * s, box - 4 * s, Style("tickHole", s)));
                if (on) list.Add(Node(8 * s + 4 * s, by + (partly ? box / 2 - 1.5f * s : 4 * s), box - 8 * s, partly ? 3 * s : box - 8 * s, Style("tickOn", s)));
                continue;
            }
            list.Add(Node(0, y, textW - valueW - 10 * s, rowH - 2 * s, Style("row", s), UiNodeKind.Button, st.Label, about, st.Key));
            float vx = textW - valueW;
            if (st.Kind == ModSettingKind.Slider)
            {
                list.Add(Node(vx, y, 40 * s, rowH - 4 * s, Style("button", s), UiNodeKind.Button, "-", change, st.Key + "|-"));
                list.Add(Node(vx + 44 * s, y, valueW - 88 * s, rowH - 4 * s, Style("cell", s), UiNodeKind.Label, st.Text));
                list.Add(Node(vx + valueW - 40 * s, y, 40 * s, rowH - 4 * s, Style("button", s), UiNodeKind.Button, "+", change, st.Key + "|+"));
            }
            else list.Add(Node(vx, y, valueW, rowH - 4 * s, Style("button", s), UiNodeKind.Button, st.Text, change, st.Key + "|+"));
        }
        if (rows.Count == 0) list.Add(Node(0, 0, textW, rowH, Style("muted", s), UiNodeKind.Label, $"No setting matches \"{lastQuery}\"."));

        // what the setting under the mouse (or the last name clicked) does, always in the same place
        win.Children.Add(Node(10 * s, about0, w - 20 * s, 94 * s, Style("tip", s)));
        string tip = told is null
            ? SettingsFile.OlderChoices is > 0 and var older ? UiLanguage.Format("{0} choices from an older version still count. Defaults clears them.", older)
                : "Point at a setting to see what it does."
            : NetBridge.Replica
                ? (SettingsFile.PlayersOwn.Contains(told.Key) ? "Yours alone in multiplayer. "
                    : SettingsFile.ServerDecides ? "The server's: only its host and admins can change it, for everyone. "
                    : "The server's: a change here applies for everyone. ") + told.Hint
                : told.Hint ?? "";
        var lines = Wrap(Shown(tip), Math.Max(30, (int)((w - 40 * s) / (7.4f * s))), 4);
        for (int i = 0; i < lines.Count; i++)
            win.Children.Add(Node(10 * s, about0 + 3 * s + i * 22 * s, w - 20 * s, 22 * s, Style("tipText", s), UiNodeKind.Label, lines[i]));
        return win;
    }

    /// <summary>
    /// <summary>The titles catalog with only the held titles (lines marked "*"), each group's header kept only when it has one.</summary>
    static string[] EarnedOnly(string[] lines)
    {
        var keep = new List<string>();
        string? header = null;
        foreach (var l in lines)
        {
            if (l.StartsWith("--", StringComparison.Ordinal)) { header = l; continue; }
            if (l.Length == 0) continue;
            if (!l.StartsWith('*')) { if (keep.Count == 0) keep.Add(l); continue; }
            if (header is not null) { keep.Add(""); keep.Add(header); header = null; }
            keep.Add(l);
        }
        if (keep.Count <= 1) keep.Add("No titles earned yet.");
        return [.. keep];
    }

    // Export only the text published by the tick. The UI callback never reads the world.
    static string Export(bool chronicle)
    {
        try
        {
            const string Folder = "The Wasteland Remembers";
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string directory = Path.Combine(documents.Length > 0 ? documents :
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Folder);
            Directory.CreateDirectory(directory);
            string name = chronicle ? $"Squad chronicle {DateTime.Now:yyyy-MM-dd HHmmssfff}.html"
                : $"Squad story {DateTime.Now:yyyy-MM-dd HHmm}.txt";
            string file = Path.Combine(directory, name);
            File.WriteAllText(file, chronicle ? ChronicleHtml() : LineLanguage.Shown(StoryText()));
            return $"Saved to {file}";
        }
        catch (Exception e)
        {
            RecordHost.Log($"story export failed: {e.GetBaseException().Message}");
            return "Could not save the file (see log.txt).";
        }
    }

    static string ExportPlaytest()
    {
        try
        {
            string name = $"TWR-playtest-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.txt";
            WritePlaytest(name);
            return $"Saved {name}";
        }
        catch (Exception e)
        {
            RecordHost.Log($"playtest export failed: {e.GetBaseException().Message}");
            return "Could not save the playtest log (see log.txt).";
        }
    }

    /// <summary>For tests: where playtest logs go instead of Documents\The Wasteland Remembers.</summary>
    internal static string? PlaytestFolder;

    /// <summary>Writes the playtest report to <paramref name="name"/> in Documents\The Wasteland Remembers (or Local Application Data
    /// without a Documents folder): the button's export and the automatic one (PlaytestLog.AutoExport) share it. Throws on failure.</summary>
    internal static string WritePlaytest(string name)
    {
        const string folder = "The Wasteland Remembers";
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string directory = PlaytestFolder ?? Path.Combine(documents.Length > 0 ? documents :
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), folder);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name), temp = path + ".tmp";
        File.WriteAllText(temp, PlaytestLog.Report(StoryText()));
        File.Move(temp, path, overwrite: true);                  // a crash mid-write leaves the last whole copy
        return path;
    }

    static List<(string Title, string Body)> StoryChapters()
    {
        List<(string, string)> chapters =
        [
            ("The squad", RecordHost.Panel),
            ("Titles", RecordHost.CatalogText),
            ("History", RecordHost.HistoryText),
            ("The fallen", RecordHost.FallenText),
        ];
        string outposts = OutpostMemories.Chronicle;
        if (outposts.Length > 0) chapters.Add(("Outposts", outposts));
        return chapters;
    }

    internal static string StoryText()
    {
        string line = Environment.NewLine;
        return string.Join(line + line, StoryChapters().Select(part => part.Title.ToUpperInvariant() + line + part.Body));
    }

    internal static string ChronicleHtml()
    {
        // a story, not the window's tabs (seen in bv): History from day 1 forwards, repeats folded; titles earned, not all 75; a heading
        // with the squad's name and the days covered
        IReadOnlyList<(string Title, string Body)> individual = [];
        if (LwMod.Settings.ChronicleChapters) individual = RecordHost.Chronicle;
        var chapters = StoryChapters().Where(c => individual.Count == 0 || c.Title != "The fallen").Select(c => c.Title switch
        {
            "Titles" => (Title: UiLanguage.Text(c.Title), Body: ChronicleRules.EarnedTitles(c.Body)),
            "History" => (Title: UiLanguage.Text(c.Title), Body: ChronicleRules.Forwards(c.Body)),
            _ => (Title: UiLanguage.Text(c.Title), c.Body),
        }).ToList();
        string heading = ChronicleRules.Heading(RecordHost.Panel, RecordHost.HistoryText, UiLanguage.Format);
        if (individual.Count > 0) chapters.InsertRange(2, individual);
        var rivals = RecordHost.AtlasPages.Where(page => page.Key.StartsWith("r:", StringComparison.Ordinal))
            .OrderBy(page => page.Key, StringComparer.Ordinal).Select(page => page.Value);
        string grudges = string.Join("\n\n", rivals);
        if (grudges.Length > 0) chapters.Add((UiLanguage.Text("Rivals"), grudges));
        var html = new System.Text.StringBuilder("""
            <!doctype html>
            <html lang="en-GB">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
            <title>{{TITLE}}</title>
            <style>
            body { margin: 0 auto; width: min(44rem, 90vw); color: #2d251d; background: #f6f0e4; font: 1rem/1.55 Georgia, serif; }
            header { border-bottom: 0.2rem solid #7a3e2a; padding: 2rem 0 1rem; }
            h1, h2 { line-height: 1.2; }
            h2 { break-after: avoid; }
            section { border-bottom: 1px solid #c5ad95; padding: 0.5rem 0 1rem; }
            .lines { white-space: pre-wrap; overflow-wrap: anywhere; }
            @media print {
                body { width: auto; color: #000; background: #fff; }
                section { break-inside: avoid-page; }
                .lines { orphans: 3; widows: 3; }
            }
            </style>
            </head>
            <body>
            <header><h1>{{TITLE}}</h1></header>
            <main>

            """);
        foreach (var (title, body) in chapters)
        {
            html.Append("<section><h2>").Append(System.Net.WebUtility.HtmlEncode(title))
                .Append("</h2><div class=\"lines\">").Append(System.Net.WebUtility.HtmlEncode(LineLanguage.Shown(body)))
                .AppendLine("</div></section>");
        }
        html.AppendLine("</main></body></html>");
        return html.Replace("{{TITLE}}", System.Net.WebUtility.HtmlEncode(heading)).ToString();
    }

    // Meitou 0.19 image nodes, found by name so older versions (no faces) still load: UiNodeKind.Image and UiNode.Portrait.
    static readonly UiNodeKind? ImageKind = Enum.TryParse<UiNodeKind>("Image", out var k) ? k : null;
    static readonly System.Reflection.PropertyInfo? ImageProp = typeof(UiNode).GetProperty("Image");
    static readonly System.Reflection.PropertyInfo? PortraitProp = typeof(UiNode).GetProperty("Portrait");
    public static bool CanShowFaces => ImageKind is not null && PortraitProp is not null;

    /// <summary>A portrait of a CHARACTER record, drawn as the squad bar draws portraits; null on a Meitou without image nodes.</summary>
    UiNode? PortraitNode(float x, float y, float size, string key)
    {
        if (ImageKind is not { } kind) return null;
        string? record = RecordHost.AtlasPortraits.GetValueOrDefault(key);
        CharacterId? live = AtlasLiveFaces.Find(key);
        if (live is null && (record is null || PortraitProp is null)) return null;
        try
        {
            var node = new UiNode(reg!.Key($"n{ids++}"), kind) { Placement = new UiPlacement(size, size, x, y), Pickable = false };
            if (live is { } actor) AtlasLiveFaces.Set(node, actor);
            else
                PortraitProp!.SetValue(node, record);
            return node;
        }
        catch { return null; }
    }

    /// <summary>
    /// What the window shows for a text: the interface catalogue's words, else the lines files' (the texts the mod builds: History, the Atlas,
    /// the record), English when neither has it.
    /// </summary>
    static string Shown(string text) => text.Length == 0 ? text : LineLanguage.Shown(UiLanguage.Text(text));

    UiNode Node(float x, float y, float w, float h, string style, UiNodeKind kind = UiNodeKind.Panel, string text = "", string? action = null,
        string argument = "")
    {
        string shown = Shown(text);
        return new(reg!.Key($"n{ids++}"), kind)
        {
            Placement = new UiPlacement(Math.Max(0, w), Math.Max(0, h), x, y), Style = kind == UiNodeKind.Button ? Fitted(style, shown, w) : style,
            Text = shown, Action = action ?? "", Argument = argument, Pickable = kind == UiNodeKind.Button,
        };
    }

    /// <summary>The window's look (a setting): "Vanilla" dresses it in the game's own skins (Kenshi_UI.png's rusted plates, its buttons, its
    /// paper text boxes), "Plain" in flat colours (the look before; also the fallback if a UI mod's skins clash), "Framed" in a shadowed frame
    /// under a parchment title band, after the look of the windows other Meitou mods draw (grizz's idea, Discord, 2026-12-20; our own code).</summary>
    public static readonly string[] Looks = ["Vanilla", "Plain", "Framed"];

    public static volatile string Look = Looks[0];

    static bool Vanilla => !Framed && Look != "Plain";
    static bool Framed => Look == "Framed";

    // the framed look: a soft shadow in two steps, a dark edge, a thin parchment line, then the window itself
    static readonly System.Numerics.Vector4 Parchment = new(0.78f, 0.7f, 0.54f, 1f), ParchmentLine = new(0.55f, 0.47f, 0.33f, 1f),
        FrameBody = new(0.085f, 0.075f, 0.06f, 1f), FrameEdge = new(0.03f, 0.025f, 0.02f, 1f);

    /// <summary>Draws the frame under everything else in the window.</summary>
    void Frame(UiNode win, float w, float h, float s)
    {
        foreach (var (inset, role) in new[] { (1.5f, "frameShadow"), (3f, "frameEdge"), (4f, "frameLine"), (5f, "frameBody") })
            win.Children.Add(Node(inset * s, inset * s, w - 2 * inset * s, h - 2 * inset * s, Style(role, s)));
    }

    static readonly Dictionary<string, string> framedTitles = new()
    {
        ["Squad record"] = "Squad Record", ["Squad record - titles"] = "Squad Record: Titles", ["Squad record - history"] = "Squad Record: History",
        ["Squad record - the fallen"] = "Squad Record: The Fallen", ["Squads - roles"] = "Squads: Roles", ["What’s active"] = "What’s Active",
    };

    /// <summary>The title as a heading in English; a translated title is left as its translator wrote it.</summary>
    static string FramedTitle(string title) =>
        UiLanguage.Text(title) is { } said && said != title ? said : framedTitles.GetValueOrDefault(title, title);

    /// <summary>The framed look's style for a role; null where the plain one does.</summary>
    static UiStyle? FramedStyle(string role, float s, UiInsets pad) => role switch
    {
        "window" => new UiStyle { Background = new(0, 0, 0, 0.3f) },
        "frameShadow" => new UiStyle { Background = new(0, 0, 0, 0.55f) },
        "frameEdge" => new UiStyle { Background = FrameEdge },
        "frameLine" => new UiStyle { Background = ParchmentLine },
        "frameBody" => new UiStyle { Background = FrameBody },
        "header" => new UiStyle { Background = Parchment },
        "title" => new UiStyle { Text = PaperInk, TextScale = 1.15f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0), FontName = "Kenshi_PaintedTextFont_Medium" },
        "button" => new UiStyle { Background = new(0.24f, 0.19f, 0.13f, 1f), Hover = new(0.34f, 0.27f, 0.18f, 1f), Active = new(0.45f, 0.36f, 0.23f, 1f), Text = Ink,
            TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "tab" => new UiStyle { Background = new(0.17f, 0.14f, 0.1f, 1f), Hover = new(0.29f, 0.23f, 0.16f, 1f), Active = new(0.45f, 0.36f, 0.23f, 1f), Text = Muted,
            TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "tabOn" => new UiStyle { Background = new(0.42f, 0.34f, 0.22f, 1f), Hover = new(0.42f, 0.34f, 0.22f, 1f), Active = new(0.45f, 0.36f, 0.23f, 1f), Text = Ink,
            TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "row" => new UiStyle { Background = FrameBody, Hover = new(0.24f, 0.19f, 0.13f, 1f), Active = new(0.34f, 0.27f, 0.18f, 1f), Text = Ink, TextScale = 0.86f * s, TextPadding = pad },
        "fold" => new UiStyle { Background = new(0.19f, 0.155f, 0.11f, 1f), Hover = new(0.29f, 0.23f, 0.16f, 1f), Active = new(0.45f, 0.36f, 0.23f, 1f), Text = Parchment,
            TextScale = 0.95f * s, TextPadding = pad },
        "search" => new UiStyle { Background = new(0.045f, 0.04f, 0.03f, 1f), Hover = new(0.12f, 0.1f, 0.07f, 1f), Active = new(0.24f, 0.19f, 0.13f, 1f), Text = Muted,
            TextScale = 0.86f * s, TextPadding = pad },
        "card" or "stripe" => new UiStyle { Background = new(0.135f, 0.115f, 0.085f, 1f) },
        "line" => new UiStyle { Background = ParchmentLine },
        "rust" => new UiStyle { Background = Parchment },
        "section" => new UiStyle { Text = Parchment, TextScale = 0.95f * s, TextPadding = pad },
        _ => null,
    };

    // the game's text colour on its paper boxes (#140806, the palette's Secondary: Meitou docs/game/ui-screens.md) and two softer inks
    static readonly System.Numerics.Vector4 PaperInk = new(0.08f, 0.03f, 0.02f, 1f), PaperMuted = new(0.27f, 0.19f, 0.13f, 1f),
        PaperRust = new(0.45f, 0.17f, 0.08f, 1f);

    /// <summary>The vanilla look's style for a role; null where the plain one does (labels on the window's plate keep their inks).</summary>
    static UiStyle? VanillaStyle(string role, float s, UiInsets pad) => role switch
    {
        "window" => new UiStyle { Skin = "Kenshi_FloatingPanelSkin" },
        "header" => new UiStyle { Skin = "Kenshi_GenericWindowHeaderSkin" },
        "title" => new UiStyle { Text = Ink, TextScale = 1.15f * s, TextPadding = new UiInsets(14 * s, 0, 6 * s, 0), FontName = "Kenshi_PaintedTextFont_Medium" },
        "button" or "native" => new UiStyle { Skin = "Kenshi_Button1Skin", Text = Ink, TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "tab" => new UiStyle { Skin = "Kenshi_Button1Skin", Text = Muted, TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "tabOn" => new UiStyle { Skin = "Kenshi_Button1Skin", Text = SkillInk, TextScale = 0.9f * s, TextAlign = "Center VCenter" },
        "fold" => new UiStyle { Skin = "Kenshi_FloatingPanelThinSkin", Text = Ink with { W = 0 }, TextScale = 0.92f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "foldText" => new UiStyle { Text = Ink, TextScale = 0.92f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "search" => new UiStyle { Skin = "Kenshi_GenericTextBoxFlatSmallSkin", Text = PaperMuted, TextScale = 0.86f * s, TextPadding = new UiInsets(10 * s, 0, 6 * s, 0) },
        "card" => new UiStyle { Skin = "Kenshi_GenericTextBoxFlatSkin" },
        "cardHead" => new UiStyle { Text = PaperInk, TextScale = 0.95f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "cardBody" => new UiStyle { Text = PaperMuted, TextScale = 0.82f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "cardQuote" => new UiStyle { Text = PaperRust, TextScale = 0.9f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "tip" => new UiStyle { Skin = "Kenshi_GenericTextBoxFlatSkin" },
        "tipText" => new UiStyle { Text = PaperInk, TextScale = 0.82f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
        "line" => new UiStyle { Background = Rust with { W = 0.7f } },
        "plate" => new UiStyle { Skin = "Kenshi_BuildPanelSkin" },
        "section" => new UiStyle { Text = new(0.80f, 0.68f, 0.44f, 1f), TextScale = 0.95f * s, TextPadding = pad },
        // rows sit on the plate itself: no fill of their own, a lighter wash under the pointer
        "row" => new UiStyle { Background = Clear, Hover = ButtonHover with { W = 0.7f }, Active = ButtonDown with { W = 0.8f }, Text = Ink, TextScale = 0.86f * s, TextPadding = pad },
        _ => null,
    };

    /// <summary>No fill to speak of, but one: Meitou draws the hover colour on a button's text, not behind it, when it has none at all.</summary>
    static readonly System.Numerics.Vector4 Clear = new(0, 0, 0, 0.004f);

    /// <summary>A style for a role at this scale, registered the first time it is asked for.</summary>
    string Style(string role, float s)
    {
        bool vanilla = Vanilla, framed = Framed;
        string key = $"{(vanilla ? "v-" : framed ? "f-" : "")}{role}-{(int)MathF.Round(s * 20)}";
        if (styles.TryGetValue(key, out var made)) return made;
        var pad = new UiInsets(8 * s, 0, 6 * s, 0);
        var style = (vanilla ? VanillaStyle(role, s, pad) : framed ? FramedStyle(role, s, pad) : null) ?? role switch
        {
            "window" => new UiStyle { Background = WindowBg },
            "header" => new UiStyle { Background = HeaderBg },
            "line" => new UiStyle { Background = Line },
            "title" => new UiStyle { Text = Ink, TextScale = 1.2f * s, TextPadding = pad },
            "welcome" => new UiStyle { Text = SkillInk, TextScale = 0.9f * s, TextPadding = pad },
            "welcomeHead" => new UiStyle { Text = SkillInk, TextScale = 1.12f * s, TextPadding = pad },
            "section" => new UiStyle { Text = Line, TextScale = 0.95f * s, TextPadding = pad },
            "muted" => new UiStyle { Text = Muted, TextScale = 0.82f * s, TextPadding = pad },
            "button" => new UiStyle { Background = ButtonBg, Hover = ButtonHover, Active = ButtonDown, Text = Ink, TextScale = 0.9f * s,
                TextAlign = "Center VCenter" },
            // the game's own button look (the skin Meitou gives mod buttons in its panels), for the HUD button beside the game's buttons
            "native" => new UiStyle { Skin = "Kenshi_Button1Skin", TextAlign = "Center VCenter" },
            "tip" => new UiStyle { Background = HeaderBg },
            "tipText" => new UiStyle { Text = Ink, TextScale = 0.82f * s, TextPadding = pad },
            "row" => new UiStyle { Background = WindowBg, Hover = ButtonHover, Active = ButtonDown, Text = Ink, TextScale = 0.86f * s, TextPadding = pad },
            "tabOn" => new UiStyle { Background = TabOn, Hover = TabOn, Active = ButtonDown, Text = Ink, TextScale = 0.9f * s, TextAlign = "Center VCenter" },
            "tab" => new UiStyle { Background = ButtonBg, Hover = ButtonHover, Active = ButtonDown, Text = Muted, TextScale = 0.9f * s, TextAlign = "Center VCenter" },
            "search" => new UiStyle { Background = SearchBg, Hover = ButtonHover, Active = ButtonDown, Text = Muted, TextScale = 0.86f * s, TextPadding = pad },
            "searchHint" => new UiStyle { Text = vanilla ? PaperMuted : Muted with { W = 0.75f }, TextScale = 0.86f * s, TextPadding = new UiInsets(12 * s, 0, 6 * s, 0) },
            "tickRow" => new UiStyle { Background = Clear, Hover = ButtonHover with { W = 0.7f }, Active = ButtonDown with { W = 0.8f }, Text = Ink, TextScale = 0.86f * s,
                TextPadding = new UiInsets(36 * s, 0, 6 * s, 0) },
            "tickEdge" => new UiStyle { Background = framed ? ParchmentLine : Line },
            "tickHole" => new UiStyle { Background = SearchBg },
            "tickOn" => new UiStyle { Background = SkillInk },
            "fold" => new UiStyle { Background = FoldBg, Hover = ButtonHover, Active = ButtonDown, Text = Rust, TextScale = 0.95f * s, TextPadding = pad },
            "new" => new UiStyle { Text = SkillInk, TextScale = 0.78f * s, TextAlign = "Right VCenter", TextPadding = new UiInsets(0, 0, 6 * s, 0) },
            "card" => new UiStyle { Background = CardBg },
            "rust" => new UiStyle { Background = Rust },
            "cardHead" => new UiStyle { Text = Ink, TextScale = 0.95f * s, TextPadding = pad },
            "earned" => new UiStyle { Text = SkillInk, TextScale = 0.86f * s, TextPadding = pad },
            "small" => new UiStyle { Text = Muted, TextScale = 0.72f * s, TextPadding = pad },
            "note" => new UiStyle { Text = SkillInk, TextScale = 0.84f * s, TextPadding = pad },
            "cell" => new UiStyle { Text = Ink, TextScale = 0.86f * s, TextAlign = "Center VCenter" },
            "stripe" => new UiStyle { Background = CardBg },
            "cardBody" => new UiStyle { Text = Muted, TextScale = 0.82f * s, TextPadding = pad },
            "cardQuote" => new UiStyle { Text = SkillInk, TextScale = 0.9f * s, TextPadding = pad },
            _ => new UiStyle { Text = Ink, TextScale = 0.86f * s, TextPadding = pad },
        };
        made = reg!.RegisterStyle(key, style);
        styles[key] = made;
        dressed[made] = style;
        return made;
    }

    /// <summary>The registered styles by name, for the smaller copies <see cref="Fitted"/> makes.</summary>
    readonly Dictionary<string, UiStyle> dressed = [];

    UiFrameContext? frame;

    /// <summary>The width a button needs for its text as the player sees it, never under <paramref name="least"/>.</summary>
    float Room(string text, float least, float s) => frame is null ? least : Math.Max(least, MeasuredWidth(frame, Shown(text), 0.9f * s) + 22 * s);

    /// <summary>
    /// A button's style, or a copy with smaller letters when its text is wider than the button (translations: "¿Qué está activo?" on a tab made for
    /// "What's active" lost both its ends). Down to 60% in steps of 5%.
    /// </summary>
    string Fitted(string style, string text, float width)
    {
        if (text.Length < 2 || frame is null || !dressed.TryGetValue(style, out var look)) return style;
        float scale = TextWrap.FitScale(MeasuredWidth(frame, text, look.TextScale), width);
        if (scale >= 1) return style;
        string key = $"{style}-fit{(int)MathF.Round(scale * 100)}";
        if (styles.TryGetValue(key, out var made)) return made;
        return styles[key] = reg!.RegisterStyle(key.Split(':')[^1], look with { TextScale = look.TextScale * scale });
    }
}
