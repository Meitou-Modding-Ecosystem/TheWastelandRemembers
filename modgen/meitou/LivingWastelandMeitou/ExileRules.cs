using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingWasteland.MeitouMod;

/// <summary>Someone exiled from the player's Fiefdom town who comes back for it (Jame's idea): the choices with no engine in them.</summary>
public static class ExileRules
{
    /// <summary>In a hundred exiles, how many hold it against the squad. "Not a guarantee, but a possibility" (Jame).</summary>
    public const int GrudgeChance = 33;

    /// <summary>Game hours before they set out: three days, and up to three more.</summary>
    public const int Away = 72, AwaySpread = 72;

    /// <summary>The most men they bring. Vanilla's starving mobs run to a hundred.</summary>
    public const int Hands = 6;

    /// <summary>The most friends one who can't fight any more sends or brings.</summary>
    public const int Friends = 4;

    /// <summary>How far from the town (in map cells of 460 m) a gang is looked for, before settling for Dust Bandits.</summary>
    public const int GangReach = 12;

    /// <summary>
    /// The gangs who'd ride along for a share: bandits and ninjas who rob for a living. Not the Holy Nation's outlaws, the Reavers, the
    /// Skin Bandits, the Crab Raiders, cannibals and the like, who follow a cause, a leader or an appetite of their own.
    /// </summary>
    static readonly HashSet<string> gangs = new(StringComparer.Ordinal)
    {
        "200-gamedata.base",     // Dust Bandits
        "1305-gamedata.base",    // Starving Bandits
        "1085-gamedata.base",    // Sand ninjas
        "18007-rebirth.mod",     // Black Dragon Ninjas
        "51638-rebirth.mod",     // Swamp Ninjas
        "51652-rebirth.mod",     // Red Sabres
        "56595-Dialogue.mod",    // Band of Bones
    };

    /// <summary>Nobody is made nearer the squad than this (600 m): a character isn't drawn from there, nor yet in the world.</summary>
    public const float OutOfSight = 6000;

    /// <summary>Game hours an exile waits for the men at most.</summary>
    public const double LongestWait = 12;

    /// <summary>
    /// Where the men join: beside the exile, or as near as can be without the squad seeing them come from nowhere. Null when no spot will do.
    /// </summary>
    public static (float X, float Z)? Beside((float X, float Z) exile, IReadOnlyList<(float X, float Z)> players, Func<float, float, bool> walkable)
    {
        static float Apart((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        bool Fits(float x, float z) => players.All(p => Apart(p, (x, z)) >= OutOfSight) && walkable(x, z);
        if (Fits(exile.X, exile.Z)) return exile;
        for (float ring = 500; ring <= 2 * OutOfSight; ring += 500)
            for (int i = 0; i < 16; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.PI / 8);
                if (Fits(exile.X + cos * ring, exile.Z + sin * ring)) return (exile.X + cos * ring, exile.Z + sin * ring);
            }
        return null;
    }

    /// <summary>Whether the men are still well behind (over 100 m) and the exile isn't yet close to the squad (150 m).</summary>
    public static bool Behind(System.Numerics.Vector2 exile, System.Numerics.Vector2 men, IReadOnlyList<(float X, float Z)> prey)
    {
        if (prey.Count == 0) return false;
        float Left(System.Numerics.Vector2 from) => prey.Min(p => System.Numerics.Vector2.Distance(from, new(p.X, p.Z)));
        float left = Left(exile);
        return left > 1500 && Left(men) > left + 1000;
    }

    public const string LastResort = "1302-gamedata.base";    // Dust Bandit squad

    public static bool ForHire(string? faction) => faction is not null && gangs.Contains(faction);

    /// <summary>For tests: everyone holds it.</summary>
    internal static bool Always;

    public static bool HoldsIt(ulong roll) => Always || roll % 100 < GrudgeChance;

    public static string Grudge(string town) => $"was exiled from {town}";

    /// <summary>One of the squads, by weight; null when none has any.</summary>
    public static string? Pick(IReadOnlyList<(string Squad, int Weight)> squads, ulong roll)
    {
        ulong total = 0;
        foreach (var (_, weight) in squads) total += (ulong)Math.Max(0, weight);
        if (total == 0) return null;
        ulong at = roll % total;
        foreach (var (squad, weight) in squads)
        {
            ulong w = (ulong)Math.Max(0, weight);
            if (at < w) return squad;
            at -= w;
        }
        return null;
    }
}
