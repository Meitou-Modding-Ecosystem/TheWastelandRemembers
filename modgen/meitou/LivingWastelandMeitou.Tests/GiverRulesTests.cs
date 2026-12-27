using LivingWasteland.MeitouMod;
using Xunit;

// Seen in bv: a lone Starving Vagrant offered a 4,400-cat contract.
public class GiverRulesTests
{
    [Theory]
    [InlineData("Starving Vagrant", false)]
    [InlineData("Drifter", false)]
    [InlineData("Escaped Slave", false)]
    [InlineData("Hungry bandit", false)]
    [InlineData("Shek Warrior", true)]
    [InlineData("Holy Nation Outlaw Hunter", true)]
    [InlineData(null, true)]
    // the patch 102 census: slavers matched "Slave" inside "Slaver" and left the Slave Traders without givers
    [InlineData("Slaver Guard", true)]
    [InlineData("Slaver Caravan Boss", true)]
    [InlineData("Anti-Slaver Jonin", true)]
    [InlineData("Slavemonger", true)]
    [InlineData("Slave Master Haga", true)]
    [InlineData("Slave Trader", true)]
    [InlineData("Slave Market Master", true)]
    [InlineData("Rebirth Slave", false)]
    [InlineData("Garret's slave", false)]
    [InlineData("Slave escapee Holy Nation", false)]
    [InlineData("Flotsam Refugee", false)]
    public void Only_people_with_standing_offer_work(string? record, bool may) => Assert.Equal(may, GiverRules.MayOffer(record));

    // Remurr (de): a Traders Guild caravan boss offered jobs on every Trade click and never opened his trade window
    [Theory]
    [InlineData("Caravan trader boss", true, false)]
    [InlineData("Shek Warrior", true, false)]
    [InlineData("Caravan guard", false, true)]
    [InlineData("Starving Vagrant", false, false)]
    public void Nobody_who_sells_offers_work(string record, bool sells, bool may) => Assert.Equal(may, GiverRules.MayOffer(record, sells));

    // Jame (2026-12-23): everyone in a squad had a job for you
    [Fact]
    public void One_person_makes_every_offer_a_squad_shares()
    {
        var givers = GiverRules.Share<string>([("leader", [1, 2, 3]), ("guard", [1, 2, 3]), ("other guard", [1, 2, 3])]);
        Assert.Equal(["leader", "leader", "leader"], new[] { givers[1], givers[2], givers[3] });
    }

    [Fact]
    public void Whoever_carries_the_most_makes_them_and_only_what_they_lack_goes_to_another()
    {
        var givers = GiverRules.Share<string>([("leader", [1]), ("guard", [1, 2, 3]), ("shek", [2, 4])]);
        Assert.Equal(["guard", "guard", "guard", "shek"], new[] { givers[1], givers[2], givers[3], givers[4] });
        Assert.Empty(GiverRules.Share<string>([]));
        Assert.Empty(GiverRules.Share<string>([("trader", [])]));
    }
}
