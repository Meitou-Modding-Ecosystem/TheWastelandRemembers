// "Ask for news", the talk itself (roadmap 2.209, the owner, 2026-12-29): the squad member asks out loud, and whoever is asked answers as
// who they are, with something real where there is anything, and remembers being asked. No engine types: unit tested (AskVoicesTests).
namespace LivingWasteland.MeitouMod;

public enum AskPeople { None, Holy, Shek, Hive, Empire, Tech, Swamp, Skeleton }

public enum AskJob { Any, Bar, Guard, Trader, Farmer, Road, Slave }

/// <summary>Who somebody is, for the way they pass on news. A faction says how its own people talk; a machine talks like one anywhere.</summary>
public readonly record struct AskVoice(AskPeople People, AskJob Job, bool Collects = false)
{
    static readonly string[] Bars = ["Barman", "Bartender"], Guards = ["Guard", "Sentinel", "Samurai", "Paladin", "Police", "Soldier", "Mercenary"],
        Traders = ["Trader", "Merchant", "Shop"], Farmers = ["Farm", "Peasant"],
        // no guards by name, but they'd bring somebody in for the money, or have it done
        Takers = ["Inquisitor", "Holy Chosen", "Protector Of The Flame", "Shek Warrior", "Shek Fighter", "Invincible", "Bounty Hunter", "Elite Hunter",
            "Noble", "Eyegore", "Tengu", "Hound", "Big Grim"], Roads = ["Nomad", "Caravan", "Drifter", "Wandering", "Vagrant"];

    /// <summary>From the game's own (English) names of the faction, the race and the character's record.</summary>
    public static AskVoice Of(string? faction, string? race, string? record, bool enslaved)
    {
        bool Has(string[] words) => record is not null && words.Any(w => record.Contains(w, StringComparison.OrdinalIgnoreCase));
        var people = Machine(race) ? AskPeople.Skeleton : faction switch
        {
            "The Holy Nation" => AskPeople.Holy,
            "Shek Kingdom" => AskPeople.Shek,
            "Western Hive" => AskPeople.Hive,
            "United Cities" => AskPeople.Empire,
            "Tech Hunters" => AskPeople.Tech,
            "Hounds" or "Swampers" => AskPeople.Swamp,
            _ => AskPeople.None,
        };
        // a caravan's guard and a nomad trader live on the road first
        var job = enslaved ? AskJob.Slave : Has(Roads) ? AskJob.Road : Has(Bars) ? AskJob.Bar : Has(Guards) ? AskJob.Guard
            : Has(Traders) ? AskJob.Trader : Has(Farmers) ? AskJob.Farmer : AskJob.Any;
        return new AskVoice(people, job, Has(Guards) || Has(Takers));
    }

    internal static bool Machine(string? race) => race is not null && (race.Contains("Skeleton", StringComparison.Ordinal) || race is "P4 Unit" or "Soldierbot");
}

/// <summary>The last wordings used, so the next few people asked say it differently. A pool smaller than the memory gives its oldest.</summary>
public sealed class AskMemory
{
    public const int Keep = 8;
    readonly List<string> used = [];

    public string Pick(IReadOnlyList<string> pool, ulong roll)
    {
        string best = pool[0];
        int oldest = int.MaxValue;
        for (int i = 0; i < pool.Count; i++)
        {
            string line = pool[(int)((roll + (ulong)i) % (ulong)pool.Count)];
            int at = used.LastIndexOf(line);
            if (at < oldest) (best, oldest) = (line, at);
            if (at < 0) break;
        }
        used.Add(best);
        if (used.Count > Keep) used.RemoveAt(0);
        return best;
    }
}

public static class AskLines
{
    /// <summary>Seconds between the question and the answer: long enough to read the one before the other.</summary>
    public const double AnswerAfter = 2.2;

    /// <summary>Game hours between two words of a gang in one town: on the bench thirteen people in a row named a different one each.</summary>
    public const double GangEvery = 4;

    /// <summary>Game hours within which the same person remembers being asked, and within which a second question is still the same talk.</summary>
    public const double Remembers = 24, SameTalk = 1;

    // ---- the squad member's question

    static readonly string[] Asks = ["Heard anything lately?", "What's the word around here?", "Any news?", "What are people saying?",
        "Anything I should know about?", "Anything going on round here?", "Been quiet, has it?"];
    static readonly string[] ShekAsks = ["What news?", "Any fights worth hearing about?", "Speak. What have you heard?"];
    static readonly string[] HiveAsks = ["What have you heard, friend?", "Does anyone here have news?", "Any word from the road?"];
    static readonly string[] SkeletonAsks = ["What has changed?", "Report any news. Please.", "Has anything happened? Anything at all?"];
    static readonly string[] More = ["Anything else?", "Is that all?", "What else?", "Nothing more?"];
    static readonly string[] Later = ["Anything new since?", "Heard any more?", "Any change?"];

    /// <summary>What the squad member asks: their own people's way half the time, and shorter to somebody they asked today.</summary>
    public static IReadOnlyList<string> Questions(string? race, double? hoursSince, ulong roll) => hoursSince switch
    {
        <= SameTalk => More,
        <= Remembers => Later,
        _ => (roll >> 7) % 2 == 0 ? Asks : race is "Shek" ? ShekAsks
            : race?.StartsWith("Hive ", StringComparison.Ordinal) == true ? HiveAsks : AskVoice.Machine(race) ? SkeletonAsks : Asks,
    };

    // ---- openings: {0} is a whole sentence of news

    static readonly string[] Plain = ["Heard this: {0}", "Word is, {0}", "They're saying {0}", "Not long ago: {0}", "Funny you should ask. {0}",
        "There is one thing. {0}", "I heard {0}", "News? Not much, out here. Though... {0}"];

    static string[] Job(AskJob job) => job switch
    {
        AskJob.Bar => ["You hear things, pouring drinks. {0}", "Somebody at the counter told me {0}", "You didn't get it from me. {0}",
            "Buy something next time. {0}", "They were on about it in here. {0}", "News? Not much. Though... {0}"],
        AskJob.Guard => ["Came in with the last patrol. {0}", "We were told at the change of watch. {0}", "I'll keep it short. {0}",
            "Talk at the gate is, {0}", "Keep moving after this. {0}"],
        AskJob.Trader => ["This one's free. {0}", "A customer told me {0}", "Word travels with the goods. {0}", "You can have it for nothing. {0}",
            "Between sales, you listen. {0}"],
        AskJob.Farmer => ["We hear things late, working the land. {0}", "Somebody passing the fields said {0}", "I only dig. But I heard {0}",
            "It got as far as us, so it must be old. {0}", "News? Not much, out here. Though... {0}"],
        AskJob.Road => ["Picked this up on the road. {0}", "Two camps back, they were saying {0}", "From somebody walking the other way: {0}",
            "You hear it at every fire. {0}", "News? Bits and pieces. {0}"],
        AskJob.Slave => ["Not so loud. {0}", "I heard the guards talking. {0}", "Quick, before they look round. {0}", "They think we don't listen. {0}"],
        _ => [],
    };

    static string[] People(AskPeople people) => people switch
    {
        AskPeople.Holy => ["At prayers they were saying {0}", "It has reached even us, under Okran's light. {0}", "The Paladins spoke of it. {0}",
            "Pray on this. {0}", "I shouldn't gossip. But {0}"],
        AskPeople.Shek => ["Listen, then. {0}", "The warriors speak of it. {0}", "I'll say it once. {0}", "Heard it by the fires. {0}", "Plain words, then. {0}"],
        AskPeople.Hive => ["One of us heard, so we all heard. {0}", "Our traders brought it home. {0}", "We heard {0}", "It has reached the hive. {0}",
            "We talk about it, quietly. {0}"],
        AskPeople.Empire => ["It's not treason to repeat it. {0}", "Don't say I told you. {0}", "Heard it queuing to pay my tax. {0}",
            "Everybody knows, nobody's saying. {0}", "The nobles are talking about it, so we all are. {0}"],
        AskPeople.Tech => ["I noted it down. {0}", "One of the expeditions brought it back. {0}", "Not confirmed, mind. {0}", "For the record: {0}",
            "This one's worth writing down. {0}"],
        AskPeople.Swamp => ["Keep it under your hat. {0}", "Word comes slow through the mud. {0}", "Nobody saw a thing, but {0}",
            "You're not with the law? Good. {0}", "Out here you keep your ears open. {0}"],
        AskPeople.Skeleton => ["This was said in my hearing. {0}", "A recent event: {0}", "I have heard it before, with other names. {0}",
            "You want something new. {0}", "Humans keep repeating this one. {0}"],
        _ => [],
    };

    // not from an emperor, a samurai or a Paladin
    static readonly string[] CommonFolk = ["Heard it queuing to pay my tax. {0}", "The nobles are talking about it, so we all are. {0}",
        "The Paladins spoke of it. {0}", "The warriors speak of it. {0}"];

    /// <summary>The ways this person may open. The Hive and machines speak only as themselves; the rest as their people, their trade, and,
    /// where neither says much about them, as anybody would.</summary>
    public static IReadOnlyList<string> Openings(AskVoice voice) => voice switch
    {
        { Job: AskJob.Slave } => Job(AskJob.Slave),
        { People: AskPeople.Hive or AskPeople.Skeleton } => People(voice.People),
        { People: AskPeople.None, Job: AskJob.Any } => Plain,
        { People: AskPeople.None } => [.. Job(voice.Job), .. Plain[..4]],
        { Collects: true } => [.. People(voice.People).Except(CommonFolk), .. Job(voice.Job)],
        _ => [.. People(voice.People), .. Job(voice.Job)],
    };

    static readonly string[] AboutYou = ["You'd know better than me: {0}", "Everyone's on about your lot. {0}", "That was you, wasn't it? {0}",
        "Folk won't shut up about you. {0}", "You're the ones, aren't you? {0}", "Your lot's the talk of the place. {0}"];

    /// <summary>The same for news about the squad itself.</summary>
    public static IReadOnlyList<string> OpeningsAboutYou(AskVoice voice) => voice switch
    {
        { Job: AskJob.Slave } => ["They talk about you, even in here. {0}", "It was you, wasn't it? {0}"],
        { People: AskPeople.Hive } => ["We heard of you. {0}", "It was you. We all know it. {0}"],
        { People: AskPeople.Skeleton } => ["This one concerns you. {0}", "You were there, I believe. {0}"],
        _ => AboutYou,
    };

    static readonly string[] MoreFrom = ["There's this, too. {0}", "One more thing, then. {0}", "That's not all. {0}", "Well, there's this. {0}"];
    static readonly string[] StillHere = ["You again? There's this, then. {0}", "Back already? {0}", "Still here? {0}"];

    /// <summary>To somebody who asked them today already: the second time another piece of news, later with less patience.</summary>
    public static IReadOnlyList<string> OpeningsAgain(AskVoice voice, int asked) => voice switch
    {
        { Job: AskJob.Slave } => ["And this. {0}", "One more, then go. {0}"],
        { People: AskPeople.Hive } => ["We know one more thing. {0}", "There is this, also. {0}"],
        { People: AskPeople.Skeleton } => ["An additional item. {0}", "There is this, also. {0}"],
        _ => asked <= 1 ? MoreFrom : StillHere,
    };

    // ---- nothing to tell

    static readonly string[] Nothing = ["Nothing much, these days.", "Quiet, lately.", "Haven't heard a thing.", "Same as ever."];

    public static IReadOnlyList<string> NothingHere(AskVoice voice) => voice switch
    {
        { Job: AskJob.Slave } => ["Nobody tells us anything.", "We work. That's the news."],
        { People: AskPeople.Hive } => ["Nothing new has reached us.", "The hive is quiet."],
        { People: AskPeople.Skeleton } => ["No change.", "Nothing. I can wait.", "Nothing new. There seldom is."],
        { People: AskPeople.Shek } => ["Nothing worth a story.", "No battles. No news."],
        { People: AskPeople.Holy } => ["Only Okran's peace, for now.", "None. That's a blessing."],
        { People: AskPeople.Tech } => ["Nothing worth writing down.", "Nothing new. Not above ground, anyway."],
        { People: AskPeople.Swamp } => ["Nobody's seen anything. Nobody ever does.", "Mud and flies. Same as ever."],
        { Job: AskJob.Bar } => ["Quiet, lately. Quiet's bad for trade.", "Nobody's said much. Nobody's drunk much, either."],
        { Job: AskJob.Guard } => ["All quiet. Let's keep it that way.", "Nothing to report."],
        { Job: AskJob.Trader } => ["Slow week. For news as well.", "Nothing, and I can't sell you nothing."],
        { Job: AskJob.Farmer } => ["Same dust, same work.", "Nothing out here but weather."],
        { Job: AskJob.Road } => ["Just the road. Long, as ever.", "Nothing since the last town."],
        { People: AskPeople.Empire } => ["Nothing anybody's admitting to.", "Business as usual."],
        _ => Nothing,
    };

    static readonly string[] NothingNew = ["Nothing new.", "Nothing you haven't heard.", "Same as the last one told you.", "Ask someone else, I've nothing.",
        "Nothing since the last lot.", "You've heard all I have."];

    static readonly string[] ThatsAll = ["That's all I know.", "That's the lot.", "I've told you what I've heard.", "Nothing more from me."];
    static readonly string[] YouAgain = ["You again? I've told you everything.", "Do I look like a town crier?", "Ask somebody else, would you?",
        "Same answer as before.", "Still nothing. Give it a day."];

    /// <summary>With nothing left for them: first that others have told the squad, then "that's all I know", then "you again?".</summary>
    public static IReadOnlyList<string> NothingLeft(AskVoice voice, int asked, bool told) => (asked, voice) switch
    {
        ( <= 0, _) => told && voice is { People: not (AskPeople.Hive or AskPeople.Skeleton), Job: not AskJob.Slave } ? NothingNew : NothingHere(voice),
        (_, { Job: AskJob.Slave }) => ["That's all. They're looking.", "No more. They'll see us."],
        (_, { People: AskPeople.Hive }) => ["We told you what we know.", "Nothing more has reached us."],
        (_, { People: AskPeople.Skeleton }) => ["My answer has not changed.", "That was everything.", "You asked. I answered."],
        (1, _) => ThatsAll,
        _ => YouAgain,
    };

    // ---- what is really there, when the board has nothing

    public static readonly string[] PriceOnYou = ["You know there's {1} cats on your head here? I'd keep walking.", "You're {0}. Worth {1} cats, last I heard.",
        "News? You are the news. {1} cats, for bringing you in."];
    public static readonly string[] PriceOnYours = ["There's {1} cats on {0}'s head. You didn't hear it from me.", "Somebody wants {0}. {1} cats' worth.",
        "I'd keep {0} out of sight. {1} cats is a lot of food."];
    public static readonly string[] Known = ["People talk about {0}. {1}, they say.", "That's {0} you've got with you? {1}. I'd heard.",
        "Half the stories have {0} in them. {1}, folk say."];
    public static readonly string[] KnownAsYou = ["You're {0}, aren't you? {1}. I'd heard.", "People talk about you, {0}. {1}, they say.",
        "{0}, isn't it? {1}. I've heard the stories."];
    public static readonly string[] Hunted = ["{0} is still looking for your lot, I hear.", "Word is, {0} hasn't forgotten you.", "Your name came up. {0} was the one saying it."];
    public static readonly string[] Fought = ["There was a fight near here. {0} down, I heard. Yours?", "{0} down, in that fight. We're still talking about it.",
        "That fight of yours was the last thing that happened here. {0} down."];
    public static readonly string[] Watched = ["The guards have been asking about your lot.", "You're being watched here, you know.", "Careful round the guards. They've got your faces."];
    public static readonly string[] Unwelcome = ["You've some nerve, showing your faces here.", "I'd not stay the night, if I were you. The guards are looking for your lot.",
        "Your lot have made a name here, and the guards know it."];
    public static readonly string[] AtOdds = ["Nothing settled with {0}. I doubt it ever will be.", "Still no peace with {0}.", "Same as ever with {0}. We'd kill them, they'd kill us."];
    public static readonly string[] NextTown = ["If you're moving on, there's {0}, {1}.", "The next place along is {0}, {1}. That's all I can tell you.",
        "Most who pass through are off to {0}, {1}."];
    public static readonly string[] Raiding = ["Word is, {0}'s lot are out raiding, not far from here.", "{0}'s people are on the raid again. Watch the road.",
        "{0} is out raiding. Somebody near here will be sorry.", "I'd stay behind the walls a bit. {0}'s lot are about."];
    public static readonly string[] Recruiting = ["Word is, {0} is taking on men, not far from here.", "{0} is after fighters. Anyone hungry will do.",
        "Two from round here went off to join {0}, they say."];
    public static readonly string[] Hiding = ["Nobody's seen {0} lately. Makes you wonder.", "{0} has gone quiet. I don't trust quiet."];
    public static readonly string[] Hurt = ["{0} took a beating, they say. Gone off somewhere to mend.", "Somebody finally hurt {0}. Not enough, I'll bet."];

    /// <summary>Puts a sentence after an opening: its capital stays after a full stop, and goes after "Word is,".</summary>
    public static string After(string opening, string sentence)
    {
        int at = opening.IndexOf("{0}", StringComparison.Ordinal);
        string before = at < 0 ? "" : opening[..at].TrimEnd();
        return before.Length == 0 || before.EndsWith("...", StringComparison.Ordinal) || before[^1] is not ('.' or '!' or '?') ? NewsAskRules.Uncap(sentence) : sentence;
    }
}
