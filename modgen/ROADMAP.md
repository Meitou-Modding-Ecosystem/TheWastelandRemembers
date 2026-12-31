# The Wasteland Remembers: roadmap

What's planned for the mod, in rough order. Items move when play tests and player reports say they should.
Updated 2026-12-28 (build dk, Meitou 0.17.3 through 0.65.x).


For TWR reports, run `Save logs for a bug report.bat` or `save-logs.sh` in LivingWasteland and send the ZIP to the mod author.

## Now: polish before new features
Players asked for the existing features to work properly before more are added, so this comes first.

- **Prisoner recovery.** Your captured squadmates are taken somewhere real, and you can get them back: by force, by paying, or by
  stealth. A long job, done in stages, released only after a play test.
- **Bounty crews and their own town's guards.** A crew a town hired shouldn't end up fighting that town's guards.
- **Rivals on solid ground.** A rival's party should never arrive stuck on a rock face.
- **Cleaner logs.** Each status logged once, then only when it changes.
- **Compatibility pass.** Every mod in `modgen/COMPATIBILITY.md` checked at its current version, plus the ones players run most beside
  TWR.

## Next: features with a clear shape
- **Rivals grow.** A rival who survives brings a bigger crew each time, maybe hired blades, and may take a trophy from your fallen.
- **Hunters sized to the squad.** Bounty crews that match how strong your squad really is.
- **Escorts.** Hired bodyguards that stay with who they're guarding, with their status in the Squads tab.
- **Titles from other mods.** Mods that add bosses or feats can add titles to the squad record.
- **Outlaws live their news.** A raiding outlaw roams and hits caravans; one lying low keeps off the roads; one gathering men has more of
  them.
- **Cave outlaws with Excavation.** A couple of named outlaws who exist only when Excavation is installed, each holding a cave you can
  go into to fight them.
- **Named outlaws drink in town.** Now and then one turns up drinking in a bar in their own region.
- **Your base.** Settlers who talk about base life (no beds, a good harvest, a friend's empty bunk); guards who call out who's coming.
- **The chronicle.** More chapters: kindness, outposts, outlaws.
- **Meitou's newer hooks.** How someone left a cell (bought free, broke out, released) and how a limb was lost, so the record says what
  really happened.
- **Translations.** Nine languages are in (dj). About 600 of the newest lines are still in English.

## Later: bigger or depending on others
- Records added from your real load order: criers, gossip and titles for modded factions and towns.
- **Allies, the rivals' mirror.** Someone you spared, freed or helped turns up when your base is raided, keeps their own faction's
  patrols off you, offers quests, and with your help climbs the ranks inside their faction. *(a player's idea)*
- Fame draws challengers: duellists for title holders, a rival's kin.
- Thieves at your base, remembered: what was taken, talk near the thief's ground, getting it back.
- Rivals who cheat death (a setting): a downed rival slips away before the killing blow.
- Rival outlaws moving in on empty ground; hunters going after an outlaw with a big price on their head.
- War news from other mods' wars.
- Criers with something to say in towns that are quiet now, starting with the Fishing Villages.

## Recently done
- Prisoners matter: a caged gang leader's men may come for them, and the Western Hive pays for its Queen (di).
- Squadmates call each other by nicknames they've earned (di).
- Five wanted outlaws who never appeared can be found, and go for your squad only (di).
- Tora's duel can be finished, and a dozen jobs that almost nobody could offer are easier to find (di).
- One person in a squad offers work instead of all of them, which also makes holding Alt lighter (di).
- Rivals mostly keep their own names (di).
- Nine languages, translated by Beep Tofuson, who also wrote the first version of the code behind them (Russian in di, the rest in dj).
- A rival's name over their head, and their story in the Atlas. Jame's idea (dj).
- With the script refused by Meitou, the mod's people stay quiet and pay nothing. Reported by SMIDGE and Porkatree (dj).
- The mod's rules work in translated games (di).
- Off by default: hunters who rob a beaten squad and leave, and a bar of your own (di).
- The twelve recruits can be hired again, and pay is only taken when they join (dh).
- The squad defends itself against bounty crews (dk).
- A bounty crew that beats the squad robs it, bandages one person and leaves. Two settings, both on (dk).
- Only the host and admins change the mod's settings on a server, on Meitou 0.53 or later (dk).
- Someone exiled from a Fiefdom town, or an Excavation guide who led the squad into a trap, may come back as a rival (dk).
- Most of the named outlaws can be recruited with Recruitable Prisoners (dk).
- Rivals who were looted come back dressed, and bounties are offered near where the outlaw is (dk).
- Translated games use their own names for towns and factions (dk).
- Prisoners say the lines they were given (dh).
- Jobs and contracts on an outlaw stop once they're dead (dh).
- 15 jobs and 8 outlaw contracts that nobody offered can be found again (dh).
- People who don't speak in the base game don't speak here (dh).
- A warning before a fight over a training dummy, and no attack warnings about visitors (dh).
- Remarks from people who see your squad don't cost standing or add bounties (dh).
- In co-op, a friend's server no longer overwrites your own settings (dh).
- Three jobs can be finished again: their steps named a faction nobody in the game belongs to. A new check catches such lines (dg).
- Bandit toll, parley and begging talk reads your standing again (dg).
- A rival still far off is no longer called "waiting outside" before they reach the town (dg).
- The Squad record's What's active tab no longer makes the window vanish (dg).
- Locals asked for news talk about Supply Lines' sieges, hunger, prices and shortages, and its caravans stay its own (dg).
- Wild-squad rivals use Meitou's TakeWildSquad when a Meitou build has it, and turn it off if it fails (dg).
- Runs on Meitou up to 0.65 (dk).
- Outlaws stay out of zones they outclass: Skin Bandits back in the Sonorous Dark, not next to the Hub (de).
- Caravan traders trade again instead of offering jobs on every Trade click (de).
- Works with Excavation: an outlaw's gang in one of its caves stays there (de).
- About 120 lines reworded to fit who hears them (Shek, Hivers, skeletons, Holy Nation women, lone travelers) (de).
- Rivals and bounty crews walk around rocks off screen, get the time to reach you from far off, and wild-squad rivals come at you (de).
- Bounty hunters and rivals come to the edge of the town you're in and wait there, instead of stopping far off; bounty crews go after squad members outside town (dc).
- The Atlas tab opens again for squads that met two factions with the same name (db).
- Graves are off by default: turn on "Build graves" in Settings to place them (db).
- Rivals reach you more often, take off their shackles before coming back, and escaped slaves lie low first (db).
- Only guards notice contraband; about 40 leaders and bosses, Skin Bandits and the United Heroes League react to your real standing (db).
- Errand givers remember you; works better with Living Voices and Skill Level Up Info (db).
- Windows bug-report ZIPs include Meitou dialogue logs when available (cy).
- Multiplayer players can use the grave menus, guest beds, prisoner deals and rival recruitment offers (cx).
- The new Squad Record adds a sortable member table, History filters and an Atlas with pins, cross-links and a camera-based Near you filter (cu).
- Former squadmates who settle in a Fiefdom town keep their records and are remembered if they die (cu).
- Paid live captures count toward bounty titles, and news follows named outlaws through capture, jail and release (cu).
- A Jobs tab in Squad Record: every open job, what to do next, where, and the pay; Dismiss frees a slot (cm).
- Outlaw jobs pay for a capture too, and nobody asks you to kill an outlaw who is already in chains (cm).
- Ruins and empty sites no longer build town heat or hire bounty crews (cm).
- Importing a save can keep the squad's record, History and keepsakes (cm).
- Less added talk out of the box (25%), and bounty, recruitment and trade conversations come before small talk (cm).
- No Fogmen, Fishmen, thralls or dying people as rivals; rivals treat their wounds and re-arm before they return (cm).
- Named outlaws' bands leave a new squad alone for its first two days (cm).
- TWR items keep their record numbers, so they survive updates (cm).
- Looting the dead in town counts as scavenging: noticed, but never enough to make you wanted (cd).
- A name chosen in character creation isn't treated as a rename (cd).
- Pursuers chase your squad, not other mods' people who share your faction (cd).
- Works on Meitou 0.25 (cd2).

Full history: `modgen/CHANGELOG.md`.
