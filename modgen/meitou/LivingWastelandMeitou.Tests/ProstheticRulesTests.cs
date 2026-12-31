using LivingWasteland.MeitouMod;
using Xunit;
using static LivingWasteland.MeitouMod.ProstheticRules;

// A returning rival's replacement limbs follow what their people can afford: starving bandits get a shoddy Economy Leg and keep a lost arm
// lost; the middling a standard leg and arm; Tech Hunters and the like a high-grade Skeleton leg and arm.
public class ProstheticRulesTests
{
    [Theory]
    [InlineData("Starving Bandits", Tier.Poor)]
    [InlineData("Hungry Bandits", Tier.Poor)]
    [InlineData("Dust Bandits", Tier.Poor)]
    [InlineData("Some Mod's Faction", Tier.Poor)]
    [InlineData(null, Tier.Poor)]
    [InlineData("Shek Kingdom", Tier.Middle)]
    [InlineData("united cities", Tier.Middle)]
    [InlineData("Tech Hunters", Tier.Wealthy)]
    [InlineData("Traders Guild", Tier.Wealthy)]
    public void A_faction_is_poor_middling_or_wealthy(string? faction, Tier tier) => Assert.Equal(tier, Of(faction));

    [Fact]
    public void The_poor_get_a_shoddy_economy_leg_and_no_arm()
    {
        Assert.Equal(("96136-Newwworld.mod", 20), Limb(Tier.Poor, 2));
        Assert.Equal(("96135-Newwworld.mod", 20), Limb(Tier.Poor, 3));
        Assert.Null(Limb(Tier.Poor, 0));
        Assert.Null(Limb(Tier.Poor, 1));
    }

    // Jame asked (Discord, 2026-12-30) whether the Holy Nation's come back with robot limbs. They did; they attack people who wear them
    [Theory]
    [InlineData("The Holy Nation", false)]
    [InlineData("Inquisition", false)]
    [InlineData("Holy Nation Outlaws", true)]
    [InlineData("Shek Kingdom", true)]
    public void The_Holy_Nation_wear_no_iron(string faction, bool wears)
    {
        for (int slot = 0; slot < 4; slot++) Assert.Equal(wears, Limb(Of(faction), slot, faction) is not null);
    }

    [Theory]
    [InlineData(Tier.Poor, false)]
    [InlineData(Tier.Middle, false)]
    [InlineData(Tier.Wealthy, true)]
    public void Only_the_wealthy_replace_the_same_limb_twice(Tier tier, bool again)
    {
        Assert.Equal(again, Limb(tier, 2, null, 1 << 2) is not null);
        Assert.NotNull(Limb(tier, 3, null, 1 << 2));                       // the other leg
    }

    [Theory]
    [InlineData(Able.Fights)]
    [InlineData(Able.Fights, 0)]
    [InlineData(Able.Fights, 1)]
    [InlineData(Able.NoArms, 0, 1)]
    [InlineData(Able.NoLegs, 2)]
    [InlineData(Able.NoLegs, 0, 1, 3)]
    public void What_stays_lost_decides_what_they_can_do(Able able, params int[] missing) => Assert.Equal(able, AbleWith(missing));

    [Theory]
    [InlineData(0, 5, 99, true)]                                            // the stubborn, always
    [InlineData(7, 5, 99, true)]
    [InlineData(0, 50, 59, true)]
    [InlineData(0, 50, 60, false)]
    [InlineData(1, 50, 0, false)]                                           // once is all their friends will do
    public void Friends_are_sent_once_or_by_the_stubborn(int beaten, int nature, int roll, bool sent) => Assert.Equal(sent, SendsFriends(beaten, nature, roll));

    [Theory]
    [InlineData(20, 1, 0.66, 95, 30.3)]                                     // 66% of it counts: what's left is what it was
    [InlineData(80, 1, 0.66, 95, 95)]
    [InlineData(20, 0.66, 0.66, 95, 20)]                                    // made up for already
    [InlineData(20, 0.66, 1, 95, 20)]                                       // an arm again: kept
    [InlineData(90, 1, 0.26, 80, 90)]                                       // never lowered to the most
    public void A_skill_is_made_up_for_once(float stat, float before, float now, float most, float expected) => Assert.Equal(expected, MadeUp(stat, before, now, most), 1);

    [Theory]
    [InlineData(550, 1200, true)]                                           // the crew is there and the rival isn't
    [InlineData(550, 650, false)]
    [InlineData(100, 1200, false)]                                          // on top of them
    [InlineData(900, 2000, false)]                                          // nobody near enough to charge
    public void Nobody_charges_before_the_one_whose_hunt_it_is(float nearest, float lead, bool early) => Assert.Equal(early, PaceRules.TooEarly(nearest, lead));

    [Fact]
    public void Those_ahead_wait_and_those_behind_come_on()
    {
        Assert.True(PaceRules.Waits(1000, 1100));
        Assert.False(PaceRules.Waits(1050, 1100));
        Assert.False(PaceRules.Waits(1500, 1100));
    }

    [Fact]
    public void The_middling_get_standard_economy_limbs_arms_included()
    {
        Assert.Equal(("96136-Newwworld.mod", 40), Limb(Tier.Middle, 2));
        Assert.Equal(("96134-Newwworld.mod", 40), Limb(Tier.Middle, 0));
        Assert.Equal(("96137-Newwworld.mod", 40), Limb(Tier.Middle, 1));
    }

    [Fact]
    public void The_wealthy_get_high_grade_skeleton_limbs()
    {
        Assert.Equal(("95872-rebirth.mod", 60), Limb(Tier.Wealthy, 2));
        Assert.Equal(("96022-rebirth.mod", 60), Limb(Tier.Wealthy, 3));
        Assert.Equal(("95747-Newwworld.mod", 60), Limb(Tier.Wealthy, 0));
        Assert.Null(Limb(Tier.Wealthy, 4));
    }

    [Fact]
    public void The_road_says_what_they_came_back_on()
    {
        Assert.Equal(", on a shoddy iron leg", Arrival(Tier.Poor, true, false));
        Assert.Equal(", on a new iron leg and with a new iron arm", Arrival(Tier.Middle, true, true));
        Assert.Equal(", with a fine skeleton arm", Arrival(Tier.Wealthy, false, true));
        Assert.Equal("", Arrival(Tier.Wealthy, false, false));
    }
}

// What a rival says about the limbs they came back with: a wealthy one in their own faction's voice, and a replaced arm is never denied.
public class RivalLimbLinesTests
{
    [Fact]
    public void A_wealthy_rival_with_a_new_limb_talks_about_it_in_their_factions_voice()
    {
        var tech = Enumerable.Range(0, 2).Select(k => BarkLines.Rival("lost a leg to your squad", 0, 0, k, "Tech Hunters", Tier.Wealthy, legFitted: true)).ToList();
        Assert.All(tech, l => Assert.Contains(l, new[] { "World's End fitted me with ancient work. It hits harder than the leg you took.",
            "Skeleton make, dug out of a ruin. Better than the one you cost me." }));
        Assert.StartsWith("Sold three", BarkLines.Rival("lost an arm to your squad", 0, 0, 0, "Slave Traders", Tier.Wealthy, armFitted: true));
        Assert.Equal("Best arm in the market. You'll fetch less.",
            BarkLines.Rival("lost an arm to your squad", 0, 0, 1, "Slave Traders", Tier.Wealthy, armFitted: true));
        Assert.Equal("Best leg in the market. You'll fetch less.",           // both fitted: the one the squad took
            BarkLines.Rival("lost a leg to your squad", 0, 0, 1, "Slave Traders", Tier.Wealthy, armFitted: true, legFitted: true));
        Assert.Equal("Best arm in the market. You'll fetch less.",
            BarkLines.Rival("lost an arm to your squad", 0, 0, 1, "Slave Traders", Tier.Wealthy, armFitted: true, legFitted: true));
        Assert.DoesNotContain("{limb}", string.Join(" ", Enumerable.Range(0, 2).SelectMany(k => new[] { "Tech Hunters", "Traders Guild", "Trade Ninjas",
            "Nobles", "Mercenary Guild", "Manhunters", "Slave Traders" }.Select(f => BarkLines.Rival("lost a leg to your squad", 0, 0, k, f, Tier.Wealthy, legFitted: true)))));
    }

    [Fact]
    public void Without_a_new_limb_or_lines_of_their_own_they_say_what_they_said_before()
    {
        string before = BarkLines.Rival("lost a leg to your squad", 0, 0, 0);
        Assert.Equal(before, BarkLines.Rival("lost a leg to your squad", 0, 0, 0, "Tech Hunters", Tier.Wealthy));            // nothing fitted yet
        Assert.Equal(before, BarkLines.Rival("lost a leg to your squad", 0, 0, 0, "Second Empire", Tier.Wealthy, legFitted: true));   // no lines
        Assert.Equal(before, BarkLines.Rival("lost a leg to your squad", 0, 0, 0, "Dust Bandits", Tier.Poor, legFitted: true));
        Assert.StartsWith("Back for another", BarkLines.Rival("lost a leg to your squad", 0, 1, 0, "Tech Hunters", Tier.Wealthy, legFitted: true));
    }

    [Fact]
    public void A_rival_whose_arm_was_replaced_never_says_they_have_one_arm()
    {
        foreach (int k in new[] { 0, 1 })
        {
            string line = BarkLines.Rival("lost an arm to your squad", 0, 0, k, "Shek Kingdom", Tier.Middle, armFitted: true);
            Assert.DoesNotContain("One arm", line);
            Assert.Contains(line, new[] { "Remember me? You took my arm. I've a new one.", "New arm. Same grudge." });
        }
        Assert.Contains(BarkLines.Rival("lost an arm to your squad", 0, 0, 1), new[] { "Remember me? You took my arm.", "One arm's enough for you lot." });
    }

    [Fact]
    public void Shouting_from_a_shoulder_no_line_comes_twice_in_a_hunt()
    {
        for (ulong who = 0; who < 100; who++)
            Assert.Equal(RivalStoryRules.ShoulderLines, Enumerable.Range(0, RivalStoryRules.ShoulderLines).Select(n => RivalStoryRules.Shoulder(who, n)).Distinct().Count());
        Assert.True(ProstheticRules.Watches(ProstheticRules.Able.Carried) && ProstheticRules.Watches(ProstheticRules.Able.NoArms));
        Assert.False(ProstheticRules.Watches(ProstheticRules.Able.NoLegs) || ProstheticRules.Watches(ProstheticRules.Able.Fights));
    }
}
