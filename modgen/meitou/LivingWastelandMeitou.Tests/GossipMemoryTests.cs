using System.Collections;
using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;

// Seen in bv: one Starving Vagrant told every local rumour, then, asked for news, said "Haven't heard a thing".
public class GossipMemoryTests
{
    [Fact]
    public void One_person_tells_at_most_two_rumours_a_day()
    {
        var g = new GossipMemory();
        Assert.True(g.MayTell("v", 10));
        g.Told("v", "Squin", "Borun Vahl hit a caravan.", 10);
        g.Told("v", "Squin", "Sayo's gang got mauled.", 11);
        Assert.False(g.MayTell("v", 12));
        Assert.True(g.MayTell("someone else", 12));
        Assert.True(g.MayTell("v", 36));
    }

    [Fact]
    public void A_repeated_rumour_counts_as_another_telling()
    {
        var g = new GossipMemory();
        const string rumour = "Borun Vahl hit a caravan.";
        g.Told("v", "Squin", rumour, 10);
        g.Told("v", "Squin", rumour, 17);
        Assert.False(g.MayTell("v", 18));
        Assert.Equal(rumour, g.LastBy("v", 18));
        Assert.Equal(rumour, g.FromTown("Squin", 18, 1));
        Assert.True(g.MayTell("v", 34.1));
    }

    [Fact]
    public void Road_rumours_prune_expired_speakers_and_keep_live_quotas()
    {
        var g = new GossipMemory();
        for (int i = 0; i < 400; i++)
            g.Told($"speaker {i}", null, "Old news.", 0);
        g.Told("traveller", null, "The pass is open.", 24);
        g.Told("traveller", null, "The road's bad.", 25);

        var speakers = (IDictionary)typeof(GossipMemory)
            .GetField("bySpeaker", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(g)!;
        Assert.Equal(1, speakers.Count);
        Assert.False(g.MayTell("traveller", 25));
        Assert.Equal("The road's bad.", g.LastBy("traveller", 25));
    }

    [Fact]
    public void Dialogue_gossip_gate_checks_the_window_without_allocating()
    {
        var g = new GossipMemory();
        g.Told("v", null, "Road's bad.", 10);
        g.Told("v", null, "Hungry out here.", 11);
        for (int i = 0; i < 1000; i++) g.MayTell("v", 34);

        int allowed = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            if (g.MayTell("v", 34)) allowed++;
            if (g.MayTell("v", 34.01)) allowed++;
            if (g.MayTell("v", 10)) allowed++;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(20000, allowed);
        // under a byte a call: one object a call would be 24 or more. Not exactly 0: the runtime now and then allocates a little of its own when it
        // recompiles the loop (2,880 bytes in all on the public CI, 2026-12-31)
        Assert.InRange(allocated, 0, 29999);
    }

    [Fact]
    public void Asked_for_news_they_repeat_what_they_told_or_what_the_town_says()
    {
        var g = new GossipMemory();
        g.Told("v", "Squin", "Sayo's people are holed up south-west of Admag.", 10);
        Assert.Equal("Like I said, Sayo's people are holed up south-west of Admag.", NewsAskRules.Fallback(g.LastBy("v", 11), null, 0));
        Assert.Equal("Folk round here say Sayo's people are holed up south-west of Admag.",
            NewsAskRules.Fallback(g.LastBy("guard", 11), g.FromTown("Squin", 11, 0), 0));
        Assert.Null(NewsAskRules.Fallback(g.LastBy("v", 30), g.FromTown("Squin", 70, 0), 0));
        Assert.Null(g.FromTown("Admag", 11, 0));
    }

    [Fact]
    public void A_repeated_rumour_loses_its_own_hearsay()
    {
        // the bx play test: "As I told you, Teodric Clackjaw took a beating, I heard. Licking wounds somewhere in the Howler Maze."
        string heard = "Teodric Clackjaw took a beating, I heard. Licking wounds somewhere in the Howler Maze.";
        Assert.Equal("Like I said, Teodric Clackjaw took a beating. Licking wounds somewhere in the Howler Maze.", NewsAskRules.Fallback(heard, null, 0));
        Assert.Equal("Folk round here say Veldt Harrow is camped north of Trader's Edge.",
            NewsAskRules.Fallback(null, "Veldt Harrow is camped north of Trader's Edge, if you're asking.", 0));
        Assert.Equal("Folk round here say The Hub's well is dry.", NewsAskRules.Fallback(null, "Word is, the Hub's well is dry.", 0));
    }

    [Fact]
    public void A_rumour_told_as_someones_own_words_is_passed_on_whole()
    {
        // #2939 and #2949 (a player's logs): "Folk round here say Quiet man, soft voice, good hands. Used to be a priest. I've no idea of what."
        Assert.Equal("What I keep hearing: Quiet man, soft voice, good hands. Used to be a priest. Of what, nobody knows.",
            NewsAskRules.Fallback(null, "Quiet man, soft voice, good hands. Used to be a priest. Of what, nobody knows.", 0));
        Assert.Equal("Heard this in town: I heard about a cannibal who is polite.",
            NewsAskRules.Fallback(null, "I heard about a cannibal who is polite.", 1));
        Assert.True(NewsAskRules.Clause("Veldt Harrow is camped north of Trader's Edge."));
        Assert.False(NewsAskRules.Clause("Someone told me he sang to the dying."));
        Assert.True(NewsAskRules.Clause("The clicking stops when Tchik's about to strike. It's like the world holding its breath."));
        Assert.True(NewsAskRules.Clause("Bread, water and salt are dear in Stoat, as ever."));
    }

    // Kenshi Ultimate Overhaul renames the vanilla Cannibals "Painted Tribe" (same record) and adds three more cannibal tribes; the player
    // can ally with them there. They stay silent when asked for news, by record as well as by name.
    [Fact]
    public void Cannibals_renamed_or_split_by_an_overhaul_stay_silent()
    {
        Assert.True(NewsAskRules.NoConversationNews("Painted Tribe"));
        Assert.True(NewsAskRules.NoConversationNews("Gnawed Bone Tribe"));
        Assert.True(NewsAskRules.NoConversationNews("Some Other Name", "518-gamedata.base"));
        Assert.False(NewsAskRules.NoConversationNews("Cannibal Hunters", "16855-gamedata.base"));
        Assert.False(NewsAskRules.NoConversationNews("The Sunmane Pride"));
    }

    // The play test of cb: "Ask for news" was offered on a garru and on a knocked-out Dust Bandit.
    [Fact]
    public void Animals_and_the_knocked_out_carried_or_abed_are_not_asked_for_news()
    {
        Assert.True(NewsAskRules.CanBeAsked(hasBody: true, unconscious: false, dead: false, playingDead: false, carried: false, inBed: false));
        Assert.False(NewsAskRules.CanBeAsked(false, false, false, false, false, false));     // an animal
        Assert.False(NewsAskRules.CanBeAsked(true, true, false, false, false, false));       // knocked out
        Assert.False(NewsAskRules.CanBeAsked(true, false, true, false, false, false));       // dead
        Assert.False(NewsAskRules.CanBeAsked(true, false, false, true, false, false));       // playing dead
        Assert.False(NewsAskRules.CanBeAsked(true, false, false, false, true, false));       // carried
        Assert.False(NewsAskRules.CanBeAsked(true, false, false, false, false, true));       // in a bed
    }
}

public sealed class UnanchoredLineTests
{
    [Theory]   // play test cr (2026-12-09): "Like I said, the clicking stops when he's about to strike."
    [InlineData("The clicking stops when he's about to strike. It's like the world holding its breath.", true)]
    [InlineData("I tried to bargain with him. He smiled with six mouths and shook his head with one.", true)]
    [InlineData("His drones carry spears of bone, polished.", true)]
    [InlineData("Tchik was hive once. Now he's everything the hive was afraid of: free.", false)]
    [InlineData("The clicking stops when Tchik's about to strike.", false)]
    [InlineData("Sayo's people are holed up south-west of Admag.", false)]
    [InlineData("The caravan never reached the gate.", false)]
    public void A_repeated_line_needs_a_name_for_its_he_or_she(string line, bool unanchored) =>
        Assert.Equal(unanchored, LivingWasteland.MeitouMod.NewsAskRules.Unanchored(line));

    [Fact]
    public void The_fallback_does_not_repeat_an_unanchored_line()
    {
        Assert.Null(LivingWasteland.MeitouMod.NewsAskRules.Fallback("The clicking stops when he's about to strike.", null, 0));
        Assert.StartsWith("Folk round here say",
            LivingWasteland.MeitouMod.NewsAskRules.Fallback("The clicking stops when he's about to strike.", "The caravan never reached the gate.", 0));
    }

    [Fact]
    public void A_line_passed_on_is_not_passed_on_again_in_that_town_for_half_a_day()
    {
        // the cv test: one rumour heard in Stoat, so everyone asked passed on the Tchik line, and the same citizen then said "As I told you"
        var g = new GossipMemory();
        const string tchik = "The clicking stops when Tchik's about to strike.";
        g.Told("patron", "Stoat", tchik, 10);
        Assert.Equal(tchik, g.FromTown("Stoat", 11, 0, RumourTopic.Any, t => g.RelayedLately("town:Stoat", t, 11)));
        g.Relayed("citizen", "Stoat", tchik, 11);
        Assert.True(g.RelayedLately("citizen", tchik, 12));
        Assert.Null(g.FromTown("Stoat", 12, 0, RumourTopic.Any, t => g.RelayedLately("town:Stoat", t, 12)));   // the next person asked
        g.Told("patron", "Stoat", "The caravan never reached the gate.", 12);
        Assert.Equal("The caravan never reached the gate.",
            g.FromTown("Stoat", 12, 0, RumourTopic.Any, t => g.RelayedLately("town:Stoat", t, 12)));             // a new rumour still goes round
        Assert.False(g.RelayedLately("town:Stoat", tchik, 11 + GossipMemory.RelayAgainHours));                 // and half a day later, the old one
    }
}
