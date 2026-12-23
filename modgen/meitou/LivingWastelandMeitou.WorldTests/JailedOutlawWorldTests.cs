using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation.Crime;
using Xunit;

// Player report #2172 (build co, 2026-12-07): Sayo of the Grey Ribbon sat in a jail cell, yet the outlaw news had her "gathering men",
// bar talk said drifters went off to join her and her lot took a cart, and her bounty grew from 9280 to 9860.
[Collection("settings")]
public sealed class JailedOutlawWorldTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_jailed_outlaw_has_no_news_and_no_growing_price(bool jailed)
    {
        var settings = LwMod.Settings;
        var before = settings.GrowingBounties;
        try
        {
            settings.GrowingBounties = true;
            var outlaw = W.Rec("named-sayo", FcsRecordType.Character, "Sayo");
            outlaw.Ints["bounty amount"] = 1000;
            var data = W.Data([outlaw], []);
            var camps = new OutlawCampsSystem([new CampCode(0, outlaw.Name, outlaw.StringId, "camp-template", [])], null, data);
            using var world = W.World(camps);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            var actor = W.Spawn(world, "Sayo", W.Bandits, Vector3.UnitX * 50);
            var cold = world.Characters.Cold(actor.Slot)!;
            cold.RecordId = outlaw.StringId;
            world.Uniques.Bind(outlaw.StringId, actor);
            cold.Bounties = new BountyLedger();
            var posted = cold.Bounties.Get(W.Bandits, "Shek Kingdom");
            posted.Amount = 1;
            if (jailed)
            {
                world.Uniques.Captured(outlaw.StringId, false);
                typeof(Meitou.Simulation.CharacterCold).GetProperty("InSomething")!.SetValue(cold, Meitou.Simulation.Locks.HeldState.Imprisoned);   // in the cage, not only called so (F2)
            }
            world.RunTicks(320);

            int doing = OutlawCampsSystem.DoingIn(world, 0);
            if (jailed)
            {
                Assert.Equal(0, doing);
                Assert.Equal(1, posted.Amount);
            }
            else
            {
                Assert.InRange(doing, 1, 4);
                Assert.True(posted.Amount >= 1000, $"bounty {posted.Amount}");
            }
        }
        finally { settings.GrowingBounties = before; }
    }
}
