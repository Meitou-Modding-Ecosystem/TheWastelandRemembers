# The Wasteland Remembers: changelog

## Next build

## Build 20261231dp (Steam release)

**Rivals got a lot more personal, and the Squad record window got a lot easier to use.** Safe to update in the middle of a game.
It runs on Meitou 0.25 up to 0.72. Checked with automated tests on 0.60, 0.59.2 and 0.25, and by scripts in a real 0.60 game.

**Fewer settings, better window**
- **101 settings are now 54.** Small ones joined the feature they belong to. Anything you had turned off stays off, and Defaults clears it.
- **The Squad record window scrolls.** Mouse wheel, scroll bar or PgUp and PgDn on every tab, no more pages.
- **A real search box** that takes any alphabet.
- **The Settings tab has tick boxes and sections you can close,** and tells you what each setting does as you point at it.
- **The TWR button can sit right above the build button again.** With Meitou's own interface it had been stuck in the column with INV and MAP.
- **Ask for news and the Atlas remembers the answer.** Most people they name get a page right away (a hidden boss still takes a few rumors), and towns and factions get it on theirs.
- Portraits in the Atlas stay inside their frame, and its text lines up.
- In the Vanilla look, the row under your mouse no longer goes dark and unreadable.
- **Things that were hidden behind "(test)" are on now:** your own bar gets customers, squadmates remember each other, animals are mourned, leaders you kill or cage are talked about, traders bring news to your outpost, the map marks your jobs and rivals, and more.

**Rivals**
- **One rival keeps count.** Beat somebody often enough and they start a list: every beating, every limb, every friend you killed. They read it out when they find you, shout the new number over their dead, and never give up from losing. One at a time.
- **New limbs aren't free anymore.** Poor rivals get one scrap leg for each leg they lose and no arms. Better-off ones replace each limb once. Only the wealthy keep buying.
- **The Holy Nation never wears iron.** One of theirs who can't walk gets carried in by a friend, shouts the whole time while the others fight, and gets carried off again when they lose. Asked by Jame.
- **A rival who can't fight sends friends,** or gives up. With no arms they stand back, curse you, and run when their friends are beaten.
- **One arm means a different way of fighting:** a one-handed weapon, or fists and feet.
- **Their crew walks with them.** Nobody charges in while the rival is still limping along behind. Reported by Jame.
- **Coming back stronger shows now.** Weapon skill and dexterity go up too, and so does the weapon. Asked by Jame and Alcomancer.
- **Rivals answer when you talk to them.** One with a grudge has a word for you, and so does one who has called it square or given up. They used to chat like strangers, or ask you for a toll.
- **A rival with a grudge no longer pays you for a finished job.** Neither does anyone sent after you.
- A rival knocked out on the way doesn't wake up having "lost your trail". The hunt waits for them, two days at most.
- A rival who is coming to make peace is "looking for you" in the News, not "hunting you".
- "You're the ones they keep asking about" now fits one person as well as a squad.
- **History tells you when somebody who matters is sold on as a slave:** an outlaw you turned in, or a jailed rival. From Bric3d's log.

**PZA's Composer**
- With [PZA's Composer](https://github.com/Meitou-Modding-Ecosystem/PZAComposer) installed, rivals, bounty crews, outlaw reprisals and rescue parties ask it before they set out, so they don't all land at once with trouble from Dustlife or Supply Lines. It can hold one back for a day and a half at most. Without it, nothing changes.

**Flesh and Fear**
- **Your people fear a rival by name,** not the whole faction behind them. Needs LittleSauce's Flesh and Fear 0.3.0 or newer.
- **Beat a rival you were afraid of** and it goes into History. That person becomes the Unshaken.

**Small fixes**
- **A rival leads their own squad.** One who came from the ranks used to walk behind somebody else in it. Reported by Bric3d.
- **Rivals, bounty crews and outlaws wait further from a town that hates them,** so a Holy Nation rival isn't cut down by samurai outside the walls before you ever meet. From Bric3d's report too.
- **People hear about your fights late.** For a day after you fight a rival, someone may ask "Did they find you yet?" instead of telling you they're looking for you. Bric3d again.
- Rivals, bounty crews and raiders sent after you no longer offer you work or turn you down for it (Bric3d: a rival he bandaged kept refusing him a job).
- **An outlaw you turned in stays turned in.** When slavers led one out of the cage, or you left town before the guards had them in it, the game let them wander the road alone and get killed the same day. Now a slave travels with the slavers. If one really does get loose and dies, History says so. Reported by Bric3d.
- **Town criers stop calling old deaths fresh news.** Only a death from the last few days gets shouted now. From Bric3d's log.
- **People who keep getting beaten up in the same town have more to say about it,** and notice when it stops. The old "I remember this place" lines are for a town that did it once or twice. From Bric3d.
- **Less work for your computer, mostly in big squads and long games.** The menus, the Atlas and the talk checks only redo things when something changed. By Strawma.
- **Other mods can show their jobs in the Jobs tab.** The Three-Legged Bonedog's favors will be the first. They say which mod they're from and don't count toward your job limit.
- **"Word on the road" stops repeating itself.** With Supply Lines, one story about seized contraband came up again for every town. Now it's one message a week.
- **A tidier History.** The same person going down again the same day is one line, the first of your squad to finish off a fallen enemy speaks for the day, and raided supply caravans are one line a week.
- **Fewer repeats.** Each lookout warning rests six hours. Each town crier's cry, and each thing your people say getting back up, rests two days.
- **Asking around for work gets you different answers.** People who won't hire you have several ways to say it now, and the same one won't come back within six hours.
- Nobody tells somebody with no arms to buy a weapon.
- Someone killed by acid rain or acid water "died of acid burns", not "of their wounds".
- **Squad record button position:** "Auto" is what the default always did. "Top, by Feedback" now really puts it there.
- The United Cities no longer pay for Ilsa Hearthmourn. Heresy is the Holy Nation's problem.
- **A prisoner over your shoulder no longer makes small talk in a bar.** From Bric3d's log.
- "I remember this place. From the ground, mostly." comes up once every few days in a town, not every time you walk back in. The United Cities line about where their grandfathers came from is rarer too. From Bric3d's log.
- Carrying a dead squadmate home no longer has the squad mourn them every half hour. Each person says it once a day, three people at most.
- Other mods can now get a character's titles sorted best first, ready for Jame's Unintrusive Character Titles (Eddie's idea). It shows once his mod adds its side.
- "Titles in character names" now shows the best title instead of the latest, and leaves out anyone you've titled in Unintrusive Character Titles.
- Needs MeitouClient 0.25 or newer now (it was 0.17.3).
- **One person alone with you in a shop stops talking eventually.** Before, they had something new to say every hour, all day.
- **No more empty speech bubbles** after the first fight with a gang. Found in jaxperzxcy's log.
- **Guards don't call out the news to their own slaves,** and nobody in your squad says "back on my feet" while a guard carries them off.

**Talk that fits who's there** (found on the test bench)
- **Hive Prince lines are for Princes.** Drones could say them, and Princes could get lines meant for drones. Greenlanders and Scorchlanders no longer get each other's lines either.
- **Victory lines about people** aren't said over dead animals anymore.
- **Guards at a bail desk** no longer ask a shackled slave to state their business.
- **Guards don't talk to you like a visitor** while you're sitting in their cage: no greetings, no travel warnings, no errands, no "move along".
- **Lookouts** don't raise the alarm over somebody who can only crawl.
- **The Inquisitorium** no longer says "brother" twice in a row.

## Build 20261230dn (Steam release)

**Asking for news is a real exchange now, being a slave finally feels like it, and rivals stop growing legs.** Safe to update in the middle of a game.
It runs on Meitou 0.17.3 up to 0.72. Checked with automated tests on 0.59.2, 0.58 and 0.17.3, and by scripts in a real 0.59.2 game. Nobody has played it yet.

If Meitou says "Script mod not loaded: built for Meitou ..." after updating, unsubscribe, delete `steamapps/workshop/content/233860/3839368189`, then subscribe again. Steam can keep the old download.

**Ask for news**
- **No more progress bar.** The squad member closest to them asks out loud, and the answer comes a moment later.
- **People answer like who they are.** Holy Nation, Shek, Hivers, the United Cities, Tech Hunters, swampers and Skeletons each have their own way of saying it, and so do barmen, guards, traders, farmers, travelers and slaves.
- **"Nothing new" is a lot less common.** With no fresh news they may bring up a price on your head, your last big fight there, a rival who's after you, your name and title, a gang nearby, who their town is at odds with or where the next town is.
- **They remember you asked.** Ask again and you get something else, or a "You again?"

**Slaves and Rebirth**
- **Your enslaved people stop talking like travelers.** No more calling out Holy Nation patrols from inside Rebirth. Reported by Pengo1.
- **Guards stop treating your slaves like customers.** They don't offer them jobs, ask for donations or greet them like someone passing through. Runaways in shackles don't get small talk either.

**Rivals**
- **No more endless prosthetics.** A rival who lost a limb got a new one on the spot every time you took it. Now it's one refit per hunt. Reported by Jame.
- **No more rivals who can't fight.** One who lost their arms now gets iron ones if their weapon needs them. Also reported by Jame. A rival who's already on the way gets theirs the next time they come for you.
- **New setting, "Rival alerts".** On by default. Turn it off to keep rival messages off your screen. You can still read it all in History and the Atlas. Thanks to Strawma, who wrote it.

**Fixed**
- **Job targets stuck on "whereabouts unknown".** With the "Moving outlaw camps" test setting on, you never got word of where Mara Crust, Ned Potlid and the others were. Now you do, and the Jobs page tells you which area to head for until then. Reported by mayamuya and Artichs.
- **Naming your first character no longer shows up in History as a name change.** Reported by VolcanicThunder.
- **Your own squad no longer greets you like a stranger** ("You're with the Headtakers, aren't you").
- **An outlaw you put in a cage yourself** is no longer credited to the town guards.
- **History is tidier.** Sieges that were already over when you heard about them stay out of it, and so do repeats of the same Supply Lines sentence.
- **With Flesh and Fear,** the Fallen page says when somebody died of thirst, heat, cold or blood poisoning.

## Build 20261229dm (Steam release, hotfix)

**People you turn in no longer think they owe you.** It also adds a setting to turn off the "Word on the road" messages. Safe to update in the middle of a game.
It runs on Meitou 0.17.3 up to 0.72. Checked with automated tests on 0.57, 0.56 and 0.17.3, and the bounty and cage fixes were run in a real 0.57 game by a script. Nobody has played it yet.

If Meitou says "Script mod not loaded: built for Meitou ..." after updating, unsubscribe, delete `steamapps/workshop/content/233860/3839368189`, then subscribe again. Steam can keep the old download.

**Fixed**
- **Nobody thanks you for selling them.** If you bandaged someone who was dying and then turned them in for the bounty, they could still act like you had saved them. Now they owe you nothing once your squad turns them in, puts them in a cage, keeps them as a slave or knocks them out. Bandaging them again in the cage doesn't win them back. The same goes for a rival you bandaged and then handed over. Someone you turned in before this update may still feel grateful. Thanks to Jame for catching it.

**New**
- **You can turn off the "Word on the road" messages.** There's a new setting, "Word on the road alerts", on by default. Turn it off and the messages about faraway news, bounty hunters, outlaws and rivals stay off your screen. You can still read what happened in History or the Atlas, and nothing else changes. Thanks to Strawma, who wrote it.

## Build 20261229dl (Steam release)

**Rivals have a proper story now, with an ending. With the Excavation mod, three new outlaws live in caves.** Also: job targets are marked on your World Map, jailbreaks go down in History, and pursuers no longer go backward when you load a save.
It runs on Meitou 0.17.3 up to 0.72. Checked with automated tests on 0.57, 0.56 and 0.17.3, and by scripts in real Meitou games. Nobody has played it yet.

If Meitou says "Script mod not loaded: built for Meitou ..." after updating, unsubscribe, delete `steamapps/workshop/content/233860/3839368189`, then subscribe again. Steam can keep the old download.

**Rivals**
- **Mercy counts.** Leave a rival alive, or better, bandage them, and they may come back only to call it square. Some still fight you, but let your squad live once if they win. The rest just want you dead. Hit one who came in peace and the hunt is back on. Bandage a beaten enemy who was bleeding to death and they may be the one who comes back. (Needs Meitou 0.24 or later.)
- **A rival can have enough.** Put the same rival down four times in a row and they may give up for good, more likely each time. If you're still standing there when they get up, they'll tell you (Meitou 0.24 or later). If they beat you, the count starts over, and about one in five never gives up at all, so a rivalry can last the whole game. Hit one after they've quit and they're back for good.
- **Rivals may keep a lost arm or leg.** About a third of those who lose one to your squad take it with them and carry it when they come back. Its description says who took it, where and on what day. The rest leave it lying. Loot it or pick it up, and they'll have something to say about it. (Needs a Meitou newer than 0.17.3.)
- **Rivals from roaming squads come after you from anywhere.** Someone out of a wandering band used to wait where you left them until you came back that way, or until you loaded a save. Now they set out for you however far off you are. Needs Meitou 0.57 or later, which has a change we wrote for this. Thanks to Jame for the advice on it and to VlcekM for taking it in.
- **Your squad knows a rival when it sees one.** Somebody who was in the earlier fight speaks up when a rival is coming, and a rival you beat and left alive may throw it back at you.
- **Loading a save no longer sends pursuers back.** A bounty crew or rival you had already met, saved while it was on its way to you, turned up back where you last saw it. Now it carries on from where it had got to. This helps saves you already have.

**Caves (with [Excavation](https://steamcommunity.com/sharedfiles/filedetails/?id=3859655142))**
- **Three outlaws live underground.** Hettie Crale lets runaways think her cave is safe, then sells them. Wilmot Harrigan's farmers rob food caravans for him and go hungry while he hoards it. Dol-Ket is a Skeleton who thinks his cave is the whole world, so you must be a mistake. From day 4, once you've been in their part of the world, each picks an empty cave there, furnishes it and stays. There's talk of them, a job on each, and a note to find in each cave. Harrigan's boxes and barrels are full of food you can take, and Crale has two runaways locked in cages at the back of hers that you can free. Which cave it is changes from game to game. Without Excavation (2.0.6 or later) they aren't in the world at all. Thanks to LittleSauce, who makes Excavation, for adding what this needed.
- **A cave near your starting squad keeps its people.** For the first three days we keep the named outlaws' bands away from a new squad, and that could also empty a cave hideout one of those bands had moved into.

**New**
- **Easier to find who a job is about.** The Jobs tab now says which side of the town they were last seen on, not only which town, and marks them on the World Map. There's a setting for the marks ("Mark job targets on the world map"), on by default. Thanks to Rake - Draconus on Steam for asking.
- **Jailbreaks are remembered.** When one of your people breaks out of a town's cells, or somebody in your squad opens the cage for them, the History now says who, where and who opened it, once they've stayed free for an hour. The towns nearby talk about it, and a local may bring it up if they come back. Before, only bail, fines and served time were written down. Needs Meitou 0.26 or later. The idea came from reading DYLAN216's Better Imprisonment.
- **People you ask for news can tell you of a caravan.** With PZA's [Supply Lines](https://steamcommunity.com/sharedfiles/filedetails/?id=3853017634) 0.17.1 or later, someone may know of a caravan bound for a place you haven't found. Supply Lines marks it on your World Map, so you can follow it there. News you haven't heard comes first, and each town has such word once a day at most. PZA wrote this one.
- **The squad talks about its big moments.** A day or more after a last stand, a rival giving up, or a bail that cost 1,000 cats or more, two of your people may bring it up.

**Fixed**
- **Holy Nation guards no longer tell slaves they're free.** A guard letting a Rebirth slave out of a cage gave the speech meant for a prisoner whose time is up. Now only people who really are free to go hear it, there and in the other towns.
- **Bandits only mention your heavy pack if somebody in your squad has one.**
- **One guard no longer does all the talking.** Somebody who has just said something to you waits two game hours before starting on you again, so the talk is spread over the people around you. Warnings, news and answers still come at once. A person also keeps to one secret now in what they say to you unasked.
- **Children are treated as children.** With Mazal's Repopulate The Wasteland (0.38 or later) or Children of Kenshi, nobody starts one of our lines on a child, and children don't say them. They don't get nicknames, offer jobs, tell you news or become rivals, and bounty hunters and outlaws' men don't go after them. If all the adults are down, the hunters take their money and leave.
- **Babies from Children of Kenshi are no longer taken for wounded squadmates.** With that mod's 1.0 beta, a baby in the squad stopped your people using nicknames and could keep bounty hunters from bandaging anyone. Its first name isn't written up as a change of name either.
- **History keeps the bigger stories in a very large squad.** Once History is full (300 lines), first kills now make room before titles, rivals and losses do. When several of your people patch up the same person at once, it's one line instead of one for each medic.

## Build 20261228dk (Steam release)

**Bounty hunters who beat your whole squad now take money and patch one of you up.** Also: your squad fights back against them, only the host and admins can change this mod's settings on a server, and a lot of bugs are fixed.
It runs on Meitou 0.17.3 up to 0.65. Checked with automated tests on 0.55, 0.54 and 0.17.3, and by scripts in real Meitou games. Nobody has played it yet.

If Meitou says "Script mod not loaded: built for Meitou ..." after updating, unsubscribe, delete `steamapps/workshop/content/233860/3839368189`, then subscribe again. Steam can keep the old download.

**What changes in your game**
- **Losing to bounty hunters costs you.** They take half your cats, 5,000 at most, and leave. Beat that crew later and you get it back. This was off unless you turned it on. Now it's on for everyone. The switch is "Hunters rob a beaten squad" in Settings.
- **They don't leave you to bleed out.** If the whole squad is down, one of them with a first aid kit bandages whoever will wake up first, so that one can save the rest. It has its own switch, also on.
- **Your squad defends itself.** Against bounty crews your people just stood there unless you ordered them to attack. Now they fight back.
- **On a server, only the host and admins change this mod's settings** (Meitou 0.53 or later). Before, any player could change them for everyone. How your own window looks is still up to you. Thanks to Beep Tofuson for the Meitou side of it.

**New**
- **Exiles hold grudges.** Someone you exile from a town in the Fiefdom mod may come back for you with hired thugs. Jame's idea.
- **Guides who lied.** In the Excavation mod, a guide who leads you into a trap and gets away may come back too.
- **Recruit our outlaws.** With the mod Recruitable Prisoners, most of the 40 outlaws can be talked round once you have them in a cage. Asked for by PZA.
- **More bar talk:** 14 new topics for anyone in a bar. Someone traveling alone no longer shouts orders to a squad that isn't there.

**Fixed: rivals and bounties**
- Rivals you looted come back dressed. Thanks to Alcomancer.
- An outlaw you take a job on is placed near where you took the job, not at the far end of the map. Thanks to Sonsee.
- An outlaw who joined your squad is no longer announced as coming for you. Thanks to Jame.
- Hunters could pace one spot for hours, or get stuck behind a cliff or a locked door. Now they find a way round, break in where the game lets them, or wait outside.
- Some outlaw camps stood where nobody could walk to them.
- Caged outlaws no longer offer themselves as bodyguards.
- Children are never made rivals or asked to give out jobs.

**Fixed: everything else**
- On a server, another clan could give orders to your squads. That and three things a save forgot were fixed by TheIvoryDisaster.
- The Squad record button goes where you put it in Settings. Thanks to Jame.
- Hosting a game no longer resets your own window settings.
- In translated games, towns and factions have the names on your map, and the Squad record handles them properly.
- One siege told by two mods is told once, and one big fight is one line in History.
- Runaway slaves no longer shout the town news.

## Build 20261226dj (Steam release)

**Fixes the mod on Meitou 0.51.** The last build stopped at 0.50, so on 0.51 its script didn't load ("Script mod not loaded: built for Meitou ..."). This one runs on every Meitou
up to 0.60. Checked with automated tests and by scripts in real Meitou 0.51 games. Nobody has played it yet.

If you still see that message after updating, unsubscribe, delete `steamapps/workshop/content/233860/3839368189`, then subscribe again. Steam can keep the old download.

- **No more endless money.** With the script refused, any shopkeeper paid for any job, again and again. If the script ever can't load again, the people of this mod now stay quiet and
  pay nothing. Thanks to SMIDGE and Porkatree for the reports.
- **The Squad record button is back.** Since Meitou 0.48 the column of window buttons (INV, STA, MAP) shows two buttons from mods and you scroll for the rest. When ours was
  out of sight, the one at the top of the screen hid itself too. Now it stays.

New:
- **The mod in nine languages, by Beep Tofuson:** Russian, Simplified Chinese, Japanese, Korean, German, French, Spanish, Italian and Brazilian Portuguese. It follows your game's
  language. Some of the newest lines are still in English. If a line reads wrong, tell us.
- **You can tell a rival on sight.** A rival you've heard about has their name over their head (Meitou 0.34 or later). The switch is in Settings under Rivals. Jame's idea.
- **The story so far.** A rival's page in the Atlas now lists what happened between you, day by day.
- **Rivals of the wilds don't vanish any more** (Meitou 0.47 or later). The game used to clear them away once you were far off. Now they're kept while the grudge lasts.
- **Fits better with PZA's [Dustlife](https://steamcommunity.com/sharedfiles/filedetails/?id=3861739608).** War news leaves room for other talk, nobody says their own town fell while it stands, and sieges are followed for as long as they last.

Also fixed:
- Squadmates no longer treat your own animal, or a trader's pack beast, as wildlife.
- Prisoners you let out of a cage beside you are no longer called out as an enemy patrol.
- A day of stealing in one town is one line in History. A rival held up on the way is told once. News about your own outpost isn't told twice.
- Raiders sitting in your cages were beaten by you, and History says so.
- After a fight, History names five of a big squad and counts the rest. The fallen are always named.
- The drone who gives the Hive job no longer answers as the worker he sent you to find. Three more jobs had the same fault.
- News from other mods says "cactus", not "food.cactus".

## Build 20261223di (Steam release)

The big one. Checked with automated tests and by scripts in real Meitou games, including loading a save from the last build, but nobody has played it yet.

New:
- **Prisoners matter.** On by default. Keep a named Dust Bandit leader in your cage and after a day their gang may come to break them out. Kral's Chosen may
  attack your gate for Maruka Tal-Khesh, and Sand Ninjas may slip in for Sayo of the Grey Ribbon. The Western Hive sends an envoy to buy back its Queen.
  Switches are in Settings under Prisoners. If you had picked Light or Record only, they stay off, and so do the nicknames.
- **Squad nicknames.** On by default. Squadmates call each other by names they've earned: Kipper for the one who's always flat out, Garru for the one who
  carries everybody home. A couple a day at most.
- **Five wanted outlaws show up at last.** Hask Morrow, Ilsa Hearthmourn, Aldric Roane, Tchik of Seven Voices and Veth of the Closed Hand had contracts, but
  were never in the world. Morrow, Hearthmourn, Roane, Hodd Crake and Pyke Ludlow now attack your squad on sight, outside towns and if you don't outnumber them.
- **People speak Russian.** Play Kenshi in Russian and the people of this mod speak it too. Nobody has proofread it yet and some short lines are still in
  English, so tell us what reads wrong. Thanks to Beep Tofuson, who did the translation and the code behind it.
- **Rivals go by their own name.** The bandit who lost a leg to you is just Fitch, and the news says why Fitch wants you. One in ten still gets a name like
  Fitch Crutch. Jame's idea.
- **Criers in more towns:** Deadcat's fishing villages, Flotsam Village, Mongrel, and every Tech Hunter waystation.
- **A framed look for the Squad record.** In Settings. grizz's idea.
- **Off until you turn them on** (Settings, search "test"): hunters who rob you and leave, your own bar with Jame's
  [Building Variety](https://steamcommunity.com/sharedfiles/filedetails/?id=3846561746), visitors who notice how you build, trampled ground at outlaw camps, and
  named outlaws who get the blame for caravan raids in PZA's [Supply Lines](https://steamcommunity.com/sharedfiles/filedetails/?id=3853017634).

Fixed:
- **Tora knows about the duel.** Once a gate guard has told you the terms, call her out or walk away. Thanks to Sonsee.
- **Jobs you can find.** About a dozen jobs were so picky about who offers them that almost nobody did. Thanks to Sonsee.
- **One person in a squad has the work,** and holding Alt in a crowd is lighter. Thanks to Jame.
- **Rescuers, traders and envoys arrive.** They turned back after three days, or stopped at the edge of your outpost. Rescuers can open the cage now, and the
  Hive really pays.
- **Hand an outlaw in at any police desk and the contract is settled.** One live outlaw pays once.
- **Jailed means jailed.** An outlaw you knock out and put down isn't a prisoner, and one who gets out is really out.
- **Works in games that aren't in English.** Much of the mod didn't know the translated names of factions. From a player's save.
- **Fights are counted fairly.** Running from a lost fight isn't a win, and avenging a squadmate takes the one who killed them.
- **People say what they were meant to.** Lookouts call out bandits, bandits have words when they spot you, and people you saved thank you.
- **A beaten band that says it won't fight keeps to it,** for half a day or until you hit them. An outlaw's men wait outside town.
- **Trouble at a guild's shop stays the town's business,** so paying the fine helps again.
- **Rivals don't vanish** when their gang is off in the wilds. From a player's save.
- **Personal errands are paid by whoever asked.** The Jobs page says who. From a player's log.
- **"Ask for news" works in multiplayer** and says more. Thanks to Mask.
- **Nobody holds it against you when nobody saw.** Looting the dead and missing goods need a witness. Bric3d's idea.
- **An import tells you which jobs it ended.** Thanks to Geotanasy.
- **The History keeps the good parts,** and remembers who got carried off. From players' saves.
- **Extra Inventory Sections:** the neck slot no longer covers Hands. From a player's report.
- **[Open Arms](https://steamcommunity.com/sharedfiles/filedetails/?id=3849771364):** a captive let out to work is still your captive.
- **Recruits tell you when you've no room,** and nobody blesses Skeletons or calls every prisoner "he".
- **Multiplayer:** prisoners last through a server restart, and your settings stay yours.
- **Runs on Meitou up to 0.50.** Checked on 0.46.2, the newest.
- **For mod makers:** API version 9, see MODDER_API.md.

## Build 20261223di in full

The change note above is short because Steam allows 8,000 characters.

- **Prisoners matter now.** On by default for everyone. Keep a named Dust Bandit leader in your cage and after a day their gang may come to break them out.
  Kral's Chosen may attack your gate for Maruka Tal-Khesh, and Sand Ninjas may slip in for Sayo of the Grey Ribbon. The Western Hive sends an envoy to
  ransom its Queen, and freed captives are walked home. Each part has its own switch in Settings, under Prisoners. If you had picked Light or Record
  only, they stay off, and so do the nicknames.
- **Squad nicknames.** On by default. Squadmates who've been together a while call each other by names they've earned: Kipper for the one who's always flat
  out, Garru for the one who carries everybody home, Spare Parts for four robotic limbs. A couple a day at most, never in the days after a death, and
  not while someone is hurt, caged or taken.
- **Five wanted outlaws show up at last, and they're after you.** Hask Morrow, Ilsa Hearthmourn, Aldric Roane, Tchik of Seven Voices and Veth of the Closed
  Hand had contracts and stories, but their gangs were always made with nobody in them. Morrow, Hearthmourn, Roane, Hodd Crake and Pyke Ludlow also used to
  walk right past you. Now they threaten your squad and attack. They leave everyone else alone, and won't start on a squad bigger than theirs.
- **Rivals go by their own name.** The bandit who lost a leg to you is just Fitch now, and the news says "Fitch, who lost a leg to your squad". About one in
  ten still gets a name like Fitch Crutch. Rivals already in your save keep the name they have. Jame's idea.
- **A beaten band that says it won't fight keeps to it,** for half a day or until you hit them.
- **Hand an outlaw in at any police desk and the contract on them is settled.** One live outlaw pays once.
- **People say what they were meant to.** A lot of lines never came up. Lookouts now call out the bandits who attack anyone they meet. Those bandits have
  their own words when they spot you. People you freed or saved thank you when you meet again. Someone who lost an arm in a town remembers it on coming
  back. And a faction that likes you doesn't go quiet on you.
- **Fights are counted fairly.** Running from a lost fight isn't a win. Avenging a squadmate takes the one who killed them, not any Dust Bandit. And you
  broke a march only if your squad put down at least three of them.
- **Trouble at a guild's shop stays the town's business.** Stealing from one used to hand the town's whole grudge to the guild, so paying the fine or doing
  your time no longer helped.
- **An outlaw's men wait outside town.** They used to follow you in and die to the guards.
- **Longer jobs that end with a wanted outlaw tell you where to look,** and that outlaw is somewhere to be found. Marta Cull and The Convoy on the Tide
  Line, for one.
- **An outlaw you knock out and put down isn't a prisoner.** They only count as jailed in chains or a cage. If one gets out, whoever took over the gang
  steps down after a few hours.
- **Criers in more towns.** Deadcat's fishing villages, Flotsam Village and Mongrel have news of their own now, and Tech Hunter waystations call out every
  time instead of half of it.
- **Traders who stop at your outpost on their way to somewhere else count as visitors now.** Until now only ones who set out for your outpost did, so some
  never made "first trader" on its Atlas page or took an offered guest bed.
- **Your first bar, keep or hive mound goes on the record.** The first Swamp Bar, Swamp Inn, Hive Queen's Mound, Ancient Keep, Desert Manor, Stepped Keep
  and metal Watchtower at each outpost gets a line in History and on its Atlas page. Ones you built before this show on the page without a day.
- **A framed look for the Squad record.** In Settings, "Squad record window look", pick Framed for a shadowed frame and a parchment title band. Vanilla stays
  the default. grizz's idea.
- **New to try, off until you turn them on** (Settings, search "test"):
  - **Hunters rob you and leave.** Bounty crews and the men an outlaw sends take half your cats, 5,000 at most, when they beat you, and walk away. Beat them
    before they get away and you get it back. With it off they stay on you, as before.
  - **Your own bar.** Build a Swamp Bar or Swamp Inn from Jame's
    [Building Variety](https://steamcommunity.com/sharedfiles/filedetails/?id=3846561746) and squadmates inside talk over a drink. If the town and the bar are
    open to the public and there's a stool free, one or two people from a visiting trade party come in for an hour. No money, no bonuses. Visitors need
    Meitou 0.23 or newer.
  - **Visitors notice how you build.** Hivers think your hive mound looks like home, and the Holy Nation has opinions about it. Once a day at most.
  - **Outlaw camps leave a mark.** With moving outlaw camps on, the ground under a camp is trampled dirt and stays bare for three days after they leave.
    Needs Meitou 0.27 or newer. It's kept in your save, so turn "Trampled ground at outlaw camps" off and save before you remove the mod.
  - **Named outlaws get the blame for caravan raids.** With PZA's
    [Supply Lines](https://steamcommunity.com/sharedfiles/filedetails/?id=3853017634), people say whose lot raided a caravan, and the price on that outlaw grows.

- **Tora knows about the duel.** The Shek sent you to duel Tora the Fearless, and she had nothing to say about it. Once a gate guard has told you the terms, talk
  to her and she answers: call her out and it's a fight, or walk away. The guard now tells you where she lives, too. Her people still fight beside her. Thanks to Sonsee.
- **Jobs you can find.** Tora's duel and about a dozen other jobs were so picky about who offers them that almost nobody did. Thanks to Sonsee.
- **One person in a squad has the work.** Everyone in a squad used to offer you jobs and contracts. Now it's their leader, or one of them if the leader can't.
  Holding Alt has less to work out in a crowd, too. Thanks to Jame.
- **People speak Russian.** Play Kenshi in Russian and the people of this mod now speak it too: jobs, rumors, rivals and your own squad. Nobody has proofread it
  yet, so if a line reads wrong, tell us which one and it gets fixed. A few lines, mostly short ones over people's heads, are still in English. More languages are planned. Thanks to Beep Tofuson,
  who did the translation and the code behind it.

- **People really come for your prisoners.** A gang only sent a rescue party if your squad had met whoever sent it, so almost none ever set out.
  Those that did stood outside a locked cage with no way in. Now they come, they cut the lock if nobody can pick it, and you hear about it.

- **Recruits tell you when you've no room.** Talk to one of our twelve recruits with a full squad and they used to say nothing at all.
- **The Holy Nation doesn't bless Skeletons.** A few friendly greetings reached them too. Mercenaries also have more to say than two lines.
- **People talk about your prisoner, whoever it is.** Buyers, bandits, bounty desks and your own squad called everyone you carried "he", women too.
- **Rescuers from far away actually arrive.** Anyone walking to your outpost, be it a gang, a trader with news or the Hive's envoy, turned back after
  three days however far they had to come. You could be told a gang was marching on you and never see them. They now get as long as the walk takes.
- **The Western Hive really pays for its Queen.** While she's in your cage the game keeps every Hive caravan at home, so the envoy never set out,
  and one who did had spent the ransom money on the way. Now the Hive sends an envoy, or a go-between if it can't, they ask you about her, they pay,
  and they walk her home. Whoever is walked home gets there even when the last of their guards is dead.

- **The envoy waits for your answer.** Save and load while an envoy stood there with the ransom and they walked off home with it. On the way to the
  cage they took one step a second. And handing the Queen over from too far away now tells you to come closer. If nobody meets the envoy, the Hive sends
  another three days later.

- **Multiplayer: prisoners last through a restart.** A server that loaded its save wrote off everyone in your cages as missing, and sent away whoever
  was on the road for them.

- **Traders carry news again.** They stopped at the edge of your outpost, turned around and left. Now they come up to your squad and tell you.

- **Outlaws are at their own camps.** Wandering squads could take the leader first, which left a gang with nobody to lead it.

- **Nobody says you've been north unless you have.** Some people talked about your trip to the cannibals or the Fog Islands on day one. Now they
  only do once your squad has been there. Squadmates also stop complaining about the acid rain and the dust a while after they've said it once, and
  nobody barefoot complains about boots.

- **Two deserters stopped preaching.** Hask Morrow and Aldric Roane walked away from the Holy Nation but still quoted Okran at everyone. And your own
  squad no longer wonders what your own prisoner did.

- **Multiplayer: your settings stay yours.** Joining a server put its settings into your own single player game. Settings you change while hosting
  are saved now, and a dedicated server keeps its own through a restart.

- **A squad's home is a house.** The Squads tab offered whatever you built closest to them, even a prisoner cage.

- **Two towns with one name.** When the Fogmen take a village, the news says which one: "Hive Village near Stack".

- **The Atlas doesn't count empty lists.** A page could say "Places (1)" with nothing under it.

- **Works properly in games that aren't in English.** With a translation on, the world has other names for its factions, and much of the mod
  didn't recognize them: titles for killing one kind of enemy never came, nobody talked about the wars, Dust and Starving Bandit rivals could never
  be won over, and prices, warnings and some lines fell back to the plain ones. Kills you already have count.
  From a player's save.

- **"Ask for news" works in multiplayer.** The question never reached the server, so nobody answered. Thanks to Mask, who noticed.

- **"Ask for news" only shows on people who can answer.** Someone who never speaks in the base game, like Scraphouse's Soldierbot Guards, still had
  it and said nothing.

- **An outlaw who gets out of jail is really out.** They went on counting as jailed for good, so their raids and contracts stopped and someone else
  could take over their gang. And nobody is "free again" while still out cold on the floor. From a player's save.

- **Two rivals won't share a nickname so easily.** Each has a second one now, so Flint the Unbowed can be followed by Edda the Unbroken. And a kill
  goes into the History when it happened, not after things that came later. From a player's save.

- **The neck slot no longer covers the Hands slot with Extra Inventory Sections.** With that mod on, keepsakes and charms go in its own neck
  slot, and a right click puts them there. Anything already worn in ours moves across when you load your save, even with a full bag. Charms
  worn there show on your character too. From a player's report.

- **Rivals don't vanish.** A rival whose gang was somewhere off in the wilds could be written off as "never seen again" half a day after they
  were due back. Now they get up to ten days to turn up. From a player's save.

- **Nobody holds it against you when nobody saw.** Picking over the dead near a town only counts if one of its people is close and can see you.
  Goods that go missing with no witness are only blamed on you if the town already knows you for trouble. And no town cares what you take off
  a dead Fogman. Bric3d's idea.

- **Ask for news gets you some.** With nothing else going on, people tell you which outlaws are out raiding or taking on men nearby, instead of
  "Same as ever." From a player's log.

- **The History keeps the good parts.** Scuffles nobody won aren't written down, the same rescue isn't told over and over, and when the History is
  full, everyday fights drop off before the big moments do. From a player's save.

- **Shek who serve the Kingdom don't talk like exiles.** Some guards in Squin had a message for home that they "couldn't carry" themselves. From a
  player's log.

- **Gossip says who it's about.** Around 150 tavern rumors talked about "he" or "she" and never gave a name. They do now. From players' logs.

- **Personal errands go back to whoever asked.** If the Undertaker in Mongrel gives you a job, the Undertaker pays for it, not the nearest guard.
  The Jobs page says who to see. If they're dead, jailed or nowhere to be found in their town, anyone like them will do. From a player's log.

- **The History remembers who got carried off.** When Fogmen or slavers drag a squadmate away it goes in the History, along with who got them back.
  From a player's log.

- **One line when a faction can't make up its mind.** A faction that turns on you, warms to you and turns again on the same day gets one line in the
  History, not three. From a player's save.

- **Mongrel's guards have more to say,** and nobody in Mongrel talks about the town as somewhere they've only heard of. From a player's log.

- **An import tells you which jobs it ended.** Importing a save starts every job over, and the open ones went without a word. Now a message names
  them, and the History keeps the list. Thanks to Geotanasy for the report.

- **Works better with Open Arms.** A captive your overseer lets out to work each morning is still your captive: no more "released" and "taken alive"
  every day. Your squad stops calling out your own slaves as enemies, beating one isn't a won fight, and an outlaw you sell has "a new master"
  instead of being taken on the road.

- **Runs on Meitou up to 0.50.** Checked on Meitou 0.46.2, the newest release.

- **For mod makers: API version 9.** A mod can say which squads are its guests, so TWR leaves them alone the way it does Bathhouse's and House
  of Pancakes', and can let them join in bar talk. It can also read the live news. Details in `MODDER_API.md`.

- **People leave a guest or a card game in peace.** Bathhouse's and House of Pancakes' guests, and anyone at a card table in PZA's Minigames, could
  still get remarks from passers-by. Our lines leave them be now.

- **A dozen remarks called whoever was listening "a man".** They fit anyone now.

## Build 20261222dh (Steam release)

Fixes only this time. Checked with automated tests, including loading a save from the last build, but not play tested yet.

- **The twelve recruits can be hired again.** Venna Marsh and the others only had small talk, so nobody could take them on. You pay when
  they join, and their own jobs come up once they're with you.

- **Prisoners talk to you.** People in cages had lines of their own that never came up. Captured leaders such as the Phoenix, Tinfist and
  Tengu have plenty to say now.

- **Nobody hires you to kill the dead.** Jobs and contracts on an outlaw stop once they're dead. New contracts also stop while they're in
  someone else's cell or in your squad. If someone else kills your target after you've taken the job, the Jobs page tells you.

- **15 jobs and 8 outlaw contracts nobody offered can be found again.** Among them are Books for the University, Bread for a Stranger, The
  Convoy on the Tide Line, Hemp for the Den, The Meat Lord's Table and the contracts on Hodd Crake, Ulla Weeper, Pim Sillery and Teodric
  Clackjaw. The Hounds pass on the Swamp's work, any Cannibal Hunter who isn't leading a squad has the hunters' work, and freelance Bounty
  Hunters have the Mercenary Guild's. Found in a check of every job after Sonsee's reports.

- **Any hive merchant can point you to the Fog Prince.** The step "Ask a hive merchant" in Why the Fogmen Take the Living only worked on a
  few caravan leaders. Thanks to Sonsee for the report.

- **The Fogmen job pays, and talk about a Fog Prince you killed stops.** Meitou doesn't remember which Fog Prince died, so TWR does.

- **"Ask a drifter" works across the wastes.** Four job steps only reached one plastic surgeon.

- **People who don't speak in the base game don't speak in TWR.** Fogmen, Shrieking Bandits, the Fishmen, thralls, the Skeleton Legion and
  the silent leaders of the Ashlands had been given spoken lines. They keep their own noises now.

- **No more lines for everybody.** Acid rain, burning gas, a lost limb and getting back up used one shared set for every people in the
  world. Only the plain-spoken factions use it now, and the hives have their own.

- **Training dummies: a warning first.** Guards attacked the moment you touched someone's dummy. Now you get warned, as in the base game.

- **Nobody warns of an attack when it's only a visitor.** Prayer Day, the tax man, Shek tribute and hive traders set off warnings that an
  army was heading for your base.

- **Being looked at no longer costs you.** Remarks from people who saw your squad could take standing off you or add thousands to your
  bounty, again and again. They don't anymore.

- **Co-op no longer overwrites your own settings.** Changing one of your settings on a friend's server saved the server's settings over
  yours.

- **An outlaw in chains sends nobody after you.** Outlaws taken by slavers could still send men to settle the score.

- **Gifts can't vanish.** If your bag is full, the gift lands at your feet, and a message says what you got.

- **People keep up with the news.** They stop drinking to a death "tonight" months later, talking about a dead or jailed leader as if
  nothing happened, and telling you where to hire someone who already walks with you.

- **Tips about outlaws point to the right region.** Several sent you to a place the outlaw never goes.

- **Big Grim, Esata and the Phoenix get to their own business first.** Our small talk could come up in its place.

- **The same speech doesn't come back every few minutes.** Beggars, town moods, reputation warnings and outlaw news wait hours or days.

- **Lines that fit.** Cannibal Hunters don't talk like cannibals, Ilsa Hearthmourn no longer sells peace, job givers don't call a Shek
  "flatskin", Skeletons don't ask for bandages, nobody chats at the bar in the middle of a fight, and a town that's hunting you doesn't greet
  you like its best friend.

- **Eleven quiet errands depend on how you're seen.** People whose faction dislikes the squad keep them to themselves.

- **Your squad gets it right.** They don't look for a bar in a wolf den, they mourn people by the name you gave them, and keepsakes don't
  say "Not yet avenged" about someone who starved.

- **The Atlas has its people right.** It named the wrong side for two outlaws, described three people wrong, kept dead rulers on a town's
  page and gave away hidden bosses.

- **With Raid Commander, a beaten raid is told under your base's name.** History named a random town.

- **Settings are filed under the right headings.** Most used to sit under "Squad record".

- **Quieter log.txt.** A drawing fault is logged once and not every frame, and the "game data problems" from TWR's own records are gone.

## Build 20261221dg (Steam release)

- **The What's active tab opens again.** With "Panel icons" off, which is the default, opening What's active in the Squad record made
  the whole window vanish, and it stayed gone each time you reopened it. TWR gave each running feature an empty icon, and Meitou
  can't draw an empty icon. Running features now get no icon unless Panel icons is on. Thanks to grizz for the report.

- **Three jobs can be finished again, and lines nobody could say are gone.** Some jobs and lines were given to factions that exist in
  the game's files but have nobody in them, so they never came up. Why the Fogmen Take the Living was stuck at "Ask a Fisher": a Mongrel
  guard now tells you about the poles. The Convoy on the Tide Line now starts with the drifter who found the wagons, The Missing Walkers
  is offered by Nomads, and Cuddy Pell's bounty is posted by the Traders Guild. If you're stuck at the old step, go to the new speaker. 28
  lines for factions nobody belongs to were removed, and a new check stops this from happening again. Thanks to Sonsee for the report.

- **A rival is only "waiting outside town" once they're there.** With your squad in a town, a rival coming for you was announced as
  waiting outside it right away, even while they were still 11 km off on the road. You now hear it when they reach the town's edge.
  Thanks to grizz for the log.

- **Bandit talk reads your standing again.** Bandit gangs' toll and parley offers, and hungry bandits begging for food, never came up:
  their check read the gang's standing with itself. They now come up when the gang is wary of you but not out for blood. Starving
  Bandits no longer greet everyone as "the one who fed us", people with doubts about their own faction confide only in a squad it
  trusts, and guild license offers skip a squad the guild dislikes.

- **Rivals leave other mods' caravans alone.** If someone from a [Supply Lines](https://steamcommunity.com/sharedfiles/filedetails/?id=3853017634)
  caravan became your rival, TWR could take over the whole caravan to chase you while Supply Lines was still driving it to the next town,
  and the rival could vanish when the caravan arrived. TWR now leaves any party another mod is driving to that mod, and the rival comes for
  you on their own once they're free of it. Found by reading Supply Lines' code, not seen in play.

- **Townsfolk talk about how their town is doing.** With [Supply Lines](https://steamcommunity.com/sharedfiles/filedetails/?id=3853017634)
  running, ask a local for news and they'll tell you if their town is under siege or going hungry, if food has gotten expensive, or if
  the shops can't get building materials, iron or weapons. A siege or hunger comes up before news from the roads. Each comes up once
  every half day per town. Nothing changes without Supply Lines.

- **Rivals and bounty crews will stay clear of sieges.** Supply Lines gets its sieges from PZA's Dustlife, which isn't out yet. Once it is,
  a rival or crew waiting outside a besieged village for your squad to leave waits past the besiegers instead of among them. Towns
  already had room.

- **Rivals from wild squads can come after you (needs a Meitou update).** A rival who was part of a squad roaming the wilds had no party
  TWR could send, so off screen they just stayed put and their return date passed. Once Meitou adds the change we've sent them, that squad
  becomes the rival's own party and comes after you like any other. Until then nothing changes.

- **Runs on Meitou up to 0.47.** Checked on Meitou 0.43, the newest release.

## Build 20261220de (Steam release)

- **No more Skin Bandit gangs next to the Hub.** Aldous Peel and his Skin Bandits spawned in Skinner's Roam, right by the Hub, and
  once Peel was out his henchmen kept spawning there on their own. Vanilla only has Skin Bandit patrols in the Sonorous Dark, so that's
  where he stays now. Thanks to Lambda! for the report and for digging through the save to find it. Three other outlaws were checked
  the same way and moved out of starting areas: Elric Vosk's mercenaries leave the Border Zone, Teodric Clackjaw's Crab Raiders leave
  the Howler Maze next to Heng, and Pim Sillery and Hollis Gantry no longer fill the Central and Empire zones, where they made up most
  of the wild squads. A camp already standing in a region its outlaw left goes back to the outlaw's own ground once no one is watching.
- **Skin Bandit talk points at the Sonorous Dark.** Your squad's uneasy lines about skinners (the smiling figure on the ridge, the
  neat pair of boots by the track) now play when you enter the Sonorous Dark instead of Skinner's Roam, and bar rumors about the Skin
  Bandits place them there too. Vanilla's Skin Bandits live in the Sonorous Dark, not in Skinner's Roam.
- **Fits Excavation.** Excavation fills dug caves with the region's squads, which can include a TWR outlaw's gang. TWR no longer takes
  such a cave crew for the outlaw's own camp and drags it out of the cave.
- **Caravan traders trade again.** Clicking Trade on a Traders Guild caravan boss could bring up a TWR job offer instead of the trade
  window, every time, until you took the job (and sometimes a second one after it). Meitou plays a trader's talk line before trading,
  and the check meant to keep job offers off traders missed caravans. Nobody who sells offers work now. The caravan's guards still do.
  Thanks to Remurr for the report.
- **Lines fit who hears them.** Shek, Hivers and skeletons are no longer called "flatskin" to their faces: Shek speakers now use the
  game's own word, which picks "outsider" or "outcast" for a Shek, "tin man" for a skeleton, "bug man" for a Hiver and earned titles
  when you have them. Holy Nation officials speak to a woman as the Holy Nation does ("woman", "child") instead of calling her
  "brother". Others say brother or sister to match. Skin Bandit threats about your skin go only to humans, as their lore has it, and
  skeletons no longer hear about blood or eating. Lines that assumed a squad of several ("all of you", "your friends") were reworded
  where a lone traveler hears them. About 120 lines in all.
- **Rivals from far off get the time to walk to you.** A hunt gave up after four days whatever the distance, which at walking pace is
  about 26 km. It now lasts the walk and two days more.
- **A rival still out there isn't written off.** One whose party the game had stored out of sight could be called lost ("nobody has
  seen them in days") while still on its roster. Not any more.
- **A rival's camp is no longer hidden until you leave.** When a fight cost a rival's camp most of its people, the game held it back
  until your squad left the area, even after TWR kept the rival's people in it. That hold now comes off too.
- **Rivals and bounty crews walk around rocks and cliffs off screen.** When the game left a hunting party standing, TWR walked it on
  by hand, but only straight at you or a few meters to either side, so a wide rock or cliff stopped it for hours (one rival stood
  2 km out for ten game hours). It now walks around it.
- **Rivals from a wild squad now come at you.** A rival made from a squad that roams a stretch of the wilds (not a traveling party)
  had nothing sending them once the hunt began: they stood with their crew and fought whoever passed. In the world they now go for
  the nearest squad member outside a town. F10 no longer calls such a rival "off screen" while they stand next to you, and past
  their recovery date it says "due back" instead of "back in 0.0 days".
- **"Ask for news" is gone from animals again.** It came back on bulls, goats and pack beasts with newer Meitou, which now gives
  animals a body in the menu, and TWR used the missing body to spot an animal. It now reads Meitou's own animal flag.
- **Atlas:** someone named in news you've heard now shows on the People list. Every town was talking about slavers taking Rennik Salt
  while he stayed off the list.


## Build 20261220dc (Steam hotfix)

- **Bounty hunters and rivals wait at the edge of town, not miles away.** While your squad was in a town, a crew or rival that was
  still far off stopped dead wherever it was, sometimes 7 km out, until it gave up. Now it comes on to the town's edge and waits there.
  Bounty crews also go after squad members working outside town, as rivals already did, instead of waiting while anyone is inside.
  Found in a player's log (Meitou #3077).
- **Cleaner logs.** Three lines that filled play logs are gone or trimmed (kill credit lost to someone else, a crier with nothing to
  say, a game value set to what it already was), and a rival whose hunt is on hold now logs why.

## Build 20261219db (Steam release)

- **The Atlas tab opens again** for squads that have met two factions with the same name (the game has several called Drifters).
  Thanks to Kalen for the log.
- **Graves are off by default.** The Stone Grave, Cairn and Memorial can only be placed with "Build graves" turned on in the mod's
  settings. Graves you already built stay, and the keepsake no longer suggests building one while it's off. Very old Meitou versions
  can't block them, so there the setting does nothing.
- **Ready for newer Meitou.** Checked on Meitou 0.38.1, and TWR now loads on Meitou up to 0.44.
- **Rivals reach you more often.** A hunting rival skips fights on the road while off screen (on Meitou versions with that hook), and
  on screen they're kept alive if something else knocks them down, until your squad hits them. A rival whose camp lost most of its people
  stays in it when the game rebuilds the camp, so their hunt can still reach you. Thanks to Jame and Bric3d for the reports.
- **Rivals in chains.** A rival takes off their shackles before coming back, and an escaped slave lies low for a while first. You also
  hear when a rival is held up, has lost your trail or is waiting outside town. Thanks to grizz8006 and Jame.
- **Sparring.** Prisoner bouts from the Sparring mod count as sport: no rival and no heat. Thanks to Gegionek.
- **Only guards notice contraband.** Townsfolk, slavers and priests no longer "spot" illegal goods in your pack and set off the
  "discovered smuggling" notice over and over. Gate guards, city guards, scouts, police, paladins and inquisitors still can, the same
  people who search you in the base game. Thanks to Jame for the report.
- **Leaders and bosses react to your standing.** About 40 of them (Esata, Phoenix, Tengu, Tinfist, Moll, Big Grim and more) have
  hostile, wary, respected and friendly lines. Only the friendliest ones ever played before, even if their faction hated you. Now they match how their faction
  sees you.
- **Errand givers remember you.** After you finish one of the courier errands (the knotted cord, the sealed note and the rest), the
  person who gave it greets you once the next time you're back in their town, and may pass on some news or a few cats.
- **Works better with Living Voices.** With Living Voices on, TWR's squad lines after a fight and during first aid turn off so you don't
  get two lines for the same moment. TWR still has a lone survivor talk after a fight and keeps its lines for lost limbs, empty kits
  and the like.
- **Works with Skill Level Up Info.** With that mod on, TWR's skill level notices turn off so you don't get two for every level, same as
  with Level Up Notify. Standing notices stay.
- **Skin Bandits and the United Heroes League check your standing too.** Skin Bandits you've been cutting down now say so, and
  League members only call you citizen once they like you.
- **Fogmen don't talk.** They only scream, hum and eat, like in the base game. Lines that gave them words are gone.
- **Co-op duels (Meitou 0.38).** A friendly duel between two players' fighters counts as sport. The loser doesn't become a rival and
  nobody gets heat.
- **Carrying your own.** Carrying a downed squadmate no longer gets you called a slaver, or treated as carrying a captive, by
  Anti-Slavers and others.
- **Lookouts** warn about animals with animal lines instead of "someone's coming". Every faction now has at least six warnings
  (United Cities samurai ten), and they fit who's coming: Gutters are Beak Things that eat the fallen, Reavers want conscripts,
  Manhunters sell people as runaway slaves.
- Skill-up notices no longer show for a squadmate who has died. Lines about the night only play at night.
- Rumors passed on in town no longer run a quote into "Folk round here say".
- Shorter logs: the same item stolen again and again, the outlaw list and the feature list after each load each take one line.
- Rivals only announce a hunt when the game can find them or their party.
- Lookouts have six ways to warn you about Swamp Ninjas. They no longer assume the ninjas are hiding in reeds.
- The squad waits two in-game hours before repeating its acid rain warning. Thanks to grizz8006 for the log.
- Outpost visitors now use their standing with your squad for 30 greetings and offers. Guild traders ask about permits without assuming you lack one. Skeletons and Black Dragon Ninjas keep their own lines.

## Build 20261218cz (Steam release)

- **Holy Nation patrols.** Paladins and Holy Sentinels no longer tell Hivers and Shek to do a smaller job first.
  Casual talk waits while a patrol has a challenge open. You can still hand in existing jobs. Thanks to Bric3d for the logs.
- **Rivals and the Manhunters.** Rivals pause the hunt while they or anyone in their party is captive.
  The Atlas shows when a rival is enslaved, on the run or waiting for captured companions. Once the party is free,
  an escaped rival can hunt you again. Thanks to Bric3d for the report and save.
- **Jobs say where to go.** Twelve contracts now give clearer directions. For example, the Jobs tab tells you which towns
  have a farm shop for Boss Simion's job. If the target is already dead or your prisoner, it shows which step to finish
  before reporting back. Thanks to Geotanasy for the report.
- **Pacifiers** keep their peace talks available when you have a lead on the Dust King. They still accept valid contract targets.
- **Captives** can talk about camp life without giving shopping tips or pointing you to distant Pacifiers.
- **Outposts.** United Cities, Holy Nation and Shek remarks now reflect your standing, including United Cities warnings about illegal construction.
- **Amputations 1.2.0.** TWR recognizes surgery on Meitou 0.33 again, so losing a limb on the operating table leaves no grudge against the town.
- **Husbandry.** With animal companion records enabled, pups born into your squad appear in History even when the hitching post is full.
- **For mod authors.** The Rivals API reports `PursuitPaused` so other mods can skip road warnings while a hunt is on hold.
- **Meitou compatibility.** Tested through 0.35.0. The manifest allows versions through 0.40.x. Versions after 0.35.0 are untested.

## Build 20261216cy (Steam release)

- **Meitou compatibility.** TWR loads on Meitou 0.31 and 0.32. The new version cap allows later Meitou releases through 0.36.x.
- **Windows bug reports.** The log ZIP includes Meitou's dialogue log when it is available. Thanks to Shroomma for the report and save.

## Build 20261215cx (Steam release)

- **Works on Meitou 0.30.** TWR wouldn't load on Meitou 0.30 only because its version cap stopped below it. Nothing in 0.30 breaks it
  (a build and tests on 0.30.0 to 0.30.2, not a play test). TWR now loads on Meitou 0.17.3 through 0.30.x.
- **House of Pancakes:** guests seated at your restaurant are left alone, as Bathhouse's customers already were. They don't answer Ask
  for news, lookouts don't call them out, and TWR's barks and bar talk skip them until they leave.
- **Apprenticeship's skill names:** "Crossbow Smith" and "Engineer" now read as crossbow smithing and engineering in the Squad Record
  and in town talk about masters. Older Apprenticeship builds' names still work. TWR's own skill-up notices use the skill screen's
  names too ("Crossbow Smith", was "Bow Smith"; "Engineer", was "Engineering").
- **Husbandry:** with companion records on, an animal recalled and summoned through a Beast Capsule keeps its record and fight history.
- **Multiplayer:** players can use prisoner deals, offer guest beds and answer rival recruitment offers from their own game (the host
  checks the choice is still open), and see the custody status of verified captives. Graves work for players too: who a grave is for,
  the epitaph, choosing another name, and the Memorial's piece. Use the same TWR build on the host and every player's game. Tested in
  test worlds, not in a real multiplayer game yet.
- **Graves:** the skeleton leg on a Memorial now leans against the pillar's edge, where it's easier to see. Two new test settings, off
  by default: "Remember the fallen at graves" (a squadmate who served with them may say a few words there) and "Town talk about
  Memorials" (the nearest town may speak of a named Memorial, with an Atlas page).
- **Which lines are TWR's?** Two test settings, off by default: "Heard lately" lists TWR's last 20 conversation openings in the Squad
  Record, and "Mark TWR's lines" puts a small TWR mark on its dialogue. Thanks to NopeGuy072.

## Build 20261214cw (Steam release)

- **Works on Meitou 0.29.** TWR wouldn't load on Meitou 0.29.0 only because its version cap stopped at 0.28. Nothing in 0.29 breaks
  it (a build and tests against 0.29.0, not a play test). TWR now loads on Meitou 0.17.3 through 0.29.x.
- **Multiplayer (Meitou co-op and clans): the Squad Record works on every player's game.** In a hosted game the window said "No world
  yet". Now the server sends the Record, Titles, History, Fallen, Jobs, Squads and Atlas pages to every player, along with the skill and
  standing pop-ups. Pinning Atlas entries, dismissing a job or setting a squad's role from a player's window reaches the server. The
  Settings tab shows the server's settings, and a change there applies for everyone. How your own window looks and opens stays yours,
  and your single-player settings come back when you play alone. Clans all see the one shared record for now. Map marks, titles
  over heads and the record rows on the character panel show on players' games too. Needs Meitou 0.28 or newer. Tested in test
  worlds, not yet in a real multiplayer game: please send a log.txt from the host and a player if something looks off. Thanks to EdwardJS.
- **Rivals who lose really get away.** A rival who "got away again" often died where they fell, finished off by wildlife or passers-by.
  Now a beaten rival lying down can't be killed by anyone but your squad until they leave; once up they walk off, and when your squad
  is out of the way their party goes back to a camp or town of their own faction. "Got away again" is said when they actually leave.
  Thanks to NopeGuy072.
- **Graves for the fallen: a test feature that shipped in this build by accident** (not play tested yet; feedback and logs welcome). Stone Grave (2 Raw Stone), Cairn (6 Raw
  Stone) and Memorial (6 Raw Stone, 4 Building Materials) are in the CAMPING build menu, outdoors only. A finished grave takes the newest
  squadmate who has none yet, and its button picks another of the Fallen. With Meitou 0.25 or newer, TWR lays stones around it, and a
  Memorial gets a piece for the role they had (fighter, builder, farmer...). When a squadmate falls, a notice says they can have a grave.
- **Ready for Apprenticeship** (also in this build, left out of the first change note). The modder feed (version 8) takes teaching hours,
  apprentices who graduate and master lessons from Apprenticeship: the Time spent page shows hours teaching and learning, and five
  titles (the Teacher, the Schoolmaster, the Mentor, the Quick Study, the Master's Pupil) can be earned. Masters it adds who are alive in
  the world get town rumours and an Atlas page. Nothing changes until Apprenticeship sends them.
- **Hunting rivals wait outside town.** A rival hunting your squad no longer walks into the town you're in to be cut down by the gate
  guards. They go after squad members outside town (at a mine, say) and wait outside only while all of you are in town. Thanks to
  Bric3d.

## Build 20261213cv (Steam release)

- **Ready for the next Meitou release.** TWR now loads on Meitou 0.28 too, so if the next stable Meitou is numbered 0.28.0, TWR keeps
  working without waiting for an update. Checked against every recent Meitou nightly (a build and tests, not a play test).
- **Bounty targets are easier to find.** Named outlaws only reached the world through the random wandering-squad spawns, a few per
  cent of new squads in their regions, so a contract could leave you searching for days. Now, when you take a contract on a named
  outlaw, word comes of which town they were seen near ("Word on the road: Hask Morrow was seen north-east of Bast."), and with the
  Atlas on, the Jobs page shows it too. If they aren't out in the world at all, their band is placed once in their own regions, near
  a town and never in sight of your squad. A new setting, "Find contract targets" (Jobs and outlaws, on by default), turns it off.
  Moving outlaw camps, when on, already does this. Thanks to Geotanasy.
- The four starter bounties (Ned Potlid, Mara Crust, Nessa Reedfoot, Tobin Greycap) said "{reward}" instead of the pay, then named
  the pay again ("We've put up {reward} for her. It pays 1100 cats."). They now say it once, in place.
- The recruits' job "Mara's Missing Caravan" is now "Mara Tull's Missing Caravan", so it isn't mistaken for the bounty on Mara Crust.
- When someone could offer a contract but doesn't because the outlaw's ground is too far off or the squad isn't strong enough yet,
  log.txt says so once ("contract offer: ... offers nothing on ...").
- **More people offer contracts.** Each contract was offered only by people of one personality type, about 1 in 6 of those who could,
  so a whole town's guards could have nothing for you. Starter contracts are now offered by anyone eligible (a United Cities guard,
  say, for a United Cities bounty), and the others by about half. Everyone who offered a contract before still does.
- **Gate guards and police talk again.** None of a town's gate guards would talk (no speech bubble), so none offered a contract or a
  job step. Their only business line, the drug-bust bribe, stays locked until a guard busts you, but the build counted it as business
  and took all of TWR's talk off their dialogue package. Now TWR's lines stay and wait only while a bust is open with that guard. The
  same applied to scouts, bounty hunters, Shek gate guards and others whose business lines start locked. Samurai Police and Police
  Sergeants also offer United Cities contracts now; the Police Chief keeps the bounty desk.
- **Steam copies now include "Save logs for a bug report".** The log collectors (`.bat` for Windows, `save-logs.sh` for Linux,
  macOS and Proton) were only in the zip, beside the mod folder, and Steam uploads only the mod folder. Both are now inside it too.
- "Ask for news" with nothing new no longer passes on the same rumor again and again. Early in a game a town may have heard only one,
  so everyone you asked repeated it, and asking the same person twice gave "As I told you" with it. Now a line passed on is told once
  per town every half a day.
- Bar patrons wait for an awake squadmate who can listen. They no longer tell rumors to someone asleep, unconscious, or being carried.
- Cannibal tribes added by overhauls no longer build up town heat or send bounty hunters. Renaming the Western or Southern Hive no longer lets their drones become rivals.
- The Gate has been retired from new worlds. Existing saves can keep Gate camps they already saved and any Gate keepsakes.
- Skill-up notices count only trained levels, so a buff or debuff (KenZzz's Tired / Well rested, for example) no longer reads as a
  skill gained or lost, and the notice plate is sized to its text. Thanks to TheIvoryDisaster.
- History's name filter is a drop-down now: Everyone, then each squadmate by name, scrolling for a big squad. Two squadmates with the
  same name are listed apart ("Takao (1)", "Takao (2)") and each shows only their own lines. The old button cycled through names and got
  stuck when two squadmates shared one. Thanks to Bric3d.
  - Lines written before this update only have the name, so they show under both namesakes.
- The TWR button above the build button steps aside while the town panel is on screen (the panel covered it); the top "Squad record"
  button stands in. Thanks to Bric3d.
- If a page of the TWR window fails to draw, the window shows a short note and the error goes to log.txt. Before, the window and the top
  button vanished until Esc. Thanks to NopeGuy072.
- A rival no longer "beat your squad and walked away laughing" when town guards knocked him out before he reached you. Only a fight
  between the rival and the squad counts, and it's his win only if one of yours went down and he's still standing. Found in Bric3d's log.
- Squadmates talk a little less in two spots that came up too often in players' logs. A Hive ronin in the squad has more to say
  and says it less often (Bric3d's log). The angry lines after losing a squadmate come up about half as often and have more variety
  (koronevirusz's log).
- The Atlas has a line of lore for 18 factions whose pages had nothing to show but their standing with you (Vagrants, Nomads, the
  Hounds, Fogmen and others).
- The lookout calls cannibals and Skin Bandits a second time when they get within about 30 meters before a fight starts, with its own
  short lines ("They're on us!"). Other enemies are still called once.
- A few night-time lines: Holy Nation women warning a woman out alone after dark, Holy Nation and United Cities guards on night watch,
  and late bar talk. They only play between sunset and sunrise on the game clock.
- The Atlas data is rebuilt from its sources: it catches more of the gossip you overhear (about 280 lines it was missing, including
  lines about Bugmaster, the Grand Wizard, the Dust King, Esata, the Fog Prince and the Preacher), and drops lines from the retired Gate.
- Every conversation TWR starts now writes one line to log.txt ("said <dialogue> by <speaker> to <listener>"), and the daily summary
  counts them. When a line seems odd, a log shows whether it came from TWR or the base game. Nothing changes in game. Thanks to
  NopeGuy072 for asking.
- With PZA's Minigames installed, TWR leaves anyone at a card table alone: no barks or bar talk to or from the dealer and the player,
  and the lookout calls through someone else.
- People who would know notice your gear: the Shek scorn a rusty blade and respect Edge steel, United Cities folk price an Edge blade
  or Masterwork armor, and traders make fun of patched-up armor.


## Build 20261211cu (Steam release)

- **A new Squad Record for long games.** The Atlas has collapsible sections, pins, unread markers, cross-links and a Back button. Near you follows the camera on Meitou 0.23 and later. Outposts have their own short histories. History groups events by day and filters by squadmate or event type. The Record can sort squadmates by their stats, and the Fallen have individual cards. The window has vanilla and plain looks. One HUD button opens it, with a top-right button when the Faithful outpost panel occupies its usual spot.
- **Settled squadmates are still remembered.** People who served in your squad keep their record when they move to a Fiefdom town and return. If they die while settled, you get a notice and the death goes into the Squad Record. Thanks to Jame for the report.
- **Living Voices shares memories with TWR.** With both mods loaded, confirmed rescues and squad deaths can become Living Voices memories. TWR keeps the Squad Record, death notices and keepsakes, and lets Living Voices voice a shared remembrance.
- **News from PZA's Minigames.** Different qualifying results from the same town can all become local rumors, even within 12 game hours. Repeating the exact result is still throttled.
- **More credit for live bounties.** Paid captures count towards Bounty Takers and Wanted-Enders. Catching a named boss alive can earn a title like Bug-Catcher.
- **Outlaw captures make the news.** Word gets around when a named outlaw is taken in chains, jailed, or gets free. Their Atlas entry reflects the news, and their camp reflects it when Outlaw Camps is enabled. History keeps your own capture once.
- **Fewer false crimes and losses.** A foe your squad fights still counts as defeated when someone else takes them down. A guard's remark about your reputation can no longer add a bounty or lower relations by itself. Gear taken from downed or carried characters no longer counts as theft from a town's stores.
- **Town talk makes more sense.** Criers choose free locals. Ordinary talk stops in a fight, and NPCs stay quiet when they're picked up or only an animal is listening. Fogmen only draw lookout calls up close. The United Cities and Holy Nation contraband checks run less often and check the player squad. Thanks to the player who sent Meitou report #2274.
- **Other fixes.** Dates agree with the game clock, new rivals use unused names while available, and Rebirth's slaver will still buy a prisoner who carries a Holy Nation bounty.
- **Mod compatibility.** TWR leaves raids to the war layer in both editions of Kenshi Ultimate Overhaul. The optional Town Impacts API lets economy mods read what was taken from town stores and which townsfolk were knocked out or killed.

Thanks to Bric3d and NopeGuy072 for the reports and logs that helped shape this update.

## Build 20261209cs (play test build for the user, not on Steam; from the cr play test, 2026-12-09)
Squad record window:
- **The Atlas's section bars show their names.** In the vanilla look the folding bars drew no text, so a shut Atlas looked empty. The
  name and count now sit on top of the bar.
- **Light / Standard / Full lights the profile in use** in yellow, like other chosen options; none once a switch is changed by hand
  (`SettingsFile.ProfileIn`).
- **The TWR button above the build button** is now the build button's size and centred on its rust plate, which rests on the build
  button's plate instead of overlapping it. While the outpost panel shows its "Outpost history" row (the panel grows a row upward,
  over that spot) the TWR button steps aside.
- **One button at a time:** the old top-right "Squad record" button hides while the TWR button (above the build button, or on Meitou's
  own HUD) is on screen.
- **Outpost pages in the Atlas** open with a heading and one line from their story ("Held through 3 raids.", "Your squad built this
  from nothing.").
- **"Near you" measures from the squad member the camera is on** (Meitou 0.23+), not from every member: with one member in The Hub and
  one in Shark it listed both regions. Older Meitou keeps the old rule.

Fixes:
- **History said a capture twice** ("Rennik Salt has been taken alive." and "The squad took Rennik Salt alive."): the rumour of the
  squad's own capture is still news, but stays out of History.
- **Asking for news no longer repeats a line whose "he" names no one** ("Like I said, the clicking stops when he's about to strike").
  That Tchik of Seven Voices line names him now.
- The log line for a relation change across a threshold no longer reads "from -30 to -30" (a decimal when the whole numbers match).
- Play test builds: heat on the world map is on by default.
- **The cannibal contracts on Alder Quill and Mother Brine took any captive.** With one of those jobs open, carrying any wanted
  person to a Holy Nation or United Cities speaker paid that bounty and closed the contract. Now only Quill or Brine closes it.
  Found in a sweep of every bounty hand-in after NopeGuy's report.
- Play test builds only: F10 "spawn a test captive" also sets the captive's faction to -30 with the squad if it was friendlier, so a
  recovery party can come (the Dust Bandits start at -10).

## Build 20261208cr (play test build for the user, not on Steam)
Held back from 20261207cn2, 20261207co, 20261208cp and 20261208cq until the user has seen them in game; in this play test build:
- **Squad record window, for long games:** the Atlas groups its entries into sections that fold open and shut (big ones start shut),
  with a "Near you" filter, three sort orders, pins that keep an entry at the top, a "new" mark on entries changed since you last
  read them ("Mark all read" clears them), "See also" links on each entry and a Back button that walks back along what you opened.
  Search remembers itself per tab. History is grouped by day, repeats fold into "(3 times)", and it filters by kind (fights, deaths,
  titles, jobs, towns) and by squad member. The Fallen are shown as cards; Titles can show only those earned. The Record tab has a
  sortable table of members (kills, knockouts, fights won, times downed, damage, distance). Pages: First and Last buttons, click the
  page number to jump, PgUp/PgDn/Home/End, Esc steps back then closes, and the mouse wheel turns pages on Meitou 0.23 and later. A
  "Since you last looked" note opens the window when there is news.
- **A vanilla look for the window** (setting "Squad record window look", Vanilla or Plain): the game's own rusted panels, paper text
  boxes, buttons and painted title font, and the TWR button sits on the same rust plate as the build button.

Fixes from Bric3d's report and log (Discord, 2026-12-08), for the next build. The change note thanks Bric3d by name, and NopeGuy for
the cp fixes found in his log (Tora's duel lines, Esata), which shipped without his name:
- **A fight the town's guards finish is still the squad's win.** TWR counted a fight as won only when someone in the squad landed a
  knockout or kill, so when two samurai knocked out the rival the squad was fighting, History said the squad "traded blows and came away
  without a win" and the rival "beat your squad". A foe of the squad that goes down, dies, or is carried off or caged, by anyone, now
  counts towards the win (`Deeds.FoeFell`; world test `A_foe_someone_else_puts_down_is_still_a_fight_the_squad_won`).
- **Remarks on sight no longer post bounties or cut relations.** Where a town had the squad marked as wanted or hunted, guards who only
  saw the squad could put a bounty on whoever they looked at (United Cities: 1500 "for None", twice on the same man) and take 2 or 3 off
  the faction's relations each time, with no new crime. The remarks stay (the ones that named a new bounty are reworded or gone); bounties
  still come from the law seeing an assault (`content/heat.json`; test `HeatRemarksOnSightCostNothing`).
- **Gear from someone who comes round while being stripped isn't theft.** A Sand Ninja the town's guards knocked out woke while Takao
  was stripping him, and the rest of his gear (950 cats) went down as theft from Sho-Battai, taking it from noticed to wanted. Taking from
  any character is now picking over a body (only someone dead, down, held or carried can be looted), so the town's own kills stay free
  to strip; only containers are theft, and only containers go to `TownImpacts` (`Thefts.FromBody`).

## Build 20261208cq (public beta on GitHub; not on Steam)
Checked on Meitou 0.27.0, the 0.27.1 nightly and 0.17.3 to 0.26.0 by building, unit and world tests (not a play test). For mod
authors to try `WastelandApi` 7 before the next Steam build.
- **KUO Standalone:** TWR's harassment raids now stand aside for the new base-game edition of Kenshi Ultimate Overhaul too, as they
  already did for the UWE edition (its wars run the raids and ambushes).
- **For mod authors: what the squad does to towns.** `WastelandApi` version 7 lists goods the squad takes from a town's shops and stores
  and townsfolk it knocks out or kills (`TownImpacts(sinceSeq)`), so an economy mod can make a robbed town short
  and a beaten one slower. TWR changes nothing in towns by it. MODDER_API.md has the rows.
- **Taking gear from a captive you're carrying is no longer theft.** Meitou (nightly 20261208) counts a carried character as down, awake
  or not, so taking from one isn't a crime. TWR counted only dead or knocked-out owners as bodies, so stripping an awake captive over
  your shoulder near a town became a theft for the town to miss. It now counts as picking over a body, like a knocked-out one
  (`Thefts.FromBody`; test `Taking_from_a_captive_the_squad_carries_is_picking_over_a_body_not_theft`).
- **Fewer "discovered smuggling" notices (Discord, 2026-12-08: United Cities nobles kept getting caught with their own Bloodrum,
  in towns, not in the squad):** on Meitou every contraband check that finds something posts "X has been discovered smuggling Y".
  TWR's 29 contraband lines are meant for the player, but they checked for contraband before checking that the squad was the
  player's, so guards searched every NPC squad they passed and announced what the nobles carried. The check now comes after every
  other condition, "is it the player" included (Meitou checks conditions in order and stops at the first that fails). The five lines
  from people who aren't the law (Traders Guild, drifters, Hounds, Dust Bandits and lawless friends) are left out, and the law's
  remarks and bribe offers roll half as often.
  The heat lines keep their chance. Vanilla's own searches are unchanged: a noble with Bloodrum is still searched like anyone else.
## Build 20261208cp (Steam release)
Checked on Meitou 0.27.0, the 0.27.1 nightly and 0.17.3 to 0.26.0 by building, unit and world tests (not a play test). The Squad
Record window changes are still held back for a later build.
- **TWR button on Meitou's new HUD (Meitou 0.27.1+).** In the Meitou UI mode, the default, Meitou now draws its own HUD and leaves out
  other mods' HUD buttons, so the TWR button above the build button was missing. TWR (and Squad Record, as REC) now adds a button to
  that HUD's Command Dock; the old button stays for the Faithful UI mode. Built and tested on the 0.27.1 nightly, not play tested.
- **TWR doesn't talk over people.** A line TWR starts on its own (lookouts' and crews' barks, squad memories, criers, townsfolk who
  remember you, rivals asking to join) waits if that character is already talking: a vanilla bubble or another mod's line (Reflection's
  fight replies, for one). It's said once they stop, or dropped after 15 seconds. Before, TWR's line could replace another mod's.
  Tested with builds and world tests, not play tested.
- **Jailed named outlaws stop making news.** A named outlaw sitting in a cell (a town jail or your own) no longer has townsfolk saying
  they're raiding, recruiting or lying low, and their bounty no longer keeps growing. Found in a player's log: a jailed boss was still
  "gathering men" and her price rose by 580. Tested with a world test, not play tested.
- **Stripping someone the town wants isn't stealing.** Taking gear off anyone the town itself had a bounty on (claimed or not), down,
  dead or awake in your cage, no longer warms the town against you. Before, a bounty hunter turning in Manhunters at Sho-Battai and
  stripping them pushed its heat to just below wanted while the Cities paid for the same bodies, and another player's squad got burglary
  heat in Bark for taking Veldt Harrow's gear in their cage before turning him in. Other bodies at the gates still count as scavenging.
  World and unit tests, not play tested.
- **No congratulations from a town that's hunting you.** Locals no longer praise a bounty or an outlaw you brought in while their town
  has you marked wanted or hunted. Found in a player's log: Bark's gate guards congratulated a squad Bark was hunting for burglary.
  World and unit tests, not play tested.
- **Friendly lines wait until a town cools down.** The 25 TWR lines that warm up on good relations (the Cities' "You have a talent for
  this. The Empire could use you.", nobles' and bosses' words of respect) are no longer said by someone whose town has you marked
  wanted or hunted. Unseen burglaries don't lower relations, so before, a Bark shopkeeper praised a squad Bark was hunting. Every such
  line gets this check when the mod is built, new ones included. Compiler test, not play tested.
- The log line for a shopkeeper's remark on prices now says what they said and the price change.
- **Stripping someone the town put down costs nothing.** Picking over a body that the town's own guards cut down (a Sand Ninja who
  attacked a samurai in Sho-Battai) no longer counts as scavenging at its gates (#2207: it took the town's heat to 5.3).
- **A cell is not a bar.** A jailed squadmate no longer hears bar gossip, and caged prisoners no longer tell it (#2207: twelve rumours in
  four hours from pen-mates at Stone Camp, shopping tips included).
- **No outpost compliments without an outpost.** The town crier's trigger was shared with the "nice outpost" reactions, so a crier
  calling out could make a guard praise an outpost the player didn't have (#2207, Sho-Battai, day 1). On Meitou those reactions are
  left out; nothing else fires them there.
- **The game's log says why a rival attacks.** A rival's party closing in now gives its attack a reason ("Orsa Quillon's grudge against
  the squad (The Wasteland Remembers)"), which Meitou writes in its fight log and Charge Sheet shows on the character's paper (Meitou
  0.27.0+). Bounty and reprisal crews still attack through an order that can't carry a reason.
- **Lords don't talk like peasants.** The commoners' lines about the Year of the Harvest and the dregs ("My brother ran with the
  rebels...") are no longer said by nobles; Lord Nagata said one to a player (#2205).
- **Hive drones hold no grudges.** A Western or Southern Hive soldier or worker drone no longer becomes a rival; their princes still can,
  and so can a hiver who has left the hive.
- **Fishmen don't hire mercenaries.** Towns whose people don't deal in cats (Fish Isle's Fishmen, Fogmen, cannibal villages, the Skin
  Bandits, Berserkers, the Southern Hive and the Thrall Masters) no longer keep town heat, so they never mark you wanted or hire bounty
  hunters, and a request from another mod for a crew from one of them is turned down. Heat an older save holds for such a town is
  dropped on load. They still attack you on sight, as in vanilla. Reported on Discord ("so fish isle send mercenaries after me").
  World and unit tests, not play tested.
- **Tora's duel, if you cage her instead.** The Shek job "The Terms of Tora's Duel" asks for one blade in the open; bringing Tora in
  alive still pays, but the gate guard no longer says "That'll do nicely." Three grudging lines in its place ("You took her alive. She
  was owed a sword, not a cell."). Found in a player's log.
- Two lines called Esata the Stone Golem "he". She's the Shek queen; fixed.
- The log now says when a town that has you marked hunted holds its bounty hunters back because your squad is inside that town (once a
  day a town). Before, four days of "hunted" with no crew left no trace.
- More things for locals to say when you're paid a bounty: three new lines for a live catch, two for a body, and two more of the United
  Cities' own beside "Another one for the Cities' cages.", which had come up in three of seven turn-ins.
- `make_release.py`'s test now requires the whole change note in the SteamCMD file.

## Build 20261207co (Steam release)
Checked on Meitou 0.27.0 and 0.17.3 to 0.26.3 by building, unit and world tests (not a play test). The Squad
Record window changes are still held back for a later build.
- **Fits Extra Inventory Sections.** With that mod loaded, TWR's neck slot steps aside and becomes a second neck section, so
  Extra Inventory Sections starts again (it failed to load at all next to TWR: seen in a player's log).
- **Towns that changed hands say so.** New bar talk when the Fogmen fill the Western or Southern Hive's villages, when the Southern Hive
  takes Iron HQ or the Skinhouses, when the peasants hold Heng, Port North or Port South, when the Mercenary Guild has the Manhunter
  Base, when slavers empty the Settled Nomads, and when blood spiders overrun Rot. Lines that name a town are now said only near it.
- **People notice what you carry.** A King Gurgler's or Fog Prince's head, the Great White's claw, Ashland stormgoggles or a fog mask
  get remarked on, Mongrel cheers a Fog Prince's head, the Holy Nation knows the Holy Seal (and what it means once the Phoenix is dead
  by your hand), and a boss's Meitou blade is known for what it is: Tengu's katana, the Phoenix's Paladin's Cross, Cat-Lon's Falling
  Sun, the Preacher's Moon Cleaver, a Shek leader's axe. Wearing the old Empire's rusting samurai plate says you've been among
  Cat-Lon's legion. A Meitou you forged yourself is your own: only the blades Cross made count.
- **Far-off news arrives garbled.** Past the distance the real story of a boss's death or capture travels, out to twice as far, people
  have heard something: roughly who and where, not whether it was a death or a capture.
- **Fogmen warnings wait until they're close.** In the fog, a squadmate calls out Fogmen only once one is within 30 m (other enemies
  still at 150 m), with five new lines, not every time the squad spots them in the distance. A player's log had the
  warning about once an hour near the Fog Islands.
- **"Fell in the wilds", not "at the wilds"** in History, the Fallen and the character panel when a squadmate dies away from any town.
- **The log says when a squadmate starts mourning** ("is remembering"), so a player's log shows the keepsake is on its way.

## Build 20261207cn2 (Steam release; replaces cn, which was never uploaded)
Runs on Meitou 0.27.0 (the previous build refused it). Checked on Meitou 0.27.0 and 0.17.3 to 0.26.3 by building, unit and world
tests (not a play test). The Squad Record window changes are held back for a later build.
- **Runs on Meitou 0.27.0.** Both mods now accept Meitou up to 0.27.x.
- **TWR items keep their identity with other mods around.** On Meitou 0.27, keepsakes, warrants and outlaw tokens carry TWR's own
  mark as well as the shared one, so another mod marking the same item no longer turns it into a plain item for TWR.
- **Cage Beast - Roaming Fortress:** riding on a Cage Beast's deck counts as distance ridden, not walked. Its slavers, Guild crews,
  caged prisoners and noble hunters say a word when your squad comes close, and townsfolk notice your own cage beast (setting "Cage
  Beast talk"). Freeing someone from one of its cages counts for Kindness remembered.
- **Bounty crews wait outside any town your squad is in,** not only the town that hired them (setting "Bounty crews wait outside
  towns"), so a hunt no longer becomes a brawl in the streets of a town that had no part in it (seen in a player's log: a crew
  followed the squad into Mongrel and the town's people fought it). The hunt picks up again when you leave. Ruins and nests are no
  shelter.
- **Keepsakes and warrants left on the ground stay there.** A warrant dropped by a beaten bounty crew, or a keepsake put down
  because its bearer's bag was full, is kept when you leave the area (on Meitou builds from 2026-12-06 on, loose items otherwise vanish
  when their area unloads, as in the original game).

## Build 20261206cm (Steam release)
The first Steam update since cd3. Checked on Meitou 0.26.2 (recommended) and 0.17.3 to 0.26.2, and on the 0.26.3 nightly. Please
update before Meitou 0.26.3 comes out: the previous build's Squad Record stops working on it.
- **TWR items in your saves stay the same items after an update.** Keepsakes, warrants, outlaw tokens and TWR gear now keep fixed
  record numbers, so items from the previous Steam build come through this update unchanged (checked with a keepsake from cd3).
- **A TWR button** sits above the build (hammer) button and opens the Squad record window. Either button can be hidden in Settings.
- **Jobs tab:** your open jobs in one place: who gave each, what to do, where to go, what to bring and the pay. Dismiss one to free a
  slot. It sends you back to the giver if you lose a courier item.
- **Bounties for every stage:** small Starving Bandit bounties for new squads, new starter bounties in the Swamp and World's End, and
  named-outlaw contracts suited to your squad's strength. Bringing a named target in builds rank with the faction that pays.
- **Outlaw jobs pay for a capture too.** The Jobs tab says "Kill or capture", nobody offers a job on an outlaw already in chains, and
  the Atlas says "taken by your squad, in chains".
- **Named outlaws leave a new squad alone for its first two days.** Their bands could find a fresh squad in The Hub on day one.
- **Witnesses remember faces is now on by default:** someone who saw your crime may know you again when you come back to town. On
  Meitou 0.26.3, townsfolk also remark on a squadmate let out of the cells, on bail, and on a bounty you hand in.
- **Rivals:** a rival who crawled off comes back again (their party is kept while they recover). While they recover, the map and
  Atlas show only where they were last seen. They treat their wounds before returning, replace lost gear at a grade their people can
  afford, and are marked lost when the game no longer knows them.
- **Talk:** street gossip about named outlaws is a third as frequent; a United Cities guard no longer calls a squad with 5,000 cats a
  peasant; more townsfolk ask for alms; on Meitou 0.26.3 a starving or wounded squadmate's arrival line comes before the plain ones.
- **Fixes:** bounty crews and rivals sent after you no longer count as your hired blades (their fights were counted as yours); the
  neck slot sits clear of the character window's info box; ruins and nests no longer build town heat or send bounty crews; a town's
  hired crews wait outside while you are in town.
- **Fits more mods:** Bathhouse (a soak clears Old wound), Sparring (the Drillmaster title), Rent & Ruin (Bad Debt), Kenshi Ultimate
  Overhaul (Champion-Breaker), Fiefdom, and Moonscript loaded in either order.

## Build 20261206cl (proposed Steam build, not play tested as a whole)
Release check, December 5: a keepsake made on the Steam build (cd3) on Meitou 0.26.2 loaded in cl on 0.26.2 as the same item, with the
same tooltip (pass). The neck slot's label sits clear of the info box.
Build ck plus fixes from the December 5 play test:
- **Named outlaws no longer find a new squad on day one.** For the first two game days, an outlaw band the game spawns near the squad
  is kept away before it loads (Rennik Salt's and Orsa Quillon's bands both attacked a new squad in The Hub, with the nest multiplier at
  2.5). Their camps and the rest of the world are unchanged.
- **Outlaw jobs pay for a capture too.** The recruits' jobs on a named outlaw ("Mara's Missing Caravan" and the rest) now pay when the
  squad takes the outlaw alive, with their own lines, and the Jobs page says "Kill or capture". A job is no longer offered once the
  outlaw is already in chains (the squad brought Rennik Salt in, then was asked to kill him).
- **The Atlas says who took them:** "Now: taken by your squad, in chains." when the squad brought the outlaw in.
- **The neck slot sits lower and centred** under the character window's info box, so its NECK label no longer overlaps the box edge.
- The **TWR** button above the build button, in the game's button skin (builds ci to ck).

## Build 20261206ck (play-test build, not on Steam, not play tested)
Build cj with the TWR button drawn in the game's own button skin (`Kenshi_Button1Skin`, as Meitou's own mod buttons are) instead of
Squad Record's flat style.

## Build 20261206cj (play-test build, not on Steam, not play tested)
Build ci with the trial button moved: a square **TWR** button the size of the build button (the hammer), just above it. The stand-alone
Squad Record labels it REC.
- Bounty crews, rivals, reprisal parties and raiders sent after the squad no longer count as the squad's hired blades. Their follow
  contract names a squadmate as employer, so their fights with others were the squad's: a Stack crew's brawl with Grey Ribbon
  ninjas was logged as "your squad struck" and moved that camp, and their kills could count towards the squad's titles.

## Build 20261206ci (play-test build, not on Steam, not play tested)
Build ch plus a trial: a **REC** button on top of the HUD's bottom-right column (above the floor selector) opens and closes the Squad
Record. The other Squad Record buttons stay for now; this one is to see whether the spot works.

## Build 20261206ch (play-test build, not on Steam, not play tested)
Build cg2 plus fixes from the December 5 play test:
- **TWR items in saves no longer turn into other records after an update.** Every record had the next number in build order, so any
  content change shifted the rest: a saved Old Empire Katana or Bounty Hunter's Warrant became a dialogue line (seen in play), and
  Steam updates have done the same to keepsakes. Named records now keep a fixed id (`record_ids.json`), pinned to the build on Steam
  (cd3), so items from a cd3 save come back on the next update. Saves from the beta builds since cd3 (ce to cg2) keep the wrong ids.
- Street gossip about named outlaws is about a third as frequent (several guards in Sho-Battai passed on outlaw news in two hours).
  Bar talk is unchanged.
- A United Cities guard no longer calls a squad carrying 5,000 cats or more a peasant who should scrub up.
- A local's remark on a first release no longer begins "Back again".

## Build 20261205cg2 (beta build, not on Steam, not play tested)
Build cg plus the town remarks, raider shouts and raid gossip listed under "Next build", and a check for Meitou's 0.26.3 nightly of
December 5 (20261205.2):
- Arrival banter now runs the best-scoring line, as the original game does, not the first one found (VlcekM/MeitouClient #2028). TWR's
  scored arrival lines (a starving or wounded squadmate, a recruit's story, the gate and Skinner's Roam lines) now win over the plain
  ones as their scores intended. The mod build now refuses a scored zone line with no chance, repeat limit or condition, since it
  would be said on every arrival and nothing else there would be heard.
- Raiders now walk to an outpost's gate to bash it instead of wandering off (#2026), so more raids reach the walls: expect more
  defences, breaches and "got in" endings in the outpost record. Nothing in TWR relied on the old behaviour.

## Build 20261205cg (beta build, not on Steam, not play tested)
Build cf plus three Meitou hooks from our own pull requests (VlcekM/MeitouClient #1987 and #1989). They are in the Meitou 0.26.3 nightly,
not yet in a full release; on older Meitou nothing changes.
- Bounty receipts come from Meitou's own payout notice (desk or cage handover) instead of TWR's patch on the payout.
- How a raid on an outpost ended goes into its history line: beaten, fell back, gave up and went home, or "couldn't keep them out".
  With the outpost defence record on (a preview), a raid the squad never fought is recorded too when it reached the outpost and was
  beaten off without the squad, or got in.
- A fine paid, bail, or a sentence served settles the debt where it happened: if that town's heat is with the same law, its crime heat
  halves (blood heat stays). The squad's History notes it either way.

## Build 20261205cf (beta build, not on Steam, not play tested)
Build ce plus the rest of the December 4 play test and the code review:
- A hunting rival with no party left, whom the game no longer knows, is marked lost after half a day instead of "hunting, whereabouts
  unknown" for four days with no one coming.
- An outlaw camp's map mark says "They may have moved on since" when the camp has moved more than 300 m from where you heard of it.
- More townsfolk ask for alms or an offering (two personalities in seven, not one): nobody in Heng asked in the play test.
- A brief "Atlas updated" notice at the top of the screen when the squad overhears something new (at most once a minute; off with the
  other notices).
- The F10 "give up job" command gives a job up the same way as the Jobs page's Dismiss, with the same standing cost.
- An outpost's first generator is "built and ready to make power", not "running", since a generator can be built without fuel.
- Settings presets: Guest beds is on in Full and off in Light and Standard; entrusted cargo stays your own choice. Outpost history,
  chronicle chapters, factions' change of heart and live Atlas portraits lose "(test)", since they are on by default.

## Build 20261205ce (play-test build, not on Steam, not play tested)
Everything under "Next build" below, plus fixes from the December 4 play test:
- Rivals come back again. A rival who crawled off kept their party only while TWR was hunting with it, so if the squad went far away
  during the two days of recovery the game cleared the party and the hunt had no one to send (seen with Pike Twice-Born). The party
  is now kept from the day they crawl off.
- While a rival recovers, the map and Atlas say their whereabouts are unknown and show only where they were last seen, so the squad
  can't walk straight over and finish them. The F10 row still gives the real distance.
- One Squad record button at a time: the HUD button hides while the map, faction and research overview shows its own.
- The Old Empire Katana is a little better (attack 8, cut 1.15) and says where it comes from.

## Next build
- TWR items in saves stay the same items after an update (keepsakes, warrants and TWR gear used to turn into other records).
- Street gossip about named outlaws is about a third as frequent.
- Townsfolk react to the Meitou 0.26.3 notices (nightly only; with "Witnesses remember faces" on, a preview):
  - A squadmate let out of the cells says a word on walking free ("Never again. Probably."), and the first local to see them says
    something within three days: sharper for a serious bounty ("They let you out? After what you did?"), different for bail, and
    "You again?" on a second stay in the same town's cells. The Holy Nation, the United Cities and the Shek have lines of their own.
  - A bounty paid out gets a remark from a local at the handover (a body or a live captive, someone known by name, a fortune), and
    for someone known the town is still talking about it over the next two days ("You're the one who brought in Peel, aren't you?").
- With the outpost defence record on (a preview): a raider still standing shouts as a raid on an outpost ends ("Fall back! It's not
  worth it."), and word of the raid on the roads says how it ended ("They were beaten.", "They turned back.", "They got in.").
- On the Meitou 0.26.3 nightly, scored arrival lines (a starving or wounded squadmate, a recruit's story) win over plain ones, as
  the original game picks them.
- On Meitou 0.26, tracked captives can show custody details beside their character status.
- The Jobs tab keeps your open quests, destinations and pay in Squad Record. It points you back to a giver for lost courier items and lets you dismiss a job to free a slot.
- Meitou 0.26 credits the squadmate the game identifies when they free a prisoner from another faction's cage.
- Squad Record can open from a button beside the map, faction and research overview.
- Adds starter bounties for the Swamp and World's End. Named-outlaw reports match the posted live bounty at base pay, and successor hand-ins check the target's identity.
- Named-outlaw contracts offer work suited to nearby fighters, with two small Starving Bandit bounties for starting squads. Turning in the named target builds faction rank.
- More regional bar rumours respect the Gossip setting, and old speaker records expire during road travel.
- Ashlands and Skin Bandit bar rumours now follow the Gossip setting and the speaker's daily limit.
- Named-outlaw bar rumours now follow the Gossip setting and count toward the speaker's daily limit.
- With Bathhouse installed, a soak clears Old wound unless you choose to keep it. Grieving continues for its usual duration.
- A jailed rival recruited through another mod now leaves the rival list and is recorded as joining your squad.
- With Sparring installed, a squadmate earns the Drillmaster after ten training spars won by knockout.
- The exported chronicle includes remembered kindness and named outlaw deaths, with print styling that keeps short sections together.
- Townsfolk can tell your squad about a nearby live outlaw camp when they have no other news.
- Adds optional world map colours for town heat and known outlaw camps on Meitou 0.24.4 and later.
- Adds the Bad Debt for Rent & Ruin and Champion-Breaker for Kenshi Ultimate Overhaul, with tavern tales and town reactions.
- Escorts keep guarding a carried leader, and the Squads tab shows when they are guarding, catching up or out of reach.
- Independently run residents no longer count as squadmates for bar chatter, victory and mourning lines, courier pages or skill notices.
- Loading Moonscript after TWR no longer prevents TWR from starting.
- The neck slot is labelled on newer Meitou, and Squad Record gives the cause of limb loss when the engine reports it.
- Rivals treat wounds before returning, follow the squad out of town and show as hostile on their hunt marker. Rival death logs include the cause when known.
- A returning rival replaces a missing weapon or body armour from their usual gear at a grade their faction can afford.
- Pursuing parties check the ground and take short detours when they would otherwise walk onto an inaccessible slope.
- Fogmen, Fishmen, mind-wiped thralls and people already dying from a vital injury can no longer become rivals. Recovering rivals are less likely to bleed out between updates.
- New settings start at 25% for added talk and gossip. Bounty, recruitment and trade conversations get priority over casual talk,
  including when a character gets those conversations from a separate dialogue package.
- Feature and outlaw statuses are logged when they change. Reloading a save leaves the daily summary available without repeating the startup list.
- Ruins, nests and empty sites no longer build town heat or send bounty crews. A town that becomes a ruin drops its heat.
- Fiefdom's guards and residents leave Squad Record's warnings to your squad. Captives in active Fiefdom towns stay outside squad custody.
- Importing a save can keep your squad's record, History and keepsakes. You can turn this off in the mod's settings.
- A town's hired crews wait outside while your squad is in town. The hunt resumes when you leave.
- If another mod claims the Squad Record's default key, the record uses a free alternative and shows where to change it.
- If a captive disappears from a known cage, bringing the squad back to the empty cage closes the case and calls off the recovery party.
- Your squad's defenders and sentries handle prisoner recovery, and only your squad reports clues.
- Save compatibility checks use the Workshop's cd2 build to verify that progress survives switching between versions.

## Build 20261203cd3 (Steam hotfix, not play tested)
Build cd2 with one change: the manifests allow Meitou 0.26.x (`<0.27.0`), so Meitou 0.26.0 loads it. Checked on 0.26.0, 0.25.0,
0.24.5, 0.23.2 and 0.17.3 (build, load, unit and world tests, RefCheck); not play tested.

## Build 20261201cd2 (Steam hotfix, not play tested)
Build cd with one change: the manifests allow Meitou 0.25.x (`<0.26.0`). Meitou 0.25.0 refused cd ("needs <0.25.0"). Checked on 0.25.0,
0.24.5, 0.23.2 and 0.17.3 (build, load, unit and world tests, RefCheck); not play tested.

## Build 20261130cd (Steam release, not play tested)
Fixes only, on top of cb, with cc's two fixes. Not play tested.
- **Looting the dead near a town no longer counts as stealing from it** (reported by NopeGuy072 on Discord: looting Reavers and
  butchering animals near a Tech Hunter town had it send bounty hunters). A town now counts as theft only goods of its own people,
  from its chests, its machines or its people, alive, knocked out or dead. Picking over anyone else's body in or near a town is
  **scavenging**: the town minds a little (a History line the first time, a little heat), but scavenging alone never takes a town past
  "noticed", so it never sends hunters. Bodies out on the road count for nothing.
- **A name given in character creation isn't a rename** (from a play test of cb: "Day 1, The Hub: Maggie goes by Al now"). A name
  changed within the first game hour of meeting someone is just their name; later renames still go into History.
- **Bounty crews, reprisals, rivals and raids go for your squad**, not for Fiefdom's townsfolk, guards or caravans (player-faction
  squads that mod runs itself), which they could set out from or walk at when those were nearer.

## Build 20261129cc (play test, not on Steam)
- **"Ask for news" only for someone who can answer** (from a play test of cb): no longer offered on animals, or on anyone knocked out,
  dead, playing dead, carried or lying in a bed. Caged captives can still be asked; they answer in their own way.
- **The log shows when TWR keeps a hunting party alive** (issue #35): when Meitou asks to remove a bounty crew, reprisal party or
  hunting rival that's still on the hunt and TWR refuses, a line says so (at most once a game hour), so a play test can confirm it.

## Build 20261129cb (Steam release, not play tested)
A small update on top of ca: the courier fix, fits with other Meitou mods, and Meitou 0.24.3. Built and checked on Meitou 0.24.3, 0.24.2,
0.23.2 and 0.17.3 (251 unit, 347 world tests); not play tested.
- Lighter: the checks for Sparring and Level Up Notify look for those mods at most every 10 seconds, not on every blow.
- **Courier jobs no longer take over every conversation** (reported by PZA, issue #31). The "You said you lost it? Here. Another."
  line, meant for an item a full inventory swallowed, opened the talk of anyone who could have given the job, and handed out
  another copy each time, for as long as the job was open. It now shows only when nobody in the squad carries the item.

**Compatibility with other Meitou mods:**
- **Sparring:** a spar between two squadmates is training. It starts no fight in the record, its blows are sport (no rivals, heat or
  History), and someone knocked out in a spar isn't counted as downed.
- **Squad Autonomy:** a squad that Squad Autonomy runs shows as "Run by Squad Autonomy" in the Squads tab, and TWR leaves its role and home
  alone (changing them here would take the squad from that mod).
- **Level Up Notify:** with it loaded, TWR's own skill-up notices stand down, so one level gives one notice.
- **SlaverMod:** a slave your squad owns isn't a squadmate in the record.
- **Kenshi Ultimate Overhaul:** its data renames the cannibals "Painted Tribe" and splits off three more tribes, and you can ally with
  them there. They stay silent when asked for news, as the vanilla cannibals do. Silent factions are now known by their record too, so
  a rename by any mod keeps them silent.
- **Fiefdom:** its town's guards, shops and homes aren't listed in the Squads tab (they're Fiefdom's people, not squads you command).
- **Kenshi Ultimate Overhaul, titles:** cannibals it renames ("Painted Tribe") or splits into tribes count towards "Eater-Killer" again.
- **Amputations:** a limb taken off on its operating table is "had an arm amputated" in History, and your squadmate no longer holds it
  against the town it happened in.
- **Rent & Ruin:** beating off its debt collectors no longer makes one of them a TWR rival. They come back each week on that mod's own
  terms; a rival would have taken its crew for TWR's hunts.

## Build 20261128ca (Steam release)
The first Steam update since build bm: everything from the betas bn to bz, made for Meitou 0.24.1 (works on 0.17.3 to 0.24.x).
- **Kindness remembered** (an idea from Lodred, thank you): people your squad frees from a cage or saves from bleeding out remember it, settle somewhere, and speak up when you pass, with news or a small gift.
- **Rivals come back properly.** A hunting rival follows their own people when the game splits their party, shows on the map and in the Atlas, says their challenge when close enough to hear, returns on the prosthetics their people can afford, and may ask to join after you beat them enough times. Beaten hunters stop following you.
- **Talk that fits the speaker.** Travellers talk about the roads; guards, traders and barkeeps about the town. Each person tells at most two rumours a day, and asked for news they repeat what they told you rather than "Haven't heard a thing". No contracts or errands from vagrants and beggars; nobody hostile can be asked for news.
- **Your outposts are remembered:** founding, the first generator and first turret go into History, with an Atlas page for each outpost.
- **Anniversaries**, and History notes when a faction turns against your squad or warms to it, and why.
- **The squad chronicle:** U > History > Save chronicle writes your story as a page to open in a browser: History from day 1, a chapter for each squadmate (the fallen too), and the titles within reach.
- **The U window:** a What's active page, Light / Standard / Full presets, a rebindable record key, live portraits in the Atlas, "Heard any news?" in conversations, short "Remembering..." and "Listening..." bars, and Grieving and Old wound statuses.
- **Steadier on Meitou 0.23 and 0.24:** bounty hunters, reprisals and outlaw successors spawn again, pursuits keep their party between areas and through saves, a fight saved half-way keeps its record, and much less work for big mod lists (the new "Lighter checks" setting goes further).
- **Fits other mods:** a neck section for keepsakes beside NUE; with Kill Counter, TWR's panel row reads "Squad record".
- **Test features** (off; turn on in U > Settings, each marked "test"): moving outlaw camps, world map marks and last known whereabouts, prices by reputation, witnesses who remember faces, squadmates who remember each other, prisoner cases and recoveries, and more.
- If the launcher says TWR "will not load: needs MeitouMoonscript, which loads after it", press Arrange on the Mods page (or switch Moonscript off): TWR doesn't need Moonscript, but if it's on it must load first.
- Thanks to Jack for the log that found the bounty-hunter bug.

## Build 20261128bz (beta, not on Steam)
- **Outlaw camps no longer fight each other forever.** Two camps could be placed 30 m apart; the game fought them off screen, the
  loser's camp was made again on the spot, and they fought again (about 120 times each in a play test). Camps now keep a kilometre
  apart, and a camp wiped out in a fight regroups for a day before it's made again.
- A beaten bounty crew's survivors no longer follow your squad around: the "follow the squad" order ends when a hunt does (bounty
  crews, outlaw reprisal parties and rivals).
- A crew or rival says its challenge when it's close enough to hear, not when it's ordered to attack from 200 m off.
- A rival you haven't seen since gets a reported place on the map and in the Atlas, including rivals made before the last build.
- An outpost's first generator goes into History ("Your Outpost has power of its own: the first wind generator is running.").
- So does its first turret ("Your Outpost has its first defences: a harpoon turret stands ready."). Training turrets don't count.

## Build 20261128by (beta, not on Steam)
- **Recruit beaten rivals and Anniversaries are on by default.** An error in either now turns off only that feature for the session
  (before, a recruitment error stopped every rival).
- A newly made rival shows on the world map and in the Atlas at once (with Last known whereabouts on, one who crawled off straight away
  had no mark until seen again).
- People whose faction is hostile to the squad can't be asked for news.
- A Nomad on the road invites you to that night's fire rather than one that isn't there.
- Asked for news, someone repeating a rumour no longer says "I heard" twice ("Like I said, Teodric Clackjaw took a beating.").

## Build 20261128bx (beta, not on Steam)
- With dxseba's Kill Counter installed, TWR's row on the character panel reads "Squad record", so its kill count isn't mistaken for Kill
  Counter's (the two count differently).
- Lost-limb lines no longer assume a fight: on Meitou 0.24.1 the game's cry also plays for bites, the rack and festering wounds.
- "Lost a arm" reads "Lost an arm".
- Slavers (Slaver Guards, Slave Masters, Slave Traders) can offer work again: the vagrant rule caught "slave" inside their names.
- About one contract or errand in seven was spread onto a personality Meitou never gives townsfolk, so almost no one offered it. Those
  jobs now go to people of the other personalities.
- The chronicle preview gives squadmates their own chapters, remembers the fallen and shows progress towards the nearest titles.
- Atlas whereabouts preview keeps the last witnessed or reported place when rivals and camps move out of sight.
- Rumour preview gives travellers road talk and guards and traders town news. Ordinary talk, crier calls and fight reactions leave the rumour allowance free.
- On clients with lasting identities, a returning traveller remembers the rumours they told your squad earlier in the session.
- Checking whether a speaker can tell another rumour uses less memory.
- Cage diagnostics drop their temporary records when a captive leaves the loaded world.
- The compatibility check runs the whole world-test suite with the same helper DLL players receive.
- Covert recovery scouts can find a place to work on a lock again on newer Meitou clients.
- A rival's hunt follows the living rival when their old party leaves them behind, even if someone else shares their name.
- Outlaw camps stay at their marked spot while waiting for you to arrive. They move at most two kilometres when their plans change.
- Repeating the same rumour counts towards a speaker's daily limit.

## Build 20261127bw (beta, not on Steam)
- **Rivals no longer stand still off screen.** On Meitou 0.24 a hunting rival could be steered through a party that no longer held them (one
  the game holds back until the squad leaves), so the hunt never moved and nobody was there. The rival is now found in the party that does
  hold them, a held-back party is never walked into the squad's area, and the F10 row says "whereabouts unknown" when neither is found.
- Outlaw camps log what is there when the squad comes near (people standing, or why not).
- Typing in the Settings search no longer opens photo mode with P, and camera keys stay still while typing.
- Ordinary people (vagrants, drifters, beggars, refugees, escapees, slaves) no longer offer contracts or errands.
- One person tells at most two rumours a day; asked for news with nothing new, they repeat what they told you or what the town is saying,
  instead of "Haven't heard a thing".
- The saved chronicle reads as a story: History from day 1, repeats folded, earned titles only, a heading with the squad's name and days.
  History now notes bounty hunters hired and beaten, rivals coming back, and people freed or kept from bleeding out.
- A fallen squadmate of less than a day reads "served less than a day", without a repeated epitaph.
- "Save logs for a bug report" also collects saved chronicles.
- Prisoners flickering in and out of a cage no longer fill the log (Meitou 0.24 reported Rebirth's cages changing nearly every tick).
- Grudge title (test) gives the squad a name for settling three known grudges in the field.

- The compatibility check now places a bounty crew with the same helper DLL players receive on each supported test client.

## Build 20261127bv (beta, not on Steam)
- **Bounty crews, outlaw reprisals, successors, raids and outlaw camps work again on Meitou 0.23 and later.** Placing their squads failed
  with "Method not found" (a Meitou property changed how it is set), so they quietly never appeared. Found from a player's log.

- Switching off title suffixes restores ordinary character names even while the game is paused.

- Panel icons (test) mark earned titles and the features that are on in What’s active.

- Saved character tags (test) also mark verified outlaws, remembered people and the squadmates who receive a named keepsake.

- Saved character tags (test) help the squad recognise a verified returning rival after a name change or a load.

- Rivals and bounty crews can deliver their challenge once the speaker is back on their feet.

- The performance check now compares Meitou 0.24.0, 0.23.2 and 0.17.3 with the same squad fixture.

- Compatibility checks now cover Meitou 0.24.0 alongside 0.23.2 and 0.17.3.
- Works on Meitou 0.24 (the version range now allows Meitou below 0.25).

## Build 20261126bs (beta, not on Steam)

- Newer Meitou builds can remember a known outlaw successor even with Growing bounties switched off.

- The squad record can pick up a saved opponent who appears a little after the squad loads.

- Character-panel titles join Meitou’s display-text system only when enabled at startup.

- The What’s active page uses the interface catalogue for feature names and status messages.

- Tracking characters by their lasting identities takes less work on supported Meitou builds.

- Titles in character names (test) can show a squadmate's latest title in their own panels on newer Meitou builds.

- Live Atlas portraits (test) can show the current face of a known person or rival while they are nearby.

- On newer Meitou builds, an outlaw successor keeps their TWR identity if their name or squad changes.

- On newer Meitou builds, the squad and its enemies skip repeat victory lines when the game has already called for one.

- Visiting traders and couriers wait for someone from your squad to hear their outpost news.
- Outpost defence record (test) remembers the raids your squad fought and who fell during recent defences.
- Outpost defences credit the squad for its own fighting and casualties.
- Animal companions remembered (test) gives fallen squad animals a memorial and seasoned companions a title.
- Witnesses remember faces (test) lets someone who saw a crime recognise the culprit on their return to town.
- Squadmates remember each other (test) adds occasional words for a friend they lost or avenged.
- Anniversaries (test) remember the squad’s first milestones and its fallen friends when another year comes round.
- Fallen leaders remembered (test) records verified deeds and gives their old towns weeks of news about your squad.
- Leader news only credits the squad for a fatal blow it was seen to land.
- Light, Standard and Full in Squad Record Settings switch between lighter checks, the usual features and the preview features.
- Archived the first Lua test notes and linked them to the current Meitou play-test guide.
- Outpost histories share one pass over nearby people when several settlements are being watched.
- The Squad Record keeps a fight’s progress when you save and load before it ends.
- What’s active in the Squad Record shows which features are on and why an enabled feature may be unavailable.

## Build 20261126br (beta, not on Steam)
- Couriers retain their route when a companion mod uses the shared platoon tag.
- Daily playtest summaries restart their counts when you load a world.
- Long playtest logs keep their first feature events as well as the most recent ones.
- History names only the squadmates who actually went down in a fight.
- Silent factions stay quiet when asked for news through the character menu.
- A few lines put right: "Honour" and "adviser", the old empire's famine told as the rumour it is, and no promised deadline for
  Grayflayer Village.
- Prisoner news can reach the squad when all other sources of news are off.
- The escort menu keeps the named target when a different squad leaves the roster.
- Bodyguards and base defenders only count as your hired blades when their contract serves your faction.
- Couriers, Western Hive envoys, prisoner recovery parties and escorts can start on Meitou 0.23.2.

## Build 20261126bq (beta, not on Steam)
- On Meitou clients with the new Controls hook, the Squad Record key is rebindable by default.
- Keepsake heirs can show Grieving, and returning rivals can show Old wound. The two status lines leave stats alone.
- The Atlas keeps a page for people the squad helped. History remembers a reunion or a confirmed death.
- A person who remembers your help may pass on nearby news or give what they can spare.
- Someone you helped may recall the deed when your squad comes back to where they settled.
- Kindness remembered can keep track of where someone settled after the squad helped them.
- Kindness remembered keeps the story of a prisoner the squad verifiably releases from another faction’s cage.
- When you talk to a townsperson, you can ask “Heard any news?” on Meitou clients that support conversation replies.
- Cage entry and release now appear in the play-test journal when Meitou reports them.
- Kindness remembered begins keeping the names and deeds of strangers the squad tends in a life-threatening moment. Thanks to Lodred for the idea.
- Bathhouse patrons are left out of lookout calls and town news menus. Added world checks for Bathhouse parties and Kenshi Races recruits.
- **Active pursuits stay on the road.** Bounty crews, outlaw reprisals and hunting rivals keep their party when Meitou would otherwise remove it between loaded areas.

## Build 20261125bp (beta, not on Steam)
Everything in bn and the bo performance hotfix, plus:
- **Collect bug-report logs on Linux and macOS.** The release includes a terminal command that bundles Meitou and recent TWR logs.
- **Limb losses reach the squad record when they happen.** On current Meitou, the record gives credit for a new loss once and leaves
  prosthetic changes out of that tally.
- **One fight through a brief knockout.** A nearby opponent coming round can still be part of the same fight on current Meitou.
- **The squad record clears stale entries as characters leave the world.** A named enemy's last-hit claim still follows them off
  screen and gives way if someone strikes them when they return.
- **History names who got there first.** When Meitou identifies the faction that killed a known outlaw off screen or names another
  character who killed your rival, the news credits them. An earlier hit from your squad no longer claims a confirmed outside kill.
- **The road can finish a raid or outlaw reprisal first.** News says when another party wiped them out off screen, and your squad
  gets no credit for it. If Meitou simply removed the party, it can pick up where it left off. Rivals confirmed among the dead of a
  wiped-out party are remembered in History.
- **Bounty crews stay on the road through a save.** On current Meitou, a new crew is saved even if it has yet to come into view.
  The same crew keeps hunting when you load.
- **Rivals and bounty crews can be found again after loading** even if another mod uses the same squad's old shared tag. Their old tags
  still work on earlier versions of Meitou.
- **Lighter on the game** (after a player found TWR laggy on a big mod list): town criers do far less work when nobody is close
  enough to hear them; the Atlas builds its pages about three times faster and reuses a person's page until something on it changes;
  the Squad record panels share one look at the squad instead of each scanning everyone. Nothing plays differently.
- **New setting "Lighter checks"** (off): existing Atlas pages and the Squad record panels refresh half as often, for big mod lists.
  What the squad sees, hears and does is still noticed at the usual rate.

## Build 20261125bo (Steam hotfix, built from bm's source, not from bn)
bm plus the four performance changes listed under "Next build" above ("Lighter on the game" and "Lighter checks"), nothing else.

## Build 20261125bn (beta, not on Steam)
- **Rivals come back with what their people can afford.** A rival who lost a leg used to return on a shoddy Economy Leg whoever they were,
  and a lost arm stayed lost. Now their faction decides: starving and hungry bandits, Dust Bandits and the like still limp back on a shoddy
  Economy Leg and stay one-armed; the nations, the hives, the ninjas and the bigger gangs come back on a standard Economy Leg and with a
  lost arm replaced too; Tech Hunters, traders, nobles, the guilds and slavers on a high-grade Skeleton leg and arm. Word on the road says
  which ("on a fine skeleton leg").
- **Wealthy rivals talk about their new limbs**, in their own people's voice, when they close in: a Tech Hunter's ancient work from World's
  End, the Traders Guild putting it on your account, a slaver who sold three of your sort to pay for it (each names the arm or leg). A rival whose arm was replaced no
  longer says "One arm's enough for you lot."
- **The neck slot works beside NUE.** NUE's inventory claims the game's neck slot for itself and hides it, which left TWR without one
  (trophies and keepsakes couldn't be worn). On Meitou 0.23 TWR now adds its neck as a second neck section in its usual place.
- **For other mods (API version 6):** `LeaveAloneId` leaves another mod's named character alone by Meitou 0.23's lasting id, so a rename
  doesn't undo it (asked for on TheWastelandRemembers #36); `StrikableAfter` and `StrikeAnswer` tell a war mod when it may strike a named outlaw's
  camp: 7 game days after they rose, once per 30 game days, never while wounded, unknown to the squad, or with their men out after it
  (WarOrchestration #42).
- **For other mods (API version 5):** `Titles(character)` gives one squad member's titles with their names, so a mod like PZA's Service
  Record can show them beside its own numbers.

## Build 20261125bm (Steam release)
Build bl plus, on Meitou 0.23 (setting "Squad record in the game's panels", on):
- **Titles and record in the character panel.** Under a squad member's stats: the title they are known by (all of them on hover) and
  their kills and fights won.
- **Keepsakes and warrants on hover.** A keepsake's tooltip says how and where its owner fell and whether they were avenged; a bounty
  hunter's warrant, which town signed it.

## Build 20261125bl (Steam release candidate, not uploaded)
- **Meitou 0.23 support.** 0.23.0 refused the mod (its version range stopped below 0.23); the range now runs up to 0.24. Checked on 0.23.0:
  builds, loads with every setting, every engine call the DLL makes is there, and every test passes. Not play tested on 0.23 yet.
- **What bk did on the 0.22.2 nightlies now works on 0.23.0**, the first release with Meitou's AI rewrite: stalled bounty crews attack,
  the Fallen say how they died, and a crew the game removes keeps hunting.
- **Meitou 0.23's character lifecycle notices** (MeitouClient#1370): with Collect playtest diagnostics on, the log
  notes the squad's knockouts and limbs lost, named characters leaving the world, and (with Log quest changes) anyone put in or let out
  of a cage and anyone joining or leaving the squad. Someone who joins is counted as with the squad from that moment. Older Meitou: no
  change.

## Build 20261124bk (Steam release candidate, not uploaded)
Build bj plus, on Meitou's 0.22.2 nightlies (each needs a hook the nightlies added; 0.22.1 and older play exactly as bj):
- **The Fallen say how they died.** One who bled out after the fight, starved, or was shot, executed or eaten was "Cause of death
  unknown" on the Fallen page, their grave and their keepsake. The game's own death notice now says how ("Bled out on day 3 at Squin"),
  and names a killer the squad record didn't see strike (a crossbow bolt, an execution). Kept in the save (record format 14).
- **A bounty crew the game removes is no longer "finished".** Any crew that vanished counted as beaten by your squad. The game now says
  why a squad left the world: one it took out for its own reasons is placed again and keeps hunting; one beaten on the road by someone
  else is no win of yours ("The road finished them first").

## Build 20261123bj (Steam release candidate, not uploaded)
Build bi plus:
- **Ask townsfolk for news is on by default** and no longer a test feature (Meitou 0.20.2 and later: right-click someone in a town).
- **The Hub's crier speaks**, and so do the criers of the United Cities' prosperous towns (Heft, Heng, Bark and the rest in their good
  times). Those towns belong to factions with no news lines of their own, so their criers never had anything to say; they now pass on
  what their neighbours hear (the drifters' news in the Hub, the United Cities' in the peasants' towns).
- **On Meitou's AI rewrite (the 0.22.2 nightlies), a bounty crew that stops short of you attacks again.** The order the game used to
  give was removed in the rewrite; TWR now gives the rewrite's own Assault order through the order queue. Older Meitou is unchanged.

## Build 20261123bi (Steam release candidate, not uploaded)
Build bh's code, released to the Workshop (the first upload since 20261115ai). Test features stay off by default; Collect playtest
diagnostics is off. Checked on Meitou 0.17.3, 0.22.1 and v0.22.2-nightly.20261123 (build, settings, engine references, unit and world
tests); not play tested as a build of its own.

## Build 20261122bh
From a second play test (bg):
- **Keepsake and charm icons, really this time.** The items still told the game to draw their icon from the coin's 3D model, which shows
  as nothing; with their own icon set, they now use it.
- **Captives answer in their own voice.** Ask a caged Shek, a Holy Nation zealot, a bandit, a skeleton, a ninja, a hiver or a cannibal for
  news and each refuses in their own way; a Hive Queen screams.
- **Names keep their capital in news** ("Not long ago: The Queen was taken alive", not "the Queen").
- **"Lost a limb and kept going" only when they did.** A limb lost in the hour before death no longer counts.
- **Victory and mourning lines play whenever talk is on.** At the default talk amount most of them were silently dropped; the amount now
  thins only gossip, reactions and banter.
- **The Hive envoy's F10 row says what holds it back** (her cage, the outpost, the hive's mood), so a missing envoy can be traced.

## Build 20261122bg
From a play test of bf (a new save, every test feature on):
- **Keepsakes and charms show in the bag.** They were copied from a coin record with no icon, so they were invisible. Each now has an
  icon of its own.
- **A fallen squadmate leaves the Record page at once**, not when the body is cleared away.
- **An empty shelter is enough to found an outpost.** Before, it needed a piece of furniture inside.
- **News of a captive comes from your outpost**, not from the nearest town ("News from Rebel Base").
- **Captives can't be asked for news, and nobody tells you news about themselves.** The caged Queen had told the squad she'd been taken.
- **The Western Hive envoy and the ransom find the Queen in your cage** by who she is, as the prisoner case does.
- **Day numbers agree.** Keepsakes and heard news counted a day ahead of History and the game's own clock.
- **The neck slot sits clear of the inventory** (under the weight box), and an F10 row moves the neck charms live to find their fit.
- **Play-test logs keep the whole session.** The outlaw camps wrote a line per camp every refresh, which filled the log and pushed
  every other event out of the timeline; now a camp's line is written when it changes, and the general log can no longer push out a
  feature's own rows.
- **Fiefdom (and mods like it):** a town mod's residents and guards are left out of the squad record, its fights, keepsakes and rivals.
- F10 rows with line breaks showed "?"; Rivalry Core and Recap are logged with their own version numbers.

## Build 20261121bf
Play testing made simpler:
- **With Collect playtest diagnostics on, the play-test log saves itself** every minute, one file per launch
  (Documents > The Wasteland Remembers). No Export click needed; a crash or a second launch loses at most a minute.
- **The visible neck charms have their models** (setting "Visible neck charms", off by default): a Shek charm on Kral's Mark and Holy
  Nation beads on Okran's Token, 3D models by **Mazal Tofuson**. Their fit is a first guess until a play test.
- **Save logs for a bug report.bat also collects the play-test logs** (the last 14 days) and TWR's settings, so one double click still
  gathers everything.

## Build 20261121be
**Works on Meitou's AI rewrite** (code-mod API 3, in the 0.22.2 nightlies from 21 November). On those, bounty crews, couriers and outlaw
camps could not be made at all: the engine call that picks a squad's orders changed shape. TWR now uses whichever shape the game has, from
0.17.3 to the newest nightly. On the AI rewrite, a crew that stalls short of you is no longer ordered to charge (the order is gone); it
keeps following.

From an outside review's fourth round and a full sweep (each with a test that fails on bd):
- **A squadmate's memorial no longer names a killer who wasn't one.**
- **Handing in part of what a quest or toll asks for no longer counts as the whole.** The line that takes the items now checks you have
  them all.
- **News heard from someone keeps its own time and place**, not another event's.
- **With town heat off, no bounty hunters come for heat.**
- **A new game no longer shows the last game's map marks** (rivals included).
- **Other mods passing a broken number to TWR's heat calls are refused** instead of spoiling a town's heat.

**New, all off by default** (Squad record > Settings, each marked "test"): outpost history and couriers, town handover history, prices by
reputation, recruiting a rival beaten three times, keepsake stories, prisoner cases and deals, Western Hive envoys, outlaw, Shek and covert
recovery parties, escorts for freed prisoners, visible neck charms, a native record hotkey. **Collect playtest diagnostics** (also off)
keeps a timeline you can export from History (Mark test point, Export playtest log) for bug reports.

## Build 20261119bd
From an outside review's third round (each with a test that failed on bc):
- **Squad roles work on Meitou 0.22.** Choosing a role (Guard home and the others) failed: the engine's command gained new parameters.
- **Escorts follow the same squad after a load** (Meitou with saved squad tags); an old escort setting is cleared once and chosen again.
- **Stolen goods count for the town they were taken from**, even when the thief is standing outside it.
- **Bounty crews keep their own identities across saves** (Meitou 0.20.2+), and a raid party that hadn't loaded yet comes back after a
  load instead of counting as caught.
- **Another mod's tag on a rival's squad is left alone**, and Recap no longer gets a place from the previous game.

## Build 20261119bc
From a play test of bb (lookouts and alms confirmed working):
- **A hunting rival comes for you after a load.** Since ba, a rival out of sight after loading was never steered and sat where it was,
  "hunting", for days. TWR now tags the rival's squad, and Meitou 0.20.2 and later keep the tag in the save. On older Meitou the rival
  waits until you come near.
- **A rival who lost a leg gets the iron leg whenever they're in the world.** Before, only at the moment the hunt began, so one out of
  sight then crawled after you instead.
- **Recap pictures:** our moments without a place of their own use where your squad is, so Recap can take a picture. A squadmate's
  death is no longer sent twice (Recap shows it itself).
- **World map tooltips:** rows no longer run together ("Rivalhunting your squad"); the meaningless "Last heard of here" row is gone.

## Build 20261119bb
From an outside review's second round (each tested against the old code):
- **Lookouts call out hostiles again.** They never did on Meitou: a counter started at the lowest possible number and the first call was
  always "too soon". A sleeping squadmate no longer takes the call from one who is awake.
- **Contracts, alms and raid rewards warm the faction again.** The faction was looked up by its display name where the game wanted its
  record id, so no reward ever reached it.
- **After loading another save:** a march watched in the old game is no longer credited to the squad as broken; an "Ask for news" click
  from the old game's menu can't be answered by someone in the new one; pursuers no longer inherit the old game's progress and orders.
- F10's quest and raid rows read a line written in the tick, as the others already did.
- Tests that save and load the squad record for build ba's keepsake and arena fixes.

## Build 20261118ba
Fixes from an outside review of the code (each checked against the code first; the tests fail on the old code):
- **Rivals no longer stop for the session after a load.** A rival pass in the first ticks after loading, before the squad was in view,
  threw an error and switched rivals off until the next start.
- **Two bounty crews after a load each find their own squad.** A crew left out of the save could take another crew's, and that crew was
  then placed again beside its own.
- **A rival's saved squad number no longer steers someone else's squad** after a load (squad numbers are handed out again at every load).
- **A won fight stays won** when a squadmate dies elsewhere during it.
- **Keepsakes wait for someone to keep them:** if nobody is standing when the hour runs out, the keepsake waits (up to two days), and a
  keepsake still to be given is now kept in the save.
- **Arena sport survives a save:** a named fighter struck in a bout who bleeds out after a reload still counts as sport (no heat).
- **An outlaw's successor whose gang wasn't in the save** is placed again once the spot is clear, not only on the first try.
- **Stolen goods:** takes from one town and owner within an hour count as one theft; a later one waits on its own 12 hours.
- **Ask for news:** a question asked just before a load isn't answered in the loaded game, nor after the setting is switched off.
- **F10 rows** read a line each system writes in its own tick, instead of reading the game while it runs.

## Build 20261118az
- **After loading a save (Meitou 0.21+), bounty crews and outlaw reprisal parties the save left out come back at once**, on the first
  tick with your squad in view, instead of at the next pass a few seconds in: the engine now says when a save has loaded. Older Meitou
  works as before. Not play tested.

## Build 20261118ay
- **Meitou 0.22 support.** The version range now runs up to 0.23 (0.22.0 would have refused the mod). Checked on 0.22.0 and the
  0.21.1 nightly: builds, loads with all settings, every engine call the DLL makes is there, and every test passes. Not play tested on
  0.22 yet. Nothing else changed from ax.

## Build 20261118ax
- **Keepsakes on Meitou 0.21 (bug fix).** When a squadmate died on 0.21, no keepsake came and the squad record stopped for the rest of the
  session: 0.21 changed the game's "add to inventory" call. Fixed, and the same for barmen's gifts. If nobody comes to the body within a
  game hour, the nearest squadmate still gets the keepsake. Also in hotfix 20261118ai3 for the Steam version.
- **Bounty crews that stop short now attack.** A crew on screen that gets no nearer for a while is ordered to attack (seen in play: one
  waited 375 m away for half a day). Distances are measured from the crew's people.
- **Rivals in F10:** the rivals row says how far a rival is and whether they're on the road or in the world; the log notes it hourly.
- **Ask for news (test):** the same piece isn't told again for six game hours (a day for news about your squad); people say "Nothing
  new." and the like instead. More ways to say news is about you.

## Build 20261118aw
- **Bounty crews (and rivals and outlaw reprisals) keep closing in off screen.** In play they drifted away from a squad that waited for
  them; a hunter that goes the wrong way off screen is now walked on towards you at walking pace. The log notes where each crew is once a
  game hour.
- **Arena wins get their victory line again** (av had taken it away with the fight count): a Proving Grounds bout counts as a fight.

## Build 20261118av
- **News heard once:** news another mod has already written into History (Proving Grounds notes your arena wins and reports them too) no
  longer gets a second identical line.
- **Ask for news (test):** townsfolk tell you other news first. When the only news is something your squad did, they say so ("Everyone's
  on about your lot.") instead of telling you about yourselves as a stranger would.
- **Map marks (test):** news marks no longer repeat the town's name over its own label, and long texts in tooltips sit on a row of their
  own, where they used to run into the row's label.

## Build 20261117au
- **Proving Grounds (BeatTheCount's arena, 0.2.0 and later):** a blow traded in one of its bouts, in your own arena or Scratch's, is
  sport. Your record still keeps the knockouts, but no town's heat rises, nobody becomes a rival, no outlaw counts as struck and no raid
  party as broken. Scratch's arena fighters are never made rivals or renamed. Nothing changes without Proving Grounds.

## Build 20261117at
- **For other mods (API version 4):** `Outlaws()` lists TWR's named outlaws (status, successor, mood, bounty, home regions, camp),
  `OutlawAt(x, z)` says whose ground a point is on, `HideoutStruck(...)` lets another mod's war band strike an outlaw's camp (the outlaw lies
  low, and no reprisal comes after your squad), and `TownNode(town)` gives a town's stable id for shared frameworks. Nothing changes in play
  unless another mod uses them.

## Build 20261117as
- **Towns miss stolen goods** (Meitou 0.21 and later; setting "Towns miss stolen goods", on). Goods your people take from a town's shops,
  homes, storage and machines raise that town's heat, more for more valuable goods. Seen taking them: at once, on top of the crime
  itself. Unseen: the town misses them half a day later, and heat rises then; anything worth 2000 cats or more goes into History ("Squin is
  missing a katana and wants to know who took it."). Your own faction's goods, ownerless goods and anything under 100 cats don't count.

## Build 20261117ar
- **Meitou 0.21 support.** Meitou 0.21.0 refused the mod (its version range stopped below 0.21); the range now runs up to 0.22. Checked
  on 0.21.0: builds, loads with all settings, and every test passes. Not play tested on 0.21 yet.
- Behind the scenes: TWR's link to Rivalry Core is now tested against the real Rivalry Core (its published 0.6 beta), not only a stand-in.

## Build 20261117aq
- **A bounty crew or reprisal party killed just before a save stays dead.** Meitou's newest nightly keeps killed squads in the save; TWR
  now reads one as beaten instead of sending the same men after you again.
- **Three new test features for Meitou v0.20.2-nightly.20261117 and later, all off by default** (Esc > Settings > Mod settings):
  - *Marks on the world map:* rivals still about, outlaw camps the Atlas knows, places of news your squad heard this week.
  - *Ask townsfolk for news:* right-click someone in a town and ask; they tell you the biggest news that has reached them.
  - *Factions' change of heart in History:* when a faction turns against your squad or warms to it, History says why.
- Behind the scenes: tests now make real bounty crews with the game's own population system.

## Build 20261116ap
- **For other mods (API version 3):** `SendHunters(town, reason)` has a town send a bounty crew now, for another mod's reason (a bank's
  unpaid loan, a broken contract), and `LeaveAlone(name, faction, source)` marks a character another mod has named (a war leader) so
  it is never made one of your rivals. Nothing changes in play unless another mod uses them.

## Build 20261116ao
- **One hunting party at a time with Rivalry Core.** When Rivalry Core 0.6 or later is installed (The Ashen Hand and other mods build on
  it), our bounty crews, outlaw reprisal parties and returning rivals share its rule: only one hostile party is after you at once, whichever
  mod sends it. A crew or rival whose turn it isn't waits and sets out once the other party has been beaten or given up. Without Rivalry
  Core nothing changes.

## Build 20261116an
- **Right-click a keepsake** (Meitou 0.20.2 and later): whoever holds it turns it over and says a line for the fallen ("For Hollin.",
  "Bad Pete is still out there, Hollin. Not for long."), and you're told how they died and whether they've been avenged. The keepsake's
  story is written again as it stands now: who holds it, and who avenged them if someone has since.
- **Right-click a bounty hunter's warrant** (Meitou 0.20.2 and later): it says which town hired the crew, whether that town still wants
  you, and whether another of its crews is on the road. Warrants dropped before this build don't say who signed them; they list the
  towns that want you instead.
- On older Meitou both items behave as before.

## Build 20261116am
- **Pursuers speak.** A bounty crew, an outlaw's reprisal party or a rival come back says a line over their head the first time they close
  in to attack: "Squin sends its regards.", "Aldous Peel hasn't forgotten you.", and from a rival, words that fit what your squad did to
  them ("Remember me? You took my arm.", "Walked a long way on this iron leg to find you."), or a boast if they've beaten you before.
- News from other mods reads better: "Okran's Shield has fallen to the United Cities", "A caravan of the Traders Guild went missing".
- Behind the scenes: tests that run the mod's own systems in small synthetic game worlds against the real Meitou files (rivals getting
  away once and surviving a save, someone else on a rival's old handle, keepsake stories written into their records, news told once and
  heard near the place, a pursuer's line said once). They run on every Meitou release check.

## Build 20261116al
- **Keepsakes written for the fallen.** The keepsake a mourner takes from a fallen squadmate is now theirs by name ("Keepsake of
  Hollin") and tells their story: what it is, how long they were with the squad, their titles, named kills, who they mostly fought, last
  stands and lost limbs, how and where they fell and who avenged them, and their record (kills, fights won, knockouts, km walked).
  Written from the squad record at the moment of death, and kept with the save. A dozen keepsakes are written at once; after that the
  oldest story gives way to the newest.
- **Charms from the lore.** The Shek charm is now Kral's Mark (red cord round a sliver of horn shaped like Kral's), and every faction
  charm has a description of its own people: Tinfist's Anti-Slavers, Moll's Flotsam Ninjas, World's End's Tech Hunters, the Swampers'
  blood spider fang.

## Build 20261116ak
- **News from other mods** (Meitou Worldbuilding issue #23). Another mod can report what happens in the world: a town falls, a siege
  begins, a caravan is lost, a warlord rises (`WastelandApi.Report`, API version 2). Townsfolk, bar patrons and criers near the place talk
  about it, and when your squad comes within earshot it goes into History, the Atlas's new News section and Recap (weighty news is also
  posted as a message). The same news from two mods is told once. New setting "News from other mods" (on), and an F10 row.
- Play-test builds: F10 "test news" reports a siege at a town you type, to try it without another mod.

## Build 20261115aj
- For other mod makers: a small public API (`WastelandApi`, read by reflection, no hard dependency). Read and add town heat, see rivals
  and who is hunting the player, write to History, send Recap moments. Documented in "For modders - API.md" in the download.

## Build 20261115ai (release)
- Bounty hunters, outlaw reprisals and enemies gloating are on by default (play tested over several sessions).
- A recovering rival doesn't bleed out awake either (in play, a one-armed rival bled out on their feet).

## Build 20261115ah
- A fight is over only when everyone your squad fought is dead, down, or more than 50 m off. One who gets back up and comes at you again
  is the same fight. Other hostiles about (a busy road, a high population setting) don't count, and a stand-off ends after about a
  minute. Rivals, victory lines and the squad record's fight count all use this.
- Fighting alone? Your fighter now has a few victory lines of their own ("Just me, then, and it was enough."). The lines spoken to the
  rest of the squad ("Take their boots") wait for someone within 50 m to hear them.
- A beaten bounty hunters' crew drops a Bounty Hunter's Warrant with your squad's name on it, a trophy of the fight.
- A named outlaw killed by someone else, once you've heard of them: "Word on the road: Orsa Quillon is dead, and not by your hand."
- The log says why no rival was made after a won fight (no one notable left alive, the chance, or the last one too recent).

## Build 20261115ag
**From the build af play test** (a rival made, then dead within hours, not by the squad)
- A rival licking their wounds doesn't bleed out where they lie.
- A rival who dies at someone else's hands gets a quiet line ("is dead, and not by your hand") and no Recap moment. One your squad kills
  gets the Recap moment.
- Becoming a rival ("crawled away from the fight") is a stronger Recap moment.
- With no rival about (none yet, or the last one dead or jailed), the next won fight that leaves someone alive always makes one. Before,
  only your very first was sure; after that it was 30% and two days apart.

## Build 20261115af
**From the build ae play test** (no rival in a whole save; a beaten crew still "attacking")
- Rivals are made at once. Build ae waited until you'd walked away before making the rival, and in play every survivor was lost in the
  meantime: some unloaded once you were far off, and an unloaded character can't be renamed. The rest got back up, fought on and were
  killed. Now the survivor becomes the rival when the fight ends. You're told when you've been gone two hours and 250 m, as before. Until
  then:
  - they don't bleed out;
  - if they're killed soon after, the next survivor of the same fight takes the grudge;
  - if you carry them off or they're jailed, it's let go quietly.
- A crew or reprisal party with nobody left standing counts as beaten: "The bounty hunters Squin hired are finished." Before, one
  survivor lying in the dirt kept it "attacking".

## Build 20261115ae
- Rivals: the timer no longer resets mid-fight. A downed rival who got back up and was knocked down again counted as a new fight each
  time ("got away again", return pushed back, stronger again). Now only a rival who came hunting you can lose and get away, and one fight
  counts once. A rival's first return comes sooner (one to two days).
- A game's first three days: a downed named outlaw doesn't bleed out (in both play tests, named outlaws were dead by day 2). A killing
  blow still kills.
- Fewer named outlaws in the Border Zone (ten shared it; now three), so the Hub's first days aren't crowded with bosses.
- Town criers in the Hub: the Trade Ninjas have a crier of their own now, and every faction's proclamation comes up a little more often.
- Crews and reprisal parties: one shared check for "beaten or just not in the save", started again for each loaded game; a crew that
  runs out of time just goes home instead of being "wiped out".
- The log gets one summary line per game day (kills, Atlas, criers, victory lines, rivals, crews...), and a game shows a warning if the
  data and code builds don't match (a stale mod folder).

## Build 20261115ad
- Pursuers attack. A bounty crew, reprisal party or hunting rival loaded near you follows you (the bodyguards' follow goal, given once,
  since a running contract can't be changed). Within 60 m each of them gets the attack order vanilla dialogue uses.
- Rivals: no more "got away again" from fights they weren't in. The game reuses an unloaded rival's slot, so a respawning crew member
  counted as them; the rival's name is now checked too. Rival messages are written to the log.
- A beaten crew no longer comes back. Only a crew never seen since the game loaded is placed again (the save leaves those out).
- F10: the bounty hunters row says whether a crew is on the road, following you or attacking. The squad record row shows the build.

## Build 20261115z
- Crews, reprisal parties and hunting rivals keep walking pace all the way to you. Close to you, Meitou only nudged them along (about 70 m
  an hour in play).

## Build 20261115y
- Bounty crews, outlaw reprisal parties and successors' gangs survive a save and reload. Meitou's save leaves out a squad that has never
  been near you, so after a load it was missing (and counted as beaten). Now it is placed again where it was. "Wiped out" and "cut down"
  only when they really died.

## Build 20261115x
- Works with Meitou 0.20 (the mod's version range was "<0.20.0", so 0.20 refused it). Checked: builds and loads on 0.20.0, and the
  engine rules our moving squads depend on are unchanged.

## Build 20261115w
- Bounty crews, outlaw reprisals, hunting rivals and roaming successors move for real now. Build v's fix left them standing still: Meitou
  never moves a kept squad that has no job. They walk on a short-range patrol job aimed at you. If a squad still doesn't move, the mod
  walks it toward you at walking pace until it loads near you.

## Build 20261115v
**From the build u play test**
- Bounty hunters, outlaw reprisals, rivals hunting you and roaming successors now actually walk to their target. Since the fix in build r
  they were walking to their home town instead.
- Rivals: a rival far away could be counted in a fight it was nowhere near ("got away again" out of nowhere), which also pushed its return
  back. Fixed.
- Rivals: become one after 2 game hours with your squad at least 250 m away. One who lost a leg comes back on an Economy Leg (a real
  prosthetic), never crawling. Atlas wording: "Once a Rebel Fighter.", "Licking their wounds." Names vary per game and never repeat
  among your rivals (60 names).
- Atlas: a town you walk into counts as visited. The 12 hireable outlaws have proper descriptions. Isolde Marr is a woman in new games.
- The Squad record button sits beside Feedback at the top by default. The bounty hunters F10 row shows distance and time since sent.

## Build 20261115u
- Rivals: a survivor becomes a rival once your squad has walked away and they look like living (not bleeding out); one who dies first is
  let go. Their Recap moments come with the place, so Recap can take a picture. "Once a Dust Bandit." on their Atlas page.
- Outlaw successors now actually start (their check never ran in build t).
- Bounties start at their base price in a new game (they used to start grown); Recap only mentions an outlaw's price once they are in
  your Atlas.
- The welcome note is in gold.

## Build 20261115t
**New: rivals**
- Win a fight and leave someone alive, and they may come back for you. The survivor (the actual person your squad beat) is renamed for
  what happened: Hollin One-Arm, Tesk Crutch, Mara the Unbowed. They swear to come back.
- Your first won fight that leaves someone notable alive always makes one. After that it happens now and then, at most three at a time.
- Two to four days later they hunt your squad, a little stronger each time. Beat them and live, and they get away again. Lose, and they
  boast about it in every bar. Kill them or put them in chains to end it.
- Townsfolk near a rival talk about them by name. The Atlas has a Rivals section with each one's story. History and Recap note every
  turn. New setting **Rivals** (on) and an F10 row.

**New players**
- The Record tab opens with a short "what to expect" note in a new game, which goes away once your story gets going.

## Build 20261114s
**Plays well with other mods**
- **Landmark Banners:** with it installed, the Atlas page of each town you've been to lists what's there (a bar, a doctor, a police
  station, shops, a thieves' guild).
- **TimeLight Map:** works alongside. Both sit top right by default, so move the map (console: `topcam corner bottom-right`) or the
  Squad record button (Settings > Squad record button position).

## Build 20261114r
**New: outlaw successors** (an idea from the Meitou Discord)
- When a named outlaw dies or is jailed, someone from their gang takes over the same ground three game days later, under their own name.
  Examples: Peel's apprentice Merrin Stitch, Quillon's niece Benna, and the skeleton Tuppence built to carry his loot.
- Each of the 36 successors has a short backstory on their Atlas page.
- Their bounty starts at 60% of the outlaw's and grows while their gang raids, up to double.
- 24 new contracts, from the same givers as the outlaw's, offered once the successor has taken over.
- Townsfolk near the ground talk about the takeover, and it shows up in Recap.
- New setting **Outlaw successors** (on), and an F10 row that shows where each one stands.

**Fixes**
- Squads the mod places in the world (successors, and the test features: bounty hunters, reprisals, raids, moving camps) no longer
  throw an error when they load near you.
- Town criers, lookouts and bar patrons skip sleeping characters. From Meitou 0.19.1 sleepers can't talk, so lines were being lost.
- The Workshop title now says [Meitou].

## Build 20261114n (first release)
- Early release on the Steam Workshop, as one mod.
