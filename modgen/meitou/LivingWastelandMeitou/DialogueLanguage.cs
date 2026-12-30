using System.Reflection;
using HarmonyLib;
using Meitou.Modding;

namespace LivingWasteland.MeitouMod;

// Puts our dialogue lines into the game's language as Meitou reads them. A mod's own `.translation` file can't do it: the first mod
// that ships one replaces the player's whole game language (MeitouClient docs/formats/localisation.md). Instead every text a dialogue
// node is given passes through LineLanguage when the dialogue tables are built, which happens after Initialize. A game without the
// node's Texts setter keeps the lines English and says so in the log.
internal static class DialogueLanguage
{
    internal static string Diagnostics { get; private set; } = "English";

    internal static void Register(ModContext context, Action<string> log)
    {
        string? locale = typeof(ModContext).GetProperty("Language")?.GetValue(context) as string;
        string? loaded;
        try { loaded = LineLanguage.Load(context.Folder, locale); LineLanguage.Interface = UiLanguage.Text; }
        catch (Exception error)   // a damaged file must not stop the mod: the lines stay English
        {
            Diagnostics = $"{locale}: the lines file can't be read, English ({error.GetBaseException().Message})";
            log($"spoken language: {Diagnostics}");
            return;
        }
        if (loaded is null)
        {
            Diagnostics = string.IsNullOrEmpty(locale) ? "English" : $"{locale}: no lines file, English";
            return;
        }
        Diagnostics = $"{loaded}, {LineLanguage.Count} lines";
        var setter = AccessTools.TypeByName("Meitou.Data.Gameplay.Dialogue.DialogueNode")
            ?.GetProperty("Texts", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(nonPublic: true);
        if (setter is null)
        {
            Diagnostics += " (barks only: this Meitou has no dialogue texts to translate)";
            log($"spoken language: {Diagnostics}");
            return;
        }
        try
        {
            new Harmony($"{LwMod.ModId}.dialoguelanguage").Patch(setter,
                prefix: new HarmonyMethod(typeof(DialogueLanguage).GetMethod(nameof(Translate), BindingFlags.Static | BindingFlags.NonPublic)));
        }
        catch (Exception error)
        {
            Diagnostics += $" (barks only: {error.GetBaseException().Message})";
        }
        log($"spoken language: {Diagnostics}");
    }

    static void Translate(ref IReadOnlyList<string> value) => value = LineLanguage.Texts(value);
}
