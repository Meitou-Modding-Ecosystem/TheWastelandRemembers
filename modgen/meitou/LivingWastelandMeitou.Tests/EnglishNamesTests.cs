using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>Meitou #3465 (2026-12-23), a Spanish game: the records are renamed, and our rules know them by their English names.</summary>
public class EnglishNamesTests
{
    static EnglishNamesTests()
    {
        EnglishNames.LearnFactions([("Bandidos de la Polvareda", "Dust Bandits"), ("Neblinos", "Fogmen"), ("Caníbales", "Cannibals"),
            ("Reino Shek", "Shek Kingdom"), ("La Nación Sagrada", "The Holy Nation"), ("Cazadores de Tecnología", "Tech Hunters"),
            ("Enjambre del Sur", "Southern Hive"), ("VidaSalvaje", "Wildlife"), ("Desolladores", "Skin Bandits")]);
        EnglishNames.LearnTowns([("El Centro", "The Hub")]);
        EnglishNames.LearnRaces([("Obrero Enjambre", "Hive Worker Drone")]);
        EnglishNames.LearnPeople([("Señor Sagrado Fénix", "Holy Lord Phoenix")]);
    }

    [Fact]
    public void The_rules_know_a_people_by_its_translated_name()
    {
        Assert.False(WorldKinds.CanShareNews("Neblinos"));
        Assert.False(WorldKinds.CanShareNews("Caníbales"));
        Assert.False(WorldKinds.KeepsLaw("Enjambre del Sur"));
        Assert.True(WorldKinds.KeepsLaw("Reino Shek"));
        Assert.False(WorldKinds.HoldsGrudges("Neblinos", null, null, "unknown"));
        Assert.False(WorldKinds.HoldsGrudges("Enjambre del Sur", null, "Obrero Enjambre", "unknown"));
        Assert.True(WorldKinds.OfTheKingdom("Reino Shek", null));
        Assert.True(WorldKinds.ComesForYou("Bandidos de la Polvareda", 0));
        Assert.True(WorldKinds.CallsAgainClose("Desolladores"));
        Assert.Equal(300, WorldKinds.LookoutRange("Neblinos"));
        Assert.Equal(ProstheticRules.Tier.Wealthy, ProstheticRules.Of("Cazadores de Tecnología"));
        Assert.False(PlaceWords.NamesPeople("VidaSalvaje"));
        Assert.Equal("the squad: The Hub", "the squad: " + TownNames.English("El Centro (override) takeover"));
    }

    [Fact]
    public void Their_own_words_are_said_in_a_translated_game_too()
    {
        for (ulong roll = 0; roll < 8; roll++)
        {
            Assert.Equal(CaptiveTalk.Line(null, "Shek Kingdom", roll), CaptiveTalk.Line(null, "Reino Shek", roll));
            Assert.Equal(TownRemarkRules.Released("The Holy Nation", false, 9000, 1, roll), TownRemarkRules.Released("La Nación Sagrada", false, 9000, 1, roll));
            Assert.Equal(TownRemarkRules.BountyPaid("The Holy Nation", "Quill", false, 900, roll), TownRemarkRules.BountyPaid("La Nación Sagrada", "Quill", false, 900, roll));
        }
    }

    [Fact]
    public void Kills_kept_under_the_translated_name_earn_the_title_and_still_show_it()
    {
        var record = new SquadRecord([
            new TitleRule("eater", "the Eater-Killer", "member", "kills", "Cannibals", null, 2, false),
            new TitleRule("narko", "Narko", "member", "named", null, ["Holy Lord Phoenix"], 1, false)]);
        record.Kill("Leaf", "Caníbales", false, null);
        Assert.DoesNotContain("eater", record.Member("Leaf").Titles);
        record.Kill("Leaf", "Caníbales", false, null);
        Assert.Contains("eater", record.Member("Leaf").Titles);
        Assert.Equal(2, record.Member("Leaf").KillsBy["Caníbales"]);
        record.Kill("Leaf", "La Nación Sagrada", true, "Señor Sagrado Fénix");
        Assert.Contains("narko", record.Member("Leaf").Titles);
        Assert.True(record.KilledNamed("Holy Lord Phoenix"));
    }

    [Fact]
    public void A_name_nobody_translated_stays_and_a_real_english_name_is_never_taken_for_another()
    {
        Assert.Equal("Reavers", EnglishNames.Faction("Reavers"));
        Assert.Null(EnglishNames.Faction(null));
        var known = EnglishNames.With([], [("Hounds", "Hounds"), ("Hounds", "Dogs"), ("Perros", "Dogs"), ("Perros", "Wild Dogs"), ("", "Nothing")]);
        Assert.Equal(["Perros"], known.Keys);
        Assert.Equal("Dogs", known["Perros"]);
        Assert.Same(known, EnglishNames.With(known, [("Hounds", "Hounds")]));
    }

    [Fact]
    public void A_text_in_the_players_language_names_the_english_towns_and_people()
    {
        EnglishNames.LearnTowns([("Aguja de Prueba", "Testneedle"), ("Pueblo Ajeno", "Elsewhere")]);
        EnglishNames.LearnPeople([("Orsa la Probadora", "Orsa Tester")]);
        string text = "Orsa la Probadora has a camp near Aguja de Prueba, not Pueblo Ajeno, nor Admagtest.";
        Assert.Equal(["Admagtest", "Testneedle"], EnglishNames.TownsIn(text, ["Testneedle", "Admagtest", "Nowhere"]).Order());
        Assert.Equal(["Orsa Tester"], EnglishNames.PeopleIn(text, ["Orsa Tester", "Pyke Tester"]));
        Assert.Equal(["Testneedle"], EnglishNames.TownsIn("Testneedle, or Aguja de Prueba.", ["Testneedle"]));
    }
}
