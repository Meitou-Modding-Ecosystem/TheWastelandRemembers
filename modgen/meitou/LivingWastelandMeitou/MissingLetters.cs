using System.Reflection;
using Meitou.Content;
using Meitou.Game.Ui;

namespace LivingWasteland.MeitouMod;

/// <summary>
/// Accents and dots in Meitou's Faithful interface. Kenshi's own font list only lets plain English letters through; the languages Kenshi has
/// bring a list of their own, Italian (ours, not Kenshi's) has none, so "città" was drawn "citt " and the "·" between two parts of our rows was
/// a gap in English too (seen in a picture, 2026-12-27). The font file itself has those letters. Named as a fallback (Meitou 0.23 and later) it
/// is asked for whatever the list leaves out. Meitou's own interface, the default, draws them already.
/// </summary>
internal static class MissingLetters
{
    static readonly MethodInfo? add = typeof(UiRegistration).GetMethod("AddFallbackFont", [typeof(string)]);

    /// <param name="kenshi">The Kenshi folder; null to find it as the game does.</param>
    internal static void Register(UiRegistration registration, Action<string> log, string? kenshi = null)
    {
        if (add is null) return;
        try
        {
            if ((kenshi ?? GameInstall.Locate()?.Root) is not { } root) return;
            string font = Path.Combine(root, "data", "gui", "fonts", "Exo2-Medium.ttf");
            if (File.Exists(font)) add.Invoke(registration, [font]);
        }
        catch (Exception error)
        {
            log($"letters: {error.GetBaseException().Message}");
        }
    }
}
