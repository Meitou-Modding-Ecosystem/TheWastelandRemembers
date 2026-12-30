using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Xunit;

// Remurr (de): Meitou's Trade order plays an eligible talk line first, so a Traders Guild caravan boss with a job offer never opened his trade
// window. The giver condition now reads the speaker's character record: someone who sells offers no work, the guards beside them still do.
public sealed class SellerGiverWorldTests
{
    [Fact]
    public void A_caravan_boss_who_sells_offers_no_work_but_his_guard_does()
    {
        var boss = W.Rec("boss-t", FcsRecordType.Character, "Caravan trader boss");
        boss.Bools["is trader"] = true;
        var guard = W.Rec("guard-t", FcsRecordType.Character, "Caravan guard");
        guard.Bools["is trader"] = false;
        var vagrant = W.Rec("vagrant-t", FcsRecordType.Character, "Starving Vagrant");
        var data = W.Data([boss, guard, vagrant]);
        using var world = W.World();
        var state = new LwState { Data = data };
        LwState.Register(world, state);
        CharacterId Spawn(FcsRecord r, float x)
        {
            var id = W.Spawn(world, r.Name, W.Bandits, Vector3.UnitX * x);
            world.Characters.Cold(id.Slot)!.RecordId = r.StringId;
            return id;
        }

        Assert.False(LwMod.MayOfferWork(world, Spawn(boss, 10)));
        Assert.True(LwMod.MayOfferWork(world, Spawn(guard, 20)));
        Assert.False(LwMod.MayOfferWork(world, Spawn(vagrant, 30)));
        var child = Spawn(guard, 40);                                    // Children of Kenshi: a child of a race of its own
        world.Characters.Cold(child.Slot)!.Race = new() { Name = "Shek Child" };
        Assert.False(LwMod.MayOfferWork(world, child));
    }
}
