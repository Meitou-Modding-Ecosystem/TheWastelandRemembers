using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>The record pages a server sends its players (NetBridge): what the Squad Record window shows, built from <see cref="RecordHost"/>.</summary>
public sealed class NetRecord
{
    internal int World;
    internal string Panel = "", CatalogText = "", HistoryText = "", FallenText = "";
    internal IReadOnlyList<string[]> HistoryKeys = [];
    internal IReadOnlyList<(string Title, string Body)> Chronicle = [];
    internal IReadOnlyList<RecordView.MemberRow> Members = [];
    internal JobRow[] Jobs = [];
    internal IReadOnlyList<SquadRoles.Row> Squads = [];
    internal string? SquadsProblem;
}

/// <summary>The Atlas a server sends its players (NetBridge), built from <see cref="RecordHost"/>.</summary>
public sealed class NetAtlas
{
    internal string List = "";
    internal IReadOnlyDictionary<string, string> Pages = new Dictionary<string, string>(), Portraits = new Dictionary<string, string>();
    internal IReadOnlySet<string> Near = new HashSet<string>(), Pins = new HashSet<string>();
    internal IReadOnlyDictionary<string, int>? Seen;
}

/// <summary>The server's values of the settings it owns (NetBridge, SettingsFile.PlayersOwn are left out).</summary>
public sealed class NetSettings
{
    internal IReadOnlyDictionary<string, string> Values = new Dictionary<string, string>();
}

/// <summary>The server's newest floating notices, numbered (NetBridge, Notices.Recent).</summary>
public sealed class NetNotices
{
    internal string Session = "";
    internal (long Serial, string Text, Notices.Kind Kind)[] Items = [];
}

/// <summary>The squad record in the game's own panels (PanelLines) and the titles beside names (CharacterTitleDisplay), from a server.</summary>
public sealed class NetPanels
{
    internal PrisonerCases.CustodyBoard? Custody;
    internal NetMenus.Row[] Menu = [];
    internal IReadOnlyDictionary<string, GraveBook.Row> Graves = new Dictionary<string, GraveBook.Row>();
    internal IReadOnlyDictionary<ulong, string> Titles = new Dictionary<ulong, string>();
    internal IReadOnlyDictionary<CharacterId, string> Rivals = new Dictionary<CharacterId, string>();
    internal IReadOnlyDictionary<CharacterId, IReadOnlyList<PanelLines.Row>> Squad = new Dictionary<CharacterId, IReadOnlyList<PanelLines.Row>>();
    internal IReadOnlyDictionary<string, IReadOnlyList<PanelLines.Row>> Fallen = new Dictionary<string, IReadOnlyList<PanelLines.Row>>();
}

/// <summary>The map's marks and heat (NightlyHooks), from a server.</summary>
public sealed class NetMap
{
    internal IReadOnlyList<MapMark> Marks = [];
    internal NightlyHooks.MapHeatView? Heat;
}

/// <summary>Who can be asked for news (NightlyHooks.AskSession), from a server: a player's game has no world to work it out from.</summary>
public sealed class NetNews
{
    internal (float X, float Z)[] Towns = [];
    internal IReadOnlySet<int>? SilentFactions, Hostile;
    internal IReadOnlySet<CharacterId>? Guests, Silent;
}

/// <summary>
/// What a player's window asks of the server (NetBridge): <c>atlas-pin</c>, <c>atlas-seen</c>, <c>atlas-seen-all</c> (as
/// <see cref="RecordHost.AtlasAsks"/>), <c>job-dismiss</c> (a job's id, step and revision), <c>setting</c> (a key and -1 or +1, as a click on
/// the Settings tab), <c>preset</c> (a preset's name), <c>squad-role</c> (a squad's id and the Squads tab's choice), <c>squad-home</c> (a
/// squad's id), <c>ask-news</c> (the person asked: slot and generation).
/// </summary>
public sealed record TwrAsk(string Kind, string Key, int A, int B) : SimCommand;

/// <summary>
/// Multiplayer (roadmap 2.91; EdwardJS on Discord, 2026-12-14: the Squad Record said "No world yet" in a hosted game). In a Meitou
/// multiplayer game only the server has a world and runs our systems; every player's game, the host's too, is a replica drawing snapshots, so
/// the statics our systems fill (<see cref="RecordHost"/>) stay empty there. The server publishes the window's pages as two snapshot
/// extras (<see cref="NetRecord"/>, <see cref="NetAtlas"/>), which Meitou 0.28+ (API 9, <c>RegisterSnapshotExtra</c>) sends to every
/// player; each player's frame puts them back into <see cref="RecordHost"/>. What the window asks goes up as a networked command
/// (<see cref="TwrAsk"/>, <c>RegisterCommand</c>). All by reflection, with codecs made at load (ObserverEmit): the DLL builds against
/// Meitou 0.17.3, which has none of it, and there this does nothing. A single player's world publishes nothing (no server).
/// </summary>
public static class NetBridge
{
    static object? context;
    static MethodInfo? enqueue;
    static PropertyInfo? tick;
    static Func<World, bool>? isServer;
    static volatile NetRecord? appliedRecord;
    static volatile NetAtlas? appliedAtlas;
    static volatile NetSettings? appliedSettings;
    static volatile NetNotices? appliedNotices;
    static volatile NetPanels? appliedPanels;
    static volatile NetMap? appliedMap;
    static volatile NetNews? appliedNews;

    /// <summary>This game is a player's of a server: the server's pages have come in. The window's asks go to the server then.</summary>
    public static volatile bool Replica;

    /// <summary>The codecs made at load (world tests read them).</summary>
    internal static object? RecordCodec, AtlasCodec, SettingsCodec, NoticesCodec, PanelsCodec, MapCodec, NewsCodec, AskCodec;

    /// <summary>Registers the extras, the command, the sources and the frame hook when this Meitou has them. Returns whether it did.</summary>
    public static bool Register(object modContext, Action<string> log)
    {
        try
        {
            var sim = typeof(World).Assembly;
            if (sim.GetType("Meitou.Simulation.Network.ISnapshotExtraCodec`1") is not { } extraCodec ||
                sim.GetType("Meitou.Simulation.Network.ICommandCodec`1") is not { } commandCodec ||
                sim.GetType("Meitou.Simulation.ISnapshotSource") is not { } source ||
                typeof(WorldSettings).GetProperty("Server") is not { } server ||
                Generic(modContext, "RegisterSnapshotExtra", 2) is not { } registerExtra ||
                Generic(modContext, "RegisterCommand", 3) is not { } registerCommand)
            {
                log("multiplayer: this Meitou has no networked extras (API 9, Meitou 0.28+); the record window works in single player only");
                return false;
            }
            var world = Expression.Parameter(typeof(World), "world");
            isServer = Expression.Lambda<Func<World, bool>>(Expression.NotEqual(
                Expression.Property(Expression.Property(world, nameof(World.Settings)), server), Expression.Constant(null)), world).Compile();

            RecordCodec = Codec(extraCodec, typeof(NetRecord), nameof(WriteRecord), nameof(ReadRecord), "NetRecordCodec");
            AtlasCodec = Codec(extraCodec, typeof(NetAtlas), nameof(WriteAtlas), nameof(ReadAtlas), "NetAtlasCodec");
            SettingsCodec = Codec(extraCodec, typeof(NetSettings), nameof(WriteSettings), nameof(ReadSettings), "NetSettingsCodec");
            NoticesCodec = Codec(extraCodec, typeof(NetNotices), nameof(WriteNotices), nameof(ReadNotices), "NetNoticesCodec");
            PanelsCodec = Codec(extraCodec, typeof(NetPanels), nameof(WritePanels), nameof(ReadPanels), "NetPanelsCodec");
            MapCodec = Codec(extraCodec, typeof(NetMap), nameof(WriteMap), nameof(ReadMap), "NetMapCodec");
            NewsCodec = Codec(extraCodec, typeof(NetNews), nameof(WriteNews), nameof(ReadNews), "NetNewsCodec");
            AskCodec = Codec(commandCodec, typeof(TwrAsk), nameof(WriteAsk), nameof(ReadAsk), "TwrAskCodec");
            var recordSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishRecord))!, "NetRecordSource");
            var atlasSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishAtlas))!, "NetAtlasSource");
            var settingsSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishSettings))!, "NetSettingsSource");
            var noticesSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishNotices))!, "NetNoticesSource");
            var panelsSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishPanels))!, "NetPanelsSource");
            var mapSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishMap))!, "NetMapSource");
            var newsSource = ObserverEmit.BuildSnapshotSource(source, typeof(NetBridge).GetMethod(nameof(PublishNews))!, "NetNewsSource");
            if (RecordCodec is null || AtlasCodec is null || SettingsCodec is null || NoticesCodec is null || PanelsCodec is null || MapCodec is null ||
                NewsCodec is null || newsSource is null || AskCodec is null || recordSource is null || atlasSource is null || settingsSource is null || noticesSource is null ||
                panelsSource is null || mapSource is null)
            {
                log("multiplayer: could not build the network codecs; the record window works in single player only");
                return false;
            }
            registerExtra.MakeGenericMethod(typeof(NetRecord)).Invoke(modContext, ["record", RecordCodec]);
            registerExtra.MakeGenericMethod(typeof(NetAtlas)).Invoke(modContext, ["atlas", AtlasCodec]);
            registerExtra.MakeGenericMethod(typeof(NetSettings)).Invoke(modContext, ["settings", SettingsCodec]);
            registerExtra.MakeGenericMethod(typeof(NetNotices)).Invoke(modContext, ["notices", NoticesCodec]);
            registerExtra.MakeGenericMethod(typeof(NetPanels)).Invoke(modContext, ["panels", PanelsCodec]);
            registerExtra.MakeGenericMethod(typeof(NetMap)).Invoke(modContext, ["map", MapCodec]);
            registerExtra.MakeGenericMethod(typeof(NetNews)).Invoke(modContext, ["news", NewsCodec]);
            registerCommand.MakeGenericMethod(typeof(TwrAsk)).Invoke(modContext, ["ask", AskCodec, null]);
            var add = modContext.GetType().GetMethod("AddSystem");
            if (add is not null)
            {
                var factory = add.GetParameters()[1].ParameterType;
                foreach (var (name, type) in new[] { ("lw-net-record", recordSource), ("lw-net-atlas", atlasSource), ("lw-net-settings", settingsSource), ("lw-net-notices", noticesSource), ("lw-net-panels", panelsSource), ("lw-net-map", mapSource), ("lw-net-news", newsSource) })
                {
                    var input = Expression.Parameter(factory.GenericTypeArguments[0], "c");
                    var make = Expression.Lambda(factory, Expression.Convert(Expression.New(type), typeof(ITickSystem)), input).Compile();
                    add.Invoke(modContext, [name, make, End(add.GetParameters()[2].ParameterType)]);
                }
            }
            context = modContext;
            enqueue = modContext.GetType().GetMethod("Enqueue", [typeof(SimCommand)]);
            tick = modContext.GetType().GetProperty("Tick");
            if (!Frames(modContext)) log("multiplayer: no frame hook; a player's window stays empty");
            log("multiplayer: record window networked (extras record, atlas, settings, notices, panels, map and news; command ask)");
            return true;
        }
        catch (Exception error)
        {
            log($"multiplayer: not networked ({error.GetBaseException().Message})");
            return false;
        }
    }

    /// <summary>SystemAnchor.End: a struct with a static End in the Meitou this was written against; an enum's End otherwise.</summary>
    static object End(Type anchor) => anchor.GetProperty("End", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ??
        (anchor.IsEnum ? Enum.Parse(anchor, "End") : throw new MissingMemberException(anchor.FullName, "End"));

    static MethodInfo? Generic(object target, string name, int parameters) =>
        target.GetType().GetMethods().FirstOrDefault(m => m.Name == name && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 &&
            m.GetParameters() is { } ps && ps.Length == parameters && ps[0].ParameterType == typeof(string));

    static object? Codec(Type codec, Type of, string write, string read, string name) =>
        ObserverEmit.BuildCodec(codec.MakeGenericType(of), typeof(NetBridge).GetMethod(write)!, typeof(NetBridge).GetMethod(read)!, name) is { } type
            ? Activator.CreateInstance(type) : null;

    static bool Frames(object modContext)
    {
        var add = modContext.GetType().GetMethods().FirstOrDefault(m => m.Name == "AddFrame" && m.GetParameters() is [var p] &&
            p.ParameterType.IsGenericType && p.ParameterType.GetGenericTypeDefinition() == typeof(Action<>) &&
            p.ParameterType.GenericTypeArguments[0].GetProperty("Snapshot")?.PropertyType.GetProperty("Extras") is not null);
        if (add is null) return false;
        var type = add.GetParameters()[0].ParameterType;
        var frame = Expression.Parameter(type.GenericTypeArguments[0], "frame");
        var body = Expression.Call(typeof(NetBridge).GetMethod(nameof(Frame))!,
            Expression.Property(Expression.Property(frame, "Snapshot"), "Extras"));
        add.Invoke(modContext, [Expression.Lambda(type, body, frame).Compile()]);
        return true;
    }

    // ---- the server ----

    static NetRecord? lastRecord;
    static NetAtlas? lastAtlas;

    /// <summary>The extras this process published. A server runs mods' frames too, on its own snapshot: these very objects, never decoded copies.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> own = new();

    static T Own<T>(T extra) where T : class
    {
        own.Add(extra, extra);
        return extra;
    }

    /// <summary>The record pages, on a server's world only; the same object while nothing changed (its bytes are written once).</summary>
    public static object? PublishRecord(World world)
    {
        if (isServer?.Invoke(world) != true) return null;
        var last = lastRecord;
        if (last is not null && last.World == RecordHost.World && ReferenceEquals(last.Panel, RecordHost.Panel) &&
            ReferenceEquals(last.CatalogText, RecordHost.CatalogText) && ReferenceEquals(last.HistoryText, RecordHost.HistoryText) &&
            ReferenceEquals(last.FallenText, RecordHost.FallenText) && ReferenceEquals(last.HistoryKeys, RecordHost.HistoryKeys) &&
            ReferenceEquals(last.Chronicle, RecordHost.Chronicle) && ReferenceEquals(last.Members, RecordHost.Members) &&
            ReferenceEquals(last.Jobs, JobsPage.Rows) && ReferenceEquals(last.Squads, SquadRoles.Squads) &&
            ReferenceEquals(last.SquadsProblem, SquadRoles.Problem)) return last;
        return lastRecord = Own(new NetRecord
        {
            World = RecordHost.World, Panel = RecordHost.Panel, CatalogText = RecordHost.CatalogText, HistoryText = RecordHost.HistoryText,
            FallenText = RecordHost.FallenText, HistoryKeys = RecordHost.HistoryKeys, Chronicle = RecordHost.Chronicle,
            Members = RecordHost.Members, Jobs = JobsPage.Rows, Squads = SquadRoles.Squads, SquadsProblem = SquadRoles.Problem,
        });
    }

    /// <summary>The Atlas, on a server's world only; the same object while nothing changed.</summary>
    public static object? PublishAtlas(World world)
    {
        if (isServer?.Invoke(world) != true) return null;
        var last = lastAtlas;
        if (last is not null && ReferenceEquals(last.List, RecordHost.AtlasList) && ReferenceEquals(last.Pages, RecordHost.AtlasPages) &&
            ReferenceEquals(last.Portraits, RecordHost.AtlasPortraits) && ReferenceEquals(last.Near, RecordHost.AtlasNear) &&
            ReferenceEquals(last.Pins, RecordHost.AtlasPins) && ReferenceEquals(last.Seen, RecordHost.AtlasSeen)) return last;
        return lastAtlas = Own(new NetAtlas
        {
            List = RecordHost.AtlasList, Pages = RecordHost.AtlasPages, Portraits = RecordHost.AtlasPortraits, Near = RecordHost.AtlasNear,
            Pins = RecordHost.AtlasPins, Seen = RecordHost.AtlasSeen,
        });
    }

    static NetSettings? lastSettings;

    /// <summary>The server's settings, on a server's world only; the same object while none changed.</summary>
    public static object? PublishSettings(World world)
    {
        if (isServer?.Invoke(world) != true || SettingsFile.ServerValues() is not { } values) return null;
        return lastSettings is { } last && ReferenceEquals(last.Values, values) ? last : lastSettings = Own(new NetSettings { Values = values });
    }

    static NetNotices? lastNotices;

    /// <summary>The server's newest notices, on a server's world only; the same object until another is added.</summary>
    public static object? PublishNotices(World world)
    {
        if (isServer?.Invoke(world) != true) return null;
        var (session, items) = Notices.Recent();
        return lastNotices is { } last && ReferenceEquals(last.Items, items) ? last : lastNotices = Own(new NetNotices { Session = session, Items = items });
    }

    internal static IReadOnlyDictionary<string, GraveBook.Row>? RemoteGraves => appliedPanels?.Graves;
    internal static IReadOnlyList<NetMenus.Row> RemoteMenus => appliedPanels?.Menu ?? [];
    static NetPanels? lastPanels;

    /// <summary>The panel rows and titles, on a server's world only; the same object while none changed.</summary>
    public static object? PublishPanels(World world)
    {
        if (isServer?.Invoke(world) != true) return null;
        var (titles, squad, fallen) = (CharacterTitleDisplay.Shown, PanelLines.Squad, PanelLines.FallenRows());
        var graves = GraveBook.ForServer(world);
        var custody = CustodyStatusPanel.Publish(world) as PrisonerCases.CustodyBoard;
        var menu = NetMenus.Publish(world);
        var rivals = RivalNameTags.Shown;
        if (lastPanels is { } last && ReferenceEquals(last.Rivals, rivals) && ReferenceEquals(last.Menu, menu) && ReferenceEquals(last.Custody, custody) && ReferenceEquals(last.Graves, graves) && ReferenceEquals(last.Titles, titles) && ReferenceEquals(last.Squad, squad) && ReferenceEquals(last.Fallen, fallen))
            return last;
        return lastPanels = Own(new NetPanels { Rivals = rivals, Menu = menu, Custody = custody, Graves = graves, Titles = titles, Squad = squad, Fallen = fallen });
    }

    static NetMap? lastMap;

    /// <summary>The map's marks and heat, on a server's world only; the same object while neither changed.</summary>
    public static object? PublishMap(World world)
    {
        if (isServer?.Invoke(world) != true) return null;
        var (marks, heat) = (NightlyHooks.Marks, NightlyHooks.MapHeat);
        if (lastMap is { } last && ReferenceEquals(last.Marks, marks) && ReferenceEquals(last.Heat, heat)) return last;
        return lastMap = Own(new NetMap { Marks = marks, Heat = heat });
    }

    static NetNews? lastNews;

    /// <summary>Who can be asked for news, on a server's world only; the same object while it hasn't changed.</summary>
    public static object? PublishNews(World world)
    {
        if (isServer?.Invoke(world) != true || NightlyHooks.CurrentAsks is not { } asks) return null;
        var (guests, silent, hostile) = (asks.Guests, asks.Silent, asks.Hostile);
        if (lastNews is { } last && ReferenceEquals(last.Towns, asks.Towns) && ReferenceEquals(last.SilentFactions, asks.SilentFactions) &&
            ReferenceEquals(last.Guests, guests) && ReferenceEquals(last.Silent, silent) && ReferenceEquals(last.Hostile, hostile)) return last;
        return lastNews = Own(new NetNews { Towns = asks.Towns, SilentFactions = asks.SilentFactions, Guests = guests, Silent = silent, Hostile = hostile });
    }

    /// <summary>A player's ask, taken on the server (LwSystem.Inputs): the Atlas's go to its queue as the window's own would.</summary>
    internal static void Received(World world, LwState state, TwrAsk ask)
    {
        // The squad's own graves, jobs and squads are the server faction's: a player in another clan sees its pages (they are published to
        // every player) but can't change them. Their asks were taken from any seat, so a clan's player could give up the host's job (and
        // its standing) or send the host's squads off on a role.
        if (ask.Kind is "grave-choose" or "job-dismiss" or "squad-role" or "squad-home" && NetMenus.HostFactionOf(world, ask) < 0)
        {
            LwMod.Log($"multiplayer: refused {ask.Kind} from seat {SeatOf(ask)}, which doesn't play the squad's faction");
            return;
        }
        switch (ask.Kind)
        {
            case "menu": NetMenus.Receive(world, ask); break;
            case "grave-choose": GraveBook.Choose(world, ask.Key); break;
            case "ask-news" when Person(ask.Key) is { } who && NightlyHooks.CurrentAsks is { } asks:
                if (asks.Asks.Count < MaxNewsAsks) asks.Asks.Enqueue(who);
                break;
            case "atlas-pin": RecordHost.AtlasAsks.Enqueue(("pin", ask.Key, 0)); break;
            case "atlas-seen": RecordHost.AtlasAsks.Enqueue(("seen", ask.Key, ask.A)); break;
            case "atlas-seen-all": RecordHost.AtlasAsks.Enqueue(("seen-all", "", 0)); break;
            case "job-dismiss":
                JobsPage.Dismiss(world, state, new DismissJob(state, ask.Key, ask.A, ask.B) { Tick = world.Tick });
                break;
            case "squad-role" when int.TryParse(ask.Key, out int squad):
                SquadRoles.SetRole(squad, ask.A);
                break;
            case "squad-home" when int.TryParse(ask.Key, out int squad):
                SquadRoles.ToggleHome(squad);
                break;
            case "setting" or "preset" when SettingsFile.ServerDecides:
                LwMod.Log($"multiplayer: refused {ask.Kind} from seat {SeatOf(ask)}: the host and admins change settings, through Meitou");
                break;
            case "setting" when !SettingsFile.PlayersOwn.Contains(ask.Key):
                SettingsFile.Step(ask.Key, ask.A < 0 ? -1 : 1);
                LwMod.Log($"multiplayer: a player (seat {SeatOf(ask)}) changed {ask.Key}");
                break;
            case "preset" when ask.Key is "record" or "defaults" or "light" or "standard" or "full":
                SettingsFile.Preset(ask.Key);
                LwMod.Log($"multiplayer: a player (seat {SeatOf(ask)}) chose the {ask.Key} preset");
                break;
            default: LwMod.Log($"multiplayer: unknown ask {ask.Kind} {ask.Key}"); break;
        }
    }

    /// <summary>Questions waiting for the next news pass (2 seconds) at most: no player's game can pile up more.</summary>
    const int MaxNewsAsks = 32;

    static CharacterId? Person(string key) =>
        key.Split(',') is [var slot, var generation] && int.TryParse(slot, NumberStyles.None, CultureInfo.InvariantCulture, out int s) &&
        int.TryParse(generation, NumberStyles.None, CultureInfo.InvariantCulture, out int g) ? new CharacterId(s, g) : null;

    static readonly PropertyInfo? seat = typeof(SimCommand).GetProperty("Seat");
    static string SeatOf(SimCommand command) => seat?.GetValue(command)?.ToString() ?? "?";

    // ---- a player's game ----

    /// <summary>Each frame: puts the server's pages into the window's statics when new ones came, and sends the window's asks up. Nothing on the
    /// server itself: it took its own pages for another server's, so every question for news went round to itself and was never answered, and
    /// the settings changed in a hosted game weren't saved (seen on a real server, 2026-12-23).</summary>
    public static void Frame(IReadOnlyList<object> extras)
    {
        for (int i = 0; i < extras.Count; i++)
            if (own.TryGetValue(extras[i], out _)) return;
        for (int i = 0; i < extras.Count; i++)
        {
            if (extras[i] is NetRecord record && !ReferenceEquals(record, appliedRecord)) Apply(record);
            else if (extras[i] is NetAtlas atlas && !ReferenceEquals(atlas, appliedAtlas)) Apply(atlas);
            else if (extras[i] is NetNotices notices && !ReferenceEquals(notices, appliedNotices))
            {
                appliedNotices = notices;
                Replica = true;
                Notices.Take(notices.Session, notices.Items);
            }
            else if (extras[i] is NetPanels panels && !ReferenceEquals(panels, appliedPanels))
            {
                appliedPanels = panels;
                Replica = true;
                PanelLines.Take(panels.Squad, panels.Fallen);
                CharacterTitleDisplay.Take(panels.Titles);
                RivalNameTags.Take(panels.Rivals);
            }
            else if (extras[i] is NetMap map && !ReferenceEquals(map, appliedMap))
            {
                appliedMap = map;
                Replica = true;
                NightlyHooks.Marks = map.Marks;
                NightlyHooks.MapHeat = map.Heat;
            }
            else if (extras[i] is NetNews news && !ReferenceEquals(news, appliedNews)) Apply(news);
            else if (extras[i] is NetSettings settings && !ReferenceEquals(settings, appliedSettings))
            {
                appliedSettings = settings;
                Replica = true;
                SettingsFile.TakeServerValues(settings.Values);
            }
        }
        if (!Replica) return;
        // The row left from a world this game ran before it joined put the question where nobody reads it (Mask, Discord, 2026-12-23).
        if (appliedNews is null) NightlyHooks.CurrentAsks = null;
        while (NightlyHooks.CurrentAsks is { } session && session.Asks.TryDequeue(out var who))
            Send("ask-news", FormattableString.Invariant($"{who.Slot},{who.Generation}"), 0, 0);
        while (RecordHost.AtlasAsks.TryDequeue(out var ask))
            Send(ask.Ask switch { "pin" => "atlas-pin", "seen" => "atlas-seen", _ => "atlas-seen-all" }, ask.Key, ask.Value, 0);
    }

    internal static void Apply(NetRecord record)
    {
        appliedRecord = record;
        Replica = true;
        RecordHost.Panel = record.Panel;
        RecordHost.CatalogText = record.CatalogText;
        RecordHost.HistoryText = record.HistoryText;
        RecordHost.HistoryKeys = record.HistoryKeys;
        RecordHost.FallenText = record.FallenText;
        RecordHost.Chronicle = record.Chronicle;
        RecordHost.Members = record.Members;
        JobsPage.Rows = record.Jobs;
        SquadRoles.Squads = record.Squads;
        SquadRoles.Problem = record.SquadsProblem;
        RecordHost.World = record.World;
    }

    internal static void Apply(NetAtlas atlas)
    {
        appliedAtlas = atlas;
        Replica = true;
        RecordHost.AtlasList = atlas.List;
        RecordHost.AtlasPages = atlas.Pages;
        RecordHost.AtlasPortraits = atlas.Portraits;
        RecordHost.AtlasNear = atlas.Near;
        RecordHost.AtlasPins = atlas.Pins;
        RecordHost.AtlasSeen = atlas.Seen;
    }

    static NightlyHooks.AskSession? remoteAsks;

    /// <summary>The same session while the towns are the same: a menu already open keeps working when a guest walks in.</summary>
    internal static void Apply(NetNews news)
    {
        appliedNews = news;
        Replica = true;
        var session = remoteAsks is { } open && open.Towns.AsSpan().SequenceEqual(news.Towns) && Same(open.SilentFactions, news.SilentFactions)
            ? open : new NightlyHooks.AskSession(news.Towns, news.SilentFactions);
        (session.Guests, session.Silent, session.Hostile) = (news.Guests, news.Silent, news.Hostile);
        NightlyHooks.CurrentAsks = remoteAsks = session;
    }

    static bool Same(IReadOnlySet<int>? a, IReadOnlySet<int>? b) => a is null ? b is null : b is not null && a.SetEquals(b);

    /// <summary>Sends an ask to the server (a player's game only). False when there is no way to.</summary>
    internal static bool Send(string kind, string key, int a, int b)
    {
        if (context is null || enqueue is null) return false;
        try
        {
            long at = tick?.GetValue(context) is long t ? t : 0;
            enqueue.Invoke(context, [new TwrAsk(kind, key, a, b) { Tick = at }]);
            return true;
        }
        catch (Exception error)
        {
            LwMod.Log($"multiplayer: ask {kind} not sent ({error.GetBaseException().Message})");
            return false;
        }
    }

    /// <summary>A world of this game's own started (WorldReady): after a multiplayer session in the same process, the player's own settings
    /// come back and the window's asks stay here.</summary>
    internal static void LocalWorld()
    {
        if (!Replica) return;
        SettingsFile.RestorePlayersValues();
        Reset();
        LwMod.Log("multiplayer: back to a world of this game's own; the player's own settings restored");
    }

    /// <summary>Forgets what came from a server (a new session or a test).</summary>
    internal static void Reset()
    {
        Replica = false;
        appliedRecord = null;
        appliedAtlas = null;
        appliedSettings = null;
        lastSettings = null;
        appliedNotices = null;
        lastNotices = null;
        appliedPanels = null;
        lastPanels = null;
        appliedMap = null;
        lastMap = null;
        appliedNews = null;
        lastNews = null;
        if (remoteAsks is { } joined && ReferenceEquals(NightlyHooks.CurrentAsks, joined)) NightlyHooks.CurrentAsks = null;
        remoteAsks = null;
        Notices.ForgetServer();
        lastRecord = null;
        lastAtlas = null;
    }

    // ---- the codecs (called by the types ObserverEmit makes) ----

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, byte[]> written = new();

    /// <summary>Writes each published object's bytes once: a server publishes the same object every tick until something changes.</summary>
    static void Once(BinaryWriter writer, object value, Action<BinaryWriter> write)
    {
        if (!written.TryGetValue(value, out var bytes))
        {
            using var buffer = new MemoryStream();
            using (var inner = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true)) write(inner);
            bytes = buffer.ToArray();
            written.AddOrUpdate(value, bytes);
        }
        writer.Write(bytes);
    }

    public static void WriteRecord(BinaryWriter writer, NetRecord record) => Once(writer, record, w =>
    {
        w.Write(2);                                                     // layout version
        w.Write(record.World);
        w.Write(record.Panel);
        w.Write(record.CatalogText);
        w.Write(record.HistoryText);
        w.Write(record.FallenText);
        w.Write(record.HistoryKeys.Count);
        foreach (var keys in record.HistoryKeys) Strings(w, keys);
        w.Write(record.Chronicle.Count);
        foreach (var (title, body) in record.Chronicle) { w.Write(title); w.Write(body); }
        w.Write(record.Members.Count);
        foreach (var m in record.Members)
        {
            w.Write(m.Name); w.Write(m.Kills); w.Write(m.Knockouts); w.Write(m.Fights); w.Write(m.FightsWon); w.Write(m.Downed);
            w.Write(m.Damage); w.Write(m.Km); w.Write(m.Key);
        }
        w.Write(record.Jobs.Length);
        foreach (var j in record.Jobs)
        {
            w.Write(j.Id); w.Write(j.Step); w.Write(j.Revision); w.Write(j.Title); w.Write(j.Giver); w.Write(j.Destination); w.Write(j.Pay);
            w.Write(j.Payee); Maybe(w, j.Replacement); Maybe(w, j.Faction); w.Write(j.StandingLoss); w.Write(j.Debt); Maybe(w, j.Objective); Maybe(w, j.From);
        }
        w.Write(record.Squads.Count);
        foreach (var q in record.Squads)
        {
            w.Write(q.Id); w.Write(q.Label); w.Write(q.Members); w.Write(q.Autonomous); w.Write(q.Role); Maybe(w, q.Home); Maybe(w, q.NearId);
            Maybe(w, q.NearName); w.Write(q.Leader.Slot); w.Write(q.Leader.Generation); w.Write(q.EscortOf); Maybe(w, q.RunBy); Maybe(w, q.EscortStatus);
        }
        Maybe(w, record.SquadsProblem);
    });

    public static NetRecord ReadRecord(BinaryReader r)
    {
        if (r.ReadInt32() != 2) throw new InvalidDataException("unknown record layout");
        var record = new NetRecord { World = r.ReadInt32(), Panel = r.ReadString(), CatalogText = r.ReadString(), HistoryText = r.ReadString(), FallenText = r.ReadString() };
        var keys = new string[Count(r)][];
        for (int i = 0; i < keys.Length; i++) keys[i] = Strings(r);
        record.HistoryKeys = keys;
        var chronicle = new (string, string)[Count(r)];
        for (int i = 0; i < chronicle.Length; i++) chronicle[i] = (r.ReadString(), r.ReadString());
        record.Chronicle = chronicle;
        var members = new RecordView.MemberRow[Count(r)];
        for (int i = 0; i < members.Length; i++)
            members[i] = new RecordView.MemberRow(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(),
                r.ReadDouble(), r.ReadDouble(), r.ReadString());
        record.Members = members;
        var jobs = new JobRow[Count(r)];
        for (int i = 0; i < jobs.Length; i++)
            jobs[i] = new JobRow(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(),
                r.ReadString(), Maybe(r), Maybe(r), r.ReadInt32(), r.ReadBoolean(), Maybe(r), Maybe(r));
        record.Jobs = jobs;
        var squads = new SquadRoles.Row[Count(r)];
        for (int i = 0; i < squads.Length; i++)
            squads[i] = new SquadRoles.Row(r.ReadInt32(), r.ReadString(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt32(), Maybe(r), Maybe(r), Maybe(r),
                new CharacterId(r.ReadInt32(), r.ReadInt32()), r.ReadInt32(), Maybe(r), Maybe(r));
        record.Squads = squads;
        record.SquadsProblem = Maybe(r);
        return record;
    }

    public static void WriteAtlas(BinaryWriter writer, NetAtlas atlas) => Once(writer, atlas, w =>
    {
        w.Write(1);
        w.Write(atlas.List);
        Map(w, atlas.Pages);
        Map(w, atlas.Portraits);
        Strings(w, atlas.Near.ToArray());
        Strings(w, atlas.Pins.ToArray());
        w.Write(atlas.Seen is not null);
        if (atlas.Seen is { } seen)
        {
            w.Write(seen.Count);
            foreach (var (key, value) in seen) { w.Write(key); w.Write(value); }
        }
    });

    public static NetAtlas ReadAtlas(BinaryReader r)
    {
        if (r.ReadInt32() != 1) throw new InvalidDataException("unknown atlas layout");
        var atlas = new NetAtlas { List = r.ReadString(), Pages = Map(r), Portraits = Map(r) };
        atlas.Near = new HashSet<string>(Strings(r), StringComparer.Ordinal);
        atlas.Pins = new HashSet<string>(Strings(r), StringComparer.Ordinal);
        if (r.ReadBoolean())
        {
            int n = Count(r);
            var seen = new Dictionary<string, int>(n, StringComparer.Ordinal);
            for (int i = 0; i < n; i++) seen[r.ReadString()] = r.ReadInt32();
            atlas.Seen = seen;
        }
        return atlas;
    }

    public static void WriteSettings(BinaryWriter writer, NetSettings settings) => Once(writer, settings, w =>
    {
        w.Write(1);
        Map(w, settings.Values);
    });

    public static NetSettings ReadSettings(BinaryReader r)
    {
        if (r.ReadInt32() != 1) throw new InvalidDataException("unknown settings layout");
        return new NetSettings { Values = Map(r) };
    }

    public static void WriteNotices(BinaryWriter writer, NetNotices notices) => Once(writer, notices, w =>
    {
        w.Write(1);
        w.Write(notices.Session);
        w.Write(notices.Items.Length);
        foreach (var (serial, text, kind) in notices.Items) { w.Write(serial); w.Write(text); w.Write((int)kind); }
    });

    public static NetNotices ReadNotices(BinaryReader r)
    {
        if (r.ReadInt32() != 1) throw new InvalidDataException("unknown notices layout");
        var notices = new NetNotices { Session = r.ReadString() };
        var items = new (long, string, Notices.Kind)[Count(r)];
        for (int i = 0; i < items.Length; i++) items[i] = (r.ReadInt64(), r.ReadString(), (Notices.Kind)r.ReadInt32());
        notices.Items = items;
        return notices;
    }

    public static void WritePanels(BinaryWriter writer, NetPanels panels) => Once(writer, panels, w =>
    {
        w.Write(5);
        w.Write(panels.Titles.Count);
        foreach (var (id, title) in panels.Titles) { w.Write(id); w.Write(title); }
        w.Write(panels.Squad.Count);
        foreach (var (id, rows) in panels.Squad) { w.Write(id.Slot); w.Write(id.Generation); Rows(w, rows); }
        w.Write(panels.Fallen.Count);
        foreach (var (key, rows) in panels.Fallen) { w.Write(key); Rows(w, rows); }
        w.Write(panels.Graves.Count);
        foreach (var (site, row) in panels.Graves)
        {
            w.Write(site);
            w.Write(row.Caption);
            w.Write(row.Tooltip);
            Maybe(w, row.Role);
        }
        w.Write(panels.Custody?.Rows.Count ?? 0);
        if (panels.Custody is { } custody)
            foreach (var (id, row) in custody.Rows)
            {
                w.Write(id.Slot);
                w.Write(id.Generation);
                w.Write(row.Text);
            }
        w.Write(panels.Menu.Length);
        foreach (var row in panels.Menu)
        {
            w.Write(row.Token); w.Write(row.Kind);
            w.Write(row.Target.Slot); w.Write(row.Target.Generation);
            w.Write(row.Name); w.Write(row.Building); w.Write(row.Caption);
        }
        w.Write(panels.Rivals.Count);
        foreach (var (id, name) in panels.Rivals) { w.Write(id.Slot); w.Write(id.Generation); w.Write(name); }
    });

    public static NetPanels ReadPanels(BinaryReader r)
    {
        int version = r.ReadInt32();
        if (version is not (1 or 2 or 3 or 4 or 5)) throw new InvalidDataException("unknown panels layout");
        int n = Count(r);
        var titles = new Dictionary<ulong, string>(n);
        for (int i = 0; i < n; i++) titles[r.ReadUInt64()] = r.ReadString();
        n = Count(r);
        var squad = new Dictionary<CharacterId, IReadOnlyList<PanelLines.Row>>(n);
        for (int i = 0; i < n; i++) squad[new CharacterId(r.ReadInt32(), r.ReadInt32())] = Rows(r);
        n = Count(r);
        var fallen = new Dictionary<string, IReadOnlyList<PanelLines.Row>>(n, StringComparer.Ordinal);
        for (int i = 0; i < n; i++) fallen[r.ReadString()] = Rows(r);
        n = version >= 2 ? Count(r) : 0;
        var graves = new Dictionary<string, GraveBook.Row>(n, StringComparer.Ordinal);
        for (int i = 0; i < n; i++) graves[r.ReadString()] = new GraveBook.Row(r.ReadString(), r.ReadString(), Maybe(r));
        n = version >= 3 ? Count(r) : 0;
        PrisonerCases.CustodyBoard? custody = null;
        if (n > 0)
        {
            var rows = new Dictionary<CharacterId, PrisonerCases.CustodyRow>(n);
            for (int i = 0; i < n; i++)
                rows[new CharacterId(r.ReadInt32(), r.ReadInt32())] = new(default, "", r.ReadString());
            custody = new(rows);
        }
        var menu = new NetMenus.Row[version >= 4 ? Count(r) : 0];
        for (int i = 0; i < menu.Length; i++)
            menu[i] = new(r.ReadString(), r.ReadString(), new CharacterId(r.ReadInt32(), r.ReadInt32()),
                r.ReadString(), r.ReadString(), r.ReadString());
        n = version >= 5 ? Count(r) : 0;
        var rivals = new Dictionary<CharacterId, string>(n);
        for (int i = 0; i < n; i++) rivals[new CharacterId(r.ReadInt32(), r.ReadInt32())] = r.ReadString();
        return new NetPanels { Rivals = rivals, Menu = menu, Custody = custody, Graves = graves, Titles = titles, Squad = squad, Fallen = fallen };
    }

    static void Rows(BinaryWriter w, IReadOnlyList<PanelLines.Row> rows)
    {
        w.Write(rows.Count);
        foreach (var row in rows) { w.Write(row.Label); Maybe(w, row.Value); Maybe(w, row.Tooltip); }
    }

    static PanelLines.Row[] Rows(BinaryReader r)
    {
        var rows = new PanelLines.Row[Count(r)];
        for (int i = 0; i < rows.Length; i++) rows[i] = new PanelLines.Row(r.ReadString(), Maybe(r), Maybe(r));
        return rows;
    }

    public static void WriteMap(BinaryWriter writer, NetMap map) => Once(writer, map, w =>
    {
        w.Write(1);
        w.Write(map.Marks.Count);
        foreach (var m in map.Marks) { w.Write((int)m.Kind); w.Write(m.X); w.Write(m.Z); w.Write(m.Label); w.Write(m.Tooltip); w.Write(m.FromLevel); }
        w.Write(map.Heat is not null);
        if (map.Heat is { } heat)
        {
            w.Write(heat.Towns.Count);
            foreach (var (town, (at, tint)) in heat.Towns) { w.Write(town); w.Write(at.X); w.Write(at.Y); w.Write(tint.X); w.Write(tint.Y); w.Write(tint.Z); }
            w.Write(heat.Camps.Count);
            foreach (var camp in heat.Camps) { w.Write(camp.X); w.Write(camp.Y); }
        }
    });

    public static NetMap ReadMap(BinaryReader r)
    {
        if (r.ReadInt32() != 1) throw new InvalidDataException("unknown map layout");
        var marks = new MapMark[Count(r)];
        for (int i = 0; i < marks.Length; i++)
            marks[i] = new MapMark((MarkKind)r.ReadInt32(), r.ReadSingle(), r.ReadSingle(), r.ReadString(), r.ReadString(), r.ReadInt32());
        var map = new NetMap { Marks = marks };
        if (r.ReadBoolean())
        {
            int n = Count(r);
            var towns = new Dictionary<string, (System.Numerics.Vector2, System.Numerics.Vector3)>(n, StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
                towns[r.ReadString()] = (new(r.ReadSingle(), r.ReadSingle()), new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            n = Count(r);
            var camps = new HashSet<System.Numerics.Vector2>(n);
            for (int i = 0; i < n; i++) camps.Add(new(r.ReadSingle(), r.ReadSingle()));
            map.Heat = new NightlyHooks.MapHeatView(towns, camps);
        }
        return map;
    }

    public static void WriteNews(BinaryWriter writer, NetNews news) => Once(writer, news, w =>
    {
        w.Write(1);
        w.Write(news.Towns.Length);
        foreach (var (x, z) in news.Towns) { w.Write(x); w.Write(z); }
        Set(w, news.SilentFactions, static (o, f) => o.Write(f));
        Set(w, news.Hostile, static (o, f) => o.Write(f));
        Set(w, news.Guests, static (o, c) => { o.Write(c.Slot); o.Write(c.Generation); });
        Set(w, news.Silent, static (o, c) => { o.Write(c.Slot); o.Write(c.Generation); });
    });

    public static NetNews ReadNews(BinaryReader r)
    {
        if (r.ReadInt32() != 1) throw new InvalidDataException("unknown news layout");
        var towns = new (float, float)[Count(r)];
        for (int i = 0; i < towns.Length; i++) towns[i] = (r.ReadSingle(), r.ReadSingle());
        return new NetNews
        {
            Towns = towns,
            SilentFactions = Set(r, static i => i.ReadInt32()),
            Hostile = Set(r, static i => i.ReadInt32()),
            Guests = Set(r, static i => new CharacterId(i.ReadInt32(), i.ReadInt32())),
            Silent = Set(r, static i => new CharacterId(i.ReadInt32(), i.ReadInt32())),
        };
    }

    static void Set<T>(BinaryWriter w, IReadOnlySet<T>? values, Action<BinaryWriter, T> write)
    {
        w.Write(values?.Count ?? 0);
        if (values is not null) foreach (var value in values) write(w, value);
    }

    static IReadOnlySet<T>? Set<T>(BinaryReader r, Func<BinaryReader, T> read)
    {
        int n = Count(r);
        if (n == 0) return null;
        var values = new HashSet<T>(n);
        for (int i = 0; i < n; i++) values.Add(read(r));
        return values;
    }

    public static void WriteAsk(BinaryWriter w, TwrAsk ask)
    {
        w.Write(ask.Kind);
        w.Write(ask.Key);
        w.Write(ask.A);
        w.Write(ask.B);
    }

    public static TwrAsk ReadAsk(BinaryReader r, long at) => new(r.ReadString(), r.ReadString(), r.ReadInt32(), r.ReadInt32()) { Tick = at };

    static int Count(BinaryReader r)
    {
        int n = r.ReadInt32();
        // a count can't be more than the bytes left (hostile or broken bytes never allocate much)
        if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("bad count");
        return n;
    }

    static void Strings(BinaryWriter w, string[] values)
    {
        w.Write(values.Length);
        foreach (var v in values) w.Write(v);
    }

    static string[] Strings(BinaryReader r)
    {
        var values = new string[Count(r)];
        for (int i = 0; i < values.Length; i++) values[i] = r.ReadString();
        return values;
    }

    static void Map(BinaryWriter w, IReadOnlyDictionary<string, string> map)
    {
        w.Write(map.Count);
        foreach (var (key, value) in map) { w.Write(key); w.Write(value); }
    }

    static Dictionary<string, string> Map(BinaryReader r)
    {
        int n = Count(r);
        var map = new Dictionary<string, string>(n, StringComparer.Ordinal);
        for (int i = 0; i < n; i++) map[r.ReadString()] = r.ReadString();
        return map;
    }

    static void Maybe(BinaryWriter w, string? value)
    {
        w.Write(value is not null);
        if (value is not null) w.Write(value);
    }

    static string? Maybe(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;
}
