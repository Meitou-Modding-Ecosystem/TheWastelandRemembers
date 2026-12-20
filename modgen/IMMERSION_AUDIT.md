# Immersion audit: lines that don't fit who hears them (plan, 2026-12-20)

Top priority (the owner, 2026-12-20). Ships in the next build. Started by roadmap 2.123: Shek squads were called "flatskin".

## Why the earlier audits missed it
`COMMON_SENSE.md` (1.41) checked the speaker's state, faction standing, places and time. Nobody checked the listener: their race,
gender, how many they are, or titles they've earned. Vanilla handles all of this with word swaps; TWR's writers often typed the word.

## Ground truth: vanilla's own word swaps (Dialogue.mod, read 2026-12-20 with `gamedb.py`)
| Swap | What it picks between | TWR risk |
| --- | --- | --- |
| `/FLATSKIN/` | flatskin (Greenlander, Scorchlander), outsider or outcast (Shek), tin man (Skeleton), bug man (Hive), earned titles | literal "flatskin" |
| `/HE/` `/HIM/` `/HIS/` `/HEIS/` | he, she, they; him, her, it, them | gendered pronouns for a squad member |
| `/BROTHER/` `/BOY/` | brother or sister; boy, girl, man, woman | lad, lass, sir, madam, brother, sister |
| `/IWE/` `/MEUS/` | I or we; me or us (squad of one or more) | "you two", "all of you", "you alone" |
| `/RACENAME/` `/RACENAMEHIVE/` `/RACISTNAME/` | the listener's race, or a slur for it | "human" said to a skeleton or Hiver |
| `/OUTLANDER/` `/PEASANT/` `/MYFACTION/` | traveller words, caste words, the speaker's faction | fine as is; use them more |

Sizing (crude regex over `content/*.json`, 2026-12-20): about 96 distinct lines with a literal "flatskin", 420 lines with a gendered
form of address (many about third parties), 15 lines putting food, blood, hair or skin on the listener ("you look hungry" to a
skeleton), 3 that fix the squad's size.

## Classes to check
- **A. Literal swap words aimed at the listener:** flatskin, brother or sister, lad or lass, sir or madam, he or she for a squad member,
  I or we for the squad.
- **B. Race facts aimed at the listener:** to check on kenshi.wiki before any rule is written: what skeletons
  do and don't do (eating, bleeding, hair, beds), what Hivers look like and live by, Shek horns and boneplates; "human" said to someone
  who isn't one. Lore per line.
- **C. The speaker's voice:** a Shek speaker talking like a human ("we flatskins"), a Hiver using human idiom, a skeleton talking about
  food. Speaker race guards (`races`) checked against the text.
- **D. Faction stance against the listener's race or sex:** the Holy Nation warm to a Shek, Hiver or skeleton, or treating a woman as
  it would a man; the Shek speaking to a skeleton as to a flatskin. Lore first (Holy Nation: kenshi.wiki/the-holy-nation).
- **E. Earned titles and world state:** a Shek calling the Phoenix's killer "flatskin" (vanilla gives titles), a boss "still standing"
  after the squad killed them. States already guard many; recheck the ones that address the squad.
- **F. Squad facts:** lines that assume one person, several, armed, rich, a base, a slave past. Partly covered in 1.41.

## Steps
1. **Listener check tool** (`listener_check.py`, no game needed): for every TWR line, work out who can hear it from the dialogue's
   and line's conditions (target race, `DC_IS_FEMALE`, target faction, event type: bar talk speaks to the room, Talk To and
   reactions to the target), then run class A to F rules against each possible listener: male and female Greenlander and
   Scorchlander, male and female Shek, Hiver, Skeleton, a squad of one and of several. Output: one row per line that can reach a
   listener it doesn't fit, with the file, id, text and the listener. Tests with known-bad and known-good samples.
2. **Review and fix, class by class, A first.** Preference: a vanilla swap (`/FLATSKIN/`, `/BROTHER/`, `/HE/`...), else a neutral
   rewrite, else a guard (`target_races`, `DC_IS_FEMALE`), never a guard that silently drops a line for half the players. Third-person
   talk about humans in general stays. Every changed line keeps the British voice and gets its lore page noted. Grammar after a swap:
   "a" before outsider becomes "an", or rewrite.
3. **Lock it in:** `validate.py` fails the build on a class A literal in a line aimed at the listener; `listener_check.py` runs in
   `codex_check.sh` and must report zero unreviewed rows (reviewed exceptions listed in a small allowlist with the reason).
4. **Play test, then logs:** a short session each as a Shek, a female Greenlander, a skeleton and a Hiver (the owner); read the
   dialogue logs for any line that doesn't fit. Add a listener column to `log_review.py` where the log names the target.
5. **The same question for systems, not only lines:** "what does the player actually see?" for each system in `COMMON_SENSE.md`
   (the pursuers that waited 7 km off were this kind). `log_review.py` covers pursuers; add a row per system as its check is written.

## Status
- [x] 1 listener check tool (`listener_check.py`, tests in `test_listener_check.py`)
- [ ] 2 fixes: [x] A (flatskin, brother and sir, "human")  [x] B for skeletons  [x] F (squad size)  [ ] B for Hivers and Shek
  [ ] C (speaker voice)  [ ] D (faction stance)  [ ] E (titles, world state)
- [x] 3 build checks: `build_mod.py` fails on an unreviewed row or a stale allowlist entry; `codex_check.sh` runs the tool and its tests
- [ ] 4 play test  - [ ] 5 systems pass

## What step 2 found and did (2026-12-20)
The tool reads each line's guards (target race, the speaker's race when the player talks, `DC_IS_FEMALE`, `DC_SQUAD_SIZE`,
`DC_STARVING`) and tests every listener that can still be there. First run: 205 rows. Fixed:
- **Flatskin (about 50 lines):** said to the squad or about its deeds. Now `/FLATSKIN/` ("Draw, /FLATSKIN/.") or "outsider" where a
  swap can't take an article ("An outsider slew the Ghost"). Talk about humans in general stays ("the flatskin lands").
- **Holy Nation officials (10 dialogues):** kenshi.wiki/the-holy-nation: courteous to men, neutral to women ("Let me guide you,
  woman"; "child"). Each "brother" line now has a woman's copy behind `DC_IS_FEMALE`. Prisoners, dissenters, Starving Bandits, Shek,
  Valamon and squad banter use vanilla's `/BROTHER/` (brother or sister). Hivers take male address: other races call them "he"
  (kenshi.wiki/hive), and Yamdu calling a woman "sir" is canon there.
- **Skeletons:** kenshi.wiki/skeleton: no hunger, immune to weather, oil not blood, no skin. Skin threats (Skin Bandits, the Savant's
  people, Skeleton Bandits) moved to their own lines with `target_races`: humans only for the Skin Bandits (kenshi.wiki/skin-bandits:
  they hunt humans and are neutral to Shek, Hiver and skeleton players). "Eat something" and "your blood" lines reworded.
- **Squad size:** "all of you" and "your friends" about the squad reworded where a lone traveller hears them.
57 rows remain, each reviewed in `listener_allow.json` (third persons, idioms, a speaker naming both sexes on purpose).
Left: Hivers' and Shek bodies (class B), the speaker's voice (C), faction stance against race or sex (D), titles and world state (E).
