using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

internal static partial class PlayTestShortcuts
{
    internal const int TintLimit = 64;
    static readonly Vector3 CaptiveTint = new(1, 0.85f, 0.1f);
    static readonly Vector3 OutlawTint = new(1, 0.2f, 0.2f);
    static readonly Vector3 SuccessorTint = new(1, 0.48f, 0.1f);
    static readonly Vector3 RivalTint = new(0.85f, 0.25f, 1);
    static readonly Vector3 RecoveryTint = new(0.2f, 0.65f, 1);
    static readonly Vector3 EnvoyTint = new(0.15f, 1, 0.65f);

    static volatile bool highlights;
    static volatile (CharacterId Who, Vector3 Colour)[] highlightSnapshot = [];

    static void RegisterHighlights(ModContext context)
    {
        var target = context.GetType().Assembly.GetType("Meitou.Modding.GlowTarget");
        var make = target?.GetMethod("Character", [typeof(CharacterId)]);
        var tint = target is null ? null : context.GetType().GetMethod("Tint", [target, typeof(Vector3), typeof(float), typeof(float), typeof(bool)]);
        var stop = target is null ? null : context.GetType().GetMethod("StopGlow", [target]);
        var frame = context.GetType().GetMethods().FirstOrDefault(m => m.Name == "AddFrame" &&
            m.GetParameters() is [var p] && p.ParameterType.IsGenericType &&
            p.ParameterType.GetGenericTypeDefinition() == typeof(Action<>) &&
            p.ParameterType.GenericTypeArguments[0].GetProperty("CameraTarget") is not null);
        bool available = make is not null && tint is not null && stop is not null && frame is not null;
        if (available)
        {
            var callback = frame!.GetParameters()[0].ParameterType;
            var input = Expression.Parameter(callback.GenericTypeArguments[0]);
            var refresh = new HighlightRefresh(context, make!, tint!, stop!);
            var invoke = Expression.Invoke(Expression.Constant((System.Action)refresh.Draw));
            frame.Invoke(context, [Expression.Lambda(callback, invoke, input).Compile()]);
        }

        context.AddDebugCommand("TWR test: toggle character highlights", _ =>
        {
            if (!available) return "Character highlights are unavailable on this version of Meitou.";
            highlights = !highlights;
            return highlights
                ? "Highlights on: red outlaw, orange successor, violet rival, blue recovery, green envoy, yellow captive."
                : "Highlights off.";
        });
    }

    sealed class HighlightRefresh(ModContext context, MethodInfo make, MethodInfo tint, MethodInfo stop)
    {
        readonly Dictionary<CharacterId, object> drawn = [];
        long next;

        public void Draw()
        {
            long now = Environment.TickCount64;
            if (highlights && now < next) return;
            next = now + 100;
            var snapshot = highlights ? highlightSnapshot : [];
            foreach (var who in drawn.Keys.Where(who => !snapshot.Any(entry => entry.Who == who)).ToArray())
            {
                stop.Invoke(context, [drawn[who]]);
                drawn.Remove(who);
            }
            foreach (var (who, colour) in snapshot)
            {
                if (!drawn.TryGetValue(who, out var target))
                    drawn[who] = target = make.Invoke(null, [who])!;
                tint.Invoke(context, [target, colour, 4f, 0.8f, true]);
            }
        }
    }

    internal static void SnapshotHighlights(World world)
    {
        if (!PlayTest.On || !highlights || world.Tick % 15 != 0) return;
        var table = world.Characters;
        var shades = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var cases = PrisonerCases.For(world);
        foreach (var outlaw in outlaws)
        {
            shades[outlaw.Character] = OutlawTint;
            if (outlaw.Successor is { } successor) shades[successor.Character] = SuccessorTint;
        }
        var rivals = RivalsSystem.For(world)?.Told()
            .Where(r => r.Phase is "recovering" or "hunting").Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var targets = new List<(CharacterId, Vector3)>(TintLimit);
        for (int i = 0; i < table.HighWater && targets.Count < TintLimit; i++)
        {
            if (!table.Next[i].Alive || table.Next[i].Dormant || table.Cold(i) is not { IsPlayer: false } actor) continue;
            var who = table.IdOf(i);
            if (actor.IsImprisoned && cases?.TryHeld(world, actor.RecordId, out var captive) == true &&
                captive.Actor == who && cases.RouteOf(actor.RecordId) == PrisonerCases.Route.Open)
                targets.Add((who, CaptiveTint));
            else if (shades.TryGetValue(actor.RecordId, out Vector3 colour))
                targets.Add((who, colour));
            else if (rivals?.Contains(actor.Name) == true)
                targets.Add((who, RivalTint));
            else if (actor.SquadId >= 0 && world.Squads.Find(actor.SquadId) is { } squad &&
                world.Platoons.Find(squad.PlatoonId) is { } party && Pursuit.ReadTag(party) is { } tag)
            {
                if (tag.StartsWith("custody-recovery:", StringComparison.Ordinal)) targets.Add((who, RecoveryTint));
                else if (tag.StartsWith("lw:hive-envoy:", StringComparison.Ordinal)) targets.Add((who, EnvoyTint));
            }
        }
        highlightSnapshot = targets.ToArray();
    }
}
