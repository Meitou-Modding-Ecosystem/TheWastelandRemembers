# The Wasteland Remembers: roadmap

What's planned for the mod, in rough order. Items move when play tests and player reports say they should.
Updated 2026-12-01 (Steam build cd2, Meitou 0.17.3 to 0.25).

**Want to help?** Items marked *(open to help)* have an issue you can pick up. Comment on the issue first, so two people don't build the same
thing, then open a PR into `beta`. Bug reports with a log are just as welcome: in game, Meitou's Feedback button sends one.

## Now: polish before new features
Players asked for the existing features to work properly before more are added, so this comes first.

- **Prisoner recovery.** Your captured squadmates are taken somewhere real, and you can get them back: by force, by paying, or by
  stealth. A long job, done in stages, released only after a play test.
- **A ruin is not a town.** Empty or wrecked towns shouldn't count stolen goods or hire bounty crews. *([open to help](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers/issues/40))*
- **Bounty crews and their own town's guards.** A crew a town hired shouldn't end up fighting that town's guards.
- **Keep the squad's memory through an import.** Importing your characters into a new game should bring their record, titles and
  history with them.
- **Less talk by default, and never in the way.** Fewer added lines out of the box, and added talk never takes over a conversation that
  matters (handing in a bounty, a prisoner's offer, a quest).
- **Who may become a rival.** No Fogmen, Fishmen or thralls, and nobody about to bleed out. Cannibals may.
- **A looted rival comes back armed.** Strip a rival and they turn up next time with whatever they could find, not empty-handed.
- **Rivals on solid ground.** A rival's party should never arrive stuck on a rock face.
- **Cleaner logs.** Each status logged once, then only when it changes. *([open to help](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers/issues/41))*
- **Compatibility pass.** Every mod in `modgen/COMPATIBILITY.md` checked at its current version, plus the ones players run most beside
  TWR. *([open to help](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers/issues/42): checking a mod you use is a good first contribution)*

## Next: features with a clear shape
- **Rivals grow.** A rival who survives brings a bigger crew each time, maybe hired blades, and may take a trophy from your fallen.
- **Hunters sized to the squad.** Bounty crews that match how strong your squad really is.
- **Escorts.** Hired bodyguards that stay with who they're guarding, with their status in the Squads tab.
- **Titles from other mods.** Mods that add bosses or feats can add titles to the squad record. *([open to help](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers/issues/43))*
- **Outlaws live their news.** A raiding outlaw roams and hits caravans; one lying low keeps off the roads; one gathering men has more of
  them.
- **Named outlaws keep out of town early on,** then now and then turn up drinking in a bar in their own region.
- **Your base.** Settlers who talk about base life (no beds, a good harvest, a friend's empty bunk); guards who call out who's coming.
- **The chronicle.** More chapters: kindness, outposts, outlaws.
- **Meitou's newer hooks.** How someone left a cell (bought free, broke out, released) and how a limb was lost, so the record says what
  really happened.
- **Translations.** The interface text is already gathered in one catalogue, ready to translate. *([open to help](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers/issues/44): no coding needed)*

## Later: bigger or depending on others
- Records added from your real load order: criers, gossip and titles for modded factions and towns.
- Fame draws challengers: duellists for title holders, a rival's kin.
- Thieves at your base, remembered: what was taken, talk near the thief's ground, getting it back.
- Rivals who cheat death (a setting): a downed rival slips away before the killing blow.
- Rival outlaws moving in on empty ground; hunters going after an outlaw with a big price on their head.
- War news from other mods' wars.

## Recently done
- Looting the dead in town counts as scavenging: noticed, but never enough to make you wanted (cd).
- A name chosen in character creation isn't treated as a rename (cd).
- Pursuers chase your squad, not other mods' people who share your faction (cd).
- Works on Meitou 0.25 (cd2).

Full history: `modgen/CHANGELOG.md`.
