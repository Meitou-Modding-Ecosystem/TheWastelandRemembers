using System.Linq.Expressions;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Xunit;

// "Ask for news" is offered from the right-click menu's character snapshot. The play test of cb offered it on a garru and on a knocked-out
// Dust Bandit. NightlyHooks.CanBeAsked reads the snapshot's Body (null for an animal; Unconscious, Dead, PlayingDead), CarriedBy and InBed;
// this checks that reader against Meitou's real BodyStatus, on a stand-in snapshot with the same members.
public class AskForNewsMenuWorldTests
{
    public sealed class Snap
    {
        public BodyStatus? Body { get; set; }
        public CharacterId CarriedBy { get; set; } = CharacterId.None;
        public bool InBed { get; set; }
    }

    static bool Asked(Snap s)
    {
        var p = Expression.Parameter(typeof(Snap), "s");
        return Expression.Lambda<Func<Snap, bool>>(NightlyHooks.CanBeAsked(typeof(Snap), p), p).Compile()(s);
    }

    static BodyStatus Body(bool unconscious = false, bool dead = false) => new(100, 100, 300, unconscious, dead);

    [Fact]
    public void Only_someone_awake_free_and_up_is_asked_for_news()
    {
        if (typeof(BodyStatus).GetProperty("PlayingDead") is null) return;     // older Meitou: nothing more to read
        Assert.True(Asked(new Snap { Body = Body() }));
        Assert.False(Asked(new Snap { Body = null }));                         // an animal: no body
        Assert.False(Asked(new Snap { Body = Body(unconscious: true) }));      // knocked out
        Assert.False(Asked(new Snap { Body = Body(dead: true) }));
        Assert.False(Asked(new Snap { Body = Body(), CarriedBy = new CharacterId(3, 1) }));
        Assert.False(Asked(new Snap { Body = Body(), InBed = true }));
    }
}
