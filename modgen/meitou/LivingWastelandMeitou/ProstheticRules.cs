// What a returning rival's people can afford to replace a lost limb (Rivals.Mend, Rivals.Limbs.cs). A rival's faction decides it: the starving come
// back on a shoddy hiver-made Economy Leg, once for each leg, and never with an arm; the middling (the nations, the ninjas, the hives, the bigger
// gangs) on a standard Economy leg and arm, once for each limb; the wealthy (Tech Hunters, traders, nobles, the guilds, slavers) on high-grade Skeleton
// ones, every time. The Holy Nation wear none: they attack those who do. Any faction not named is poor. Pure: no engine types, unit tested.
namespace LivingWasteland.MeitouMod;

public static class ProstheticRules
{
    public enum Tier { Poor, Middle, Wealthy }

    static readonly HashSet<string> middle = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shek Kingdom", "Kral's Chosen", "The Holy Nation", "Holy Nation Outlaws", "Inquisition", "United Cities", "Empire Peasants",
        "Western Hive", "Southern Hive", "Hive Diaspora", "Sand Ninjas", "Shinobi Thieves", "Flotsam Ninjas", "Black Dragon Ninjas",
        "Hounds", "Swampers", "Anti-Slavers", "Reavers", "Bloodraiders", "Black Desert Ninjas", "Skin Bandits",
    };

    static readonly HashSet<string> wealthy = new(StringComparer.OrdinalIgnoreCase)
    {
        "Tech Hunters", "Traders Guild", "Trade Ninjas", "Nobles", "Mercenary Guild", "Manhunters", "Slave Traders", "Second Empire",
    };

    // attack anybody with a robot limb as a Skeleton (Fandom, "Robot Limbs", "The Holy Nation"). Their outlaws are on the run from all that
    static readonly HashSet<string> refuse = new(StringComparer.OrdinalIgnoreCase) { "The Holy Nation", "Inquisition" };

    /// <summary>Whether their people would sooner go without than wear iron.</summary>
    public static bool Refuses(string? faction) => EnglishNames.Faction(faction) is { } f && refuse.Contains(f);

    /// <summary>What the rival's faction can afford.</summary>
    public static Tier Of(string? faction) =>
        (faction = EnglishNames.Faction(faction)) is null ? Tier.Poor : wealthy.Contains(faction) ? Tier.Wealthy : middle.Contains(faction) ? Tier.Middle : Tier.Poor;

    // the limb records by limb slot (0 left arm, 1 right arm, 2 left leg, 3 right leg): Newwworld.mod and rebirth.mod
    static readonly string[] economy = ["96134-Newwworld.mod", "96137-Newwworld.mod", "96136-Newwworld.mod", "96135-Newwworld.mod"];
    static readonly string[] skeleton = ["95747-Newwworld.mod", "95748-Newwworld.mod", "95872-rebirth.mod", "96022-rebirth.mod"];

    /// <summary>
    /// The prosthetic a rival of <paramref name="tier"/> is fitted in limb slot <paramref name="slot"/> (0 to 3), with its level (the game's
    /// grades: 20 Shoddy, 40 Standard, 60 High); null where they go without: a poor rival's arm, anybody's whose people refuse iron, and one
    /// replaced before (<paramref name="had"/>, a bit for each slot) unless they're wealthy.
    /// </summary>
    public static (string Record, int Level)? Limb(Tier tier, int slot, string? faction = null, int had = 0)
    {
        if (slot is < 0 or > 3 || Refuses(faction) || tier != Tier.Wealthy && (had & 1 << slot) != 0) return null;
        bool arm = slot <= 1;
        return tier switch
        {
            Tier.Poor => arm ? null : (economy[slot], 20),
            Tier.Middle => (economy[slot], 40),
            _ => (skeleton[slot], 60),
        };
    }

    /// <summary>What a rival is fit for with the limbs that stay lost: to fight, to stand behind others who do, or not to come at all (one leg short
    /// is crawling, in the game). Carried: the Holy Nation's, who wear no iron and won't stay home for it (the user, 2026-12-30: one of them "whose only
    /// role there is to hold him while he shouts and the rest of the crew attacks").</summary>
    public enum Able : byte { Fights, NoArms, NoLegs, Carried }

    /// <summary>Whether they come along behind friends who do the fighting.</summary>
    public static bool Watches(Able able) => able is Able.NoArms or Able.Carried;

    public static Able AbleWith(IEnumerable<int> missing)
    {
        var gone = missing.ToHashSet();
        return gone.Contains(2) || gone.Contains(3) ? Able.NoLegs : gone.Contains(0) && gone.Contains(1) ? Able.NoArms : Able.Fights;
    }

    /// <summary>Whether one who can't fight has friends do it: the stubborn (RivalStoryRules.Stubborn) every time, the others at most once, and two in five of
    /// them give up straight away. <paramref name="nature"/> and <paramref name="roll"/> are under 100.</summary>
    public static bool SendsFriends(int beaten, int nature, int roll) => nature < RivalStoryRules.Stubborn || beaten == 0 && roll < 60;

    /// <summary>Whether a weapon of this skill category takes both hands: heavy weapons, crossbows, polearms (the game's own rule).</summary>
    public static bool TwoHanded(int category) => category is 3 or 6 or 8;

    /// <summary>What an arm that doesn't work leaves of attack, defence, strength and dexterity (Meitou's StatMultiplier).</summary>
    public const float ArmCost = 0.66f;

    /// <summary>A skill raised so that what is left of it, now that only <paramref name="now"/> of it counts, is what was left at
    /// <paramref name="before"/>; no higher than <paramref name="most"/>, and never lowered.</summary>
    public static float MadeUp(float stat, float before, float now, float most) => now <= 0 || now >= before ? stat : Math.Max(stat, Math.Min(most, stat * before / now));

    /// <summary>The words for "Word on the road: X is hunting your squad, ..." once limbs are fitted ("" when none were).</summary>
    public static string Arrival(Tier tier, bool leg, bool arm)
    {
        if (!leg && !arm) return "";
        string kind = tier switch { Tier.Poor => "a shoddy iron", Tier.Middle => "a new iron", _ => "a fine skeleton" };
        return leg && arm ? $", on {kind} leg and with {kind} arm" : leg ? $", on {kind} leg" : $", with {kind} arm";
    }
}
