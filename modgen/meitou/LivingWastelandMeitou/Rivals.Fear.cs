// What Flesh and Fear is told of our rivals and tells us of them (FearLink.cs).
using System.Globalization;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    internal static readonly TitleRule FearTitle = new("lw_unshaken", "the Unshaken", "member", "fears_beaten", null, null, 1);

    /// <summary>A rival's name for that mod, and a key that stays the same through saves (a slot alone is used again by the next rival).</summary>
    internal (string Key, string Name)? FoeOf(World world, CharacterId id)
    {
        if (id.IsNone || !LwMod.Settings.Rivals) return null;
        foreach (var r in rivals)
            if (r.Id == id && IsRival(world, r, id)) return (FormattableString.Invariant($"{r.Slot}-{r.Made:0.###}"), r.Name);
        return null;
    }

    bool felledBefore;                       // what is in felled is from a fight that is over

    void Felled(in CombatHit hit, CharacterCold victim)
    {
        if (hit.VictimWasIncapacitated || victim.Medical is not { Incapacitated: true }) return;
        if (felledBefore) { felled.Clear(); felledBefore = false; }
        if (!felled.TryGetValue(hit.Attacker, out var down)) felled[hit.Attacker] = down = [];
        down.Add(hit.Victim.Slot);
    }

    /// <summary>In the fight that made them a rival they were nobody yet: whom they beat down in it learns to fear them by name.</summary>
    void TellOfTheFelled(World world, Rival r)
    {
        if (!felled.TryGetValue(r.Id, out var down)) return;
        foreach (int s in down)
            if (world.Characters.Next[s].Alive && world.Characters.Cold(s) is { IsPlayer: true, Medical.Dead: false }) FearLink.RememberDefeat(world, world.Characters.IdOf(s), r.Id);
    }

    /// <summary>One of the squad beat down somebody they feared. Only a rival is worth a line in History: the rest that mod says itself.</summary>
    internal void FearOvercome(World world, CharacterId who, string about)
    {
        if (!LwMod.Settings.Rivals || rivals.Find(r => r.Name == about && r.Phase != Phase.Recruited) is not { } r || LwDeeds.For(world) is not { } deeds ||
            !world.Characters.TryResolveNext(who, out int s) || world.Characters.Cold(s) is not { IsPlayer: true, Animal: null } cold || OtherModsPeople.Runs(world, cold)) return;
        deeds.Record.Note($"{deeds.Record.Display(deeds.Who(cold))} beat {r.Name} and isn't afraid of them anymore.");
        deeds.Pending.AddRange(deeds.Record.BeatAFear(deeds.Who(cold)));
        LwMod.Log($"rivals: {cold.Name} got over the fear of {r.Name}");
    }
}
