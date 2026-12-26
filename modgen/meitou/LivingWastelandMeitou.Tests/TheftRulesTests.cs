using LivingWasteland.MeitouMod;
using Xunit;

public class TheftRulesTests
{
    [Fact]
    public void Only_other_factions_goods_count()
    {
        Assert.True(TheftRules.Counts(ownerFaction: 3, playerFaction: 0));
        Assert.False(TheftRules.Counts(ownerFaction: 0, playerFaction: 0));   // the squad's own
        Assert.False(TheftRules.Counts(ownerFaction: -1, playerFaction: 0));  // nobody's
    }

    [Fact]
    public void Heat_grows_with_value_is_capped_and_halved_when_seen()
    {
        Assert.Equal(0, TheftRules.Heat(99, seen: false));
        Assert.Equal(1, TheftRules.Heat(100, seen: false), 3);
        Assert.InRange(TheftRules.Heat(1000, seen: false), 3.4, 3.5);
        Assert.InRange(TheftRules.Heat(5000, seen: false), 5.6, 5.7);
        Assert.Equal(TheftRules.MaxHeat, TheftRules.Heat(10_000_000, seen: false));
        Assert.Equal(TheftRules.Heat(5000, seen: false) / 2, TheftRules.Heat(5000, seen: true), 6);
    }

    [Fact]
    public void Goods_taken_together_from_a_town_are_missed_together_half_a_day_later()
    {
        var p = TheftRules.Add(null, "Squin", "Shek Kingdom", "Katana", 1, 3000, 10);
        p = TheftRules.Add(p, "Squin", "Shek Kingdom", "Bread", 4, 200, 11);
        Assert.Equal("Katana, 4 Bread", p.Items);
        Assert.Equal(3200, p.Value);
        Assert.False(TheftRules.Missed(p, 21.9, out _));
        Assert.True(TheftRules.Missed(p, 22, out _));
        Assert.False(TheftRules.Missed(p, 5, out bool drop));               // an earlier save: dropped
        Assert.True(drop);
        Assert.Equal("Squin is missing Katana, 4 Bread and wants to know who took it.", TheftRules.Line(p));
        Assert.Equal("Squin is missing Sake, Katana, 4 Bread and wants to know who took it.", TheftRules.Joined(TheftRules.Line(p)!, "Squin",
            ["Squin is missing Sake, Katana and wants to know who took it.", "Stack is missing Grog and wants to know who took it."]));
        Assert.Equal("Squin is missing c, d, e, f, g, h, Katana, 4 Bread and wants to know who took it.", TheftRules.Joined(TheftRules.Line(p)!, "Squin",
            ["Squin is missing a, b, c, d, e, f, g, h and wants to know who took it."]));
        Assert.Null(TheftRules.Line(p with { Value = 500 }));
    }

    [Fact]
    public void A_town_minds_its_own_peoples_goods_as_theft_and_other_bodies_as_scavenging()
    {
        const int player = 0, town = 1, reavers = 2;
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(town, player, town, fromBody: false));      // its chests and people
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(town, player, town, fromBody: true));       // its dead too
        Assert.Equal(TakeKind.Scavenging, TheftRules.Kind(reavers, player, town, fromBody: true));  // a dead Reaver or an animal at its gates
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(reavers, player, town, fromBody: false));   // another faction's shop in town: as before
        Assert.Equal(TakeKind.Scavenging, TheftRules.Kind(reavers, player, -1, fromBody: true));
        Assert.Equal(TakeKind.None, TheftRules.Kind(player, player, town, fromBody: true));
        Assert.Equal(TakeKind.None, TheftRules.Kind(-1, player, town, fromBody: true));
        Assert.Equal(TakeKind.None, TheftRules.Kind(reavers, player, town, fromBody: true, wantedHere: true));   // a wanted body: the hunter's due
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(town, player, town, fromBody: true, wantedHere: true));     // the town's own dead stay theft
        Assert.Equal(TakeKind.None, TheftRules.Kind(reavers, player, town, fromBody: false, wantedHere: true));  // awake in a cage too (#2188)
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(reavers, player, town, fromBody: false, wantedHere: false)); // not wanted: theft, as before
    }

    [Fact]
    public void Scavenging_adds_half_the_heat_and_never_takes_a_town_to_wanted()
    {
        Assert.Equal(TheftRules.Heat(3000, seen: false) / 2, TheftRules.ScavengeHeat(3000, 0), 6);
        Assert.Equal(0.5, TheftRules.ScavengeHeat(3000, 13), 6);
        Assert.Equal(0, TheftRules.ScavengeHeat(3000, 20));
        Assert.Equal(0, TheftRules.ScavengeHeat(50, 0));                                         // cheap goods: nothing
        Assert.True(TheftRules.ScavengeCeiling < 14);                                            // "wanted" starts at 14 (HeatMap.Tier)
        Assert.Equal("noticed", HeatMap.Tier(TheftRules.ScavengeCeiling));
    }

    [Fact]
    public void A_body_the_towns_own_people_put_down_is_free_to_strip()
    {
        const int player = 0, town = 5, raiders = 9;
        Assert.Equal(TakeKind.None, TheftRules.Kind(raiders, player, town, fromBody: true, townsOwnKill: true));
        Assert.Equal(TakeKind.Scavenging, TheftRules.Kind(raiders, player, town, fromBody: true));             // someone else's kill
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(town, player, town, fromBody: true, townsOwnKill: true)); // the town's own dead
        Assert.Equal(TakeKind.Theft, TheftRules.Kind(raiders, player, town, fromBody: false, townsOwnKill: true)); // not a body
    }
}
