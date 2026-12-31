using System.Text.Json;
using LivingWasteland.MeitouMod;
using Xunit;

// Roadmap 2.74: a faction page that would say only how the faction stands with the squad gets one line of lore (checked against the wiki).
public class AtlasFactionLoreWorldTests
{
    [Fact]
    public void A_thin_faction_page_gets_its_line_and_a_full_one_does_not()
    {
        const string lore = "Herders who move their goats and pack beasts across the desert.";
        var thin = AtlasSystem.FactionPageLines("Nomads", -10, [], lore).ToList();
        Assert.Equal(["-- Nomads --", "With your squad: neutral (-10).", lore], thin);

        var full = AtlasSystem.FactionPageLines("Nomads", -10, ["At war with: Dust Bandits."], lore).ToList();
        Assert.DoesNotContain(lore, full);
        Assert.Equal(2, AtlasSystem.FactionPageLines("Nomads", -10, [], null).Count());
    }

    [Fact]
    public void The_shipped_atlas_carries_the_faction_lines_to_the_helper()
    {
        // the lw_codes.json shape: the helper reads it case-insensitively (LwMod)
        var table = JsonSerializer.Deserialize<AtlasTable>("""{"places": {}, "people": {}, "lines": [], "factions": {"Hounds": "The strongest gang in the Swamp."}}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal("The strongest gang in the Swamp.", table.Factions!["Hounds"]);
    }
}
