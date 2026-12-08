using LivingWasteland.MeitouMod;
using Xunit;

public class AttackCausesTests
{
    [Theory]
    [InlineData("Orsa Quillon", "Orsa Quillon's grudge against the squad (The Wasteland Remembers)")]
    [InlineData(" Rennik Salt ", "Rennik Salt's grudge against the squad (The Wasteland Remembers)")]
    [InlineData(null, "a rival's grudge against the squad (The Wasteland Remembers)")]
    [InlineData("", "a rival's grudge against the squad (The Wasteland Remembers)")]
    public void A_rivals_attack_says_whose_grudge_it_is(string? name, string cause) => Assert.Equal(cause, AttackCauses.Rival(name));
}
