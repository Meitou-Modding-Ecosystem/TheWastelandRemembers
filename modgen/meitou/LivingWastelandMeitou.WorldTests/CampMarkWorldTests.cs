using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>Seen in play (2026-12-04): a camp moved about 1.6 km after the squad heard of it; the map mark now says the word may be old.</summary>
public class CampMarkWorldTests
{
    [Fact]
    public void A_camp_more_than_300_m_from_where_it_was_heard_of_counts_as_moved()
    {
        Assert.False(OutlawCampsSystem.MovedFrom(-109290, -1140, -109290, -1140));
        Assert.False(OutlawCampsSystem.MovedFrom(-109290, -1140, -107000, -1140));
        Assert.True(OutlawCampsSystem.MovedFrom(-112527, -16758, -109290, -1140));
    }
}
