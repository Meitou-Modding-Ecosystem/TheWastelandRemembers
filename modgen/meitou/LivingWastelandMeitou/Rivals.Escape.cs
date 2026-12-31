// A rival who lost a fight gets away (NopeGuy072 on Discord, 2026-12-14: "got away again" was said while the rival lay where they fell, and
// most were finished off there by wildlife or whoever passed, so none lived to become a nemesis). After the fight:
// - while they lie down, a blow or a feeding beast can't finish them (Shield); a blow from the squad lifts that: the squad may finish
//   them, and then it is the squad's kill;
// - once they're up, they walk off from the squad; once their party is off screen, it is moved to a town or camp of their own faction
//   (else well away from the squad), where nobody of the squad can see either end;
// - "got away again" is told then, not while they still lie there.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    const float WalkOffRadius = 1500;
    const double Mercy = 1;                         // game hours without a blow: the squad isn't finishing them after all

    /// <summary>A blow from the squad at a rival getting away, or at a hunting rival: no more shield.</summary>
    void Struck(World world, CharacterId victim)
    {
        if (victim.IsNone) return;
        foreach (var r in rivals)
        {
            if (r.Id != victim) continue;
            if (r.Phase is Phase.Hunting or Phase.Settled && IsRival(world, r, r.Id)) PeaceBroken(world, r);
            if (r.Phase == Phase.Recovering && r.Let == LetBe.Bandaged) r.Let = LetBe.Left;      // patched up, then hit again: so much for that
            bool hunting = r.Phase == Phase.Hunting;
            if (!r.Escaping && !hunting || r.Away || r.Id != victim || !IsRival(world, r, r.Id)) continue;
            r.ExposedAt = world.GameHours;
            if (r.Exposed) continue;
            r.Exposed = true;
            LwMod.Log(hunting ? $"rivals: the squad struck {r.Name}: no road shield; a death now is the squad's"
                : $"rivals: the squad struck {r.Name} while they lay there: no shield; a death now is the squad's");
        }
    }

    /// <summary>The squad bandaged them and then turned them in, or put them in a cage: nothing to be grateful for.</summary>
    internal void HandedOver(World world, CharacterId who, string how)
    {
        if (who.IsNone) return;
        foreach (var r in rivals)
        {
            if (r.Id != who || r.Phase is not (Phase.Recovering or Phase.Hunting) || !IsRival(world, r, r.Id)) continue;
            if (r.Let != LetBe.None) LwMod.Log($"rivals: {r.Name} has nothing to thank the squad for ({how})");
            r.Let = LetBe.None;
            if (r.Mind is Mind.Grateful or Mind.Torn) ChangeMind(r, how);
        }
    }

    /// <summary>One who is done with the squad, or one of their people, struck it: their band went its own way and is as hostile as its faction. Hitting
    /// back breaks no peace (from a review of the code: "Square, I said. My mistake." from somebody who had started it).</summary>
    void TurnedOnUs(World world, CharacterCold attacker)
    {
        foreach (var r in rivals)
            if (r.Phase == Phase.Settled && !r.Turned && !Truces.Holds(world, attacker.SquadId) && world.Characters.TryResolveNext(r.Id, out int s) &&
                world.Characters.Cold(s) is { } them && them.SquadId == attacker.SquadId && IsRival(world, r, r.Id))
            {
                r.Turned = true;
                LwMod.Log($"rivals: {r.Name}'s people turned on the squad again; that's no peace it broke");
            }
    }

    /// <summary>Keeps every part above where a blow, a wound or a bite would destroy it (RivalRules.ShieldFloor).</summary>
    static void Shield(MedicalState med)
    {
        foreach (var p in med.Parts)
        {
            if (p.Limb == LimbState.Stump) continue;
            float floor = RivalRules.ShieldFloor(p.Stun, p.MaxHp);
            if (p.Flesh < floor) p.Flesh = floor;
        }
    }

    void GetAway(World world, Rival r, CharacterCold? cold, Platoon? platoon, List<(float X, float Z)> players)
    {
        if (r.Exposed)
        {
            if (world.GameHours - r.ExposedAt is >= 0 and < Mercy) return;            // the squad is finishing them: let it
            r.Exposed = false;                      // struck once and let be: they get away like any other (SWEEP.md)
            LwMod.Log($"rivals: the squad left {r.Name} alive: getting away after all");
        }
        if (platoon is null && r.LastWon) WalksOffAlone(world, r, cold, players, PeaceOff);
        if (platoon is not { Dead: false }) return;
        if (platoon.State == PlatoonState.Unloaded)
        {
            var from = (platoon.Position.X, platoon.Position.Y);
            if (!CampRules.MayMove(from, from, players)) return;
            var (to, home) = Refuge(world, from, cold?.Faction ?? platoon.Faction, players);
            if (to is not { } spot) return;
            platoon.Position = new Vector2(spot.X, spot.Z);
            platoon.Point = null;
            r.Away = true;
            (r.X, r.Z) = (spot.X, spot.Z);
            LwMod.Log(FormattableString.Invariant($"rivals: {r.Name} got away to {home ?? "open ground"} ({Vector2.Distance(new Vector2(from.X, from.Item2), new Vector2(spot.X, spot.Z)):0} away)"));
            TellHeld(world, r);
            return;
        }
        if (cold is null || platoon.State != PlatoonState.Loaded) return;
        if (Held(world, r) is { } by && !cold.IsImprisoned)
        {
            CarriedAway(world, r, by, players);
            return;
        }
        if (cold.Medical is { Incapacitated: true } || cold.InCombat || cold.IsImprisoned || !cold.CarriedBy.IsNone) return;
        // up again with the squad about: they walk off (and the news goes out now; the move waits till they're off screen)
        var me = world.Characters.TryResolveNext(r.Id, out int s) ? world.Characters.Next[s].Position : new Vector3(r.X, 0, r.Z);
        var near = Pursuit.Nearest(players, me.X, me.Z);
        Pursuit.WaitOutside(world, platoon, new Vector2(near.X, near.Z), r.LastWon ? PeaceOff : WalkOffRadius);   // a truce must be walked out of
        if (r.HeldLine is not null) LwMod.Log($"rivals: {r.Name} is up and walking off");
        TellHeld(world, r);
    }

    void TellHeld(World world, Rival r)
    {
        if (r.HeldLine is not { } line) return;
        Tell(world, line, r.HeldHistory, 55, new Vector3(r.X, 0, r.Z));
        r.HeldLine = r.HeldHistory = null;
    }

    /// <summary>Where a rival who got away goes: the nearest town or camp of their own faction within reach, else a spot well away from
    /// the squad; either way nowhere the squad can see.</summary>
    ((float X, float Z)? Spot, string? Home) Refuge(World world, (float X, float Z) from, int faction, List<(float X, float Z)> players)
    {
        if (data is not null && faction >= 0)
        {
            int best = -1;
            float bestD = RivalRules.HomeReach * RivalRules.HomeReach;
            for (int i = 0; i < data.Sites.Count && i < data.SiteFactions.Count; i++)
            {
                if (data.SiteFactions[i] != faction) continue;
                var at = data.Sites[i].Position;
                float dd = (at.X - from.X) * (at.X - from.X) + (at.Z - from.Z) * (at.Z - from.Z);
                if (dd < bestD && CampRules.MayMove(from, (at.X, at.Z), players)) { bestD = dd; best = i; }
            }
            if (best >= 0) return ((data.Sites[best].Position.X, data.Sites[best].Position.Z), data.Sites[best].Town.Name);
        }
        var near = Pursuit.Nearest(players, from.X, from.Z);
        var away = new Vector2(from.X - near.X, from.Z - near.Z);
        away = away.LengthSquared() > 1 ? Vector2.Normalize(away) : Vector2.UnitX;
        ReadOnlySpan<float> turns = [0, 0.5f, -0.5f, 1f, -1f];
        foreach (float turn in turns)
        {
            var dir = Vector2.Transform(away, Matrix3x2.CreateRotation(turn));
            var to = new Vector2(from.X, from.Z) + dir * RivalRules.EscapeDistance;
            if (Pursuit.Walkable(world, to.X, to.Y) && CampRules.MayMove(from, (to.X, to.Y), players)) return ((to.X, to.Y), null);
        }
        return (null, null);
    }
}
