using LivingWasteland.MeitouMod;
using Xunit;

public sealed class AtlasTextTests
{
    static string Said(string line, params string[] gone) => AtlasText.WithoutTheGone(line, gone);

    [Fact]
    public void A_places_page_stops_naming_a_ruler_who_is_gone()
    {
        const string heft = "Capital of the United Cities. Emperor Tengu holds court there.";
        Assert.Equal(heft, Said(heft));
        Assert.Equal(heft, Said(heft, "Holy Lord Phoenix"));
        Assert.Equal("Capital of the United Cities.", Said(heft, "Emperor Tengu"));
        Assert.Equal("", Said("Lord Ohta keeps his house here too, and the Emperor's ear.", "Emperor Tengu"));
        Assert.Equal("Nobles, samurai and the Emperor's palace. Money talks; everyone else bows.",
            Said("Nobles, samurai and the Emperor's palace. Money talks; everyone else bows.", "Emperor Tengu"));
        Assert.Equal("Close to Tengu's Vault, and they like it that way.", Said("Close to Tengu's Vault, and they like it that way.", "Emperor Tengu"));
        Assert.Equal("", Said("Moll leads them. The Nation wants her head.", "Moll"));
        Assert.Equal("", Said("Sadneil keeps the Skeleton Bar. He remembers a long time.", "Sadneil"));
        Assert.Equal("Capital of the Shek Kingdom, on a hill with one way in.",
            Said("Capital of the Shek Kingdom, on a hill with one way in. Esata the Stone Golem rules there.", "Esata the Stone Golem"));
        Assert.Equal("A fortified tower in the Border Zone.", Said("A fortified tower in the Border Zone. The Dust King's.", "Dust King"));
        Assert.Equal("Big Gray's people. The Swampers' hardest gang.", Said("Big Gray's people. The Swampers' hardest gang.", "Big Grim"));
    }

    // The Atlas asks for every sentence of every page every other second. With more than fifteen people gone it built their patterns anew
    // each time: 20 ms and 25 MB a go (a review of this build).
    [Fact]
    public void Asking_again_costs_nothing_however_many_are_gone()
    {
        var gone = Enumerable.Range(0, 40).Select(i => $"Lord Someone{i}").ToArray();
        const string line = "A town of traders. Lord Someone39 rules here. Someone1 drinks here. The gate shuts at night.";
        Assert.Equal("A town of traders. The gate shuts at night.", Said(line, gone));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Said(line, gone);
        long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
        Assert.True(each < 20_000, $"{each} bytes a line");
    }
}
