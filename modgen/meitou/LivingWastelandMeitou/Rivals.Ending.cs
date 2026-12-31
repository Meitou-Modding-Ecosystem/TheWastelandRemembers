// The end of a long rivalry (roadmap 2.199 e; the user, 2026-12-28: a rival may last the whole game, and one the squad flattens four or five times
// in a row may give up). Only beatings in a row count: a win of theirs starts the count over, and one who beats the squad never retires on it.
// It's settled at the end of the fight (RivalStoryRules.GivesUp). On their feet again with the squad by, they say so under a truce and go; with
// nobody by, word gets round once they're away. An offer to join (Rivals.Recruitment.cs) comes first: turned down, they give up.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    /// <summary>A fight they came looking for is lost. One who was never put down only got away: that neither counts nor starts the count over.</summary>
    static void HadEnough(Rival r, Hurt? h)
    {
        if (r.Able != ProstheticRules.Able.Fights) { r.FriendsBeaten++; return; }        // whether they go on is settled when they'd next set out
        if (LetLive(h) == LetBe.None) return;
        r.Beaten++;
        if (r.Counting || r.Quit != Quit.No || !RivalStoryRules.GivesUp(r.Beaten, Spread(r.Name + ":nature", 0, 100), Spread(r.Name + ":enough", r.Returns, 100))) return;
        r.Quit = Quit.Due;
        LwMod.Log($"rivals: {r.Name}, put down {r.Beaten} times running, has had enough");
    }

    /// <summary>One who has had enough says so and goes, or is gone. True: this pass has seen to them.</summary>
    bool GivesUp(World world, Rival r, CharacterCold? cold)
    {
        if (r.Quit != Quit.Due || r.Phase != Phase.Recovering || !r.Told) return false;
        var table = world.Characters;
        var at = new Vector3(r.X, 0, r.Z);
        if (cold is not null && table.TryResolveNext(r.Id, out int me))
        {
            if (cold.Medical is not { Incapacitated: false } || cold.InCombat || cold.IsImprisoned || !cold.CarriedBy.IsNone || Sleep.Is(world, r.Id)) return false;
            at = table.Next[me].Position;
            CharacterId who = CharacterId.None;
            float near = Earshot;
            bool about = false;
            for (int s = 0; s < table.HighWater; s++)
            {
                if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, Animal: null }) continue;
                float d = Vector3.Distance(table.Next[s].Position, at);
                about |= d < Truces.Parted;
                if (d < near && Anniversaries.CanSpeak(world, s) is not null) (who, near) = (table.IdOf(s), d);
            }
            bool says = !who.IsNone && LwMod.Settings.Talk > 0 && Truces.Available && !Speech.Wordless(world, r.Id);
            if (says && Speech.Speaking(world, r.Id)) return false;                    // about their arm, say: one thing at a time
            if (says && Truces.Begin(world, r.Id, who, 6, $"{r.Name} has had enough"))
            {
                ulong roll = (ulong)Spread(r.Name + ":done", r.Returns, 100);
                string line = r.Able != ProstheticRules.Able.Fights ? RivalStoryRules.Finished(FactionOf(cold), roll) : RivalStoryRules.Done(roll);
                Speech.Say(world, r.Id, line);
                LwMod.Log($"rivals: {r.Name}: \"{line}\"");
                if (Known(world, r, at) is { IsNone: false } mate && LwDeeds.For(world) is { } deeds)
                    deeds.Reply = (mate, RivalStoryRules.Farewell(roll / 4), world.Tick + (long)(SquadTales.ReplySeconds / world.TickSeconds));
                End(world, r, at, said: true);
                return true;
            }
            if (about) return false;                                                    // still walking off; told once they're out of the way
        }
        End(world, r, at, said: false);
        return true;
    }

    void End(World world, Rival r, Vector3 at, bool said)
    {
        (r.X, r.Z) = (at.X, at.Z);
        BeginRecovery(r, world.GameHours);
        LetGo(world, r);
        (r.Phase, r.Quit, r.Escaping) = (Phase.Settled, Quit.Gone, true);
        LogTally.Add("rivals who gave up");
        int fights = r.Returns + r.Wins + (r.Exile || r.Guide ? 0 : 1), days = Math.Max(1, GameDay.FromHours(world.GameHours) - GameDay.FromHours(r.Made) + 1);
        Tell(world, said ? $"{r.Name} has had enough, and won't be back." : $"Word on the road: {r.Name} has had enough of your squad, and won't be back.",
            r.Able != ProstheticRules.Able.Fights ? $"{r.Name} fought the squad {fights} {(fights == 1 ? "time" : "times")} over {days} {(days == 1 ? "day" : "days")}, lost too much of themselves to go on, and gave up."
                : $"{r.Name} fought the squad {fights} times over {days} days, was put down {r.Beaten} times running, and gave up.", 75, at, road: !said);
        if (LwDeeds.For(world) is { } deeds && r.Faced.Find(m => deeds.Record.Members.ContainsKey(m) && !deeds.Record.FallenMembers.Any(f => f.Name == m)) is { } who)
            deeds.Record.AddTale(new(false, who, world.GameHours, 0, [r.Name]) { Rival = true });
        wordsDirty = true;
    }

    /// <summary>The nearest of the squad who has fought them, within earshot.</summary>
    static CharacterId Known(World world, Rival r, Vector3 at)
    {
        var table = world.Characters;
        CharacterId best = CharacterId.None;
        float near = Earshot;
        if (LwDeeds.For(world) is { } deeds)
            for (int s = 0; s < table.HighWater; s++)
                if (Anniversaries.CanSpeak(world, s) is { } mate && table.IdOf(s) is var id && Vector3.Distance(table.Next[s].Position, at) is var d && d < near
                    && r.Faced.Contains(deeds.Who(world, id, mate)) && !Speech.Wordless(world, id)) (best, near) = (id, d);
        return best;
    }

    /// <summary>Struck after giving up: they hunt again, for good.</summary>
    static void TakeBack(World world, Rival r)
    {
        (r.Quit, r.Beaten) = (Quit.Never, 0);
        if (LwDeeds.For(world) is { } deeds)
            foreach (var tale in deeds.Record.Tales.Where(t => t.Rival && t.Others.Contains(r.Name)).ToList()) deeds.Record.DropTale(tale);
    }
}
