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
        public bool Animal { get; set; }
    }

    static bool Asked(Snap s)
    {
        var p = Expression.Parameter(typeof(Snap), "s");
        return Expression.Lambda<Func<Snap, bool>>(NightlyHooks.CanBeAsked(typeof(Snap), p), p).Compile()(s);
    }

    static BodyStatus Body(bool unconscious = false, bool dead = false) => new(100, 100, 300, unconscious, dead);

    [SkippableFact]
    public void Only_someone_awake_free_and_up_is_asked_for_news()
    {
        if (typeof(BodyStatus).GetProperty("PlayingDead") is null) throw new SkipException("older Meitou: nothing more to read");
        Assert.True(Asked(new Snap { Body = Body() }));
        Assert.False(Asked(new Snap { Body = null }));                         // an animal: no body
        Assert.False(Asked(new Snap { Body = Body(unconscious: true) }));      // knocked out
        Assert.False(Asked(new Snap { Body = Body(dead: true) }));
        Assert.False(Asked(new Snap { Body = Body(), CarriedBy = new CharacterId(3, 1) }));
        Assert.False(Asked(new Snap { Body = Body(), InBed = true }));
    }

    [Fact]
    public void An_animal_with_a_body_is_not_asked()
    {
        // Newer Meitou fills Body for animals; the owner's play test (2026-12-20) was offered "Ask for news" on a bull, a goat and a pack beast.
        Assert.False(Asked(new Snap { Body = Body(), Animal = true }));
        Assert.True(Asked(new Snap { Body = Body(), Animal = false }));
    }

    [SkippableFact]
    public void Meitous_own_snapshot_of_an_animal_with_a_body_is_not_asked()
    {
        // The reader runs on Meitou's real CharacterSnapshot, with a body filled in for both, as newer Meitou does for animals.
        var snap = typeof(CharacterSnapshot);
        if (snap.GetProperty("Animal") is null) throw new SkipException("older Meitou: animals have no body there (the test above)");
        CharacterSnapshot Make(bool animal)
        {
            var s = (CharacterSnapshot)Activator.CreateInstance(snap, nonPublic: true)!;
            snap.GetProperty("Body")!.SetValue(s, Body());
            snap.GetProperty("Animal")!.SetValue(s, animal);
            return s;
        }
        var p = Expression.Parameter(snap, "s");
        var asked = (Func<CharacterSnapshot, bool>)Expression.Lambda(typeof(Func<CharacterSnapshot, bool>), NightlyHooks.CanBeAsked(snap, p), p).Compile();
        Assert.True(asked(Make(animal: false)));
        Assert.False(asked(Make(animal: true)));
    }
}
