// Three features on hooks Meitou added in v0.20.2-nightly.20261117, each behind a setting (off by default, not play-tested) and found by
// reflection, so the mod still builds against and loads on Meitou 0.17.3 and later unchanged:
//
// * Map marks (UiRegistration.AddMapMarkers): rivals still about, outlaw camps the Atlas knows, places of news heard this week. The map asks
//   on the host thread every frame it shows, so the marks are worked out in a slow tick (NewsSystem) and published here.
// * "Ask for news" (UiRegistration.AddCharacterMenuVerbs): a row in a townsperson's right-click menu. The menu is built on the host thread
//   and must not touch the world, so choosing it only queues the ask; NewsSystem answers in its tick (a bark, and the news is heard).
// * Relation turns (IRelationChangeObserver): when a faction's view of the squad crosses one of the game's thresholds, History says who and
//   why. The engine finds observers among registered systems by interface; this mod can't name that interface at build time, so a small
//   system type implementing it is made at load (System.Reflection.Emit) and forwards each change to RelationWatch.Changed.
// The pure part: NightlyRules.cs.
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class NightlyHooks
{
    /// <summary>The marks to draw, worked out in NewsSystem's slow tick (empty when the setting is off).</summary>
    public static volatile IReadOnlyList<MapMark> Marks = [];

    internal sealed record MapHeatView(
        IReadOnlyDictionary<string, (Vector2 At, Vector3 Tint)> Towns, IReadOnlySet<Vector2> Camps);

    internal static volatile MapHeatView? MapHeat;

    // The menu captures the queue that belongs to the town centres it saw. A callback kept across a load can only write to the old queue.

    internal sealed class AskSession((float X, float Z)[] towns, IReadOnlySet<int>? silentFactions = null)
    {
        internal readonly (float X, float Z)[] Towns = towns;
        internal readonly IReadOnlySet<int>? SilentFactions = silentFactions;
        internal readonly ConcurrentQueue<CharacterId> Asks = new();
        // Written only by the simulation, never changed once handed to the UI.
        internal volatile IReadOnlySet<CharacterId>? Guests;
        // People with no lines in the base game (WorldKinds.NeverSpeaks), refreshed the same way: asked, they'd say nothing at all (Mask,
        // on Discord, asked for news and nothing happened).
        internal volatile IReadOnlySet<CharacterId>? Silent;
        // Factions hostile to the squad (relation -30 or worse), refreshed by the simulation each news pass: their people aren't asked
        // for news (seen in the bx play test: Heng's barman, after the squad fought the town, still offered "Ask for news").
        internal volatile IReadOnlySet<int>? Hostile;
    }

    internal static volatile AskSession? CurrentAsks;
    internal static volatile bool MarksRegistered, AskRegistered, ConversationAskRegistered, MapHeatRegistered;

    /// <summary>Adds the map marks and the menu row where the engine has them. Never throws; logs what happened.</summary>
    public static void RegisterUi(object registration, Action<string> log)
    {
        MarksRegistered = AskRegistered = ConversationAskRegistered = MapHeatRegistered = false;
        try { RegisterMarks(registration, log); } catch (Exception e) { log($"map marks: not added ({e.GetBaseException().Message})"); }
        try { RegisterMapHeat(registration, log); } catch (Exception e) { log($"map heat: not added ({e.GetBaseException().Message})"); }
        try { RegisterAsk(registration, log); } catch (Exception e) { log($"ask for news: not added ({e.GetBaseException().Message})"); }
        try { RegisterConversationAsk(registration, log); } catch (Exception e) { log($"conversation news: not added ({e.GetBaseException().Message})"); }
    }

    // ---- map marks ----

    static void RegisterMarks(object registration, Action<string> log)
    {
        var add = registration.GetType().GetMethod("AddMapMarkers");
        if (add is null) { log("map marks: this Meitou has no map markers for mods (v0.20.2-nightly.20261117 and later do)"); return; }
        var funcType = add.GetParameters()[0].ParameterType;                 // Func<UiMapContext, IEnumerable<UiMapMarker>>
        var contextType = funcType.GetGenericArguments()[0];
        var markerType = funcType.GetGenericArguments()[1].GetGenericArguments()[0];
        var ctor = markerType.GetConstructor([typeof(Vector2), typeof(string), typeof(Vector4), typeof(string), typeof(string), typeof(int), typeof(float)]);
        if (ctor is null) { log("map marks: the engine's marker type changed; none added"); return; }
        var m = Expression.Parameter(typeof(MapMark), "m");
        var at = Expression.New(typeof(Vector2).GetConstructor([typeof(float), typeof(float)])!, Expression.Property(m, nameof(MapMark.X)), Expression.Property(m, nameof(MapMark.Z)));
        var make = Expression.Lambda(typeof(Func<,>).MakeGenericType(typeof(MapMark), markerType), Expression.New(ctor, at,
            Expression.Call(typeof(NightlyHooks).GetMethod(nameof(Group), BindingFlags.NonPublic | BindingFlags.Static)!, m),
            Expression.Call(typeof(NightlyHooks).GetMethod(nameof(Tint), BindingFlags.NonPublic | BindingFlags.Static)!, m),
            Expression.Property(m, nameof(MapMark.Label)), Expression.Property(m, nameof(MapMark.Tooltip)),
            Expression.Property(m, nameof(MapMark.FromLevel)),
            Expression.Call(typeof(NightlyHooks).GetMethod(nameof(Scale), BindingFlags.NonPublic | BindingFlags.Static)!, m)), m).Compile();
        var ctx = Expression.Parameter(contextType, "context");
        var marksMethod = typeof(NightlyHooks).GetMethod(nameof(Markers), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(markerType);
        var marks = Expression.Call(marksMethod, Expression.Constant(make));
        add.Invoke(registration, [Expression.Lambda(funcType, marks, ctx).Compile()]);
        MarksRegistered = true;
        log("map marks: added (setting \"Marks on the world map\")");
    }

    sealed class CachedMarkerSet(Type markerType, object built, IReadOnlyList<MapMark> source, bool showMap, bool showJobs)
    {
        public readonly Type MarkerType = markerType;
        public readonly object Built = built;
        public readonly IReadOnlyList<MapMark> Source = source;
        public readonly bool ShowMap = showMap;
        public readonly bool ShowJobs = showJobs;
    }

    static CachedMarkerSet? lastMarkers;

    /// <summary>Drops the cached map markers on a world change so a previous world's source list and marker objects are neither reused nor kept alive.</summary>
    internal static void InvalidateMarkerCache() => Volatile.Write(ref lastMarkers, null);

    // Reuse the built marker array across frames until the source snapshot or either toggle changes.
    static IEnumerable<TMarker> Markers<TMarker>(Func<MapMark, TMarker> make)
    {
        var source = Marks;
        bool showMap = LwMod.Settings.MapMarks;
        bool showJobs = LwMod.Settings.JobMarks;
        var markerType = typeof(TMarker);
        if (Volatile.Read(ref lastMarkers) is { } cached &&
            cached.MarkerType == markerType &&
            ReferenceEquals(cached.Source, source) &&
            cached.ShowMap == showMap &&
            cached.ShowJobs == showJobs)
            return (TMarker[])cached.Built;
        int count = 0;
        for (int i = 0; i < source.Count; i++)
            if (source[i].Kind == MarkKind.Job ? showJobs : showMap) count++;
        var built = count == 0 ? [] : new TMarker[count];
        int at = 0;
        for (int i = 0; i < source.Count; i++)
        {
            var mark = source[i];
            if (mark.Kind == MarkKind.Job ? showJobs : showMap) built[at++] = make(mark);
        }
        Volatile.Write(ref lastMarkers, new CachedMarkerSet(markerType, built, source, showMap, showJobs));
        return built;
    }

    // the camp image is a dot of a few pixels on the whole map (seen on the bench, 2026-12-29): the one you were sent after is worth finding
    static float Scale(MapMark m) => m.Kind == MarkKind.Job ? 2.5f : 1f;

    static string Group(MapMark m) => MapMarkRules.Look(m.Kind).Group;

    static Vector4 Tint(MapMark m)
    {
        if (m.Hostile) return new Vector4(0.85f, 0.2f, 0.2f, 1f);
        var (_, r, g, b) = MapMarkRules.Look(m.Kind);
        return new Vector4(r, g, b, 1);
    }

    static void RegisterMapHeat(object registration, Action<string> log)
    {
        if (registration.GetType().GetMethod("AddMapMarkerFilter") is not { } add) return;
        var filterType = add.GetParameters()[0].ParameterType;
        var ask = Expression.Parameter(filterType.GetGenericArguments()[0], "ask");
        var filter = Expression.Call(typeof(NightlyHooks).GetMethod(nameof(FilterMapHeat), BindingFlags.NonPublic | BindingFlags.Static)!,
            Expression.Property(ask, "Name"), Expression.Property(ask, "Group"), Expression.Property(ask, "At"), Expression.Property(ask, "Colour"));
        add.Invoke(registration, [Expression.Lambda(filterType, filter, ask).Compile()]);
        MapHeatRegistered = true;
        log("map heat: registered (setting \"Heat on the world map\")");
    }

    static Vector4? FilterMapHeat(string name, string group, Vector2 at, Vector4 colour)
    {
        if (!LwMod.Settings.MapHeat || MapHeat is not { } view) return colour;
        if (LwMod.Settings.Heat && view.Towns.TryGetValue(name, out var town) && town.At == at)
            return Vector4.Lerp(colour, new Vector4(town.Tint, colour.W), .75f);
        if (group == "Camp" && name.StartsWith("map-camp-", StringComparison.Ordinal) && view.Camps.Contains(at))
            return Vector4.Lerp(colour, new Vector4(.7f, .52f, .3f, colour.W), .75f);
        return colour;
    }

    // ---- ask for news ----

    static void RegisterAsk(object registration, Action<string> log)
    {
        var add = registration.GetType().GetMethod("AddCharacterMenuVerbs");
        if (add is null) { log("ask for news: this Meitou has no menu rows for mods (v0.20.2-nightly.20261117 and later do)"); return; }
        var funcType = add.GetParameters()[0].ParameterType;                 // Func<UiMenuContext, IEnumerable<UiMenuVerb>>
        var contextType = funcType.GetGenericArguments()[0];
        var verbType = funcType.GetGenericArguments()[1].GetGenericArguments()[0];
        var verbCtor = verbType.GetConstructor([typeof(string), typeof(Action)]);
        var targetProp = contextType.GetProperty("Target");
        var snap = targetProp?.PropertyType;
        if (verbCtor is null || snap?.GetProperty("Id") is null || snap.GetProperty("IsPlayer") is null || snap.GetProperty("Position") is null)
        {
            log("ask for news: the engine's menu types changed; not added");
            return;
        }
        var ctx = Expression.Parameter(contextType, "context");
        var target = Expression.Property(ctx, targetProp!);
        var id = Expression.Property(target, "Id");
        Expression fights = snap.GetProperty("FightsPlayer") is { } f ? Expression.Property(target, f) : Expression.Constant(false);
        Expression faction = snap.GetProperty("Faction") is { PropertyType: var type } field && type == typeof(int)
            ? Expression.Property(target, field) : Expression.Constant(-1);
        var noTarget = Expression.Equal(target, Expression.Constant(null, snap));
        var prepare = Expression.Call(typeof(NightlyHooks).GetMethod(nameof(PrepareAsk), BindingFlags.NonPublic | BindingFlags.Static)!,
            id, Expression.Property(target, "IsPlayer"), fights, Expression.Property(target, "Position"), faction, CanBeAsked(snap, target));
        AddAskSource(registration, add, ctx, Expression.Condition(noTarget, Expression.Constant(null, typeof(Action)), prepare), verbCtor, NewsAskRules.Caption);
        AskRegistered = true;
        log("ask for news: added to townsfolk's right-click menu (setting \"Ask townsfolk for news\")");
    }

    /// <summary>WorldKinds.CanSpeak from the menu's character snapshot. Each part is read only where this Meitou's snapshot has it (else it
    /// doesn't rule anyone out): Animal (or Appearance.Animal), Body (null for an animal on older Meitou; Unconscious, Dead,
    /// PlayingDead), CarriedBy, InBed. Newer Meitou fills Body for animals too, so the body test alone let "Ask for news" back onto
    /// bulls, goats and pack beasts (the owner's play test, 2026-12-20).</summary>
    internal static Expression CanBeAsked(Type snap, Expression target)
    {
        Expression no = Expression.Constant(false), yes = Expression.Constant(true);
        Expression hasBody = yes, unconscious = no, dead = no, playingDead = no, carried = no, inBed = no;
        if (snap.GetProperty("Body") is { } bodyProp && Nullable.GetUnderlyingType(bodyProp.PropertyType) is { } bodyType)
        {
            var body = Expression.Property(target, bodyProp);
            hasBody = Expression.Property(body, "HasValue");
            var value = Expression.Property(body, "Value");
            Expression Flag(string name) => bodyType.GetProperty(name)?.PropertyType == typeof(bool)
                ? Expression.AndAlso(hasBody, Expression.Property(value, name)) : no;
            (unconscious, dead, playingDead) = (Flag("Unconscious"), Flag("Dead"), Flag("PlayingDead"));
        }
        if (snap.GetProperty("CarriedBy") is { PropertyType: var c } carriedBy && c == typeof(CharacterId))
            carried = Expression.Not(Expression.Property(Expression.Property(target, carriedBy), nameof(CharacterId.IsNone)));
        if (snap.GetProperty("InBed") is { PropertyType: var b } bed && b == typeof(bool)) inBed = Expression.Property(target, bed);
        var speaks = Expression.Call(typeof(WorldKinds).GetMethod(nameof(WorldKinds.CanSpeak))!, hasBody, unconscious, dead, playingDead, carried, inBed);
        return Expression.AndAlso(Expression.Not(IsAnimal(snap, target)), speaks);
    }

    /// <summary>The snapshot's own animal flag where it has one, else whether its appearance is an animal's; false where neither exists.</summary>
    internal static Expression IsAnimal(Type snap, Expression target)
    {
        if (snap.GetProperty("Animal") is { PropertyType: var t } flag && t == typeof(bool)) return Expression.Property(target, flag);
        if (snap.GetProperty("Appearance") is { } look && !look.PropertyType.IsValueType &&
            look.PropertyType.GetProperty("Animal") is { PropertyType.IsValueType: false } kind)
        {
            var appearance = Expression.Property(target, look);
            return Expression.AndAlso(Expression.NotEqual(appearance, Expression.Constant(null, look.PropertyType)),
                Expression.NotEqual(Expression.Property(appearance, kind), Expression.Constant(null, kind.PropertyType)));
        }
        return Expression.Constant(false);
    }

    static void AddAskSource(object registration, MethodInfo add, ParameterExpression ctx, Expression prepare, ConstructorInfo ctor, string caption)
    {
        var funcType = add.GetParameters()[0].ParameterType;
        var choose = Expression.Variable(typeof(Action), "choose");
        var verbType = ctor.DeclaringType!;
        var empty = Expression.Constant(null, typeof(Action));
        var rows = Expression.NewArrayInit(verbType, Expression.New(ctor, Expression.Constant(UiLanguage.Text(caption)), choose));
        var body = Expression.Block([choose],
            Expression.Assign(choose, prepare),
            Expression.Convert(Expression.Condition(Expression.Equal(choose, empty), Expression.NewArrayInit(verbType), rows),
                funcType.GetGenericArguments()[1]));
        add.Invoke(registration, [Expression.Lambda(funcType, body, ctx).Compile()]);
    }

    static void RegisterConversationAsk(object registration, Action<string> log)
    {
        if (registration.GetType().GetMethod("AddDialogueReplies") is not { } add) return;
        var func = add.GetParameters()[0].ParameterType;
        var types = func.GetGenericArguments();
        var ctx = Expression.Parameter(types[0], "context");
        var ctor = types[1].GetGenericArguments()[0].GetConstructor([typeof(string), typeof(Action)]);
        var npc = ctx.Type.GetProperty("Npc");
        var conversation = ctx.Type.GetProperty("Conversation");
        if (ctor is null || npc is null || conversation?.PropertyType.GetProperty("PlayerStarted") is not { } started ||
            ctx.Type.GetMethod("Leave", Type.EmptyTypes) is not { } leave)
        {
            log("conversation news: dialogue types changed; not added");
            return;
        }

        var target = Expression.Property(ctx, npc);
        var nullableTarget = Expression.Equal(target, Expression.Constant(null, npc.PropertyType));
        var playerStarted = Expression.Property(Expression.Property(ctx, conversation), started);
        var skip = Expression.OrElse(nullableTarget, Expression.Not(playerStarted));
        Expression fights = npc.PropertyType.GetProperty("FightsPlayer") is { } f ? Expression.Property(target, f) : Expression.Constant(false);
        var prepare = Expression.Call(typeof(NightlyHooks).GetMethod(nameof(PrepareConversationAsk), BindingFlags.NonPublic | BindingFlags.Static)!,
            Expression.Property(target, "Id"), Expression.Property(target, "IsPlayer"), fights, Expression.Property(target, "Position"),
            Expression.Property(target, "Faction"), Expression.Lambda<Action>(Expression.Call(ctx, leave)));

        AddAskSource(registration, add, ctx, Expression.Condition(skip, Expression.Constant(null, typeof(Action)), prepare), ctor, "Heard any news?");
        ConversationAskRegistered = true;
        log("conversation news: added the town news reply");
    }

    static Action? PrepareAsk(CharacterId who, bool isPlayer, bool fightsPlayer, Vector3 at, int faction, bool canBeAsked) =>
        canBeAsked ? Prepare(who, isPlayer, fightsPlayer, at, faction, null) : null;

    static Action? PrepareConversationAsk(CharacterId who, bool isPlayer, bool fightsPlayer, Vector3 at, int faction, Action leave) =>
        Prepare(who, isPlayer, fightsPlayer, at, faction, leave);

    static Action? Prepare(CharacterId who, bool isPlayer, bool fightsPlayer, Vector3 at, int faction, Action? leave)
    {
        if (!LwMod.Settings.AskForNews || CurrentAsks is not { } session || session.Guests?.Contains(who) == true || session.Silent?.Contains(who) == true ||
            session.SilentFactions?.Contains(faction) == true || session.Hostile?.Contains(faction) == true) return null;
        float best = float.MaxValue;
        foreach (var (x, z) in session.Towns) best = MathF.Min(best, (x - at.X) * (x - at.X) + (z - at.Z) * (z - at.Z));
        if (!NewsAskRules.Offer(isPlayer, fightsPlayer, MathF.Sqrt(best))) return null;
        return () =>
        {
            if (!ReferenceEquals(CurrentAsks, session) || !LwMod.Settings.AskForNews) return;
            session.Asks.Enqueue(who);
            leave?.Invoke();  // Conversations pause the simulation. The ordinary news reply arrives on its next pass.
        };
    }

}

/// <summary>Faction relation changes from the engine (IRelationChangeObserver), as History lines when one crosses a threshold.</summary>
public static class RelationWatch
{
    static PropertyInfo? faction, towards, before, after, cause, causeType, deed;

    /// <summary>Registers the observer where the engine has the hook. Never throws; logs what happened.</summary>
    public static void Register(ModContext c)
    {
        try
        {
            var observer = typeof(World).Assembly.GetType("Meitou.Simulation.Factions.IRelationChangeObserver");
            if (observer is null) { c.Log("relation turns: this Meitou has no relation observer (v0.20.2-nightly.20261117 and later do)"); return; }
            if (Build(observer) is not { } type) { c.Log("relation turns: the engine's observer changed; not added"); return; }
            c.AddSystem("lw-relations", _ => (ITickSystem)Activator.CreateInstance(type)!, SystemAnchor.End);
            c.Log("relation turns: watching faction relations (setting \"Factions' change of heart in History\")");
        }
        catch (Exception e) { c.Log($"relation turns: not added ({e.GetBaseException().Message})"); }
    }

    /// <summary>A system type implementing ITickSystem and the engine's relation observer, forwarding each change to <see cref="Changed"/>.
    /// Null when the observer's shape is not the one expected.</summary>
    public static Type? Build(Type observer) =>
        ObserverEmit.Build(observer, "RelationChanged", typeof(RelationWatch).GetMethod(nameof(Changed))!, "RelationWatchSystem");

    /// <summary>One relation change (the engine's RelationChange, boxed). Called serially inside the step that made it.</summary>
    public static void Changed(World world, object change)
    {
        if (!LwMod.Settings.RelationNews) return;
        try
        {
            if (faction is null)
            {
                var t = change.GetType();
                (faction, towards, before, after, cause) = (t.GetProperty("Faction"), t.GetProperty("Towards"), t.GetProperty("Before"), t.GetProperty("After"), t.GetProperty("Cause"));
                causeType = cause?.PropertyType.GetProperty("Type");
                deed = cause?.PropertyType.GetProperty("Deed");
            }
            if (faction?.GetValue(change) is not int f || towards?.GetValue(change) is not int to || before?.GetValue(change) is not float b
                || after?.GetValue(change) is not float a) return;
            if (to != world.Player.Faction || f == to || LwDeeds.For(world) is not { } deeds) return;
            string name = deeds.FactionName(f);
            if (name.Length == 0 || Meitou.Simulation.Factions.PlayerRelations.Notice(name, b, a) is null) return;    // no threshold crossed
            var c = cause?.GetValue(change);
            string type = c is null ? "" : causeType?.GetValue(c)?.ToString() ?? "";
            string what = c is null ? "" : deed?.GetValue(c)?.ToString() ?? "";
            if (RelationRules.Line(name, a < b, type, what) is not { } line) return;
            // Meitou #3428 (2026-12-22): the Dust Bandits turned, warmed (the squad had patched one up) and turned again within six hours. A
            // change of heart within a day takes the place of the one before it
            bool again = deeds.Record.TakeBack(t => RelationRules.Tells(t, name), world.GameHours, 24);
            deeds.Record.Note(line);
            if (!again) RecapLink.Moment(line, "the wastes", 55);
            LwMod.Log($"relation turns: {line} ({RelationRules.Span(b, a)}, {type} {what})");
            LogTally.Add("relation turns");
        }
        catch (Exception e) { LwMod.Log($"relation turns: skipped a change ({e.GetBaseException().Message})"); }
    }
}
