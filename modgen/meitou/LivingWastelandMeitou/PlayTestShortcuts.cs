using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;

namespace LivingWasteland.MeitouMod;

internal static partial class PlayTestShortcuts
{
    internal enum Action { Successor, HeldDay, Recover, Envoy, Hostile, RecoveryStatus, Travel }
    internal sealed record Shortcut(Action Action, string Name, CharacterId[] Selected) : SimCommand;

    sealed class Timers
    {
        public bool RecoveryPass { get; set; }
        public bool EnvoyPass { get; set; }
        public HashSet<string> Successors { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, int> HeldEpisodes { get; } = new(StringComparer.Ordinal);
    }

    static readonly ConditionalWeakTable<World, Timers> timers = new();

    static IReadOnlyList<CampCode> outlaws = [];

    internal static void Register(ModContext context, IReadOnlyList<CampCode> camps)
    {
        if (!PlayTest.On) return;

        outlaws = camps;
        foreach (double speed in new[] { 1d, 5d, 10d, 20d })
            context.AddDebugCommand($"TWR test: speed {speed:0}×", _ => SetSpeed(context, speed));

        Row("successor takes over now (outlaw name)", Action.Successor);
        Row("count as held for 24 hours (captive name)", Action.HeldDay);
        Row("try to dispatch recovery now (captive name)", Action.Recover);
        Row("try to dispatch the Hive envoy now", Action.Envoy, hasField: false);
        Row("set faction hostile (faction name)", Action.Hostile);
        Row("why no recovery yet? (captive name)", Action.RecoveryStatus);
        Row("teleport selected squadmates (place or name)", Action.Travel);
        RegisterHighlights(context);

        void Row(string label, Action action, bool hasField = true)
        {
            context.AddDebugCommand($"TWR test: {label}", d =>
            {
                var name = d.Field.Trim();
                if (hasField && name.Length == 0) return label;
                d.Enqueue(new Shortcut(action, name, d.Selected.ToArray()) { Tick = d.Tick });
                return "Queued for the next simulation tick. Unpause to apply.";
            }, hasField);
        }
    }

    static string SetSpeed(ModContext context, double speed)
    {
        if (context.GetType().GetProperty("Interface")?.GetValue(context) is { } api &&
            api.GetType().GetMethod("SetSpeed", [typeof(double)])?.Invoke(api, [speed]) is true)
            return $"Simulation speed: {speed:0}×.";
        return "Speed control is unavailable on this version of Meitou.";
    }

    internal static bool FastSuccessor(World world, string record) => PlayTest.On &&
        timers.TryGetValue(world, out var state) && state.Successors.Contains(record);

    internal static void ClearSuccessor(World world, string record)
    {
        if (PlayTest.On && timers.TryGetValue(world, out var state)) state.Successors.Remove(record);
    }

    internal static bool HeldForDay(World world, string record, int episode) => PlayTest.On &&
        timers.TryGetValue(world, out var state) && state.HeldEpisodes.TryGetValue(record, out int held) && held == episode;

    internal static bool TakeRecoveryPass(World world)
    {
        if (!PlayTest.On || !timers.TryGetValue(world, out var state) || !state.RecoveryPass) return false;
        state.RecoveryPass = false;
        return true;
    }

    internal static void RequestEnvoyPass(World world)
    {
        if (PlayTest.On) timers.GetOrCreateValue(world).EnvoyPass = true;
    }

    internal static bool TakeEnvoyPass(World world)
    {
        if (!PlayTest.On || !timers.TryGetValue(world, out var state) || !state.EnvoyPass) return false;
        state.EnvoyPass = false;
        return true;
    }

    internal static void Apply(World world, Shortcut command)
    {
        if (!PlayTest.On) return;
        var record = TestCaptive.Resolve(command.Name, outlaws)?.Record;
        string result = command.Action switch
        {
            Action.Successor => AdvanceSuccessor(world, outlaws, command.Name),
            Action.HeldDay => MarkHeld(world, record),
            Action.Recover => DispatchRecovery(world, record),
            Action.Envoy => world.Systems.OfType<HiveEnvoys>().FirstOrDefault()?.RetryNow(world) ?? "The Hive envoy system is unavailable.",
            Action.Hostile => Hostile(world, command.Name),
            Action.RecoveryStatus => world.Systems.OfType<PrisonerRecovery>().FirstOrDefault()?.TestStatus(world, record) ?? "Prisoner recovery is unavailable.",
            Action.Travel => Travel(world, command, outlaws, record),
            _ => "Unknown shortcut.",
        };
        world.Post(result);
        LwMod.Log($"play-test shortcut: {result}");
    }

    static string AdvanceSuccessor(World world, IReadOnlyList<CampCode> outlaws, string name)
    {
        var outlaw = outlaws.FirstOrDefault(o => Same(o.Name, name) || Same(o.Successor?.Name, name));
        if (outlaw?.Successor is not { } successor) return "No successor matches that name.";
        if (world.Uniques.StateOf(outlaw.Character) is not (UniqueState.Dead or UniqueState.Imprisoned))
            return $"{outlaw.Name} must be dead or imprisoned before {successor.Name} can take over.";
        if (!LwMod.Settings.OutlawSuccessors) return "Turn on Outlaw successors first.";
        timers.GetOrCreateValue(world).Successors.Add(outlaw.Character);
        return $"{successor.Name} skips the waiting period. The usual spawn checks still apply.";
    }

    static string MarkHeld(World world, string? record)
    {
        if (record is null || PrisonerCases.For(world) is not { } cases || !cases.TryHeld(world, record, out var prisoner))
            return "That named captive needs an open case in a squad cage.";
        if (cases.RouteOf(record) != PrisonerCases.Route.Open) return "That captive’s case is already settled.";
        timers.GetOrCreateValue(world).HeldEpisodes[record] = prisoner.Episode;
        return $"{prisoner.Name} counts as held for 24 hours for this recovery test.";
    }

    static string DispatchRecovery(World world, string? record)
    {
        if (world.Systems.OfType<PrisonerRecovery>().FirstOrDefault() is not { } recovery) return "Prisoner recovery is unavailable.";
        string result = MarkHeld(world, record);
        if (record is null || PrisonerCases.For(world)?.TryHeld(world, record, out _) != true) return result;
        timers.GetOrCreateValue(world).RecoveryPass = true;
        return result + " " + recovery.TestStatus(world, record);
    }

    static string Hostile(World world, string name)
    {
        if (LwState.RegisteredIn(world)?.Data is not { } data || world.Player.Faction < 0) return "Load a world first.";
        int faction = Array.FindIndex(data.Factions.ToArray(), f => Same(f.Name, name));
        if (faction < 0 || faction == world.Player.Faction) return "Type the name of another faction.";
        float current = data.Relations.Get(faction, world.Player.Faction);
        if (current <= TestCaptive.HostileLine) return $"{name} already qualifies at relation {current:0.0}.";
        data.Relations.Add(faction, world.Player.Faction, TestCaptive.HostileLine - current);
        return $"{data.Factions[faction].Name} set to relation {TestCaptive.HostileLine:0}.";
    }

    static string Travel(World world, Shortcut command, IReadOnlyList<CampCode> outlaws, string? record)
    {
        var table = world.Characters;
        var selected = command.Selected.Where(id => table.TryResolveNext(id, out int s) && table.Next[s].Alive &&
            table.Cold(s) is { IsPlayer: true, CarriedBy.IsNone: true }).ToArray();
        if (selected.Length == 0) return "Select the squadmates to teleport.";
        if (Destination(world, command.Name, outlaws, record) is not { } at) return "No placed camp, town, outpost or cage matches that name.";
        at.Y = world.Walkability.GroundHeight(at.X, at.Z);
        world.Commands.Enqueue(new DebugTeleport(selected, at) { Tick = world.Tick });
        return $"Teleporting {selected.Length} selected squadmate(s) to {command.Name}.";
    }

    static Vector3? Destination(World world, string name, IReadOnlyList<CampCode> outlaws, string? record)
    {
        if (name.StartsWith("cage ", StringComparison.OrdinalIgnoreCase))
        {
            var cageName = name[5..].Trim();
            string? captive = TestCaptive.Resolve(cageName, outlaws)?.Record;
            if (captive is not null && PrisonerCases.For(world)?.TryHeld(world, captive, out var held) == true)
                return held.Cage.Position;
            return world.Fixtures.All.FirstOrDefault(f => f.Kind == FixtureKind.Cage && Same(f.Id, cageName))?.Position;
        }

        var posts = OutpostMemories.For(world)?.FoundedTowns(world);
        if (posts is not null)
            foreach (var (_, town) in posts)
                if (Same(town.Name, name)) return town.Position;

        if (LwState.RegisteredIn(world)?.Data is not { } data) return null;
        foreach (var site in data.Sites)
            if (Same(site.Town.Name, name) || Same(site.Record.Name, name)) return site.Position;

        if (OutlawCampsSystem.For(world)?.TestCampPosition(name) is { } camp) return new Vector3(camp.X, 0, camp.Z);

        string templateName = Same("The Gate", name) ? "Gate Folk guards" : name;
        foreach (var party in world.Platoons.All)
        {
            if (party is null || party.Dead) continue;
            bool match = record is not null && outlaws.Any(o => (record == o.Character && party.TemplateId == o.Squad) ||
                (record == o.Successor?.Character && party.TemplateId == o.Successor?.Squad));
            if (match || Same(data.Db.Find(party.TemplateId)?.Name, templateName))
                return new Vector3(party.Position.X, 0, party.Position.Y);
        }
        return null;
    }

    static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
