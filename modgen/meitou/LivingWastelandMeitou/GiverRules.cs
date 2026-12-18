// Who may offer the squad paid work (contracts on outlaws, errands): someone with standing in their town. Seen in play (bv): a lone Starving
// Vagrant offered a 4,400-cat contract. Offers are spread over townsfolk by a common personality tag, and a vagrant's character record has no
// faction of its own, so nothing in the dialogue data kept the destitute out. Judged by the speaker's character record name.
namespace LivingWasteland.MeitouMod;

public static class GiverRules
{
    public static bool MayOffer(string? recordName) => WorldKinds.CanOfferWork(recordName);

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
