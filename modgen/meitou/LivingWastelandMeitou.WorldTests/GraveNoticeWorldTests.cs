using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;

/// <summary>The player's request (2026-12-13): with the keepsake, a lingering notice that the fallen can have a grave, and where to build it.</summary>
// swaps the global grave table and Notices.Mode: never alongside other tests that use them
[Collection("settings")]
public class GraveNoticeWorldTests
{
    static readonly FieldInfo Tiers = typeof(Graves).GetField("tierOf", BindingFlags.NonPublic | BindingFlags.Static)!;

    static void WithGraves(bool buildable, string mode, Action body, bool allowed = true)
    {
        object tiers = Tiers.GetValue(null)!;
        string was = Notices.Mode;
        var allowedWas = Graves.Allowed;
        try
        {
            Graves.Allowed = () => allowed;
            Tiers.SetValue(null, buildable
                ? new Dictionary<string, string>(StringComparer.Ordinal) { ["12-graves.mod"] = "t1" }
                : new Dictionary<string, string>(StringComparer.Ordinal));
            Notices.Mode = mode;
            body();
        }
        finally { Tiers.SetValue(null, tiers); Notices.Mode = was; Graves.Allowed = allowedWas; }
    }

    [Fact]
    public void A_keepsake_suggests_a_grave_once_and_it_lingers()
    {
        WithGraves(true, Notices.Modes[0], () =>
        {
            string name = "Grave notice " + Guid.NewGuid().ToString("N");
            Notices.Grave(name);
            Notices.Grave(name);
            var shown = Assert.Single(Notices.Current(), n => n.N.Text.Contains(name, StringComparison.Ordinal));
            Assert.Equal(Notices.Kind.Grave, shown.N.Kind);
            Assert.Contains("build menu", shown.N.Text, StringComparison.Ordinal);
            Assert.True(Notices.Seconds(Notices.Kind.Grave) > Notices.Seconds(Notices.Kind.Controls));
        });
    }

    [Fact]
    public void No_grave_notice_without_graves_or_with_notices_off()
    {
        string a = "No graves " + Guid.NewGuid().ToString("N"), b = "Notices off " + Guid.NewGuid().ToString("N");
        WithGraves(false, Notices.Modes[0], () => Notices.Grave(a));
        WithGraves(true, Notices.Modes[^1], () => Notices.Grave(b));
        Assert.DoesNotContain(Notices.Current(), n => n.N.Text.Contains(a, StringComparison.Ordinal) || n.N.Text.Contains(b, StringComparison.Ordinal));
    }

    [Fact]
    public void No_grave_notice_while_the_build_graves_setting_is_off()
    {
        string name = "Graves off " + Guid.NewGuid().ToString("N");
        WithGraves(true, Notices.Modes[0], () => Notices.Grave(name), allowed: false);
        Assert.DoesNotContain(Notices.Current(), n => n.N.Text.Contains(name, StringComparison.Ordinal));
    }
}
