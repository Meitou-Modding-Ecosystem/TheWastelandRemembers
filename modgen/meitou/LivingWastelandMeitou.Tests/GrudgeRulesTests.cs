using System.Text.Json;
using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>The gangs that remember a first beating, kept in step with the talk that asks about it (x_grudges.json).</summary>
public sealed class GrudgeRulesTests
{
    static string Content => Path.Combine(AppContext.BaseDirectory.Split("meitou")[0], "content");

    [Fact]
    public void Every_grudge_the_talk_asks_about_is_one_the_code_can_set()
    {
        string path = Path.Combine(Content, "x_grudges.json");
        if (!File.Exists(path)) return;
        using var pack = JsonDocument.Parse(File.ReadAllText(path));
        var asked = pack.RootElement.GetProperty("variables").EnumerateArray().Select(v => v.GetProperty("name").GetString()!).ToHashSet();
        string[] gangs = ["Shek Kingdom", "Dust Bandits", "Reavers", "Red Sabres", "Starving Bandits", "Band of Bones", "Grass Pirates", "Slave Hunters", "Slave Traders",
            "Holy Nation Outlaws", "Cannibals", "Hounds", "Blackshifters", "Twinblades"];
        Assert.Equal(asked.Order(), gangs.Select(g => GrudgeRules.Key(g)!).Distinct().Order());
        Assert.Null(GrudgeRules.Key("Tech Hunters"));
        Assert.Null(GrudgeRules.Key(null));
    }

    // A dialogue whose only line has no words still draws its speech bubble, empty (jaxperzxcy's log: twice over Starving Bandits)
    [Fact]
    public void Nobody_opens_an_empty_speech_bubble()
    {
        if (!Directory.Exists(Content)) return;
        foreach (string path in Directory.GetFiles(Content, "*.json").Where(p => !Path.GetFileName(p).StartsWith('_')))
        {
            using var pack = JsonDocument.Parse(File.ReadAllText(path));
            if (pack.RootElement.ValueKind != JsonValueKind.Object || !pack.RootElement.TryGetProperty("dialogues", out var all)) continue;
            foreach (var d in all.EnumerateArray().Where(d => d.GetProperty("event").GetString() != "EV_PLAYER_TALK_TO_ME"))
                Assert.False(d.GetProperty("lines").EnumerateArray().Any(l => l.TryGetProperty("silent", out var s) && s.GetBoolean()), Path.GetFileName(path) + " " + d.GetProperty("id"));
        }
    }
}
