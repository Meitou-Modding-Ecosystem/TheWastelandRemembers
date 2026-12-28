using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Game.Ui;
using Xunit;

/// <summary>Beep Tofuson's translations (2.157) through Meitou itself: our records' names by its shown-text source (0.23+), our messages by
/// World.Post, with everything we keep still in English.</summary>
[Collection("settings")]
public sealed class ShownLanguageWorldTests
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static void Russian(Action test)
    {
        try
        {
            LineLanguage.Use(new Dictionary<string, string>
            {
                ["Okran's Token"] = "Знак Окрана", ["{0} has joined your squad."] = "{0} теперь в вашем отряде.",
            }, "ru_RU");
            test();
        }
        finally { LineLanguage.Use(new Dictionary<string, string>(), null); }
    }

    [SkippableFact]
    public void The_game_shows_our_items_translated_and_leaves_other_mods_alone() => Russian(() =>
    {
        var shown = typeof(Meitou.Simulation.World).Assembly.GetReferencedAssemblies().Append(new AssemblyName("Meitou.Core"))
            .Where(a => a.Name == "Meitou.Core").Select(Assembly.Load).First().GetType("Meitou.Localisation.ShownText");
        Skip.If(shown is null, "can't run here: this Meitou has no shown-text source");
        object host = Activator.CreateInstance(typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!, nonPublic: true)!;
        var ctor = typeof(UiRegistration).GetConstructors(Any).Single();
        using var registration = (UiRegistration)ctor.Invoke([host, "language.test",
            .. ctor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        var said = new List<string>();
        RecordLanguage.Register(registration, said.Add);
        Assert.Empty(said);

        string Name(string record, string text) => (string)shown!.GetMethod("Record", Any)!.Invoke(null, [record, text, "name", ""])!;
        Assert.Equal("Знак Окрана", Name("4400" + RecordLanguage.Own, "Okran's Token"));
        Assert.Equal("Okran's Token", Name("4400-rebirth.mod", "Okran's Token"));
        Assert.Equal("Something new", Name("4401" + RecordLanguage.Own, "Something new"));
    });

    /// <summary>Seen in a picture of an Italian game in the Faithful interface, 2026-12-27: "citt ", "pi ", "Cosa  attivo".</summary>
    [SkippableFact]
    public void Letters_the_games_font_list_leaves_out_come_from_the_games_own_font()
    {
        var fallbacks = typeof(UiRegistration).Assembly.GetType("Meitou.Game.Rendering.Ui.UiFontFallbacks");
        Skip.If(fallbacks is null, "can't run here: this Meitou has no fallback fonts");
        string root = Directory.CreateTempSubdirectory("lw-letters").FullName;
        try
        {
            string font = Path.Combine(root, "data", "gui", "fonts", "Exo2-Medium.ttf");
            Directory.CreateDirectory(Path.GetDirectoryName(font)!);
            File.WriteAllText(font, "");
            object host = Activator.CreateInstance(typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.UiHost", throwOnError: true)!, nonPublic: true)!;
            var ctor = typeof(UiRegistration).GetConstructors(Any).Single();
            using var registration = (UiRegistration)ctor.Invoke([host, "letters.test",
                .. ctor.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
            var said = new List<string>();
            MissingLetters.Register(registration, said.Add, root);
            Assert.Empty(said);
            Assert.Contains(font, (string[])fallbacks!.GetProperty("Paths", Any)!.GetValue(null)!);

            MissingLetters.Register(registration, said.Add, Path.Combine(root, "elsewhere"));   // no such font: nothing said, nothing broken
            Assert.Empty(said);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void A_message_is_posted_in_the_players_language() => Russian(() =>
    {
        using var world = W.World();
        world.PostShown("Hollin has joined your squad.");
        Assert.Contains("Hollin теперь в вашем отряде.", world.TakeMessages());
    });
}
