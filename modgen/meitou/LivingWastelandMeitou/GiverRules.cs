// Who may offer the squad paid work (contracts on outlaws, errands): someone with standing in their town. Seen in play (bv): a lone Starving
// Vagrant offered a 4,400-cat contract. Offers are spread over townsfolk by a common personality tag, and a vagrant's character record has no
// faction of its own, so nothing in the dialogue data kept the destitute out. Judged by the speaker's character record name.
// Nor someone who sells (the character record's "is trader"): Meitou's Trade order plays an eligible talk line first, so an offer on a seller
// replaced their trade window (Remurr, de: Traders Guild caravan bosses). The dialogue data's DC_IS_A_TRADER missed them: Meitou reads it from
// the squad template, and the Traders Guild "Caravan" template is not marked as a trader while its boss is. The boss's guards still offer.
namespace LivingWasteland.MeitouMod;

public static class GiverRules
{
    public static bool MayOffer(string? recordName, bool sells = false) => !sells && WorldKinds.CanOfferWork(recordName);

    /// <summary>
    /// Who in a squad makes which offer: whoever carries the most (the first of them on a tie, so list the leader first) makes all of theirs, and
    /// an offer they don't carry goes to the next who does.
    /// </summary>
    internal static Dictionary<int, T> Share<T>(IReadOnlyList<(T Who, IReadOnlyCollection<int> Offers)> members)
    {
        var givers = new Dictionary<int, T>();
        foreach (var (who, offers) in members.OrderByDescending(m => m.Offers.Count))
            foreach (int offer in offers) givers.TryAdd(offer, who);
        return givers;
    }

    static readonly string[] TownRoles = ["Guard", "Sentinel", "Trader", "Merchant", "Shopkeep", "Barman", "Bartender"];
    static readonly string[] RoadRoles = ["Nomad", "Caravan"];

    internal static RumourTopic SpeakerTopic(string? recordName)
    {
        if (recordName is null) return RumourTopic.Any;
        if (RoadRoles.Any(w => recordName.Contains(w, StringComparison.OrdinalIgnoreCase))) return RumourTopic.Road;
        if (TownRoles.Any(w => recordName.Contains(w, StringComparison.OrdinalIgnoreCase))) return RumourTopic.Civic;
        return WorldKinds.CanOfferWork(recordName) ? RumourTopic.Any : RumourTopic.Road;
    }
}
