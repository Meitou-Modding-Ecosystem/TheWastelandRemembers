"""Second build target: the same content packs for the Meitou engine instead of RE_Kenshi + BFrizz's Extra Extensions.

Meitou (https://github.com/VlcekM/MeitouClient) does not load RE_Kenshi plugins, and its dialogue reader ignores references it does not
know. Our quests keep their state in BFrizz variables, a variable record (type 1000) and the references `variable equals`, `variable less
than`, `variable greater than`, `set variable`, `add to variable` and `take item`. Left as they are, the quests would lose their gating.

This pass rewrites them, after the packs are compiled and before the files are written, into what Meitou's code-mod API offers: dialogue
condition and effect CODES (numbers from 1000 up, named in a DIALOG_ACTION's `condition name` / `action name`; the reference's val0 is the
value). The state itself lives in a small C# code mod (modgen/meitou/LivingWastelandMeitou) that reads `lw_codes.json`, the table this pass
writes: which code is which variable or item. Dialogue text, scoring and everything else stay as they are.

Codes (kept apart from each other; Meitou refuses a second mod that claims a code another holds, so the bases are well above 1000):
    condition  CONDITION_BASE + n   compares variable n with the value (compare by 1 '<', 2 '>', else '==')
    condition  JOB_CAP_CODE         the open-job counter is below the cap in the helper's settings (replaces `LW open jobs < 5`)
    condition  GOSSIP_CODE          passes with the "Gossip amount" chance (100% uses each rumour's written chance)
    condition  HEAT_CONDITION       the heat the speaker's town feels (replaces DC_REPUTATION on the speaker: rep < -14 becomes heat > 14)
    effect     HEAT_EFFECT          value > 0 adds crime heat where the speaker stands, < 0 forgives the speaker's faction (replaces
                                    DA_AFFECT_REPUTATION, value negated)
    condition  TITLE_BASE + i       the subject holds notoriety title i (dialogues with "lw_if" titles; Meitou only)
    condition  OUTLAW_BASE + i      what living outlaw i is doing now (compared with the value; WorldNews.cs)
    condition  WAR_BASE + j         faction j is on campaign (Meitou's PopulationSystem.Wars)
    effect     SET_BASE + n         sets variable n to the value
    effect     ADD_BASE + n         adds the value (may be negative) to variable n
    effect     TAKE_BASE + m        takes `value` of item m from the target (the speaker's partner in the conversation)
Kenshi-only records are dropped (variables, LUA_SCRIPT items) and their references with them.
"""
import collections
from copy import deepcopy
from functools import cache
import json
import os

import speakers
import builder as B
from content import Compiler, wordless
from gamedb import T

CONDITION_BASE, SET_BASE, ADD_BASE, TAKE_BASE = 12000, 14000, 16000, 18000
RUMOUR_BASE = 20000          # condition RUMOUR_BASE + k: game days since world state k first turned true, compared with the value
JOB_CAP_CODE = 19000          # "open jobs are below the cap": the helper compares with its settings slider, not a number in the data
HEAT_CONDITION, HEAT_EFFECT = 19100, 19101   # heat the speaker's town feels (compared with the value) / add (>0) or forgive (<0) heat
TITLE_BASE = 19200            # condition TITLE_BASE + i: the subject (`who`) holds notoriety title i
OUTLAW_BASE = 21000           # condition OUTLAW_BASE + i: what living outlaw i is up to (1 raiding, 2 lying low, 3 gathering men, 4 wounded)
WAR_BASE = 22000              # condition WAR_BASE + j: faction j is on campaign against an NPC town (or, for the player entries, the player's)
WARTOWN_BASE = 24000          # condition WARTOWN_BASE + k: the faction numbered by the value (1-based, "warTowns.factions") marches on town k
NAMED_HELD_BASE = 25800       # condition NAMED_HELD_BASE + i: someone of name i is in the squad's cage, or was sold alive (namedHeld; HeldTruth.cs)
NAMED_BASE, NAMED_DAYS_BASE = 25000, 25500   # the squad killed named character i (bleed-outs included) / game days since, compared with the value
CAMPTOWN_BASE, CAMPDIR_BASE, STRUCK_BASE = 26000, 26500, 27000   # outlaw k's camp: nearest town (1 + its place in campNews.towns, 0 unknown) / direction from it (1-8 from north clockwise, 9 right by it) / game days since the squad struck the outlaw's people and they lived
TEMPER_ONCE, TEMPER_MARK, DESPISED_CODE = 19410, 19411, 19420   # faction temperaments (TITLES_BY_FACTION.md): condition "this faction has
                              # not yet done kind k for title i" (value = key), effect "mark it done" (value = key), condition "the target holds
                              # a title the speaker's faction despises" (who = target); key = title index * 2 + kind (0 bump, 1 gift) + 1
GIVER_CODE = 19421            # condition: the speaker has the standing to offer work (not a vagrant, drifter, beggar, refugee, escapee or slave;
CONTRACT_OFFER_CODE, CONTRACT_TARGET_CODE = 19422, 19423
                              # seen in play, bv: a Starving Vagrant offered a 4,400-cat contract). Value 1 = may offer.
ALMS_QUOTE_CODE = 27919      # condition: donation price times ten plus the standing quote kind
TARGET_NEAR_CODE = 27920     # condition: metres between the speaker and the target (who = target; lookout calls held until close)
NIGHT_CODE = 27921           # condition: night by the game clock (value 1) or day (value 0)
UNHELD_CODE = 27934          # condition: nobody holds the condition's character: not enslaved, caged or carried (squad talk that takes freedom for granted)
TIP_CODE = 27933             # condition: the target's people have been given no tip lately (value 1); effect: they have just been given one (TipTurns.cs)
RACE_KIND_BASE = 27935        # condition RACE_KIND_BASE + k: exactly that kind of race, not its whole race group (content.Compiler.RACE_KINDS; RaceKindRules.cs)
RACE_KIND_NAMES = [name for name, _, _ in Compiler.RACE_KINDS]
ANIMAL_CODE = 27927           # condition: the condition's character is an animal (lookout calls: beasts get beast lines, people get people lines)
CARRYING_STRANGER_CODE = 27926   # condition: the condition's character carries someone not of their own faction (a captive, not a downed squadmate)
GEAR_WEAPON_CODE = 27923     # condition: level of the best blade the condition's character has equipped (0: none; 2.52)
GEAR_ARMOUR_CODE = 27924     # condition: level of the best armour piece the condition's character wears (0: none; 2.52)
BUSINESS_OPEN_CODE = 27925   # condition: how many of the listed locked-at-start business lines (a bust bribe, a rescue's thanks) are unlocked for the speaker
BUSINESS_SPEAKER_CODE = 27930   # condition: the speaker is made from a character record with business of its own (trade, hire, pay; 1) or not (0)
SAID_CODE = 27922            # effect: logs "said <root>" (value = the Talk To root's index in "said.roots"); does nothing else (2.81)
VOICES_CODES = {"AfterBattle": 27928, "PatchingUp": 27929}   # condition: Living Voices is running and voices this topic itself
                              # (LivingVoicesApi.CoveredTopics), value 1; TWR's own lines for it ask for 0 and stand down
SQUAD_NEAR_CODE = 27918        # condition: how many other standing squad members are within 50 m of the speaker (solo victory lines)
MOURN_CODE, LOSS_DAYS_CODE, LOSS_TOWN_CODE, FEUD_CODE, SCAR_CODE = 27910, 27911, 27912, 27913, 27914   # memorials: the target is a dead squadmate
                              # (who = target); days since the last loss; the last loss's town (1 + its place in campNews.towns); the
                              # target's faction killed one of the squad (who = target)
FAVOUR_CODE = 27916          # effect: the speaker's faction thinks better of the player by the value, up to the manifest's cap (contract favours)
OUTNUMBERED_CODE = 27932     # condition: the squad about the target has more people standing than the speaker's band (1.3 to one, as the game counts it)
NOT_THE_GIVER = 1000         # JOB_GIVER_CODE values below minus this: the speaker isn't the one who gave job n
TRUCE_CODE = 27931           # effect: the speaker's band leaves the squad alone for `value` game hours at most (Truces.cs)
ALMS_CODE = 27917            # effect: the squad gave `value` cats away (alms and offerings; crew stat "alms")
MARCH_CODE = 27915           # condition: the target marches in a nation's campaign (lookout army lines; Marches.cs)
TALE_BASE = 29700            # condition TALE_BASE + i (title order): anyone of the squad, or the squad itself, holds title i (tavern tales)
QUESTLEG_BASE, QUESTPAY_BASE = 29000, 29500   # quest q: effect "note where this was said" (value 1: the route starts) / "pay the route's distance bonus on a reward of value"
HELD_BASE = 30600            # condition HELD_BASE + i: person i is really held now, not only picked up once (heldTargets; HeldTruth.cs)
ABOUT_BASE = 28500            # condition ABOUT_BASE + i: person i is alive and not one of the squad (aboutPeople; LwMod.StillAbout)
SQUADITEM_BASE = 30500        # condition SQUADITEM_BASE + i: how many of item i the whole squad carries (squadItems; a lost courier item)
CARRIED_BASE = 31000          # condition CARRIED_BASE + i: how many of item set i the condition's character has on them ({"carries"}; at most 200)
CARGO_BASE = 30800            # condition/effect per entrusted job, with the operation in the value
DEED_BASE = 31300             # effect DEED_BASE + i: the speaker's faction thinks `value` better or worse of the squad for deed i, once (deeds)
BEEN_BASE = 31600            # condition BEEN_BASE + i: game days since one of the squad was in one of region set i, compared with the value (been; Been.cs)
RAID_BASE, RAIDTOWN_BASE = 28000, 28100   # raid r (raids order): its state (0 none, 1 out, 2 caught, 3 got away; recent) / its town (1 + place in campNews.towns)
REPRISAL_BASE = 27600        # condition REPRISAL_BASE + k: the speaker is one of outlaw k's reprisal party (Outlaw reprisals setting)
TIER_BASE = 27500            # condition TIER_BASE + k: how far outlaw k's price has grown (0-3), compared with the value
NEWS_BASE = 29350            # condition NEWS_BASE + k: news slot k is live and its place is within the speaker's reach (News.cs, other mods' news)
RIVAL_BASE = 29400           # condition RIVAL_BASE + k: rival slot k near the speaker (0 none, 1 about, 2 has beaten the squad; Rivals.cs)
SUCCESSOR_BASE = 29500       # condition SUCCESSOR_BASE + k: outlaw k's successor has taken over and is alive (OutlawCamps.cs)
NEARPLACE_BASE = 29900       # condition NEARPLACE_BASE + t: the speaker is near town t (talk about a boss stays near the boss's home)
FARPLACE_BASE = 30300        # condition FARPLACE_BASE + t: the speaker is in town t's far ring (garbled news; content/x_far_news.json)
INCAVE_BASE = 31800           # condition INCAVE_BASE + k: whether the speaker stands in cave outlaw k's cave, compared with the value (OutlawCamps.Caves.cs)
NEWSREACH_BASE = 29800       # condition NEWSREACH_BASE + k: the speaker is within the "Outlaw news range" of outlaw k's ground (gossip)
DISTPAY_BASE, REACH_BASE = 19600, 19700   # outlaw k (campNews order): effect "pay the distance bonus on a reward of `value`" (the giver is the
                              # speaker); condition "the speaker is within the contract reach of outlaw k's ground"
GIFT_BASE = 19500             # effect GIFT_BASE + g: give `value` of gift item g to the target
GOSSIP_CODE = 19102           # condition: passes with the chance set by the helper's "Gossip amount" slider (value 1 = must pass)
GOSSIP_PREFIXES = ("rm_", "on_", "wn_", "nt_")
STEPS_ASIDE = ("bv_grim_t_", "bv_esata_t_", "bv_phx_t_")
STEPS_ASIDE_SCORE = -30
NOT_GOSSIP = {"nt_hn_f_alone", "nt_hn_guard", "nt_uc_guard", "nt_bar"}     # night.json: guards and bar keepers on the hour, not news of the squad
OUTLAW_BAR_RUMOURS = ("_rum_local", "_rum_near", "_rum_far", "_killed", "_imprisoned")
REGIONAL_BAR_RUMOURS = ("hz_far_", "cn_gw_r_", "cn_ml_r_", "cn_aq_r_", "cn_mb_r_", "cn_cc_r_", "cn_tribes_r_")
GOSSIP_ROAD, GOSSIP_CIVIC, GOSSIP_UNCOUNTED, GOSSIP_DELIVERY, GOSSIP_RIVAL = range(19104, 19109)
CAMP_REPORT = 19109
TALK_CODE = 19103             # condition: passes with the chance set by the helper's "Living Wasteland talk" slider (every dialogue of ours that is
                              # only ever said unprompted: not one the player starts by talking to someone)
HAS_HAND_CODE = 19122          # condition: whether the character has an arm to hold anything with (its own or a robotic one)
RIVAL_SELF_CODE = 19121        # condition: what the speaker is to the squad: 0 nobody, 1 a rival who called it square, 2 one who gave up, 3 one with the grudge on, 4 sent after it (Rivals.StandingOf)
SPOKE_CODE = 19120             # effect: the speaker has had their say (value: the secret they let slip, from 1; 0 none; OwnVoice.cs, 2.198)
# One person, one voice (2.198). The talk check's value says more than yes: 2 instead of 1, the speaker must have rested since their last line;
# tens and hundreds, the line belongs to secret n of m, and everybody has at most one of those their kind may keep.
SEES_SQUAD = {"EV_I_SEE_NEUTRAL_SQUAD", "EV_I_SEE_ALLY_PLAYER"}
SECRETS = (("ds_prag_", "ds_doubt_"), ("ds_sib_", "ds_doubter_"), ("ds_tc_", "ds_rk_"), ("ds_hash_", "ds_framed_"))
# Said however lately they spoke: warnings and demands (heat, tolls, contraband, the night watch, a duel) and captives. So are news (paced per
# person already) and anything that does something when it's said.
NO_REST = ("ht_", "gb_toll", "gb_br_", "nt_hn_guard", "nt_uc_guard", "ev_ill", "gt_guard_toll", "qc_duel", "pc_", "nv_mercy", "nv_nomercy", "mm_feud")
# The talk check is asked about the listener on these, so a hosted guest or someone at a card table isn't spoken to either (2.147).
EVENTS_WITH_A_LISTENER = ("EV_I_SEE_NEUTRAL_SQUAD", "EV_I_SEE_ENEMY_PLAYER", "EV_I_SEE_ALLY_PLAYER", "EV_I_SEE_ANIMAL_SQUAD",
                          "EV_I_SEE_RAGDOLL", "EV_I_DEFEATED_SQUAD")
ASKS_NOBODY = (13, 23, 26, 76)   # conditions Meitou answers without looking for a missing listener
AT_REBIRTH_CODE = 19115       # condition: the speaker is at the vanilla Rebirth site
LIVED_IN_CODE = 19117        # condition: the speaker is in a town people live in (not a den, a ruin or a camp) that would have the squad
KINGDOM_CODE = 19118         # condition: the speaker still serves the Shek Kingdom or Kral's Chosen (value 0: an exile's words, WorldKinds.OfTheKingdom)
JOB_GIVER_CODE = 19119       # condition: value n: the speaker may be told that jobGivers.jobs[n - 1] is done; value -n: they are the one who gave it
PACIFIER_CODE = 19116        # condition: the speaker is one of the vanilla peace brokers
VICTORY_TALK_CODE = 19114      # pure event-15 dialogue respects the switch for the side that won
FEATURE_CODES = {"jobs": 19110, "titles": 19111, "memorials": 19112, "alms": 19113}   # condition: the helper's switch for that feature is on
PAYS = (" - report", " - handin dead", " - handin alive", "_report", "_report_held")   # finished work paid for: not by a rival with a grudge
FEATURE_GATES = (("jobs", lambda n: n.endswith(" - offer") or n.endswith("_offer")),       # new quest and contract offers (not reports)
                 )   # The other switches go by content file: a pack's "feature" key (SWEEP.md F40: al_, nt_ and tm_ are each used by two packs)
DC_REPUTATION, DA_AFFECT_REPUTATION = 3, 5    # Kenshi heat: reputation down = heat up (same scale), so the value and the comparison flip
FLIP = {0: 0, 1: 2, 2: 1}
JOB_VAR, JOB_CAP = "LW open jobs", 5
COND_KEYS = {"variable equals": 0, "variable less than": 1, "variable greater than": 2}     # key -> compare by
DROPPED_TYPES = {1000, 322}
DROPPED_REFS = {"run lua script"}
BFRIZZ_REFS = set(COND_KEYS) | {"set variable", "add to variable", "take item", "take item from squad", "destroy item", "destroy item from squad"}


def _action_record(builder, code):
    rec = builder.action(0)
    for r in builder.records:
        if r["sid"] == rec:
            r["int"] = {"action name": code}
    return rec


def _no_pay_from_rivals(builders):
    """Somebody out for the squad's blood doesn't pay it for a job well done, nor does a party sent after it. They were already no one to ask for
    work (LwMod.MayOfferWork). The check is a point in Meitou's choice of line, so the score gives it back."""
    count = 0
    for b in builders:
        for r in [r for r in b.records if r["type"] == B.T_DIALOGUE and r["name"].endswith(PAYS)]:
            r["ref"]["conditions"] = list(r["ref"].get("conditions", [])) + [(_condition_record(b, RIVAL_SELF_CODE, 1), 3, 0, 0)]
            r["int"]["score bonus"] = r["int"].get("score bonus", 0) - 1
            count += 1
    return count


def _condition_record(builder, code, compare_by, who=0):
    sid = builder.condition(0, who=0, compare="CE_EQUALS")
    for r in builder.records:
        if r["sid"] == sid:
            r["int"] = {"compare by": compare_by, "condition name": code, "tag": -1, "who": who}
    return sid


def _reputation_to_heat(builders):
    """Our DC_REPUTATION (on the speaker) and DA_AFFECT_REPUTATION records become the helper's heat codes; every reference to them gets its
    value negated (reputation -14 is heat 14), and a condition's comparison flips. A condition record compared with a positive reputation
    anywhere stays native (heat has no positive side)."""
    refs = {}                                      # record sid -> [(ref list, index)]
    for b in builders:
        for r in b.records:
            for key in ("conditions", "effects"):
                lst = r["ref"].get(key)
                if lst:
                    r["ref"][key] = lst = [tuple(e) for e in lst]
                    for i, e in enumerate(lst):
                        refs.setdefault(e[0], []).append((r["ref"][key], i))
    n = {"heat_conditions": 0, "heat_effects": 0}
    for b in builders:
        for r in b.records:
            if r["type"] != B.T_ACTION:
                continue
            ints, uses = r["int"], refs.get(r["sid"], [])
            if ints.get("condition name") == DC_REPUTATION and ints.get("who", 0) == 0 and "action name" not in ints:
                if any(lst[i][1] > 0 for lst, i in uses):
                    continue
                ints["condition name"], ints["compare by"] = HEAT_CONDITION, FLIP.get(ints.get("compare by", 0), 0)
                key = "heat_conditions"
            elif ints.get("action name") == DA_AFFECT_REPUTATION and "condition name" not in ints:
                ints["action name"] = HEAT_EFFECT
                key = "heat_effects"
            else:
                continue
            for lst, i in uses:
                e = lst[i]
                lst[i] = (e[0], -e[1]) + tuple(e[2:])
                n[key] += 1
    return n


UNIQUE_IMPRISONED = 2        # a world state's "NPC is" value: 0 dead, 1 alive, 2 imprisoned

HANDIN_ACTIONS = {B.DA[name] for name in (
    "DA_PAY_BOUNTY", "DA_ARREST_TARGETS_CARRIED_PERSON", "DA_ENSLAVE_TARGETS_CARRIED_PERSON")}


def _mark_said(builders, by_sid_builder, talk_to_me):
    """Roadmap 2.81: players can't tell our conversations from the game's. Every Talk To root of ours gets a no-op "said" effect on its
    opening lines (one shared action record per builder; the value is the root's index), so the helper can log each conversation we
    start. Effects aren't part of Meitou's dialogue score (DialogueDatabase.Score), so this changes no pick. Returns the root names."""
    roots, seen = [], set()
    for b in builders:
        attached = [(sid, event) for r in b.records if r["type"] == B.T_PACKAGE for sid, event, *_ in r["ref"].get("dialogs", [])]
        attached += [(sid, event) for adds in b._package_adds.values() for sid, event in adds]
        for sid, event in attached:
            if event == talk_to_me and sid in by_sid_builder and sid not in seen and by_sid_builder[sid][1]["type"] == B.T_DIALOGUE:
                seen.add(sid)
                roots.append(sid)
    names, actions, marks = [], {}, {}
    openers = collections.Counter(line for sid in roots for line, *_ in by_sid_builder[sid][1]["ref"].get("lines", []))
    for sid in roots:
        root = by_sid_builder[sid][1]
        index = len(names)
        marked = False
        for line_sid, *_ in root["ref"].get("lines", []):
            if line_sid not in by_sid_builder:
                continue
            lb, line = by_sid_builder[line_sid]
            if id(lb) not in actions:
                actions[id(lb)] = _action_record(lb, SAID_CODE)
            # one line that turns somebody down for every offer there is: marked once, or one "no" was logged as 57 talks (review 2026-12-31)
            if openers[line_sid] > 1:
                marks[line_sid] = (lb, line)
                continue
            line["ref"]["effects"] = list(line["ref"].get("effects", [])) + [(actions[id(lb)], index, 0, 0)]
            marked = True
        if marked:
            names.append(root["name"])
        else:
            names.append("")
    for lb, line in marks.values():
        line["ref"]["effects"] = list(line["ref"].get("effects", [])) + [(actions[id(lb)], len(names), 0, 0)]
    if marks:
        names.append("shared by several talks")
    while names and not names[-1]:
        names.pop()
    return names


def _performs_action(root, records, actions):
    pending = [root["sid"]]
    seen = set()
    while pending:
        sid = pending.pop()
        if sid in seen or sid not in records:
            continue
        seen.add(sid)
        refs = records[sid]["ref"]
        if any(records[action]["int"].get("action name") in actions
               for action, *_ in refs.get("effects", ()) if action in records):
            return True
        pending.extend(child for child, *_ in refs.get("lines", ()))
    return False


# Everyone who speaks from these does the same business, so whoever leads the squad keeps the menu and the others can offer our work. Every
# Cannibal Hunter can be hired by the day, which had left the hunters' own jobs with nobody to give them.
SHARED_MENU_PACKAGES = {"Cannibal Hunter"}
# Beside the offers: lines that stay for whoever has no business of their own. The hunters' two are carried by nobody else, and the beggars are
# townsfolk, who share their package with a few shopkeepers (SWEEP.md F39).
SHARED_MENU_LINES = {"ht_ch_pardon", "pc_buy_hunters_cannibal", "al_uc_alms", "al_uc_alms_2"}


def _protect_business_packages(builders, base_records, talk_to_me, handin_actions, cargo_followups):
    """Keep casual Talk To out of packages with recorded trade, recruitment or payment paths.

    A business line that starts locked (the gate guards' drug-bust bribe, "You saved me!", a slave's escape offer) is said only once
    something unlocks it for that character. Counting it as business left gate guards, scouts and townsfolk with nothing of ours to say
    (a play test, 20261213cv: no Samurai Gate Guard in Stoat would talk, so none offered a contract). Packages whose business is all
    locked keep our casual lines, and each such line gets a condition that steps aside while any of those lines is unlocked for the
    speaker (BUSINESS_OPEN_CODE).

    A job or contract offer stays on a package that is protected only because some of its speakers have business of their own (a shop
    or hire package beside it), behind BUSINESS_SPEAKER_CODE: those speakers keep their menu and the rest can offer the work. Stripping
    those offers left 20 jobs and 12 outlaw contracts with nobody to offer them (roadmap 2.139). An offer on a package that does business
    itself is still stripped. Returns (protected packages, skipped attachments, suppressed roots, gated roots, unlockable roots,
    speaker-gated offer roots, character records with business of their own, squads whose leader or whose members have business)."""
    business_actions = handin_actions | {B.DA[name] for name in (
        "DA_TRADE", "DA_JOIN_SQUAD_WITH_EDIT", "DA_JOIN_SQUAD_FAST", "DA_TAKE_MONEY", "DA_GIVE_MONEY",
        "CHOOSE_ANIMALS_BUYING")}                                        # a Goat Herder sells goats

    @cache
    def any_business(root):
        record = base_records.get(root)
        return (record is not None and "Unfinished" not in record.get("name", "")
                and _performs_action(record, base_records, business_actions))

    def is_business(root):
        return any_business(root) and not base_records[root].get("bool", {}).get("locked")

    challenge = "19085-Dialogue.mod"

    def is_unlockable(root):
        # Holy Nation Beasts Talk to is unlocked by a patrol challenge, including when
        # the traveller is human but has non-human companions. It has no trade action.
        return bool(base_records.get(root, {}).get("bool", {}).get("locked")) and (root == challenge or any_business(root))

    @cache
    def package_family(package):
        pending = [package]
        seen = set()
        while pending:
            sid = pending.pop()
            base = base_records.get(sid)
            if sid in seen or base is None or "Unfinished" in base.get("name", ""):
                continue
            seen.add(sid)
            pending.extend(parent for parent, *_ in base["ref"].get("inheritsFrom", ()))
        return seen

    @cache
    def has_business(package):
        return any(talk_to_me in events and is_business(root)
                   for sid in package_family(package)
                   for root, *events in base_records[sid]["ref"].get("dialogs", ()))

    @cache
    def unlockable_in(package):
        return frozenset(root for sid in package_family(package)
                         for root, *events in base_records[sid]["ref"].get("dialogs", ())
                         if talk_to_me in events and is_unlockable(root))

    # Meitou combines all of a character's active packages with their direct Talk To roots.
    # A package attachment applies to every speaker who uses it, so protect a shared package
    # when even one of its speakers has existing business alongside it.
    shared_menus = {r["sid"] for r in base_records.values() if r.get("type") == T["package"] and r.get("name") in SHARED_MENU_PACKAGES}
    shared_business = set()
    shared_unlockable = {}
    business_speakers, leader_squads, member_squads = set(), set(), set()
    for character in base_records.values():
        if character.get("type") != T["character"]:
            continue
        refs = character["ref"]
        packages = [sid for sid, *_ in refs.get("dialogue package", ())]
        if any(has_business(sid) for sid in packages) or any(is_business(sid) for sid, *_ in refs.get("dialogue", ())):
            if any(has_business(sid) for sid in set(packages) - shared_menus) or any(is_business(sid) for sid, *_ in refs.get("dialogue", ())):
                business_speakers.add(character["sid"])
            for sid in packages:
                shared_business.update(package_family(sid))
        locked = set().union(*(unlockable_in(sid) for sid in packages)) | {sid for sid, *_ in refs.get("dialogue", ()) if is_unlockable(sid)}
        if locked:
            for sid in packages:
                for member in package_family(sid):
                    shared_unlockable.setdefault(member, set()).update(locked)

    # A squad's `dialog leader` / `dialog squad` package speaks for its leader / members too: business there counts for them.
    for squad in base_records.values():
        if squad.get("type") != T["squad"]:
            continue
        refs = squad["ref"]
        # Only in that squad: one "Holy Slave Processing" must not silence every Paladin (the built talk test, 2026-12-22).
        if any(has_business(sid) for sid, *_ in refs.get("dialog squad", ()) if sid not in shared_menus):
            member_squads.add(squad["sid"])
    for squad, who, lead, packages in speakers.voices(base_records):
        # a leader's own business is on their character record already
        if lead and who not in business_speakers and any(has_business(sid) for sid in packages):
            leader_squads.add(squad["sid"])

    def job_offer(sid, records):
        return sid in records and FEATURE_GATES[0][1](records[sid].get("name", ""))

    protected = set()
    skipped = 0
    speaker_gated = set()
    suppressed_roots = set()
    gated_roots = set()
    other_gates = set()
    unlockable = set()
    ours = {r["sid"] for b in builders for r in b.records}
    for b in builders:
        records = {r["sid"]: r for r in b.records}

        def keep(sid, event):
            if event != talk_to_me or sid not in records:
                return True
            root = records[sid]
            # A character of our own has no menu of the game's to protect: these lines are their business (the twelve recruits' hiring talk was
            # stripped from 2026-12-02 on, because the mercenary packages they speak from hire and trade: SWEEP.md F20).
            only = root["ref"].get("is character", ())
            if only and all(sid in ours for sid, *_ in only):
                return True
            if only and _for_a_prisoner(root, records, base_records):   # nobody trades or hires from inside a cage
                return True
            # Active jobs still need their reports, follow-ups and body hand-ins.
            return (sid in cargo_followups
                    or not job_offer(sid, records) and any(value > 0 for _, value, *_ in root["ref"].get("variable equals", ()))
                    or _performs_action(root, records, handin_actions))

        for package, adds in list(b._package_adds.items()):
            if not any(ev == talk_to_me for _, ev in adds):
                continue
            if package not in shared_business and not has_business(package):
                locked = unlockable_in(package) | shared_unlockable.get(package, set())
                if locked:
                    unlockable.update(locked)
                    casual = {sid for sid, event in adds if not keep(sid, event)}
                    gated_roots.update(casual)
                    if locked - {challenge}:
                        other_gates.update(casual)
                continue
            protected.add(package)

            kept = []
            for sid, event in adds:
                if keep(sid, event):
                    kept.append((sid, event))
                elif ((job_offer(sid, records) and (package in shared_menus or not has_business(package)))
                      or ((package in shared_menus or not has_business(package)) and records[sid].get("name") in SHARED_MENU_LINES)):
                    kept.append((sid, event))
                    speaker_gated.add(sid)
                else:
                    suppressed_roots.add(sid)
                    skipped += 1
            if kept:
                b._package_adds[package] = kept
            else:
                del b._package_adds[package]
    # A condition adds one point even while the challenge is locked. Cancel that point
    # only where this is the first gate, including on roots shared with other packages.
    newly_gated = gated_roots - other_gates
    if newly_gated:
        for b in builders:
            for r in b.records:
                if r["sid"] in newly_gated:
                    r["int"]["score bonus"] -= 1
    # The speaker gate adds one point too: cancel it, so the offer ranks as it did for speakers who already heard it.
    for b in builders:
        for r in b.records:
            if r["sid"] in speaker_gated:
                r["int"]["score bonus"] -= 1
    return len(protected), skipped, suppressed_roots - speaker_gated, gated_roots, unlockable, speaker_gated, business_speakers, leader_squads, member_squads


def hiring_left_out(builders, suppressed):
    """Names of our lines that join the squad but belong to nobody once the build has kept other people's menus clear."""
    joins = {B.DA["DA_JOIN_SQUAD_WITH_EDIT"], B.DA["DA_JOIN_SQUAD_FAST"]}
    out = []
    for b in builders:
        records = {r["sid"]: r for r in b.records}
        out += [records[sid]["name"] for sid in suppressed if sid in records and _performs_action(records[sid], records, joins)]
    return sorted(out)


def _for_a_prisoner(root, records, base_records=None):
    """Whether this Talk To root is written for a speaker in a cage: it asks for a caged speaker, or it belongs to one character
    ("is character") and asks for the world state that says they were taken prisoner."""
    refs = root["ref"]
    if any(value == 1 and records.get(sid, {}).get("int", {}).get("condition name") == B.DC["DC_IS_IMPRISONED"]
           and records[sid]["int"].get("who", 0) == 0 and records[sid]["int"].get("compare by", 0) == 0
           for sid, value, *_ in refs.get("conditions", ())):
        return True
    who = {sid for sid, *_ in refs.get("is character", ())}
    for state, value, *_ in refs.get("world state", ()):
        record = records.get(state) or (base_records or {}).get(state)
        if value == 1 and record and any(sid in who and v == UNIQUE_IMPRISONED for sid, v, *_ in record["ref"].get("NPC is", ())):
            return True
    return False


def _add_alms_quotes(by_sid_builder, prices):
    conditions = {}
    variants = {}
    for sid, cats in prices.items():
        b, original = by_sid_builder[sid]
        if b not in conditions:
            conditions[b] = _condition_record(b, ALMS_QUOTE_CODE, 0)
        gain = min(4, max(1, cats // 100))
        labels = (
            f"+{gain} standing",
            f"raises standing to Friendly (less than +{gain})",
            "no standing gain: Friendly cap reached",
            "no standing gain",
        )
        replies = [original]
        for _ in labels[1:]:
            reply = deepcopy(original)
            reply["sid"] = b.sid()
            reply["name"] = f"DIALOGUE_LINE{reply['sid'].split('-')[0]}"
            b.add(reply)
            replies.append(reply)
        for kind, (reply, label) in enumerate(zip(replies, labels)):
            # Meitou appends the price from the native take-money effect.
            reply["str"] = {key: f"{line} ({label})" for key, line in reply["str"].items()}
            reply["ref"]["conditions"].append((conditions[b], cats * 10 + kind, 0, 0))
        variants[sid] = [reply["sid"] for reply in replies]

    for b in conditions:
        for record in b.records:
            lines = record["ref"].get("lines", ())
            if any(sid in variants for sid, *_ in lines):
                record["ref"]["lines"] = [(variant, *args) for sid, *args in lines for variant in variants.get(sid, [sid])]


def _named_states(builders, base_records, ending, is_):
    """Our "<name> killed by player" (or "imprisoned by player") world states on a character who isn't unique, state sid -> name. Meitou keeps world states for unique
    characters only, so such a state never turns true: every fog nest has a Fog Prince, and iq_fog's report waited for ever (found in a
    player's log, 2026-12-21). The helper's own record of named kills answers for them instead."""
    ours = {r["sid"]: r for b in builders for r in b.records}
    out = {}
    for r in ours.values():
        if r["type"] != T["world_state"] or not r["name"].endswith(ending):
            continue
        targets = [ours.get(e[0]) or base_records.get(e[0]) for e in r["ref"].get("NPC is", []) if e[1] == is_]
        if len(targets) == 1 and targets[0] and not targets[0]["bool"].get("unique"):
            out[r["sid"]] = targets[0]["name"]
    return out


def _town_record_ids(names, base_records):
    """Base-game TOWN record ids by canonical town name, so a renamed town still answers to the name our data lists."""
    if not base_records:
        return {}
    wanted = {name.casefold(): name for name in names}
    found = {}
    for sid, rec in base_records.items():
        if rec.get("type") != T["town"]:
            continue
        name = rec.get("name", "")
        canonical = wanted.get(name.casefold())
        if canonical is not None:
            found.setdefault(canonical, []).append(sid)
    return found


def convert(builders, recent_marks=(), lw_marks=(), titles=(), camps=(), lw_effects=(), temperaments=None, hunters=None, trophies=None, var_moments=None, atlas=None, raids=None, title_views=None, base_records=None, job_details=None):
    """Rewrite every builder's records in place; returns the manifest dict for lw_codes.json."""
    talk_to_me = B.EV["EV_PLAYER_TALK_TO_ME"]
    handin_actions = HANDIN_ACTIONS
    cargo_followups = {sid for sid, key, _, _, operation in lw_marks if key.startswith("cargo:") and operation != 1}
    protected, skipped, suppressed_roots, gated_roots, unlockable, speaker_gated, business_speakers, leader_squads, member_squads = _protect_business_packages(
        builders, base_records or {}, talk_to_me, handin_actions, cargo_followups)
    for b in builders:
        gate = speaker_gate = None
        for r in b.records:
            if r["sid"] in gated_roots:
                if gate is None:
                    gate = _condition_record(b, BUSINESS_OPEN_CODE, 0)
                r["ref"].setdefault("conditions", []).append((gate, 0, 0, 0))
            if r["sid"] in speaker_gated:
                if speaker_gate is None:
                    speaker_gate = _condition_record(b, BUSINESS_SPEAKER_CODE, 0)
                r["ref"].setdefault("conditions", []).append((speaker_gate, 0, 0, 0))
    named_deaths = _named_states(builders, base_records or {}, " killed by player", 0)
    named_held = _named_states(builders, base_records or {}, " imprisoned by player", UNIQUE_IMPRISONED)
    if named_deaths or named_held:
        lw_marks = list(lw_marks)
        for b in builders:
            for r in b.records:
                for state, wanted, *_ in r["ref"].get("world state", []):
                    if state in named_deaths or state in named_held:
                        key = "named:" + named_deaths[state] if state in named_deaths else "namedheld:" + named_held[state]
                        lw_marks.append((r["sid"], key, 0, 0, int(bool(wanted))))
                        r["int"]["score bonus"] = r["int"].get("score bonus", 0) + 1       # a world state scores 2, a condition 1
                if any(e[0] in named_deaths or e[0] in named_held for e in r["ref"].get("world state", [])):
                    r["ref"]["world state"] = [e for e in r["ref"]["world state"] if e[0] not in named_deaths and e[0] not in named_held]
                    if not r["ref"]["world state"]:
                        del r["ref"]["world state"]
        # our own record dates those too
        lw_marks += [(sid, "nameddays:" + named_deaths[state], 0, compare_by, days) for sid, state, _, compare_by, days in recent_marks
                     if state in named_deaths]
        recent_marks = [mark for mark in recent_marks if mark[1] not in named_deaths]
        job_details = {name: dict(job, reportNamed=named_deaths[job["reportStateId"]]) if job.get("reportStateId") in named_deaths else job
                       for name, job in (job_details or {}).items()}
        job_details = {name: dict(job, reportHeldNamed=named_held[job["reportHeldStateId"]]) if job.get("reportHeldStateId") in named_held else job
                       for name, job in job_details.items()}
    variables, order = {}, []                      # sid -> (index, name, initial)
    for b in builders:
        for r in b.records:
            if r["type"] == 1000 and r["sid"] not in variables:
                variables[r["sid"]] = (len(order), r["name"], int(r["int"].get("value", 0)))
                order.append(r["sid"])
    items = {}                                     # item sid -> index

    def item_index(sid):
        return items.setdefault(sid, len(items))

    stats = {"conditions": 0, "sets": 0, "adds": 0, "takes": 0, "dropped_records": 0}
    for b in builders:
        cond_cache, act_cache = {}, {}

        def cond_sid(code, compare_by, who=0):
            key = (code, compare_by, who)
            if key not in cond_cache:
                cond_cache[key] = _condition_record(b, code, compare_by, who)
            return cond_cache[key]

        def act_sid(code):
            if code not in act_cache:
                act_cache[code] = _action_record(b, code)
            return act_cache[code]

        before = len(b.records)
        b.records = [r for r in b.records if r["type"] not in DROPPED_TYPES]
        stats["dropped_records"] += before - len(b.records)
        for r in list(b.records):
            ref = r["ref"]
            for key in DROPPED_REFS & set(ref):
                del ref[key]
            if not (BFRIZZ_REFS & set(ref)):
                continue
            conds, effects = [], []
            for key, compare_by in COND_KEYS.items():
                for e in ref.pop(key, []):
                    n = variables[e[0]][0]
                    if key == "variable less than" and variables[e[0]][1] == JOB_VAR and e[1] == JOB_CAP:
                        conds.append((cond_sid(JOB_CAP_CODE, 0), 1, 0, 0))     # the cap the player set in the mod's settings
                        stats["job_cap"] = stats.get("job_cap", 0) + 1
                        continue
                    conds.append((cond_sid(CONDITION_BASE + n, compare_by), e[1], 0, 0))
                    stats["conditions"] += 1
            for e in ref.pop("set variable", []):
                effects.append((act_sid(SET_BASE + variables[e[0]][0]), e[1], 0, 0))
                stats["sets"] += 1
            for e in ref.pop("add to variable", []):
                effects.append((act_sid(ADD_BASE + variables[e[0]][0]), e[1], 0, 0))
                stats["adds"] += 1
            required_items = {}
            for key in ("take item", "take item from squad"):
                for item, count, *_ in ref.pop(key, []):
                    code = TAKE_BASE + item_index(item)
                    effects.append((act_sid(code), count, 0, 0))
                    required_items[code] = required_items.get(code, 0) + count
                    stats["takes"] += 1
            # Vanilla's target-has-item list only checks presence. Check the exact amount on the line
            # that consumes it, after any native retargeting on the dialogue root. The condition and
            # effect registries are separate, so both can use the manifest's existing item code.
            for code, count in required_items.items():
                if count > 0:
                    conds.append((cond_sid(code, 2, who=1), count - 1, 0, 0))
            for key in ("destroy item", "destroy item from squad"):
                ref.pop(key, None)
            if conds:
                ref["conditions"] = list(ref.get("conditions", [])) + conds
            if effects:
                ref["effects"] = list(ref.get("effects", [])) + effects
    stats.update(_reputation_to_heat(builders))
    rumours, by_state = [], {}
    by_sid_builder = {r["sid"]: (b, r) for b in builders for r in b.records}
    for dialogue_sid, state_sid, state_name, compare_by, days in recent_marks:
        if state_sid not in by_state:
            by_state[state_sid] = RUMOUR_BASE + len(rumours)
            rumours.append({"code": by_state[state_sid], "state": state_sid, "name": state_name})
        b, rec = by_sid_builder[dialogue_sid]
        csid = _condition_record(b, by_state[state_sid], compare_by)
        rec["ref"]["conditions"] = list(rec["ref"].get("conditions", [])) + [(csid, int(days), 0, 0)]
        stats["rumour_conditions"] = stats.get("rumour_conditions", 0) + 1
    title_codes = {t["id"]: TITLE_BASE + i for i, t in enumerate(titles)}
    title_order = [t["id"] for t in titles]

    def temper_key(tid, kind):
        return title_order.index(tid) * 2 + (1 if kind == "gift" else 0) + 1

    camp_outlaws, camp_towns = {}, []
    news_slots = set()                               # news slots the talk uses (codes NEWS_BASE + k)
    rival_slots = set()                              # rival slots the talk uses (codes RIVAL_BASE + k)
    near_places = {}                                 # town -> t (codes NEARPLACE_BASE + t)
    far_places = {}                                  # town -> t (codes FARPLACE_BASE + t)
    raid_ids = {r["name"]: i for i, r in enumerate(raids or [])}   # raid -> r (codes RAID_BASE / RAIDTOWN_BASE + r)               # outlaw -> k (codes CAMPTOWN/CAMPDIR/STRUCK + k), towns named by camp lines
    gifts = {}                                       # item record id -> g
    deeds = {}                                       # deed (a world state's name) -> i, for DEED_BASE
    quests = {}                                      # quest id -> q (codes QUESTLEG / QUESTPAY + q)
    cargo_codes = {name: CARGO_BASE + i for i, name in enumerate(sorted(
        name for name, job in (job_details or {}).items() if job.get("cargo")))}
    alms_replies = {}
    for line_sid, key, value in lw_effects:
        b, rec = by_sid_builder[line_sid]
        if key.startswith("distpay:"):
            asid, val = _action_record(b, DISTPAY_BASE + camp_outlaws.setdefault(key[8:], len(camp_outlaws))), int(value)
        elif key.startswith("questleg:") or key.startswith("questpay:"):
            q = quests.setdefault(key[9:], len(quests))
            asid, val = _action_record(b, (QUESTLEG_BASE if key.startswith("questleg:") else QUESTPAY_BASE) + q), int(value)
        elif key == "alms":
            asid, val = _action_record(b, ALMS_CODE), int(value)
            alms_replies[line_sid] = val
        elif key.startswith("deed:"):
            asid, val = _action_record(b, DEED_BASE + deeds.setdefault(key[5:], len(deeds))), int(value)
        elif key == "tip":
            asid, val = _action_record(b, TIP_CODE), int(value)
        elif key == "mourned":
            asid, val = _action_record(b, MOURN_CODE), int(value)
        elif key == "truce":
            asid, val = _action_record(b, TRUCE_CODE), int(value)
        elif key == "favour":
            asid, val = _action_record(b, FAVOUR_CODE), int(value)
        elif key.startswith("cargo:"):
            asid, val = _action_record(b, cargo_codes[key[6:]]), int(value)
        elif key.startswith("tempermark:"):
            _, tid, kind = key.split(":")
            asid, val = _action_record(b, TEMPER_MARK), temper_key(tid, kind)
        else:
            item = key[5:]
            asid, val = _action_record(b, GIFT_BASE + gifts.setdefault(item, len(gifts))), int(value)
        rec["ref"]["effects"] = list(rec["ref"].get("effects", [])) + [(asid, val, 0, 0)]
        stats["helper_effects"] = stats.get("helper_effects", 0) + 1
    outlaws, wars = {}, {}                          # name -> code, (faction, player) -> code, in order of first use
    war_towns, war_factions, named = {}, [], {}     # town -> code, attacking factions (value - 1), named character -> index
    named_cages = {}                                # named character -> index, for NAMED_HELD_BASE
    squad_items = {}                                # item sid -> index, for SQUADITEM_BASE
    been = {}                                       # region ids joined by "|" -> index, for BEEN_BASE
    about_people = {}                               # character sid -> index, for ABOUT_BASE
    held_targets = {}                               # character sid -> index, for HELD_BASE
    carried = {}                                    # "sid|sid" -> index, for CARRIED_BASE
    contract_targets = {}                          # exact character records for tiered contract hand-ins
    offers = {}                                    # offers of work: dialogue sid -> number (OfferGivers.cs)
    job_givers = {}                                # errands reported to the one who gave them: quest variable -> number
    for dialogue_sid, key, who, compare_by, value in lw_marks:
        b, rec = by_sid_builder[dialogue_sid]
        if key == "heat":
            code = HEAT_CONDITION
        elif key.startswith("outlaw:"):
            code = outlaws.setdefault(key[7:], OUTLAW_BASE + len(outlaws))
        elif key.startswith("wartown:"):
            town, faction = key[8:].split("|", 1)
            code = war_towns.setdefault(town, WARTOWN_BASE + len(war_towns))
            if faction not in war_factions:
                war_factions.append(faction)
            value = war_factions.index(faction) + 1
        elif key.startswith("named:"):
            code = NAMED_BASE + named.setdefault(key[6:], len(named))
        elif key.startswith("namedheld:"):
            code = NAMED_HELD_BASE + named_cages.setdefault(key[10:], len(named_cages))
        elif key.startswith("nameddays:"):
            code = NAMED_DAYS_BASE + named.setdefault(key[10:], len(named))
        elif key.startswith("temperonce:"):
            _, tid, kind = key.split(":")
            code = TEMPER_ONCE
            value = temper_key(tid, kind)
        elif key.startswith("squaditem:"):
            code = SQUADITEM_BASE + squad_items.setdefault(key[10:], len(squad_items))
        elif key.startswith("held:"):
            code = HELD_BASE + held_targets.setdefault(key[5:], len(held_targets))
            assert len(squad_items) <= 100 and len(held_targets) <= 200, "too many squad items or held people for their codes"
        elif key.startswith("about:"):
            code = ABOUT_BASE + about_people.setdefault(key[6:], len(about_people))
            assert len(about_people) <= 200, "too many people for ABOUT_BASE"
        elif key.startswith("been:"):
            code = BEEN_BASE + been.setdefault(key[5:], len(been))
            assert len(been) <= 100, "too many sets of regions for BEEN_BASE"
        elif key.startswith("carried:"):
            code = CARRIED_BASE + carried.setdefault(key[8:], len(carried))
            assert len(carried) <= 200, "too many carried item sets for CARRIED_BASE"
        elif key.startswith("cargo:"):
            code = cargo_codes[key[6:]]
        elif key == "mourn":
            code = MOURN_CODE
        elif key == "scar":
            code = SCAR_CODE
        elif key == "marching":
            code = MARCH_CODE
        elif key == "feud":
            code = FEUD_CODE
        elif key == "lossdays":
            code = LOSS_DAYS_CODE
        elif key == "squadnear":
            code = SQUAD_NEAR_CODE
        elif key.startswith("voices:"):
            code = VOICES_CODES[key[7:]]
        elif key == "targetnear":
            code = TARGET_NEAR_CODE
        elif key == "gear:weapon":
            code = GEAR_WEAPON_CODE
        elif key == "gear:armour":
            code = GEAR_ARMOUR_CODE
        elif key.startswith("losstownline:"):
            town = key[13:]
            code = LOSS_TOWN_CODE
            if town not in camp_towns:
                camp_towns.append(town)
            value = camp_towns.index(town) + 1
        elif key.startswith("tier:"):
            code = TIER_BASE + camp_outlaws.setdefault(key[5:], len(camp_outlaws))
        elif key.startswith("reprisal:"):
            code = REPRISAL_BASE + camp_outlaws.setdefault(key[9:], len(camp_outlaws))
        elif key.startswith("reach:"):
            code = REACH_BASE + camp_outlaws.setdefault(key[6:], len(camp_outlaws))
        elif key.startswith("news:"):
            code = NEWS_BASE + int(key[5:])
            news_slots.add(int(key[5:]))
        elif key.startswith("rival:"):
            code = RIVAL_BASE + int(key[6:])
            rival_slots.add(int(key[6:]))
        elif key.startswith("successor:"):
            code = SUCCESSOR_BASE + camp_outlaws.setdefault(key[10:], len(camp_outlaws))
        elif key == "atrebirth":
            code = AT_REBIRTH_CODE
        elif key == "livedin":
            code = LIVED_IN_CODE
        elif key.startswith("feature:"):               # said only while that switch is on (a pack's "feature" key)
            code = FEATURE_CODES[key[8:]]
        elif key == "kingdom":
            code = KINGDOM_CODE
        elif key.startswith(("jobgiver:", "gavejob:", "notgavejob:")):
            code = JOB_GIVER_CODE
            kind, job = key.split(":", 1)
            assert job in (job_details or {}), f"no such job: {job}"
            value = job_givers.setdefault(job, len(job_givers) + 1) * (1 if kind == "jobgiver" else -1) - (NOT_THE_GIVER if kind == "notgavejob" else 0)
        elif key == "night":
            code = NIGHT_CODE
        elif key == "rivalself":
            code = RIVAL_SELF_CODE
        elif key == "unheld":
            code = UNHELD_CODE
        elif key == "hashand":
            code = HAS_HAND_CODE
        elif key == "tipdue":
            code = TIP_CODE
        elif key == "carryingstranger":
            code = CARRYING_STRANGER_CODE
        elif key == "outnumbered":
            code = OUTNUMBERED_CODE
        elif key == "animal":
            code = ANIMAL_CODE
        elif key.startswith("racekind:"):
            code = RACE_KIND_BASE + RACE_KIND_NAMES.index(key[9:])
        elif key.startswith("nearplace:"):
            code = NEARPLACE_BASE + near_places.setdefault(key[10:], len(near_places))
            assert len(near_places) <= FARPLACE_BASE - NEARPLACE_BASE, "near-place codes ran into the far-place range"
        elif key.startswith("farplace:"):
            code = FARPLACE_BASE + far_places.setdefault(key[9:], len(far_places))
            assert len(far_places) <= 200, "far-place codes ran into the squad-item range"
        elif key.startswith("newsreach:"):
            code = NEWSREACH_BASE + camp_outlaws.setdefault(key[10:], len(camp_outlaws))
        elif key.startswith("incave:"):
            code = INCAVE_BASE + camp_outlaws.setdefault(key[7:], len(camp_outlaws))
            assert len(camp_outlaws) <= SCRIPT_LOCK - INCAVE_BASE, "in-cave codes ran into the script lock"
        elif key == "despised":
            code = DESPISED_CODE
        elif key == "giver":
            code = GIVER_CODE
            assert (compare_by, value) == (0, 1), "the giver check's value is the offer's number"
            value = offers.setdefault(dialogue_sid, len(offers) + 1)
        elif key == "contractoffer":
            code = CONTRACT_OFFER_CODE
        elif key.startswith("contracttarget:"):
            code = CONTRACT_TARGET_CODE
            value = contract_targets.setdefault(key.removeprefix("contracttarget:"), len(contract_targets) + 1)
        elif key.startswith("camptownline:"):
            outlaw, town = key[13:].split("|", 1)
            code = CAMPTOWN_BASE + camp_outlaws.setdefault(outlaw, len(camp_outlaws))
            if town not in camp_towns:
                camp_towns.append(town)
            value = camp_towns.index(town) + 1
        elif key.startswith("tale:"):
            code = TALE_BASE + title_order.index(key[5:])
        elif key.startswith("raid:"):
            code = RAID_BASE + raid_ids.setdefault(key[5:], len(raid_ids))
        elif key.startswith("raidtownline:"):
            raid, town = key[13:].split("|", 1)
            code = RAIDTOWN_BASE + raid_ids.setdefault(raid, len(raid_ids))
            if town not in camp_towns:
                camp_towns.append(town)
            value = camp_towns.index(town) + 1
        elif key.startswith("camptown:"):
            code = CAMPTOWN_BASE + camp_outlaws.setdefault(key[9:], len(camp_outlaws))
        elif key.startswith("campdir:"):
            code = CAMPDIR_BASE + camp_outlaws.setdefault(key[8:], len(camp_outlaws))
        elif key.startswith("struck:"):
            code = STRUCK_BASE + camp_outlaws.setdefault(key[7:], len(camp_outlaws))
        elif key.startswith("war:"):
            faction, player = key[4:].rsplit(":", 1)
            code = wars.setdefault((faction, player == "1"), WAR_BASE + len(wars))
        else:
            code = title_codes[key.split(":", 1)[1]]
        csid = _condition_record(b, code, compare_by, who)
        held = list(rec["ref"].get("conditions", []))
        # who offers comes first: it drops everyone else in a squad before the dearer checks (roadmap 2.154)
        rec["ref"]["conditions"] = [(csid, int(value), 0, 0)] + held if key == "giver" else held + [(csid, int(value), 0, 0)]
        stats["helper_conditions"] = stats.get("helper_conditions", 0) + 1
    cave_names = {c["name"] for c in camps if c.get("cave")}

    def camp_index(index, spec):
        return outlaws[spec["name"]] - OUTLAW_BASE if spec["name"] in outlaws else len(outlaws) + index

    camp_reports = {}
    for i, spec in enumerate(camps):
        slug = "".join(c.lower() if c.isalnum() else "_" for c in spec["name"]).strip("_")
        for event in ("bar", "sight"):
            camp_reports[f"on_{slug}_where_{event}"] = camp_index(i, spec)

    # Which events actually use each root. A hostile reaction can belong to the same
    # content pack as a sit-down rumour without being a rumour the speaker tells.
    bar_talk = B._enum(B.EV, "EV_BAR_TALK", "event")
    rumour_events = {bar_talk, B._enum(B.EV, "EV_I_SEE_NEUTRAL_SQUAD", "event"), B._enum(B.EV, "EV_I_SEE_ALLY_PLAYER", "event")}
    events = {}
    for b in builders:
        for _pkg, adds in b._package_adds.items():
            for dsid, ev in adds:
                events.setdefault(dsid, set()).add(ev)
        for _zone, adds in b._zone_adds.items():
            for dsid in adds:
                events.setdefault(dsid, set()).add(-1)

    gossip = 0
    newsy = set()
    for b in builders:
        records = {r["sid"]: r for r in b.records}
        gates = {}
        delivery = None
        report = None
        tagged = set()
        for r in records.values():
            if r["type"] != B.T_DIALOGUE:
                continue
            name = r["name"]
            routes = events.get(r["sid"], set())
            if name.startswith(GOSSIP_PREFIXES) and name not in NOT_GOSSIP:
                if name.endswith("_cry") or routes - rumour_events:
                    gate = GOSSIP_UNCOUNTED
                else:
                    gate = GOSSIP_ROAD if name.startswith("on_") else GOSSIP_CIVIC
            elif routes == {bar_talk} and (name.startswith("sb_rum_") or
                    (name.startswith("ol_") and name.endswith(OUTLAW_BAR_RUMOURS))):
                gate = GOSSIP_ROAD
            elif routes == {bar_talk} and name.startswith("al_rum_"):
                gate = GOSSIP_CIVIC
            elif routes == {bar_talk} and name.startswith(REGIONAL_BAR_RUMOURS):
                # These road stories are already assigned to factions including town traders. Keep those speakers eligible.
                gate = GOSSIP_CODE
            elif name.startswith("rv_") and name.endswith(("_bar", "_sight", "_late", "_boast")):
                gate = GOSSIP_RIVAL
            else:
                continue
            if gate not in gates:
                gates[gate] = _condition_record(b, gate, 0)
            r["ref"].setdefault("conditions", []).append((gates[gate], 1, 0, 0))
            newsy.add(r["sid"])
            gossip += 1
            if gate == GOSSIP_UNCOUNTED:
                continue
            # Mark the first voiced NPC line along a branch. The effect runs on delivery,
            # so an identical sentence in an unrelated dialogue cannot spend a rumour.
            pending = list(r["ref"].get("lines", []))
            while pending:
                sid = pending.pop()[0]
                if sid not in records or sid in tagged:
                    continue
                tagged.add(sid)
                line = records[sid]
                if line["type"] == B.T_LINE and line["int"].get("speaker") == B.TK["T_ME"] and any(line["str"].values()):
                    if delivery is None:
                        delivery = _action_record(b, GOSSIP_DELIVERY)
                    topic = 2 if gate == GOSSIP_CIVIC else 1
                    line["ref"].setdefault("effects", []).insert(0, (delivery, topic, 0, 0))
                    if name in camp_reports:
                        if report is None:
                            report = _action_record(b, CAMP_REPORT)
                        line["ref"]["effects"].append((report, camp_reports[name], 0, 0))
                else:
                    pending.extend(line["ref"].get("lines", []))
    stats["gossip_dialogues"] = gossip
    talk = gated = 0
    who_of = {r["sid"]: r["int"] for b in builders for r in b.records if "condition name" in r["int"]}
    seen_or_beaten = {B._enum(B.EV, name, "event") for name in EVENTS_WITH_A_LISTENER}

    def listener_known(dialogue, evs):
        """Whether asking about the listener is safe. When a line has none (rain, waking up, eating), Meitou answers any question about it
        with a squadmate the player has selected, and the line is then said to them: so only where the event always brings a listener, or
        the dialogue asks about them already."""
        return evs <= seen_or_beaten or any(
            who_of[c[0]].get("who") and who_of[c[0]]["condition name"] not in ASKS_NOBODY
            for c in dialogue["ref"].get("conditions", []) if c[0] in who_of)

    sees_squad = {B._enum(B.EV, name, "event") for name in SEES_SQUAD}
    voiced = []                                                              # (builder, records, dialogue, secret) that count as said
    for b in builders:
        local = {r["sid"]: r for r in b.records}
        does_something = {r["int"]["action name"] for r in b.records if "action name" in r["int"]}
        for r in b.records:
            if r["type"] != B.T_DIALOGUE:
                continue
            evs = events.get(r["sid"])
            # A wanted raider's threat starts the fight (content.py HUNT_THE_SQUAD): the talk amount must not decide whether they attack.
            if evs and talk_to_me not in evs and not (r["name"].startswith("ol_") and r["name"].endswith("_taunt_stranger") and
                                                      _performs_action(r, local, {B.DA["DA_ATTACK_CHASE_FOREVER"]})):
                rests = evs <= sees_squad and r["sid"] not in newsy and not r["name"].startswith(NO_REST) and not _performs_action(r, local, does_something)
                secret, of = next(((group.index(p) + 1, len(group)) for group in SECRETS for p in group if r["name"].startswith(p)), (0, 0))
                r["ref"]["conditions"] = list(r["ref"].get("conditions", [])) + [
                    (_condition_record(b, TALK_CODE, 0, who=1 if listener_known(r, evs) else 0), (2 if rests else 1) + 10 * secret + 100 * of, 0, 0)]
                if rests or secret:
                    voiced.append((b, local, r, secret))
                talk += 1
            for feature, test in FEATURE_GATES:
                if test(r["name"]):
                    r["ref"]["conditions"] = list(r["ref"].get("conditions", [])) + [(_condition_record(b, FEATURE_CODES[feature], 0), 1, 0, 0)]
                    gated += 1
    stats["paid_by_no_rival"] = _no_pay_from_rivals(builders)
    stats["talk_dialogues"], stats["feature_gated"] = talk, gated
    # Big Grim takes on Hounds, Esata goes to war and Phoenix hands out his seal in their own Talk To, which unlocks lines and gives items
    # but trades nothing, so the business check above doesn't see it. Meitou says the highest score, and ours name the speaker and check more
    # (SWEEP.md F33): our small talk with them ranks below anything of theirs.
    for b in builders:
        for r in b.records:
            if r["type"] == B.T_DIALOGUE and talk_to_me in events.get(r["sid"], ()) and r["name"].startswith(STEPS_ASIDE):
                r["int"]["score bonus"] = STEPS_ASIDE_SCORE
                stats["steps_aside"] = stats.get("steps_aside", 0) + 1
    # Leaving a body with a bounty desk or slave trader takes priority over ambient talk.
    # Our hand-ins keep their own conditions. A caged speaker keeps the prisoner's Talk To menu.
    guarded = 0
    for b in builders:
        records = {r["sid"]: r for r in b.records}
        conditions = None
        for r in list(records.values()):
            if r["type"] != B.T_DIALOGUE or talk_to_me not in events.get(r["sid"], ()):
                continue
            if conditions is None:
                conditions = (b.condition("DC_IS_IMPRISONED", who=0), b.condition("DC_IN_COMBAT", who=0),
                              b.condition("DC_CARRYING_SOMEONE_TO_ENSLAVE", who=1))
            imprisoned, out_of_combat, empty_hands = conditions
            records.update((r["sid"], r) for r in b.records if r["sid"] in conditions)
            guards = r["ref"].setdefault("conditions", [])
            # A prisoner's own lines need the cage the others need them out of. Asking for both at once kept every one of them silent
            # from 2026-12-02 on (SWEEP.md F21).
            caged = int(_for_a_prisoner(r, records, base_records))
            for condition, value in ((imprisoned, caged), (out_of_combat, 0)):
                if not any(records.get(sid, {}).get("int") == records[condition]["int"] and v == value for sid, v, *_ in guards):
                    guards.append((condition, value, 0, 0))
                elif (condition, value, 0, 0) not in guards:
                    # asked already in its own words: no need to ask twice, but every condition is a point, and a noble's own lines without
                    # theirs ranked below the game's "Bow before me!" (a review of this build)
                    r["int"]["score bonus"] = r["int"].get("score bonus", 0) + 1
            if not _performs_action(r, records, handin_actions):
                guards.append((empty_hands, 0, 0, 0))
            # A shared mercenary package also reaches the peace brokers. Keep its veteran advice at the mercenaries.
            if r["name"] == "qc_dust_king_step2":
                guards.append((_condition_record(b, PACIFIER_CODE, 0), 0, 0, 0))
            guarded += 1
    stats["talk_business_guards"] = guarded
    stats["talk_business_packages"] = protected
    stats["talk_business_attachments_skipped"] = skipped
    stats["talk_unlockable_business_gated"] = len(gated_roots)
    stats["talk_offers_kept_behind_business_speakers"] = len(speaker_gated)
    defeat = B.EV["EV_I_DEFEATED_SQUAD"]
    for b in builders:
        records = {r["sid"]: r for r in b.records}
        effects = {r["int"]["action name"] for r in b.records if "action name" in r["int"]}
        gate = None
        for r in records.values():
            if r["type"] != B.T_DIALOGUE or events.get(r["sid"]) != {defeat} or _performs_action(r, records, effects):
                continue
            if gate is None:
                gate = _condition_record(b, VICTORY_TALK_CODE, 0, who=1)
            r["ref"].setdefault("conditions", []).append((gate, 1, 0, 0))
    if alms_replies:
        _add_alms_quotes(by_sid_builder, alms_replies)
    # The first voiced line along each branch marks its speaker as having spoken (effects run as a line is said). Last, so the checks above for
    # lines that do something don't count it.
    spoke, marked = {}, {}
    for b, local, r, secret in voiced:
        pending = [sid for sid, *_ in r["ref"].get("lines", [])]
        while pending:
            sid = pending.pop()
            if (line := local.get(sid)) is None:
                continue
            if sid in marked:
                assert marked[sid] == secret, f"{r['name']}: a line shared by two secrets"
            elif line["int"].get("speaker") == B.TK["T_ME"] and any(line["str"].values()):
                marked[sid] = secret
                if id(b) not in spoke:
                    spoke[id(b)] = _action_record(b, SPOKE_CODE)
                line["ref"]["effects"] = list(line["ref"].get("effects", [])) + [(spoke[id(b)], secret, 0, 0)]
            else:
                pending.extend(child for child, *_ in line["ref"].get("lines", []))
    stats["rested_dialogues"], stats["secret_dialogues"] = sum(1 for *_, s in voiced if not s), sum(1 for *_, s in voiced if s)
    said_roots = _mark_said(builders, by_sid_builder, talk_to_me)
    stats["said_roots"] = sum(1 for n in said_roots if n)

    manifest = {
        "format": 1,
        "protectedTalkRoots": sorted(suppressed_roots - events.keys()),
        "build": open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "BUILD_ID"), encoding="utf-8").read().strip() if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), "BUILD_ID")) else "",
        "note": "generated by modgen/meitou_target.py; the C# code mod LivingWastelandMeitou reads this",
        "variables": [{"name": variables[s][1], "initial": variables[s][2], "condition": CONDITION_BASE + variables[s][0],
                       "set": SET_BASE + variables[s][0], "add": ADD_BASE + variables[s][0]} for s in order],
        "takeItems": [{"code": TAKE_BASE + i, "item": sid} for sid, i in items.items()],
        "deeds": [{"code": DEED_BASE + i, "item": name} for name, i in deeds.items()],
        "been": [{"code": BEEN_BASE + i, "regions": ids.split("|")} for ids, i in been.items()],
        "aboutPeople": [{"code": ABOUT_BASE + i, "item": sid} for sid, i in about_people.items()],
        "heldTargets": [{"code": HELD_BASE + i, "item": sid} for sid, i in held_targets.items()],
        "squadItems": [{"code": SQUADITEM_BASE + i, "item": sid} for sid, i in squad_items.items()],
        "carried": [{"code": CARRIED_BASE + i, "items": k.partition("@")[0].split("|"), "company": k.partition("@")[2] or None}
                    for k, i in carried.items()],
        "jobs": {"variable": JOB_VAR, "cap": JOB_CAP, "capCondition": JOB_CAP_CODE},
        "jobDetails": {name: (dict(job, cargo=dict(job["cargo"], code=cargo_codes[name])) if name in cargo_codes else job)
                       for name, job in (job_details or {}).items()},
        "contractOffers": {"offer": CONTRACT_OFFER_CODE, "handin": CONTRACT_TARGET_CODE, "targets": list(contract_targets)} if contract_targets else None,
        "rumours": rumours,
        "outlaws": [{"code": c, "index": c - OUTLAW_BASE, "name": n} for n, c in outlaws.items()],
        "wars": [{"code": c, "faction": f, "player": p} for (f, p), c in wars.items()],
        "warTowns": {"factions": war_factions, "towns": [{"code": c, "town": t} for t, c in war_towns.items()],
                     "townIds": _town_record_ids(war_towns, base_records)},
        "namedKills": [{"name": n, "killed": NAMED_BASE + i, "days": NAMED_DAYS_BASE + i} for n, i in named.items()],
        "namedHeld": [{"code": NAMED_HELD_BASE + i, "item": n} for n, i in named_cages.items()],
        # faction temperaments (TITLES_BY_FACTION.md): the once-per-title memory, the job gate's despise table, the gift items
        "temperaments": {"once": TEMPER_ONCE, "mark": TEMPER_MARK, "despised": DESPISED_CODE, "giver": GIVER_CODE, "offers": list(offers), "titles": title_order,
                         "despises": (temperaments or {}), "views": title_views or {}, "gifts": [{"code": GIFT_BASE + g, "item": i} for i, g in gifts.items()]},
        # memorials (Notoriety.cs / Deeds.cs): the squad's fallen, the feuds they leave
        "marches": {"marching": MARCH_CODE},
        "news": {"codes": [NEWS_BASE + k for k in range(max(news_slots) + 1)], "tokens": [f"LWNEWS_{k}" for k in range(max(news_slots) + 1)]} if news_slots else None,
        "rivals": {"codes": [RIVAL_BASE + k for k in range(max(rival_slots) + 1)], "tokens": [f"LWRIVAL_{k}" for k in range(max(rival_slots) + 1)]} if rival_slots else None,
        "atRebirth": AT_REBIRTH_CODE,
        "livedIn": LIVED_IN_CODE,
        "ofTheKingdom": KINGDOM_CODE,
        "jobGivers": {"code": JOB_GIVER_CODE, "jobs": list(job_givers)} if job_givers else None,
        "pacifier": PACIFIER_CODE,
        "night": NIGHT_CODE,
        "tip": TIP_CODE,
        "unheld": UNHELD_CODE,
        "rivalSelf": RIVAL_SELF_CODE,
        "hasHand": HAS_HAND_CODE,
        "carryingStranger": CARRYING_STRANGER_CODE,
        "outnumbered": OUTNUMBERED_CODE,
        "animal": ANIMAL_CODE,
        "raceKinds": [{"code": RACE_KIND_BASE + i, "only": list(only), "others": list(others)} for i, (_, only, others) in enumerate(Compiler.RACE_KINDS)],
        "business": {"code": BUSINESS_OPEN_CODE, "roots": sorted(unlockable),
                     **({"speakerCode": BUSINESS_SPEAKER_CODE, "speakers": sorted(business_speakers),
                        "leaderSquads": sorted(leader_squads), "memberSquads": sorted(member_squads)} if speaker_gated else {})},
        # silent in the base game: Speech.cs puts no words over their heads either
        "silent": sorted(speakers.silent(base_records, wordless)) if base_records else [],
        "gear": {"weapon": GEAR_WEAPON_CODE, "armour": GEAR_ARMOUR_CODE},
        "said": {"code": SAID_CODE, "roots": said_roots} if said_roots else None,
        "nearPlaces": [{"town": t, "code": NEARPLACE_BASE + i} for t, i in near_places.items()],
        "farPlaces": [{"town": t, "code": FARPLACE_BASE + i} for t, i in far_places.items()],
        "favours": {"code": FAVOUR_CODE, "cap": 40, "alms": ALMS_CODE, "almsQuote": ALMS_QUOTE_CODE, "truce": TRUCE_CODE},
        "memorials": {"mourn": MOURN_CODE, "lossDays": LOSS_DAYS_CODE, "lossTown": LOSS_TOWN_CODE, "feud": FEUD_CODE, "scar": SCAR_CODE, "squadNear": SQUAD_NEAR_CODE, "targetNear": TARGET_NEAR_CODE,
                      "voicesAfterBattle": VOICES_CODES["AfterBattle"], "voicesPatching": VOICES_CODES["PatchingUp"]},
        # bounty hunters (Hunters.cs): the crew's squad template
        "hunters": hunters,
        # trophies (Trophies.cs): the keepsake item for a fallen squadmate's mourner; the neck slot is FCS slot 11
        "trophies": trophies,
        # quest variables whose first change from 0 is a Recap moment (LwMod.RegisterVariables)
        "variableMoments": var_moments or {},
        # the "Living Wasteland talk" slider and the feature switches (LwMod.RegisterTalk)
        "talk": {"code": TALK_CODE, "features": FEATURE_CODES, "victory": VICTORY_TALK_CODE, "spoke": SPOKE_CODE},
        # quests paid by the length of their route (LwMod.RegisterQuestRoutes): leg and pay effect codes per quest
        "questRoutes": [{"quest": q, "leg": QUESTLEG_BASE + i, "pay": QUESTPAY_BASE + i} for q, i in quests.items()],
        # harassment raids (Raids.cs): the raiding squad template, the faction it harasses, its state and town codes
        "raids": [{"name": r["name"], "squad": r["squad"], "target": r["target"], "raider": r.get("raider", ""), "state": RAID_BASE + raid_ids[r["name"]],
                   "town": RAIDTOWN_BASE + raid_ids[r["name"]]} for r in (raids or [])],
        # the Atlas tab (Atlas.cs): places, people (with their CHARACTER ids) and the gossip lines the helper listens for
        "atlas": {"places": atlas["places"], "people": {n: {"id": p.get("id"), "epithet": p.get("epithet", ""), "place": p.get("place"),
                                                            "region": p.get("region"), "about": p.get("about", ""), "wantedFor": p.get("wanted_for"),
                                                            "hidden": bool(p.get("hidden")), "vague": p.get("vague"), "outlaw": bool(p.get("outlaw")), **({"cave": True} if p.get("cave") else {})}
                                                        for n, p in atlas["people"].items()},
                  "lines": atlas["lines"], "factions": atlas.get("factions", {})} if atlas else None,
        # where outlaw camps are and who the squad has struck (OutlawCamps.cs): codes CAMPTOWN/CAMPDIR/STRUCK + k
        "campNews": {"towns": camp_towns, "townIds": _town_record_ids(camp_towns, base_records), "report": CAMP_REPORT if camp_reports else 0, "outlaws": [{"name": n, "town": CAMPTOWN_BASE + k, "dir": CAMPDIR_BASE + k, "struck": STRUCK_BASE + k,
                                                       "pay": DISTPAY_BASE + k, "reach": REACH_BASE + k, "newsReach": NEWSREACH_BASE + k, "successor": SUCCESSOR_BASE + k, "tier": TIER_BASE + k, "reprisal": REPRISAL_BASE + k,
                                                       **({"inCave": INCAVE_BASE + k} if n in cave_names else {})}
                                                      for n, k in camp_outlaws.items()]},
        # moving outlaw camps (OutlawCamps.cs): the index is the outlaw-news index when the outlaw has news lines, so the camp and the
        # gossip agree on what the outlaw is doing; outlaws without news lines get indexes after those
        "camps": [{"index": camp_index(i, c),
                   "name": c["name"], "character": c["character"], "squad": c["squad"], "reprisal": c.get("reprisal"), "biomes": c["biomes"], "successor": c.get("successor"),
                   **{key: c[key] for key in ("infiltrators", "captive", "cave", "furniture", "lamp", "note", "goods", "stores", "guests") if key in c}}
                  for i, c in enumerate(camps)],
        "gossip": {"code": GOSSIP_CODE, "dialogues": gossip, "road": GOSSIP_ROAD, "civic": GOSSIP_CIVIC, "writtenChance": True,
                   "uncounted": GOSSIP_UNCOUNTED, "delivery": GOSSIP_DELIVERY, "rival": GOSSIP_RIVAL},
        "notoriety": {"heatCondition": HEAT_CONDITION, "heatEffect": HEAT_EFFECT,
                      "titles": [{"code": title_codes[t["id"]], "id": t["id"], "name": t["name"], "scope": t["scope"], "stat": t["stat"],
                                  "faction": t.get("faction") or t.get("kind"), "targets": t.get("targets") or ([t["target"]] if t.get("target") else None),
                                  "at": int(t["at"]), "legendary": bool(t.get("legendary")), "tale": TALE_BASE + i,
                                  **({"requiredRecord": t["required_record"]} if t.get("required_record") else {})}
                                 for i, t in enumerate(titles)]},
    }
    manifest["stats"] = stats
    return manifest


def write_manifest(manifest, folder):
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, "lw_codes.json")
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(manifest, fh, indent=1)
    return path


SCRIPT_LOCK = 32000            # condition: always holds; the DLL puts it in the shared lock record's place (ScriptLock.cs)
LOCK_LEVEL = 1_000_000         # until then the record asks for a tech level (DC_PLAYER_TECH_LEVEL) past this


def lock_without_script(builders):
    """Every dialogue of ours stays shut until the DLL opens it. Meitou loads a mod's data even when it refuses its DLL, and passes every
    condition nobody answers: on 0.51.0 any shopkeeper paid for any errand without end (SMIDGE, Discord, 2026-12-26)."""
    owner = next(b for b in builders if any(r["type"] == B.T_DIALOGUE for r in b.records))
    sid = _condition_record(owner, 12, 2)          # DC_PLAYER_TECH_LEVEL > LOCK_LEVEL
    locked = 0
    for b in builders:
        for r in b.records:
            if r["type"] != B.T_DIALOGUE:
                continue
            r["ref"]["conditions"] = list(r["ref"].get("conditions", [])) + [(sid, LOCK_LEVEL, 0, 0)]
            r["int"]["score bonus"] = r["int"].get("score bonus", 0) - 1      # the lock adds a point: keep every rank as it was
            locked += 1
    return {"record": sid, "code": SCRIPT_LOCK}, locked


def leftover_bfrizz(builders):
    """Names of BFrizz-only references or records still present (should be empty after convert)."""
    left = []
    for b in builders:
        for r in b.records:
            if r["type"] in DROPPED_TYPES:
                left.append(f"{r['sid']} type {r['type']}")
            for key in BFRIZZ_REFS | DROPPED_REFS:
                if key in r["ref"]:
                    left.append(f"{r['sid']} {key}")
    return left
