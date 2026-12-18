using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>The player's request (2026-12-04): a brief "Atlas updated" when the squad overhears something new, not a stream of them.</summary>
public class AtlasNoticeWorldTests
{
    [Fact]
    public void Atlas_updates_show_one_brief_notice_at_a_time()
    {
        string mode = Notices.Mode;
        try
        {
            Notices.Mode = Notices.Modes[0];
            Notices.AtlasUpdated();
            Notices.AtlasUpdated();
            Assert.Single(Notices.Current(), n => n.N.Text == "Atlas updated");
        }
        finally { Notices.Mode = mode; }
    }
}
