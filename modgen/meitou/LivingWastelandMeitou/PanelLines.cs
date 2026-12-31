// The squad record in the game's own panels (Meitou 0.23+, docs/modding.md "Character panel lines" and "Item tooltip lines"): a squad
// member's titles and record under their stats in the character panel, and on a keepsake's tooltip how its owner fell and whether they were
// avenged; on a bounty hunter's warrant, which town signed it. Setting "Squad record in the game's panels".
// The sources run on the interface thread every frame and must not touch the world: the squad look (LwDeedsSystem, every PanelEvery ticks)
// publishes what they show (Publish), and they only look it up. Registered by reflection, as OutpostTownPanel, so the 0.17.3 build loads.
using System.Linq.Expressions;
using System.Reflection;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class PanelLines
{
    /// <summary>One row: label, value (or none), tooltip (or none).</summary>
    public readonly record struct Row(string Label, string? Value, string? Tooltip = null);

    static WeakReference<World>? squadWorld;  // The serial publisher owns the snapshot; UI reads only the immutable rows.
    static readonly IReadOnlyDictionary<CharacterId, IReadOnlyList<Row>> noMembers = new Dictionary<CharacterId, IReadOnlyList<Row>>();
    static volatile IReadOnlyDictionary<CharacterId, IReadOnlyList<Row>> squad = noMembers;
    static readonly IReadOnlyDictionary<string, IReadOnlyList<Row>> noFallen = new Dictionary<string, IReadOnlyList<Row>>(StringComparer.Ordinal);
    static volatile IReadOnlyDictionary<string, IReadOnlyList<Row>> fallen = noFallen;

    // ---- what the panels show (pure: the squad record only) ----

    /// <summary>
    /// "Record", or "Squad record" beside dxseba's Kill Counter (roadmap 2.32, from the 88-90 companion review): that mod keeps its own kill
    /// tally on the character panel, counted its own way, so two kill figures must not read as one counter. Detected by its assembly name
    /// once a load has finished (mods load in any order); nothing of its data is read.
    /// </summary>
    public static string RecordLabel(bool killCounter) => killCounter ? "Squad record" : "Record";

    static bool? killCounter;
    static bool KillCounterLoaded => killCounter ??= AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "KillCounter");

    /// <summary>A squad member's rows: their titles, and their record once they have one.</summary>
    public static List<Row> MemberRows(SquadRecord record, string key)
    {
        var rows = new List<Row>();
        if (!record.Members.TryGetValue(key, out var m)) return rows;
        if (m.Titles.Count > 0)
        {
            var names = m.Titles.Select(record.TitleName).ToList();
            rows.Add(new Row("Known as", names[^1], names.Count > 1 ? "Titles: " + string.Join(", ", names) + "." : null));
        }
        if (m.Kills > 0 || m.Fights > 0)
            rows.Add(new Row(RecordLabel(KillCounterLoaded), m.Kills == 1 ? $"1 kill, {m.FightsWon} of {m.Fights} fights won" : $"{m.Kills} kills, {m.FightsWon} of {m.Fights} fights won"));
        return rows;
    }

    /// <summary>A keepsake's rows: how and where its owner fell, and whether they were avenged.</summary>
    public static List<Row> FallenRows(Fallen f, Func<string, string> display)
    {
        int day = GameDay.FromHours(f.Hours);
        var rows = new List<Row>
        {
            new(f.Killer is null && f.Cause is { } how ? how : "Fell", $"day {day} {PlaceWords.At(f.Place)}"),
        };
        if (f.Killer is { } k) rows.Add(new Row("Killed by", !PlaceWords.NamesPeople(f.KillerFaction) ? k : $"{k} ({f.KillerFaction})"));
        if (f.AvengedBy is { } a) rows.Add(new Row("Avenged by", display(a)));
        else if (f.Killer is not null) rows.Add(new Row("Not yet avenged", null));
        return rows;
    }

    // ---- published by the squad look, read by the panels ----

    /// <summary>Called from the squad look: what the panels may show until the next look.</summary>
    internal static void Publish(World world, LwDeeds deeds)
    {
        var members = new List<(CharacterId Id, string Key)>();
        if (LwMod.Settings.RecordInPanels)
        {
            var table = world.Characters;
            for (int s = 0; s < table.HighWater; s++)
                if (table.Cold(s) is { IsPlayer: true, Animal: null } c && c.Medical is not { Dead: true } && !OtherModsPeople.Runs(world, c))
                    members.Add((table.IdOf(s), deeds.Who(c)));
        }
        Publish(deeds.Record, members, world);
    }

    internal static void Publish(SquadRecord record, List<(CharacterId Id, string Key)> members, World world)
    {
        if (!LwMod.Settings.RecordInPanels) { squad = noMembers; return; }
        if (squadWorld is null) squadWorld = new WeakReference<World>(world);
        else if (!squadWorld.TryGetTarget(out var publisher) || !ReferenceEquals(publisher, world)) squadWorld.SetTarget(world);
        var next = new Dictionary<CharacterId, IReadOnlyList<Row>>();
        foreach (var (id, key) in members)
        {
            var rows = MemberRows(record, key);
            if (rows.Count > 0) next[id] = rows;
        }
        var dead = new Dictionary<string, IReadOnlyList<Row>>(StringComparer.Ordinal);
        foreach (var f in record.FallenMembers)
        {
            var rows = FallenRows(f, record.Display);
            dead[f.Name] = rows;                                             // by key (a keepsake's tag)
            dead["Keepsake of " + record.Display(f.Name)] = rows;              // by the keepsake's name
        }
        if (!SameRowsMap(next, squad)) squad = next;
        if (!SameRowsMap(dead, fallen)) fallen = dead;
    }

    static bool SameRowsMap<TKey>(Dictionary<TKey, IReadOnlyList<Row>> next, IReadOnlyDictionary<TKey, IReadOnlyList<Row>> prev)
        where TKey : notnull
    {
        if (next.Count != prev.Count) return false;
        foreach (var (key, rows) in next)
        {
            if (!prev.TryGetValue(key, out var old) || rows.Count != old.Count) return false;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] != old[i]) return false;
        }
        return true;
    }

    /// <summary>What a server publishes for its players (NetBridge).</summary>
    internal static IReadOnlyDictionary<CharacterId, IReadOnlyList<Row>> Squad => squad;
    internal static IReadOnlyDictionary<string, IReadOnlyList<Row>> FallenRows() => fallen;

    /// <summary>A player's game takes the server's rows (NetBridge): the character ids are the server's, as its snapshots carry them.</summary>
    internal static void Take(IReadOnlyDictionary<CharacterId, IReadOnlyList<Row>> members, IReadOnlyDictionary<string, IReadOnlyList<Row>> dead)
    {
        squad = members;
        fallen = dead;
    }

    internal static void Reset()
    {
        squadWorld = null;
        squad = noMembers;
        fallen = noFallen;
    }

    internal static void Forget(World world, CharacterId id)
    {
        if (squadWorld?.TryGetTarget(out var publisher) != true || !ReferenceEquals(publisher, world) || !squad.ContainsKey(id)) return;
        var remaining = new Dictionary<CharacterId, IReadOnlyList<Row>>(squad);
        remaining.Remove(id);
        squad = remaining;
    }

    internal static IReadOnlyList<Row>? ForCharacter(CharacterId id) => squad.TryGetValue(id, out var rows) ? rows : null;

    internal static IReadOnlyList<Row>? ForItem(string record, string name, string? tag)
    {
        if (!LwMod.Settings.RecordInPanels) return null;
        if (Trophies.Warrant is { } warrant && record == warrant && !string.IsNullOrEmpty(tag))
            return [new Row("Signed in", tag)];
        if (LimbMark.Read(tag) is { } limb) return limb.Kept ? [new Row(limb.Lost, null), new Row(LimbMark.KeptIt, null)] : [new Row(limb.Lost, null)];
        if (!KeepsakeBook.Slots.Contains(record)) return null;
        var dead = fallen;
        if (KeepsakeBook.FallenKeyOf(tag) is { } key && dead.TryGetValue(key, out var byKey)) return byKey;
        return dead.TryGetValue(name, out var byName) ? byName : null;
    }

    // ---- registration (Meitou 0.23+) ----

    static readonly MethodInfo? addCharacter = typeof(UiRegistration).GetMethod("AddCharacterPanelLines");
    static readonly MethodInfo? addTooltip = typeof(UiRegistration).GetMethod("AddItemTooltipLines");
    static readonly PropertyInfo? styleProperty = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiCharacterLine")?.GetProperty("Style");
    static readonly ConstructorInfo? styleWithIcon = styleProperty?.PropertyType.GetConstructor([
        typeof(System.Numerics.Vector4?), typeof(System.Numerics.Vector4?), typeof(string)]);
    static object? titleStyle;
    static string? statusIcon;

    internal static bool IconsAvailable => styleWithIcon is not null && titleStyle is not null;
    internal static string? StatusIcon => LwMod.Settings.PanelIcons ? statusIcon : null;

    internal static void LoadArt(string folder)
    {
        titleStyle = null;
        statusIcon = null;
        if (styleWithIcon is null) return;
        string title = Path.Combine(folder, "twr-title.png");
        string status = Path.Combine(folder, "twr-active.png");
        if (File.Exists(title)) titleStyle = styleWithIcon.Invoke([null, null, title]);
        if (File.Exists(status)) statusIcon = status;
    }

    /// <summary>Whether this client has both hooks.</summary>
    public static bool Available => addCharacter is not null && addTooltip is not null;

    internal static bool Register(UiRegistration registration, Action<string> log)
    {
        if (!Available) return false;
        try
        {
            addCharacter!.Invoke(registration, [Source(addCharacter, nameof(CharacterLines))]);
            addTooltip!.Invoke(registration, [Source(addTooltip, nameof(TooltipLines))]);
            log("panels: the squad record in the character panel and keepsake tooltips");
            return true;
        }
        catch (Exception e)
        {
            log($"panels: not added ({e.GetBaseException().Message})");
            return false;
        }
    }

    /// <summary>A Func&lt;TContext, IEnumerable&lt;TLine&gt;&gt; of the hook's own types, calling our generic source.</summary>
    static Delegate Source(MethodInfo add, string source)
    {
        var func = add.GetParameters().Single().ParameterType;                         // Func<TContext, IEnumerable<TLine>>
        var types = func.GetGenericArguments();
        var line = types[1].GetGenericArguments().Single();
        var method = typeof(PanelLines).GetMethod(source, BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(types[0], line);
        return Delegate.CreateDelegate(func, method);
    }

    static class CharacterLineBinder<TContext, TLine>
    {
        public static readonly Func<TContext, CharacterId>? GetId = CompileProp<TContext, CharacterId>("Id");
        public static readonly Func<string?, string?, string?, TLine> Make = CompileCtor();
        public static readonly Action<TLine, object>? SetStyle = CompileStyleSetter();

        static Func<string?, string?, string?, TLine> CompileCtor()
        {
            var ctor = typeof(TLine).GetConstructors().First(k => k.GetParameters().Length == 5);
            var ps = ctor.GetParameters();
            var label = Expression.Parameter(typeof(string), "label");
            var value = Expression.Parameter(typeof(string), "value");
            var tooltip = Expression.Parameter(typeof(string), "tooltip");
            var body = Expression.New(ctor, label, value, Expression.Default(ps[2].ParameterType), tooltip, Expression.Default(ps[4].ParameterType));
            return Expression.Lambda<Func<string?, string?, string?, TLine>>(body, label, value, tooltip).Compile();
        }

        static Action<TLine, object>? CompileStyleSetter()
        {
            if (styleProperty is null || typeof(TLine) != styleProperty.DeclaringType) return null;
            var line = Expression.Parameter(typeof(TLine), "line");
            var style = Expression.Parameter(typeof(object), "style");
            var assign = Expression.Assign(Expression.Property(line, styleProperty), Expression.Convert(style, styleProperty.PropertyType));
            return Expression.Lambda<Action<TLine, object>>(assign, line, style).Compile();
        }
    }

    static class TooltipLineBinder<TContext, TLine>
    {
        public static readonly Func<TContext, string?>? GetRecord = CompileProp<TContext, string?>("Record");
        public static readonly Func<TContext, string?>? GetName = CompileProp<TContext, string?>("Name");
        public static readonly Func<TContext, string?>? GetModTag = CompileProp<TContext, string?>("ModTag");
        public static readonly Func<string?, string?, TLine> Make = CompileCtor();

        static Func<string?, string?, TLine> CompileCtor()
        {
            var ctor = typeof(TLine).GetConstructors().First(k => k.GetParameters().Length == 2);
            var label = Expression.Parameter(typeof(string), "label");
            var value = Expression.Parameter(typeof(string), "value");
            return Expression.Lambda<Func<string?, string?, TLine>>(Expression.New(ctor, label, value), label, value).Compile();
        }
    }

    static Func<TContext, TProp>? CompileProp<TContext, TProp>(string name)
    {
        var prop = typeof(TContext).GetProperty(name);
        if (prop is null || !typeof(TProp).IsAssignableFrom(prop.PropertyType)) return null;
        var ctx = Expression.Parameter(typeof(TContext), "ctx");
        Expression access = Expression.Property(ctx, prop);
        if (prop.PropertyType != typeof(TProp)) access = Expression.Convert(access, typeof(TProp));
        return Expression.Lambda<Func<TContext, TProp>>(access, ctx).Compile();
    }

    static IEnumerable<TLine> CharacterLines<TContext, TLine>(TContext context)
    {
        if (context is null || CharacterLineBinder<TContext, TLine>.GetId is not { } getId || ForCharacter(getId(context)) is not { } rows) return [];
        // UiCharacterLine(Label, Value, Bar, Tooltip, Press)
        var make = CharacterLineBinder<TContext, TLine>.Make;
        var setStyle = CharacterLineBinder<TContext, TLine>.SetStyle;
        var style = LwMod.Settings.PanelIcons ? titleStyle : null;
        var result = new List<TLine>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var line = make(Shown(row.Label), Shown(row.Value), Shown(row.Tooltip));
            if (style is not null && row.Label == "Known as")
            {
                if (setStyle is not null) setStyle(line, style);
                else styleProperty!.SetValue(line, style);
            }
            result.Add(line);
        }
        return result;
    }

    static IEnumerable<TLine> TooltipLines<TContext, TLine>(TContext context)
    {
        if (context is null) return [];
        string record = TooltipLineBinder<TContext, TLine>.GetRecord?.Invoke(context) ?? "";
        string name = TooltipLineBinder<TContext, TLine>.GetName?.Invoke(context) ?? "";
        string? tag = TooltipLineBinder<TContext, TLine>.GetModTag?.Invoke(context);
        if (ForItem(record, name, tag) is not { } rows) return [];
        // UiItemTooltipLine(Label, Value)
        var make = TooltipLineBinder<TContext, TLine>.Make;
        var result = new List<TLine>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
            result.Add(make(Shown(rows[i].Label), Shown(rows[i].Value)));
        return result;
    }

    /// <summary>A row's text in the game's language (the record keeps it in English).</summary>
    static string? Shown(string? text) => text is null ? null : LineLanguage.Shown(UiLanguage.Text(text));
}
