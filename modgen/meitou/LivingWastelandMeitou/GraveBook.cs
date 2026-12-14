using System.Collections;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>The grave panel's button was pressed: put the next of the Fallen on that grave.</summary>
internal sealed record GraveChoice(object Session, string Site) : SimCommand;

/// <summary>
/// Graves (roadmap 2.98), who each one is for: a grave's panel button steps through the Fallen and puts that name on it (one grave per
/// name: choosing it for another grave moves it). The Memorial's piece comes from the role noted when they died (<see cref="NoteRole"/>).
/// Saved with the game (TWR's own save data), by the grave's building id.
/// </summary>
public sealed class GraveBook : ITickSystem, IModSaveData, IStateHashed
{
    const int Format = 1;
    internal readonly record struct Row(string Caption, string Tooltip);

    static readonly ConditionalWeakTable<World, GraveBook> worlds = new();
    static IReadOnlyDictionary<string, Row> rows = new Dictionary<string, Row>(StringComparer.Ordinal);
    static IReadOnlyDictionary<string, string> roles = new Dictionary<string, string>(StringComparer.Ordinal);   // site -> role
    static object session = new();

    readonly SortedDictionary<string, string> graves = new(StringComparer.Ordinal);   // site id -> fallen key
    readonly SortedDictionary<string, string> roleOf = new(StringComparer.Ordinal);   // fallen key -> role
    World? seen;
    bool dirty = true;

    internal static void Register(ModContext context)
    {
        context.AddSystem("lw-graves", _ => new GraveBook(), SystemAnchor.End);
        Graves.RoleOf = site => Volatile.Read(ref roles).GetValueOrDefault(site);
    }

    internal static IReadOnlyDictionary<string, Row> Rows => Volatile.Read(ref rows);
    internal static object Session => Volatile.Read(ref session);

    /// <summary>A squadmate died: note what their Memorial would show (their best work, or a skeleton's limb).</summary>
    internal static void NoteRole(World world, string key, CharacterCold member)
    {
        if (!worlds.TryGetValue(world, out var book)) return;
        bool skeleton = member.Race?.Name?.Contains("Skeleton", StringComparison.OrdinalIgnoreCase) == true;
        float fighting = 0, building = 0, farming = 0;
        if (member.Stats is { } s)
        {
            foreach (var k in new[] { StatsEnumerated.MeleeAttack, StatsEnumerated.MartialArts, StatsEnumerated.Katanas, StatsEnumerated.Sabres,
                         StatsEnumerated.Hackers, StatsEnumerated.HeavyWeapons, StatsEnumerated.Blunt, StatsEnumerated.Polearms, StatsEnumerated.Crossbows })
                fighting = Math.Max(fighting, s[k]);
            foreach (var k in new[] { StatsEnumerated.Engineering, StatsEnumerated.SmithingWeapon, StatsEnumerated.SmithingArmour, StatsEnumerated.SmithingBow })
                building = Math.Max(building, s[k]);
            farming = s[StatsEnumerated.Farming];
        }
        if (GraveRules.Role(skeleton, fighting, building, farming) is not { } role) return;
        book.roleOf[key] = role;
        book.dirty = true;
        if (PlaytestLog.Enabled) PlaytestLog.Event(world, "graves", key, "role noted", $"{role} (fighting {fighting:0}, building {building:0}, farming {farming:0})");
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands.OfType<GraveChoice>())
        {
            if (!ReferenceEquals(command.Session, Session) || !ReferenceEquals(world, seen) || world.Buildings.Find(command.Site) is not { } site ||
                site.Owner != world.Player.Faction || Graves.TierOf(site.Record) is not { } tier ||
                LwDeeds.For(world)?.Record is not { } rec || rec.FallenMembers.Count == 0) continue;
            var fallen = rec.FallenMembers;
            int at = graves.TryGetValue(command.Site, out var now) ? fallen.ToList().FindIndex(f => f.Name == now) : -1;
            var next = fallen[(at + 1) % fallen.Count];
            foreach (var other in graves.Where(g => g.Value == next.Name && g.Key != command.Site).Select(g => g.Key).ToList())
                graves.Remove(other);                                       // one grave per name: it moves here
            graves[command.Site] = next.Name;
            dirty = true;
            string line = $"{rec.Display(next.Name)}'s name is on the {Graves.Kind(tier)} now.";
            LwMod.Log($"graves: {line} ({command.Site})");
            if (PlaytestLog.Enabled) PlaytestLog.Event(world, "graves", next.Name, "chosen", $"{Graves.Kind(tier)} {command.Site}");
        }
    }

    public void SlowWorld(World world)
    {
        if (!ReferenceEquals(seen, world))
        {
            worlds.AddOrUpdate(world, this);
            seen = world;
            Volatile.Write(ref session, new object());
            dirty = true;
        }
        if (!dirty && world.Tick % 120 != 0) return;
        dirty = false;
        foreach (var gone in graves.Keys.Where(id => world.Buildings.Find(id) is null).ToList())
            graves.Remove(gone);                                            // dismantled or destroyed
        NameNewGraves(world);
        Publish(world);
    }

    /// <summary>A grave finished with no name on it takes the most recent of the Fallen who has no grave yet (the player can still choose
    /// another); with every one of them remembered it waits for a choice.</summary>
    void NameNewGraves(World world)
    {
        if (LwDeeds.For(world)?.Record is not { } rec || rec.FallenMembers.Count == 0) return;
        foreach (var site in world.Buildings.All)
        {
            if (!site.Complete || site.Owner != world.Player.Faction || Graves.TierOf(site.Record) is not { } tier || graves.ContainsKey(site.Id))
                continue;
            var taken = graves.Values.ToHashSet(StringComparer.Ordinal);
            var who = rec.FallenMembers.Reverse().FirstOrDefault(f => !taken.Contains(f.Name));
            if (who is null) return;
            graves[site.Id] = who.Name;
            LwMod.Log($"graves: {rec.Display(who.Name)}'s name is on the new {Graves.Kind(tier)} ({site.Id})");
            if (PlaytestLog.Enabled) PlaytestLog.Event(world, "graves", who.Name, "named on completion", $"{Graves.Kind(tier)} {site.Id}");
        }
    }

    void Publish(World world)
    {
        var rec = LwDeeds.For(world)?.Record;
        var shown = new Dictionary<string, Row>(StringComparer.Ordinal);
        var drawn = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var site in world.Buildings.All)
        {
            if (site.Owner != world.Player.Faction || Graves.TierOf(site.Record) is not { } tier) continue;
            if (rec is null || rec.FallenMembers.Count == 0)
            {
                shown[site.Id] = new Row("No one to remember yet", "When a squadmate dies, choose them here and this grave carries their name.");
                continue;
            }
            if (graves.TryGetValue(site.Id, out var key) && rec.FallenMembers.LastOrDefault(f => f.Name == key) is { } f)
            {
                rec.Members.TryGetValue(key, out var member);
                shown[site.Id] = new Row($"{rec.Display(key)} (choose another)",
                    $"Here lies {rec.Display(key)}.\n\n{KeepsakeText.Epitaph(f, member, rec.Display)}");
                if (roleOf.TryGetValue(key, out var role)) drawn[site.Id] = role;
            }
            else shown[site.Id] = new Row("Choose who it's for", "Puts one of the Fallen on this grave. Press again for the next.");
        }
        Volatile.Write(ref rows, shown);
        Volatile.Write(ref roles, drawn);
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Format);
        writer.Write(graves.Count);
        foreach (var (site, key) in graves) { writer.Write(site); writer.Write(key); }
        writer.Write(roleOf.Count);
        foreach (var (key, role) in roleOf) { writer.Write(key); writer.Write(role); }
    }

    public void Read(Stream stream)
    {
        graves.Clear();
        roleOf.Clear();
        dirty = true;
        if (stream.Position == stream.Length) return;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadInt32() != Format) return;
        for (int left = reader.ReadInt32(); left > 0; left--) graves[reader.ReadString()] = reader.ReadString();
        for (int left = reader.ReadInt32(); left > 0; left--) roleOf[reader.ReadString()] = reader.ReadString();
    }

    public void Hash(ref StateHasher hash)
    {
        hash.Add(graves.Count);
        foreach (var (site, key) in graves) { hash.Add(SquadRecord.StableHash(site)); hash.Add(SquadRecord.StableHash(key)); }
        hash.Add(roleOf.Count);
        foreach (var (key, role) in roleOf) { hash.Add(SquadRecord.StableHash(key)); hash.Add(SquadRecord.StableHash(role)); }
    }
}

/// <summary>The grave's panel button (Meitou's building actions, by reflection as <see cref="GuestBedPanel"/> does).</summary>
internal static class GravePanel
{
    static readonly System.Reflection.MethodInfo? add = typeof(UiRegistration).GetMethod("AddBuildingActions");

    internal static void Register(UiRegistration registration)
    {
        if (add is null) { LwMod.Log("graves: this Meitou has no building buttons; graves cannot be named"); return; }
        try
        {
            var callback = add.GetParameters().Single().ParameterType;
            var types = callback.GetGenericArguments();
            var context = types[0];
            var action = types[1].GetGenericArguments().Single();
            var ctor = action.GetConstructor([typeof(string), typeof(string), typeof(Action)])!;
            var building = context.GetProperty("Building")!;
            var site = building.PropertyType.GetProperty("SiteId")!;
            var instance = building.PropertyType.GetProperty("Instance")!;
            var owned = building.PropertyType.GetProperty("Owned")!;
            var tick = context.GetProperty("Tick")!;
            var enqueue = context.GetMethod("Enqueue", [typeof(SimCommand)])!;

            IEnumerable Make(object panel)
            {
                if (building.GetValue(panel) is not { } selected || owned.GetValue(selected) is not true) return Array.Empty<object>();
                var shown = GraveBook.Rows;
                string? key = site.GetValue(selected) as string;
                if (key is null || !shown.TryGetValue(key, out var row))
                {
                    key = instance.GetValue(selected) as string;
                    if (key is null || !shown.TryGetValue(key, out row)) return Array.Empty<object>();
                }
                string chosen = key;
                Action press = () => enqueue.Invoke(panel, [new GraveChoice(GraveBook.Session, chosen) { Tick = (long)tick.GetValue(panel)! }]);
                return new[] { ctor.Invoke([row.Caption, row.Tooltip, press]) };
            }

            var parameter = Expression.Parameter(context, "panel");
            var source = Expression.Invoke(Expression.Constant((Func<object, IEnumerable>)Make), Expression.Convert(parameter, typeof(object)));
            var cast = Expression.Call(typeof(Enumerable).GetMethod(nameof(Enumerable.Cast))!.MakeGenericMethod(action), source);
            add.Invoke(registration, [Expression.Lambda(callback, cast, parameter).Compile()]);
        }
        catch (Exception e) { LwMod.Log($"graves: no grave button ({e.GetBaseException().Message})"); }
    }
}
