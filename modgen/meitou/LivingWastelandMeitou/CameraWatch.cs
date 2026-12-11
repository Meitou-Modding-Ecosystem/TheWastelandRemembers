using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Where the camera is looking, each frame (<c>ModContext.AddFrame(Action&lt;ModFrame&gt;)</c>, <c>ModFrame.CameraTarget</c>, Meitou 0.23+).
/// The Atlas's "Near you" measures from the squad member closest to it (play test cr, 2026-12-09: with one member in The Hub and one in
/// Shark, "near you" listed both regions). Reached by reflection: the DLL is built against Meitou 0.17.3, which has no ModFrame; there
/// <see cref="Target"/> stays null and "near" keeps the old rule (any member).
/// </summary>
public static class CameraWatch
{
    sealed class Seen(Vector3 at, long when)
    {
        public readonly Vector3 At = at;
        public readonly long When = when;
    }

    static volatile Seen? last;

    /// <summary>The camera's target, or null when Meitou has not told us one in the last few seconds.</summary>
    public static Vector3? Target => last is { } seen && Environment.TickCount64 - seen.When < 5000 ? seen.At : null;

    /// <summary>Called by the frame hook.</summary>
    public static void Look(Vector3 target) => last = new Seen(target, Environment.TickCount64);

    /// <summary>Registers the frame hook on <paramref name="context"/> when its Meitou has one. Returns whether it did.</summary>
    public static bool Register(object context, Action<string>? log = null)
    {
        try
        {
            var add = context.GetType().GetMethods().FirstOrDefault(m => m.Name == "AddFrame" && m.GetParameters() is [var p] &&
                p.ParameterType.IsGenericType && p.ParameterType.GetGenericTypeDefinition() == typeof(Action<>) &&
                p.ParameterType.GenericTypeArguments[0].GetProperty("CameraTarget")?.PropertyType == typeof(Vector3));
            if (add is null)
            {
                log?.Invoke("camera: this Meitou does not report the camera; \"near you\" counts every squad member");
                return false;
            }
            var type = add.GetParameters()[0].ParameterType;
            var frame = Expression.Parameter(type.GenericTypeArguments[0], "frame");
            var body = Expression.Call(typeof(CameraWatch).GetMethod(nameof(Look))!, Expression.Property(frame, "CameraTarget"));
            add.Invoke(context, [Expression.Lambda(type, body, frame).Compile()]);
            return true;
        }
        catch (Exception error)
        {
            log?.Invoke($"camera: not watched ({error.GetBaseException().Message})");
            return false;
        }
    }

    /// <summary>
    /// The squad positions "near you" is measured from: the one member closest to <paramref name="camera"/> (on the ground plane), or
    /// all of them when the camera is unknown.
    /// </summary>
    public static List<(float X, float Z)> Focus(List<(float X, float Z)> players, Vector3? camera)
    {
        if (camera is not { } at || players.Count <= 1) return players;
        var best = players[0];
        float bestD = float.MaxValue;
        foreach (var p in players)
        {
            float dx = p.X - at.X, dz = p.Z - at.Z, d = dx * dx + dz * dz;
            if (d < bestD) { bestD = d; best = p; }
        }
        return [best];
    }
}
