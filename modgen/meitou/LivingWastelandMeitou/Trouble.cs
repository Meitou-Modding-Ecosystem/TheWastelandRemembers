namespace LivingWasteland.MeitouMod;

/// <summary>
/// An error as the log tells it: what kind it was, what it said and, for a part that stops for good, where it happened. The message alone was too
/// little to find the fault from a player's log. Watchdog (Workshop 3862349087) also goes by the kind: without it, a part of ours that had stopped was
/// filed as a harmless note.
/// </summary>
public static class Trouble
{
    public static string Of(Exception error, bool stack = true)
    {
        var root = error.GetBaseException();
        string text = $"{root.GetType().Name}: {root.Message.ReplaceLineEndings(" ")}";
        return stack && root.StackTrace is { Length: > 0 } where ? $"{text}{Environment.NewLine}{where}" : text;
    }
}
