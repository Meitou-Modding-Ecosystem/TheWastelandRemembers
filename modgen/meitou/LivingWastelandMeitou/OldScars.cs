// "This is where I left my arm." (content/memorials.json, mm_scar_*). The game's "entered a town" event is only for whoever leads the squad, and
// on Meitou 0.17.3 not even for them, so the one with the scar never said it unless they led (SWEEP.md F17). This asks whoever comes back.
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace LivingWasteland.MeitouMod;

public sealed class OldScars
{
    const double Rest = 1;                          // game hours: one of the squad speaks up per arrival, not all of them in a row
    readonly Dictionary<string, string> where = []; // squad member -> the town they were in at the last look ("" for the open)
    readonly Dictionary<string, double> saidAt = []; // town -> the game hour of the last such remark there
    double lastSaid = double.NegativeInfinity;

    internal void Look(World world, DialogueSystem talk)
    {
        if (LwDeeds.For(world) is not { } deeds) return;
        var table = world.Characters;
        var hot = table.Previous;
        for (int s = 0; s < hot.Length; s++)
        {
            if (!hot[s].Alive || hot[s].Dormant || table.Cold(s) is not { IsPlayer: true, Animal: null } c || OtherModsPeople.Runs(world, c)) continue;
            string who = LwDeeds.Identity(c);
            string town = deeds.TownAt(hot[s].Position).Town ?? "";
            bool known = where.TryGetValue(who, out string? before);
            where[who] = town;
            // Only on coming back: not for a wound of a minute ago, and not on the first look after loading a save made in town.
            if (!known || town == before || town.Length == 0) continue;
            if (c.InCombat || Pursuit.Captive(c) || c.Medical is { Incapacitated: true }) continue;
            if (world.GameHours - lastSaid is >= 0 and < Rest) continue;
            int scar = deeds.Record.ScarHere(deeds.Record.PeekKey(who, c.Name), town);
            if (scar == 0 || !BarTalkRules.OldScarDue(world.GameHours, saidAt.TryGetValue(town, out double said) ? said : null, scar)) continue;
            if (TalkPacer.Exempt(() => talk.FireEvent(world, table.IdOf(s), CharacterId.None, OldDebts.ThanksEvent))) saidAt[town] = lastSaid = world.GameHours;
        }
    }
}
