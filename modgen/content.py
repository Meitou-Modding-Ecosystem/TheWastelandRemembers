"""Compile authored content packs (JSON) into a Kenshi .mod with ModBuilder.

A pack is a JSON file:
{
  "pack": "bosses_holy_nation",
  "world_states": [ {"name": "Phoenix killed by player", "npc": "Holy Lord Phoenix", "is": "dead", "player": true} ],
  "dialogues": [ {
      "id": "phoenix_dead_hn_bar",          unique name of the dialogue (shown in FCS)
      "event": "EV_BAR_TALK",               when it can run (an EventTriggerEnum name)
      "factions": ["The Holy Nation"],      my faction (any of); the dialogue is attached to these factions' NPCs
      "packages": ["bar"],                  optional extra dialogue packages by name (or "bar:all" for every bar NPC)
      "target_factions": [], "races": [], "target_races": [], "in_town_of": [],
      "states": [["Phoenix killed by player", true]],     world states that must be true (or false)
      "if": [ {"cond": "DC_RELATIONS", "who": "target", "cmp": "<", "value": -20} ],
      "chance": 60, "repeat": 3, "one_at_a_time": true, "monologue": true,
      "lines": [ {"say": ["variant 1", "variant 2"], "speaker": "T_ME",
                  "effects": [["DA_AFFECT_RELATIONS", -2]], "then": [ <more lines, played after this one> ]} ]
  } ]
}
`say` takes one to eight variants (the game picks one); a line with `"silent": true` says nothing and only runs its effects
(`var_add`/`var_set`/`take_items` need the BFrizz Extra Extensions mod, see AUTHORING.md); a dialogue's `score` raises its priority over other eligible dialogues; the pack's `"mod"` (default LivingWasteland)
chooses which mod file its records go to, and `"variables": [{"name": "...", "initial": 0}]` declares persistent numbers. Top-level `lines` are alternatives (one is chosen); `then`
lines follow the line they are under. Names (factions, races, characters, states, towns, packages) are looked up in the
game data; every problem is collected and reported together, so one run lists everything to fix.
"""
import os
import json
import re
import sys

import builder as B

TOKEN = re.compile(r"/([A-Z_0-9]+)/")
CMP = {"==": "CE_EQUALS", "=": "CE_EQUALS", "<": "CE_LESS_THAN", ">": "CE_MORE_THAN"}
WHO = {"me": 0, "target": 1, "interjector": 2, "0": 0, "1": 1}
STATE_IS = {"dead": 0, "alive": 1, "imprisoned": 2}
# personality tag numbers as stored in the game data (only these seven appear in use)
# Contraband lines from people who aren't the law (Meitou leaves them out: on Meitou the check itself announces the discovery).
CONTRABAND_WITNESSES = frozenset({"ev_ill_uc_civ", "ev_ill_lawless", "ev_ill_hounds", "ev_ill_bandit", "ev_ill_ally_lawless"})
# Who may notice contraband on Meitou: only the law's own dialogue packages (Discord 2026-12-19, Jame: "Guards have to inspect you to find
# that, but randos get to just call it out for free"). Vanilla checks contraband only in its guards' searches: the gate guards' bag search
# and drug bust, the Holy Nation's drug check, and the terrorist hunt of Empire City Guard, Empire Scout and Holy Nation Paladin. A line
# for any other speaker (the slavers', a citizen's) is left out on Meitou, and a line naming its own packages keeps only the law's.
CONTRABAND_LAW = {
    "United Cities": ("Empire Gate Guard", "Empire City Guard ", "Empire Scout", "police"),
    "Police": ("police",),
    "The Holy Nation": ("Holy Nation Gate Guard", "holy nation guard", "Holy Nation Paladin", "Holy Nation Inquisitor"),
    "Shek Kingdom": ("Shek Gate Guard", "Shek Kingdom Hundred Guardian"),
}
CONTRABAND_LAW_PACKAGES = frozenset(p for ps in CONTRABAND_LAW.values() for p in ps)


def contraband_speakers(d):
    """The law's packages that may say a contraband dialogue on Meitou (CONTRABAND_LAW), or an empty list when nobody of the law would."""
    if d.get("packages"):
        return [p for p in d["packages"] if p in CONTRABAND_LAW_PACKAGES]
    return sorted({p for f in d.get("factions") or [] for p in CONTRABAND_LAW.get(f, ())})
PERSONALITY = {"Honorable": 1, "Traitorous": 2, "Smart": 5, "Dumb": 6, "Brave": 9, "Fearful": 10, "Maniacal": 14}


# Talk dialogues must be eligible or not eligible consistently: the game checks "can I talk to this character" every frame to show
# the speech-bubble cursor, so a random chance on a talk dialogue makes the cursor flicker and the player has to click at the right
# millisecond. Offers are therefore spread over characters by a fixed personality tag (stable for a character), never by chance.
OFFER_TAGS = [1, 2, 5, 6, 9, 10, 14]


# Open jobs: how many accepted quests and contracts are still unpaid. Offers stop while the player carries this many.
JOB_CAP = 5
JOB_VAR = "LW open jobs"
REWARD_TAILS = ("It pays {r} cats.", "Pay is {r} cats.", "{r} cats, on proof.", "The fee: {r} cats.")


SUCC_OFFER = ["{o}'s gone, but the gang isn't. {s} runs it now, {rel}. They work the old ground.",
              "{s} took over once {o} was gone. {rel_cap}. The raids started again inside a week.",
              "You'd think getting rid of {o} would've ended it. {s} picked the gang up off the ground and kept going."]
SUCC_ACCEPTED = ["They keep to {o}'s old ground. Start there.", "Same roads {o} used to work. You'll find {s} on them."]
SUCC_REPORT = ["{s} too? Then maybe that gang is finished. Here's your pay.", "That's two of that gang's bosses now. Here's your pay."]


# Packages of people with no words of their own: their vanilla lines are screams, shrieks, gurgles, nods. A dialogue of ours with a word in it
# never attaches to one, whatever the route. A Fogman getting back up said "Please don't hit me while I'm standing!" (a player's log on dg,
# 2026-12-21) after two clean-ups that only looked at lines written for Fogmen. Lore: kenshi.wiki/fogmen, /shrieking-bandits
# ("unintelligible"), /fishmen ("never speak"), /ray (no tongue), /agnu ("unable to speak"). test_silent_voices finds the silent speakers in
# the vanilla data itself and checks the built mod.
WORDLESS_PACKAGES = {"fogman", "Shrieking bandits", "Gurgler", "Ray", "Agnu (recruit)", "Agnu (player)", "cheat police", "screeee"}
SOUND = re.compile(
    r"^(?:/(?:WREE|SHRIEK|GLURGH|AGNU|POLICE)/|\*[^*]+\*|beep|w+r+e+|h*m+|m+|n+|h+n+|schlp|e+k*|ai+y*[ae]+h*|fl+o+p|fnar+|squ?e+|(?:he){2,}h?"
    r"|(?:ha){2,}h?|g*r+g*h+|gr+a+h+|a+g*h+|gl+u+r+g+h+|s[ck]+r+e+)$", re.I)


def wordless(text):
    """Whether a line is only sounds: screams, hums, *actions*."""
    tokens = [t for t in re.split(r"(\*[^*]+\*)|[\s!?.,]+", text) if t]
    return bool(tokens) and all(SOUND.match(t) for t in tokens)


def said(line):
    yield from line.get("say") or []
    for then in line.get("then") or []:
        yield from said(then)


def successor_contracts(pack):
    """A contract on each outlaw's successor, made from the outlaw's own contract (same givers, 60% of the pay), offered only once the
    successor has taken over (the "successor:" mark)."""
    out = []
    by_state = {c.get("state"): c for c in pack.get("contracts", [])}
    for o in pack.get("outlaws", []):
        sc, c = o.get("successor"), by_state.get(f"{o['name']} killed by player")
        if not sc or not c:
            continue
        f = dict(o=o["name"], s=sc["name"], rel=sc.get("relation", "one of the gang"), rel_cap=(sc.get("relation", "one of the gang")[:1].upper() + sc.get("relation", "one of the gang")[1:]))
        n = dict({k: v for k, v in c.items() if k in ("factions", "also_paid_by", "packages", "in_town_of", "chance", "decline")},
                 accept=[f"I'll find {sc['name']}.", "Where do they work now?"],
                 id=c["id"].replace("_contract", "") + "_successor_contract", state=f"{sc['name']} killed by player",
                 reward=max(500, int(c.get("reward", 1000) * 0.6) // 100 * 100), successor_of=o["name"],
                 offer=[t.format(**f) for t in SUCC_OFFER], accepted=[t.format(**f) for t in SUCC_ACCEPTED],
                 report=[t.format(**f) for t in SUCC_REPORT])
        if "trust_rank" in c:
            n["trust_rank"] = 0
        out.append(n)
    return out


def with_reward(say, reward):
    """Offer variants that name the pay, so the player knows the price before accepting."""
    out = []
    for i, t in enumerate(say):
        # "{reward}" in the text names the pay in place (the starter bounties); it went out raw in 20261213cv ("We've put up {reward}")
        t = str(t).replace("{reward}", f"{reward} cats")
        if "{" in t or "}" in t:
            raise ValueError(f"unfilled placeholder in offer text: {t!r}")
        out.append(t if (str(reward) in t or "cats" in t.lower()) else t.rstrip() + " " + REWARD_TAILS[i % len(REWARD_TAILS)].format(r=reward))
    return out


# Contracts and faction rank: a paid contract raises the player's rank with the giver's faction (DA 35, capped), and the dangerous ones
# need a rank first (DC 10 reads the player's rank in the speaker's faction). Vanilla ranks start at 0.
RANK_CAP = 3
CONTRACT_DIFFICULTY = {
    "starter": (1, "A small gang. A fair job for a crew finding its feet."),
    "regular": (2, "They travel armed and keep company. Go ready for a fight."),
    "dangerous": (3, "This is dangerous work. Bring people you trust in a fight."),
}
HANDIN_TEXT = ["That is the one. Set it down. The bounty is the pay; the Guild adds nothing, and neither do I.",
               "You brought the body itself. Good. The posted price, then, and the matter is closed.",
               "I know that face. Leave it with me. You will be paid what was posted, no more."]


RANK_GATE_TEXT = ["There is heavier work on the books than I would hand a stranger. Finish something smaller for us first.",
                  "I have a name worth real cats. I do not give it to faces I have not seen come back. Earn it.",
                  "Not that one. Not yet. Do a small job for us and ask again.",
                  "I have work, but none I would trust to a new face. Take one of the small jobs first.",
                  "The big jobs go to people who have done the little ones. That's not you yet.",
                  "Ask me again when somebody round here can vouch for you.",
                  "You might be good. I have only your word for it. Do us a small job, then we'll talk.",
                  "That sort of work is for people we know. Get known."]
REFUSE_TEXT = ["We don't hire your kind.", "No work for you. Not here.",
               "I know what they call you. The answer is no.",
               "There's work. There's none for you.",
               "Not with your name. Try somewhere it hasn't reached.",
               "You can stop there. I'm not hiring you.",
               "I'd sooner leave the job undone.",
               "My people would have my hide if I paid you. Move along."]


def rank_needed(reward):
    """0 for everyday contracts, 1 from 5000 cats, 2 from 6500."""
    return 2 if reward >= 6500 else (1 if reward >= 5000 else 0)


# Meitou's default personality pool leaves out Maniacal (the patch 102 census: six of eleven Maniacal offers had no giver), so a job
# whose spread lands on it moves to another tag. Every other job keeps the tag it had, so its givers stay the same.
MEITOU_OFFER_TAGS = [t for t in OFFER_TAGS if t != PERSONALITY["Maniacal"]]


def offer_tag(key):
    h = sum(ord(c) for c in str(key))
    tag = OFFER_TAGS[h % len(OFFER_TAGS)]
    return tag if tag in MEITOU_OFFER_TAGS else MEITOU_OFFER_TAGS[h % len(MEITOU_OFFER_TAGS)]


# Contracts are offered by half the personality pool, not one tag of it (cv test, 2026-12-13: no guard in Stoat offered the starter
# contract; most people roll one of six tags evenly, so a single tag reached about 1 in 6 of the givers). Meitou reads several
# DC_PERSONALITY_TAG conditions as "one of" (DialogueDatabase PersonalityRequired, Meitou 0.17.3 on). The contract's old tag comes
# first, so everyone who offered it before still does. Starter contracts have no tag at all: every eligible giver offers them.
CONTRACT_OFFER_SPREAD = 3
# The law who offer the contracts a faction pays (Meitou). A squad member speaks from the squad's "dialog squad" package, or, when it has
# none, from the character's own "dialogue package"; faction lookups only see the squad packages, so the UC police offered no bounties
# (20261213cv play test in Stoat). Their own package "police" is shared with the Police Chief, whose bounty desk (bail, confiscated goods)
# must keep the first word, so these characters get a package of ours beside it that only contract lines go to.
CONTRACT_LAW_CHARACTERS = {"United Cities": ("Samurai Police", "Police Sergeant")}


# One person in a squad offers work (roadmap 2.154), so an errand takes two tags: about as many squads have it as when any of them could.
JOB_OFFER_SPREAD = 2
# Work whose own givers seldom or never roll the tags above also waits for one they do. Some people are always the same: every Anti-Slaver and
# Hound is Brave, Finch and Iyo are Smart. (Sonsee, 2026-12-23: Tora's duel couldn't be found; 13 other jobs had nobody at all.) test_job_chances.py works
# out each offer's chances from the built mod, and fails when a squad that carries it makes it too seldom.
EXTRA_OFFER_TAGS = {
    "de_hum": ("Smart",), "ol_veldt_harrow_contract": ("Brave",), "ol_teodric_clackjaw_contract": ("Traitorous",),
    "ol_ulla_weeper_contract": ("Brave",), "ol_dunmar_quell_contract": ("Brave",), "ol_elric_vosk_contract": ("Traitorous",),
    "ol_dunmar_quell_successor_contract": ("Brave",), "qc_caravan": ("Honorable",), "qc_hunt": ("Traitorous",), "qc_duel": ("Traitorous",),
    "qc_red_bandit": ("Brave",), "qc_skeleton_bounty": ("Smart",), "qc_savant": ("Fearful",), "qc_hive_drone": ("Brave",),
    "iq_shore": ("Honorable",), "iq_talker": ("Honorable", "Traitorous"), "iq_machines": ("Traitorous", "Smart"),
    "iq_tinfist": ("Honorable", "Traitorous"), "iq_domes": ("Honorable", "Traitorous"), "iq_fog": ("Traitorous",),
    "iq_rebirth": ("Honorable", "Dumb"), "rc_venna_q": ("Brave",), "rc_corvin_q": ("Honorable", "Traitorous"), "rc_dova_q": ("Traitorous",),
    "rc_hale_q": ("Traitorous",), "rc_mara_q": ("Honorable",), "rc_nub_q": ("Brave",), "rc_wren_q": ("Honorable", "Brave"),
    "cr_tally": ("Smart",), "cr_hide": ("Honorable",), "cr_note": ("Honorable",), "bg_as_splints": ("Brave",), "bg_sw_hemp": ("Honorable",),
    "bg_tg_fabrics": ("Honorable",), "cargo_guild_gauges": ("Smart",),
}


def _offer_tags(key, spread):
    first = offer_tag(key)
    i = MEITOU_OFFER_TAGS.index(first)
    tags = [MEITOU_OFFER_TAGS[(i + k) % len(MEITOU_OFFER_TAGS)] for k in range(spread)]
    return tags + [PERSONALITY[name] for name in EXTRA_OFFER_TAGS.get(key, ()) if PERSONALITY[name] not in tags]


def contract_offer_tags(key):
    return _offer_tags(key, CONTRACT_OFFER_SPREAD)


def job_offer_tags(key):
    return _offer_tags(key, JOB_OFFER_SPREAD)


class Compiler:
    def __init__(self, mod, db, tokens=None):
        self.b, self.db = mod, db
        self.errors, self.warnings = [], []
        self.states = {}                     # name -> sid (ours or the game's)
        self.created = {}                    # (kind, name) -> sid of records this build creates (outlaws, squads)
        self.hints = {}                      # quest id -> dialogue records that point at it ("until_taken")
        self.job_details = {}                # quest variable -> authored information for the Jobs page
        self.dialogue_explanations = []
        self.tokens = tokens if tokens is not None else {r["name"] for r in db.recs.values() if r["type"] == 84}
        self._pkg_cache = None
        self._our_states = {}          # our world states by id
        self._dead = None              # character -> the state that says they're dead, whoever did it
        self.stats = {"dialogues": 0, "lines": 0, "variants": 0, "states": 0, "attached": 0, "outlaws": 0, "contracts": 0, "clones": 0, "changes": 0}

    # ---- name lookups ----------------------------------------------------------------------------
    def look(self, kind, name, ctx):
        if (kind, name) in self.created:
            return self.created[(kind, name)]
        found = self.db.find(kind, name)
        if not found:
            self.errors.append(f"{ctx}: no {kind} named '{name}'")
            return None
        if len(found) > 1:
            self.warnings.append(f"{ctx}: {kind} '{name}' matches {len(found)} records, using {found[-1]['sid']}")
        return found[-1]["sid"]

    def looks(self, kind, names, ctx):
        return [s for s in (self.look(kind, n, ctx) for n in names or []) if s]

    # ---- world states ----------------------------------------------------------------------------
    def make_state(self, spec):
        name = spec["name"]
        if name in self.states:
            return self.states[name]
        existing = self.db.find("world_state", name)
        if existing and not spec.get("force_new"):
            self.states[name] = existing[-1]["sid"]
            return self.states[name]
        char = self.look("character", spec["npc"], f"state '{name}'")
        if not char:
            return None
        is_ = STATE_IS[spec.get("is", "dead")]
        sid = self.b.sid()
        r = B._rec(110, sid, name)
        r["bool"] = {"player involvement": 1 if spec.get("player", True) else 0}
        r["str"] = {"notes": spec.get("notes", "")}
        r["ref"]["NPC is"] = [(char, is_, 0, 0)]
        self.b.add(r)
        self._our_states[sid] = r
        self.states[name] = sid
        self.stats["states"] += 1
        return sid

    def state_sid(self, name, ctx):
        if name in self.states:
            return self.states[name]
        found = self.db.find("world_state", name)
        if found:
            self.states[name] = found[-1]["sid"]
            return self.states[name]
        self.errors.append(f"{ctx}: unknown world state '{name}' (define it in world_states or use a game one)")
        return None

    def killed_npc(self, sid):
        """The one character a "killed by player" state is about, or None for any other state."""
        state = (self._our_states.get(sid) or self.db.recs.get(sid)) if sid else None
        who = state["ref"].get("NPC is", ()) if state else ()
        if len(who) != 1 or who[0][1] != STATE_IS["dead"] or not state["bool"].get("player involvement"):
            return None
        return who[0][0]

    # Leaders our people name in passing, by the words they use, for a dialogue's "while_leads" key.
    LEADERS = {"Dust King": r"Dust King", "Big Grim": r"\bGrim\b", "Emperor Tengu": r"\bTengu\b|Emperor", "Holy Lord Phoenix": r"Phoenix|sixty-second",
               "Esata the Stone Golem": r"Esata|Stone Golem|(?<!Crab )\bQueen\b", "Tinfist": r"Tinfist", "Bugmaster": r"Bugmaster", "Boss Simion": r"Simion",
               "Valamon": r"Valamon", "Flying Bull": r"Flying Bull", "High Inquisitor Seta": r"\bSeta\b", "High Inquisitor Valtena": r"Valtena",
               "Bayan": r"Bayan", "Big Fang": r"Big Fang", "Big Al": r"Big Al\b", "Big Gray": r"Big Gray", "Savant": r"Savant|[Ee]ighty thousand",
               "Meat Lord": r"Meat Lord", "Cannibal Grand Wizard": r"Gran' Wizard", "Finch": r"Finch",
               "Moll": r"\bMoll\b", "Mukai The Mountain": r"Mukai", "Longen": r"Longen", "Lord Inaba": r"Inaba"}

    def leads_state(self, character, ctx):
        """The state "this leader is alive and free", the game's own where it has one."""
        who = self.look("character", character, ctx)
        for r in self.db.recs.values():
            npc = r["ref"].get("NPC is", ())
            if len(npc) == 1 and npc[0][0] == who and npc[0][1] == STATE_IS["alive"] and not r["bool"].get("player involvement") \
                    and not (set(r["ref"]) - {"NPC is"}):
                return r["name"]
        name = f"{character} is alive"
        self.make_state({"name": name, "npc": character, "is": "alive", "player": False})
        return name

    def while_leads(self, d, ctx):
        """Lines that name a leader as if they still rule are only for while they do (SWEEP.md F36). Each such line is made twice: every variant
        while the leader is alive and free, and the ones that don't name them at any time. A world state scores +2, taken off again here: a line
        that scored above the others in its dialogue would be the only one ever said."""
        leaders = d["while_leads"] if isinstance(d["while_leads"], list) else [d["while_leads"]]
        lines, found = [], set()
        for ln in d["lines"]:
            say = ln.get("say") if isinstance(ln.get("say"), list) else [ln.get("say") or ""]
            named = [who for who in leaders if any(re.search(self.LEADERS[who], t) for t in say)]
            if not named:
                lines.append(ln)
                continue
            found |= set(named)
            rest = [t for t in say if not any(re.search(self.LEADERS[who], t) for who in named)]
            lines.append(dict(ln, states=list(ln.get("states") or []) + [[self.leads_state(who, ctx), True] for who in named],
                              _bonus=ln.get("_bonus", 0) - 2 * len(named)))
            if rest:
                lines.append(dict(ln, say=rest))
        for who in leaders:
            if who not in found:
                self.errors.append(f"{ctx}: while_leads, but no line names {who}")
        return dict(d, lines=lines)

    # Names for the regions a {"been_in": ...} condition asks about: talk that knows where the squad has been (Been.cs).
    THE_NORTH = ["Cannibal Plains", "Darkfinger", "Northern Coast", "Hidden Forest", "Fog Islands", "Obedience"]
    REGIONS = {"the north": THE_NORTH, "bad country": THE_NORTH + ["Skinner's Roam", "Sonorous Dark", "The Pits", "The Shrieking Forest", "Ashlands",
                                                                   "Berserker Country", "Arach"]}

    # Talk that says or shows it only just happened. A world state stays true for the rest of the save, so without a limit people were
    # still "drinking tonight" to a death on day 20 when it was day 200 (SWEEP.md F28).
    JUST_NOW = re.compile(r"\b(tonight|today|last night|yesterday|this morning|this week)\b|^You have him\b|We have the worst man", re.I)
    JUST_NOW_DAYS = 5

    def just_now(self, d):
        """The same split for lines about a killing or a capture that say "tonight": those are only for the first days."""
        news = next((s for s, true in d.get("states") or [] if true and re.search(r"\b(killed|imprisoned|dead)\b", s, re.I)), None)
        if not news:
            return d
        lines = []
        for ln in d["lines"]:
            say = ln.get("say") if isinstance(ln.get("say"), list) else [ln.get("say") or ""]
            rest = [t for t in say if not self.JUST_NOW.search(t)]
            if len(rest) == len(say):
                lines.append(ln)
                continue
            lines.append(dict(ln, _just_now=news, _bonus=ln.get("_bonus", 0) - 1))
            if rest:
                lines.append(dict(ln, say=rest))
            self.stats["just_now"] = self.stats.get("just_now", 0) + 1
        return dict(d, lines=lines)

    def dead_state(self, killed):
        """The state "this person is dead, whoever did it" for a "killed by player" state, made when neither the game nor we have one; None for
        any other kind of state. Meitou's "killed by player" stays false when someone else did it, so a job that asked for only that went on
        being offered on the dead (SWEEP.md F1)."""
        npc = self.killed_npc(killed)
        who = (self.db.recs.get(npc) or next((r for r in self.b.records if r["sid"] == npc), None)) if npc else None
        if not who or not who["bool"].get("unique"):           # Meitou keeps no states for the many: every fog nest has a Fog Prince
            return None
        if self._dead is None:
            self._dead = {}
            for r in [*self.db.recs.values(), *self._our_states.values()]:
                who = r["ref"].get("NPC is", ()) if r["type"] == 110 else ()
                if len(who) == 1 and who[0][1] == STATE_IS["dead"] and not r["bool"].get("player involvement") \
                        and not (set(r["ref"]) - {"NPC is"}):
                    self._dead.setdefault(who[0][0], r["sid"])
        if npc not in self._dead:
            name = (self._our_states.get(killed) or self.db.recs[killed])["name"].removesuffix(" killed by player") + " is dead"
            sid = self.b.sid()
            r = B._rec(110, sid, name)
            r["bool"] = {"player involvement": 0}
            r["str"] = {"notes": ""}
            r["ref"]["NPC is"] = [(npc, STATE_IS["dead"], 0, 0)]
            self.b.add(r)
            self._our_states[sid] = r
            self.states[name] = self._dead[npc] = sid
            self.stats["states"] += 1
        return self._dead[npc]

    # ---- packages --------------------------------------------------------------------------------
    def _packages(self):
        if self._pkg_cache is None:
            by_fac, bars, every = {}, set(), set()
            for r in self.db.recs.values():
                if r["type"] == 52:
                    facs = [e[0] for e in r["ref"].get("faction", [])]
                    pk = [e[0] for k in ("dialog leader", "dialog squad") for e in r["ref"].get(k, [])]
                    for f in facs:
                        by_fac.setdefault(f, set()).update(pk)
                    every.update(pk)
            for r in self.db.recs.values():
                if r["type"] == 10:
                    for e in r["ref"].get("dialog default", []):
                        by_fac.setdefault(r["sid"], set()).add(e[0])
                        every.add(e[0])
            # A faction whose squads carry no dialogue packages (and that has no faction default) speaks through its characters' own
            # `dialogue package` lists, often the shared civilian ones (the Nomads, Machinists, Kral's Chosen...). Lines written for such a
            # faction attach there too; their "my faction" check keeps everyone else who shares those packages from saying them.
            chars = {r["sid"]: r for r in self.db.recs.values() if r["type"] == 1}
            self.voice_fallback = {}
            for r in self.db.recs.values():
                if r["type"] != 52:
                    continue
                for f in [e[0] for e in r["ref"].get("faction", [])]:
                    if by_fac.get(f):
                        continue
                    for key in ("leader", "squad", "squad2"):
                        for e in r["ref"].get(key, []):
                            pk = [x[0] for x in chars.get(e[0], {"ref": {}})["ref"].get("dialogue package", [])]
                            self.voice_fallback.setdefault(f, set()).update(pk)
            for f, pk in self.voice_fallback.items():
                if not by_fac.get(f):
                    by_fac[f] = set(pk)
            squads = {r["sid"]: r for r in self.db.recs.values() if r["type"] == 52}
            for r in self.db.recs.values():
                if r["type"] == 13:
                    for e in r["ref"].get("bar squads", []):
                        sq = squads.get(e[0])
                        if sq:
                            for k in ("dialog leader", "dialog squad"):
                                bars.update(x[0] for x in sq["ref"].get(k, []))
            self._pkg_cache = (by_fac, bars, every)
        return self._pkg_cache

    def leader_packages(self, char_sid):
        """The `dialog leader` packages of every squad template (game data or made by this build) whose leader is this character."""
        if not hasattr(self, "_leads"):
            self._leads = {}
            for r in self.db.recs.values():
                if r["type"] == 52:
                    for e in r["ref"].get("leader", []):
                        self._leads.setdefault(e[0], set()).update(x[0] for x in r["ref"].get("dialog leader", []))
        found = set(self._leads.get(char_sid, set()))
        for b in getattr(self, "all_builders", [self.b]):
            for r in b.records:
                if r["type"] == 52 and any(e[0] == char_sid for e in r["ref"].get("leader", [])):
                    found.update(x[0] for x in r["ref"].get("dialog leader", []))
        return sorted(found)

    def packages_for(self, spec, faction_sids, ctx):
        by_fac, bars, every = self._packages()
        out = set()
        for f in faction_sids:
            out |= by_fac.get(f, set())
        for cname in spec.get("characters", []):
            cands = list(self.db.find("character", cname))
            made = self.created.get(("character", cname))
            if made:
                cands += [r for r in self.b.records if r["sid"] == made]
            for c in cands:
                # A squad leader speaks from its squad's `dialog leader` package first and uses its own `dialogue package` only when the
                # squad has none (Meitou docs/game/dialogue.md, from the exe), so lines for a named leader go to both; the dialogue's
                # "is character" condition keeps other speakers of those packages out.
                pk = [e[0] for e in c["ref"].get("dialogue package", [])] + self.leader_packages(c["sid"])
                if pk:
                    out.update(pk)
                else:
                    self.warnings.append(f"{ctx}: character '{cname}' has no dialogue package of its own and leads no squad with one")
        for p in spec.get("packages", []):
            if p == "player:all":
                out |= self.player_packages()
            elif p == "bar:all":
                out |= bars
            elif p == "all":
                # Peoples speak too differently for one line to fit them all: "all" only reaches the packages of someone named.
                if not any(spec.get(k) for k in ("factions", "races", "characters")):
                    self.errors.append(f"{ctx}: a line for everybody; name the factions, races or characters who say it")
                out |= every
            else:
                made = self.created.get(("package", p))
                if made:
                    self.b.known_names[made] = p
                found = [{"sid": made}] if made else self.db.find("package", p)
                if found:
                    out.update(x["sid"] for x in found)
                else:
                    self.errors.append(f"{ctx}: no dialogue package named '{p}'")
        out = {p for p in out if self.db.get(p) or p in self.b.known_names}
        if not spec.get("lines") or not all(wordless(t) for line in spec["lines"] for t in said(line)):
            out = {p for p in out if (self.db.get(p) or {}).get("name") not in WORDLESS_PACKAGES}
        out = {self.live_package(p) for p in out}
        if spec.get("event") == "EV_BAR_TALK" and spec.get("bar_only", True) and faction_sids:
            narrowed = out & bars
            if narrowed:
                out = narrowed
        if not out:
            self.errors.append(f"{ctx}: no dialogue packages found to attach to (factions {spec.get('factions')})")
        return sorted(out)

    def law_package(self, faction):
        """Our package for the faction's law who speak from their own "dialogue package" (CONTRACT_LAW_CHARACTERS), made once and added
        beside their packages; None when the faction has none listed."""
        names = CONTRACT_LAW_CHARACTERS.get(faction)
        if not names:
            return None
        made = getattr(self, "_law", None) or {}
        self._law = made
        if faction in made:
            return made[faction]
        cur = self.b
        self.b = getattr(self, "base_builder", None) or cur
        try:
            pkg = B._rec(73, self.b.sid(), f"LW law: {faction}")
            self.b.add(pkg)
            self.b.known_names[pkg["sid"]] = pkg["name"]
            users = [r for r in self.db.recs.values() if r["type"] == 1 and r["name"] in names]
            for r in users:
                self.b.add_ref_change(r, "dialogue package", [(pkg["sid"], 0, 0, 0)])
            if len({r["name"] for r in users}) != len(names):
                self.warnings.append(f"law package for {faction}: found {sorted({r['name'] for r in users})} of {list(names)}")
            made[faction] = pkg["sid"]
            return pkg["sid"]
        finally:
            self.b = cur

    # ---- packages the game never reads -------------------------------------------------------------
    # Both Kenshi (FUN_14067e220, Verified in Meitou's decompile notes) and Meitou skip a DIALOGUE_PACKAGE whose name contains "Unfinished",
    # and do not follow its parents either. A squad whose `dialog leader` is "Cannibals --Unfinished" says nothing at all. Anything we attach
    # to such a package is dead. Instead we make one live package of ours per unfinished one, add it next to the unfinished one on every squad
    # template and character that lists it (so the game finds a readable package), and attach there.
    def live_package(self, sid):
        rec = self.db.get(sid)
        name = (rec or {}).get("name", "")
        if "Unfinished" not in name:
            return sid
        if not hasattr(self, "_live"):
            self._live = {}
        if sid in self._live:
            return self._live[sid]
        cur = self.b
        self.b = getattr(self, "base_builder", None) or cur
        try:
            clean = name.replace("--Unfinished---", "").replace("--Unfinished--", "").replace("--Unfinished", "").replace("--DISCARD--", "").strip(" -")
            live = B._rec(73, self.b.sid(), f"LW live: {clean}")
            self.b.add(live)
            self.b.known_names[live["sid"]] = live["name"]
            users = 0
            for r in self.db.recs.values():
                if r["type"] == 52:
                    for key in ("dialog leader", "dialog squad"):
                        if any(e[0] == sid for e in r["ref"].get(key, [])):
                            self.b.add_ref_change(r, key, [(live["sid"], 0, 0, 0)])
                            users += 1
                elif r["type"] == 1 and any(e[0] == sid for e in r["ref"].get("dialogue package", [])):
                    self.b.add_ref_change(r, "dialogue package", [(live["sid"], 0, 0, 0)])
                    users += 1
            self._live[sid] = live["sid"]
            self.stats["live_packages"] = self.stats.get("live_packages", 0) + 1
            self.warnings.append(f"package '{name}' is never read by the game (Unfinished): our dialogues go to '{live['name']}', added beside it on {users} squads/characters")
            return live["sid"]
        finally:
            self.b = cur

    def player_packages(self):
        """Every package a player character can have: CHARACTER `dialogue package player` values named for players, the player faction's
        `dialog default`, and the engine's fallback 5369-gamedata.base ("player character default")."""
        if getattr(self, "_player_pk", None) is None:
            found = set()
            for r in self.db.recs.values():
                if r["type"] == 1:
                    for e in r["ref"].get("dialogue package player", []):
                        p = self.db.get(e[0])
                        if p and re.match(r"(?i)player |player character default|beep \(player\)", p.get("name", "")):
                            found.add(e[0])
            for f in self.db.find("faction", "Nameless"):
                found |= {e[0] for e in f["ref"].get("dialog default", [])}
            if self.db.get("5369-gamedata.base"):
                found.add("5369-gamedata.base")
            self._player_pk = found
        return set(self._player_pk)

    # Shop and bar staff must keep their own talk menu (trade). An always-eligible talk dialogue of ours would replace it, so offers and
    # extra talk menus are never attached to packages that look like traders (found in play: the barman and the trade-goods vendor
    # could no longer be traded with once offers became deterministic).
    TRADE_PKG = re.compile(r"shop|barman|bartender|bar ?keep|trader|vendor|merchant|doctor|medic|smith|clerk|store|stall|caravan|cook|brewer|bench|dealer|market", re.I)

    def not_trade(self, pkgs):
        """Drop trade packages. If that would leave nothing (the giver is only ever a shopkeeper or bar staff, as for the Traders
        Guild contracts), keep them all rather than orphan the dialogue, and count it."""
        keep = []
        for p in pkgs:
            rec = self.db.get(p) if hasattr(self.db, "get") else None
            name = (rec or {}).get("name") or self.b.known_names.get(p, "")
            if self.TRADE_PKG.search(str(name)):
                self.trade_skipped = getattr(self, "trade_skipped", 0) + 1
            else:
                keep.append(p)
        if not keep and pkgs:
            self.trade_fallback = getattr(self, "trade_fallback", 0) + 1
            return list(pkgs)
        return keep

    # ---- conditions --------------------------------------------------------------------------------
    def condition(self, c, ctx):
        cond = c["cond"]
        if cond not in B.DC:
            self.errors.append(f"{ctx}: unknown condition {cond}")
            return None
        who = WHO.get(str(c.get("who", "me")), c.get("who", 0))
        if cond in ("DC_RELATIONS", "DC_IS_ALLY", "DC_IS_ENEMY") and who == 0:
            # Meitou compares the speaker's faction with itself: always 100 (roadmap 1.41)
            self.errors.append(f"{ctx}: {cond} must ask about the target (\"who\": \"target\"), not the speaker")
            return None
        cmp_ = CMP.get(c.get("cmp", "=="), None)
        if cmp_ is None:
            self.errors.append(f"{ctx}: bad comparison {c.get('cmp')}")
            return None
        value = c.get("value", 1)
        value = 1 if value is True else (0 if value is False else value)
        sid = self.b.condition(cond, who=who, compare=cmp_, tag=c.get("tag", -1), stringvar=c.get("var", ""))
        return (sid, int(value))

    # ---- reference conditions shared by dialogues and lines -----------------------------------------
    REF_FIELDS = (("my faction", "factions", "faction"), ("target faction", "target_factions", "faction"),
                  ("in town of", "in_town_of", "faction"), ("my race", "races", "race"),
                  ("target race", "target_races", "race"), ("no target race", "no_target_races", "race"),
                  ("is character", "characters", "character"), ("has package", "has_package", "package"),
                  ("target has item", "target_has_item", "item"), ("target has item type", "target_has_item_type", "item"))

    VAR_CMP = {"==": "variable equals", "=": "variable equals", "<": "variable less than", ">": "variable greater than"}

    def var_sid(self, name, ctx):
        sid = self.created.get(("variable", name))
        if not sid:
            self.errors.append(f"{ctx}: unknown variable '{name}' (declare it in the pack's \"variables\")")
        return sid

    # The game takes a race limit as its whole RACE_GROUP (Meitou DialogueDatabase.RaceMatches, as the original): "Hive Prince" lets every drone
    # through and "Greenlander" a Scorchlander. Where the difference matters, the helper checks the race itself (RaceKindRules.cs).
    RACE_KINDS = (("greenlander", ("Greenlander",), ("Scorchlander",)), ("scorchlander", ("Scorchlander",), ("Greenlander",)),
                  ("prince", ("Hive Prince", "Hive Prince South Hive"),
                   ("Hive Worker Drone", "Hive Soldier Drone", "Hive Worker Drone South Hive", "Hive Soldier Drone South Hive")),
                  ("drone", ("Hive Worker Drone", "Hive Soldier Drone", "Hive Worker Drone South Hive", "Hive Soldier Drone South Hive"),
                   ("Hive Prince", "Hive Prince South Hive")))

    def race_kinds(self, spec, ctx):
        """The exact race checks a dialogue's race limits need: [{"race_kind": name, "who": "me"|"target"}]."""
        out = []
        for field, who in (("races", "me"), ("target_races", "target")):
            listed = set(spec.get(field) or [])
            if not listed:
                continue
            for name, only, others in self.RACE_KINDS:
                if listed & set(only) and not listed & set(others):
                    if listed - set(only):
                        self.errors.append(f"{ctx}: {field} mixes only some of a race group ({name}) with other races: the game lets the whole group through")
                    out.append({"race_kind": name, "who": who})
        return out

    def refs_from(self, spec, ctx, exact=False):
        refs = {}
        if not exact and self.race_kinds(spec, ctx):
            self.errors.append(f"{ctx}: a race limit on part of a race group works on a dialogue only: the game lets the whole group through")
        for name, op, value in spec.get("vars", []):          # conditions on persistent variables
            sid = self.var_sid(name, ctx)
            key = self.VAR_CMP.get(op)
            if sid and key:
                refs.setdefault(key, []).append((sid, int(value)))
            elif not key:
                self.errors.append(f"{ctx}: bad variable comparison '{op}'")
        for name, count in spec.get("take_items", []):        # FCSE: the speaker takes items from the player
            sid = self.look("item", name, ctx)
            if sid:
                refs.setdefault("take item", []).append((sid, int(count)))
        for name, count in spec.get("give_items", []):        # vanilla line reference 'give item': the speaker hands the player items
            sid = self.look("item", name, ctx)
            if sid:
                refs.setdefault("give item", []).append((sid, int(count)))
        for key, field in (("add to variable", "var_add"), ("set variable", "var_set")):
            for name, value in spec.get(field, []):             # effects (lines only)
                sid = self.var_sid(name, ctx)
                if sid:
                    refs.setdefault(key, []).append((sid, int(value)))
        for key, field, kind in self.REF_FIELDS:
            sids = self.looks(kind, spec.get(field), ctx)
            if sids:
                refs[key] = [(s, 1) for s in sids]
        states = []
        for name, want in spec.get("states", []):
            sid = self.state_sid(name, ctx)
            if sid:
                states.append((sid, 1 if want else 0))
        if states:
            refs["world state"] = states
        return refs

    def turned_down(self, kind, need, texts, conditions, despised):
        """The lines that turn somebody down for paid work, shared by every offer: each wording rests six hours whoever said it, so the next giver asked
        finds other words (bench, 2026-12-30: three givers in a row with the same one). With all of them resting, the giver talks of something else."""
        made = self.__dict__.setdefault("turned_down_lines", {})
        if (kind, need) not in made:
            made[kind, need] = [self.b.line([text], conditions=conditions, repetition=2) for text in texts]
            self.stats["lines"] += len(texts)
            if getattr(self, "target", "kenshi") == "meitou":
                marks = self.__dict__.setdefault("lw_marks", [])
                marks += [(sid, "despised", 1, 0, despised) for sid in made[kind, need]]        # somebody they'd never hire isn't told to work up to it
        return [(sid, 0) for sid in made[kind, need]]

    # ---- lines -------------------------------------------------------------------------------------
    def check_text(self, t, ctx):
        for tok in TOKEN.findall(t):
            if tok not in self.tokens and tok not in ("HIM", "HE", "YOURNAME", "PLAYERNAME", "MEUS", "MYNAME", "TARGETFACTION", "PLAYERFACTION", "COST"):
                self.warnings.append(f"{ctx}: unknown word-swap token /{tok}/ in '{t[:40]}'")
        if len(t) > 200:
            self.warnings.append(f"{ctx}: long line ({len(t)} chars): '{t[:40]}...'")
        if '"' in t:
            self.warnings.append(f"{ctx}: quotation marks in '{t[:40]}' (the game adds its own)")

    def build_line(self, ln, ctx):
        say = [""] if ln.get("silent") else (ln["say"] if isinstance(ln["say"], list) else [ln["say"]])
        if not 1 <= len(say) <= 8:
            self.errors.append(f"{ctx}: a line needs 1 to 8 variants, has {len(say)}")
            say = say[:8] or [""]
        for t in say:
            self.check_text(t, ctx)
        children = [(self.build_line(c, ctx), c.get("pct", 100)) for c in ln.get("then", [])]   # follow-ups default to always
        conds = [x for x in (self.condition(c, ctx) for c in ln.get("if", [])) if x]
        effects = []
        for e in ln.get("effects", []):
            if e[0] not in B.DA:
                self.errors.append(f"{ctx}: unknown action {e[0]}")
            else:
                effects.append((e[0], e[1] if len(e) > 1 else 0))
        refs = self.refs_from(ln, ctx)
        if ln.get("lua"):               # run these Lua scripts (declared in the pack's "lua_scripts") when the line is spoken
            sids = [self.created.get(("lua", n)) for n in ln["lua"]]
            for n, sid in zip(ln["lua"], sids):
                if not sid:
                    self.errors.append(f"{ctx}: unknown lua script '{n}' (declare it in \"lua_scripts\")")
            refs["run lua script"] = [(x, 0) for x in sids if x]
        for key, names, kind in (("change relations", ln.get("relations"), "faction"),):
            if names:
                refs[key] = [(self.look(kind, n, ctx), v) for n, v in names.items() if self.look(kind, n, ctx)]
        self.stats["lines"] += 1
        self.stats["variants"] += len(say)
        lsid = self.b.line(say, speaker=ln.get("speaker", "T_ME"), effects=effects, conditions=conds,
                           children=children, chance=ln.get("chance", 100.0), refs=refs or None,
                           repetition=ln.get("repeat", 0))
        if ln.get("_just_now"):
            if not hasattr(self, "recent_marks"):
                self.recent_marks = []
            self.recent_marks.append((self.b.records[-1]["sid"], self.state_sid(ln["_just_now"], ctx), ln["_just_now"], 1, self.JUST_NOW_DAYS))
        if ln.get("_bonus"):
            self.b.records[-1]["int"]["score bonus"] = self.b.records[-1]["int"].get("score bonus", 0) + ln["_bonus"]
        if explanation := ln.get("explain"):
            for line in (explanation["question"], explanation["answer"]):
                self.check_text(line, ctx)
            self.dialogue_explanations.append((self.b, self.b.records[-1], children, explanation))
        # "lw_do": helper effects (Meitou only; meitou_target turns them into effect codes):
        # {"mark": title, "kind": "bump"|"gift"} this speaker's faction has now done that for this title (once per title per faction);
        # {"gift": item name} give one of that item to the line's target
        for e in ln.get("lw_do", []):
            if not hasattr(self, "lw_effects"):
                self.lw_effects = []
            if "mark" in e:
                if e["mark"] not in {t["id"] for t in getattr(self, "titles", [])}:
                    self.errors.append(f"{ctx}: unknown title '{e['mark']}'")
                    continue
                self.lw_effects.append((lsid, f"tempermark:{e['mark']}:{e.get('kind', 'bump')}", 1))
            elif "tip" in e:                     # the listener's people have been given a tip
                self.lw_effects.append((lsid, "tip", 1))
            elif "mourned" in e:                 # the speaker has mourned the listener's body: enough for a day (Mourning.cs)
                self.lw_effects.append((lsid, "mourned", 1))
            elif "favour" in e:                  # {"favour": n}: the speaker's faction thinks better of the squad by n (capped: contract favours)
                self.lw_effects.append((lsid, "favour", int(e["favour"])))
            elif "deed" in e:                    # {"deed": state, "relations": n}: once per faction and deed, however often it's remarked on
                if self.state_sid(e["deed"], ctx):
                    self.lw_effects.append((lsid, f"deed:{e['deed']}", int(e["relations"])))
            elif "truce" in e:                   # {"truce": hours}: the speaker's band leaves the squad alone that long at most (Truces.cs);
                self.lw_effects.append((lsid, "truce", int(e["truce"])))     # the engine's own DA_FLAG_TEMP_ALLY never wears off for the squad
            elif "alms" in e:                    # {"alms": cats}: the squad gave that many cats away (alms and offerings; squad titles count it)
                self.lw_effects.append((lsid, "alms", int(e["alms"])))
            elif "gift" in e:
                item = self.gift_sid(e["gift"], ctx)
                if item:
                    self.lw_effects.append((lsid, f"gift:{item}", int(e.get("count", 1))))
        # #3031: as for a root (build_dialogue), a line about someone carried is about a captive, never a downed squadmate
        if getattr(self, "target", "kenshi") == "meitou":
            for c in ln.get("if", []):
                if c.get("cond") == "DC_CARRYING_SOMEONE_TO_ENSLAVE" and c.get("value", 1) == 1:
                    if not hasattr(self, "lw_marks"):
                        self.lw_marks = []
                    self.lw_marks.append((lsid, "carryingstranger", 0 if c.get("who", "me") == "me" else 1, 0, 1))
                    self.stats["carrying_stranger"] = self.stats.get("carrying_stranger", 0) + 1
        return lsid

    def add_dialogue_explanations(self):
        # Append the new lines after all packs so existing record IDs stay stable.
        for mod, menu, choices, explanation in self.dialogue_explanations:
            answer = mod.line(explanation["answer"], children=choices)
            question = mod.line(explanation["question"], speaker="T_TARGET_IF_PLAYER", children=[(answer, 100)])
            menu["ref"]["lines"].append((question, 0, 0, 0))
        self.dialogue_explanations.clear()

    def gift_sid(self, name, ctx):
        """An item a line can give: food (ITEM) or a drink or trade good (type 62), by name."""
        if ("item", name) in self.created:            # an item a pack made (trophies.json charms)
            return self.created[("item", name)]
        found = [r for r in self.db.recs.values() if r["name"] == name and r["type"] in (4, 62)]
        if not found:
            self.errors.append(f"{ctx}: no food or trade item named '{name}'")
            return None
        return found[-1]["sid"]

    # ---- dialogues ---------------------------------------------------------------------------------
    CRIER_OPENERS = ["Hear the news! Hear it!", "News from the roads, for any with ears!", "Listen! Word has come.",
                     "Gather round. Here's what's being said.", "Hear this, travellers!", "News! Fresh news!"]

    # Towns whose own faction has no news lines of its own: their criers pass on what their neighbours hear. The Hub belongs to the Holy
    # Nation Outlaws (its people talk like the drifters around it), and the United Cities' prosperous towns (Heft, Heng, Bark...) to the
    # Empire Peasants. Without these their criers had nothing to say (seen in play: the Hub's crier was silent).
    CRIER_ALIASES = {"United Cities": ["Empire Peasants"], "Drifters": ["Holy Nation Outlaws"]}

    NATION_HEADS = ("Holy Lord Phoenix", "Emperor Tengu", "Esata the Stone Golem")
    _anchors = None

    def boss_anchor(self, dialogue_id):
        """The home town of the Atlas person a dialogue is about (by its id prefix), or None."""
        if Compiler._anchors is None:
            try:
                a = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "content", "_atlas.json"), encoding="utf-8"))
            except OSError:
                a = {"people": {}, "places": {}}
            places, rows = a.get("places", {}), []
            for name, x in a.get("people", {}).items():
                if name in self.NATION_HEADS or not x.get("rumours"):
                    continue
                town = x.get("place")
                if not town:
                    r = (x.get("region") or "").lower()
                    town = next((n for n, pl in places.items() if r and pl.get("region", "").lower() in r and pl.get("region")), None)
                if town:
                    rows += [(pre, town) for pre in x["rumours"]]
            Compiler._anchors = sorted(rows, key=lambda t: -len(t[0]))
        return next((t for pre, t in Compiler._anchors if dialogue_id.startswith(pre)), None)

    @staticmethod
    def crier_news(dialogue_id):
        """Whether a townsfolk news line is worth a crier calling it out (the speakers already are the factions it concerns):
        fresh rumours of what happened (rm_*_fresh), wars and marches (wn_*), an outlaw raiding or gathering men (on_*_1/_3_sight),
        a harassment raid out or beaten (on_*_out/_caught_sight). Not: older rumours, outlaws lying low or licking wounds, where a camp
        is, the squad's own fights or titles (nt_*): those stay gossip."""
        i = dialogue_id
        return (i.startswith("rm_") and i.endswith("_fresh")) or i.startswith("wn_") or (
            i.startswith("on_") and i.endswith(("_1_sight", "_3_sight", "_out_sight", "_caught_sight")))

    # Meitou raises "I see an enemy" (66) only for a faction at -30 or worse with the squad, "I see an ally" (67) from 50 up, and "I see a
    # neutral squad" (3) for everyone between. Robbers start at 0 or -10 and attack through their own talk on event 3, so what they say on
    # sight goes there too (SWEEP.md F12). STRANGERS_ATTACK lines start the attack themselves, as vanilla's own shouts do: without that they
    # would hold it up. They keep vanilla's restraint (not in town, not hurt, not outnumbered, never at someone jailed or already down).
    ROBBERS = {"Skin Bandits", "Dust Bandits", "Starving Bandits", "Band of Bones", "Red Sabres", "Reavers", "Sand ninjas", "Black Dragon Ninjas",
               "Black Desert Ninjas", "Swamp Ninjas", "Skeleton Bandits", "Shrieking Bandits", "Crab Raiders"}
    STRANGERS_ATTACK = re.compile(
        r"^(sb_v_enemy_(measure|polite|craft|patience|vanity|voice|name|stitch|tanning|sizing|shek|hiver|skeleton|greenlander|scorchlander|fogman|strangers)"
        r"|hz_skin_see_enemy|hz_sv_dead_see_enemy|sb_sav_(jailed|dead)_enemy|b[a-d]_\w+_face(_\w+)?|fv_(bones|crabs|skelbandits)_enemy"
        r"|fd_bdn_enemy_(gen|skel|shek|hive)|fd_sb_enemy_a|gb_toll_reaver_en\d|gm_\w+_(bitter|smug))$")
    # An outlaw's men and the outlaws themselves come for the squad by other means; a beaten band's line calls the fight off by itself.
    STRANGERS_SAY = re.compile(r"^(on_\w+_reprisal|ol_\w+_taunt|gm_\w+_wary)$")
    # Whether these five are meant to be enemies at all is an open question (SWEEP.md question 4): they offer to work for the squad.
    FOR_HIRE = {"Ferrant Dray", "Cuddy Pell", "Elric Vosk", "Slate Fennick", "Isolde Marr"}
    # Wanted raiders copied from peaceful patrols, and whoever takes over from them: their taunt is where the fight with the squad starts. The job
    # "attack enemies and neutrals" would have set them on every caravan and farmer they met, too (the user, 2026-12-23: only the squad).
    HUNT_THE_SQUAD = {"Hask Morrow", "Tobin Ashe", "Ilsa Hearthmourn", "Brother Caddoc", "Hodd Crake", "Wenna Crake", "Pyke Ludlow", "Esme Ludlow",
                      "Aldric Roane", "Brother Hale"}
    ATTACK_GUARDS = [("me", c) for c in ("DC_IS_SLAVE", "DC_IS_IMPRISONED", "DC_IN_COMBAT", "DC_IS_OUTNUMBERED", "DC_BROKEN_LEG", "DC_BROKEN_ARM",
                                         "DC_IN_A_NON_PLAYER_TOWN")] + [("target", c) for c in ("DC_IS_IMPRISONED", "DC_SQUAD_IS_DOWN", "DC_I_LOVE_THIS_GUY")]

    def for_strangers(self, d):
        """The copy of an "I see an enemy" dialogue for the neutral people who say it just as well, or None."""
        i = str(d.get("id", ""))
        if getattr(self, "target", "kenshi") != "meitou" or d.get("event") != "EV_I_SEE_ENEMY_PLAYER":
            return None
        hunts = i.startswith("ol_") and i.endswith("_taunt") and set(d.get("characters") or []) <= self.HUNT_THE_SQUAD
        attack, says = hunts or self.STRANGERS_ATTACK.match(i), self.STRANGERS_SAY.match(i)
        if not attack and not says or set(d.get("characters") or []) & self.FOR_HIRE:
            return None
        facs = list(d.get("factions") or [])
        if not i.startswith(("on_", "ol_")):
            facs = [f for f in facs if f in self.ROBBERS]
            if not facs:
                return None
        have = {(c.get("cond"), c.get("who")) for c in d.get("if") or []}
        conds = list(d.get("if") or [])
        if not d.get("player_only"):
            conds.append({"cond": "DC_IS_PLAYER", "who": "target", "value": 1})
        copy = dict(d, id=f"{i}_stranger", event="EV_I_SEE_NEUTRAL_SQUAD", one_at_a_time=True)
        if facs:
            copy["factions"] = facs
        if attack:
            conds += [{"cond": c, "who": who, "value": 0} for who, c in self.ATTACK_GUARDS if (c, who) not in have]
            copy["lines"] = [dict(ln, effects=list(ln.get("effects") or []) + [["DA_ATTACK_CHASE_FOREVER", 0]]) for ln in d["lines"]]
            # The game's "outnumbered" counts enemies it can see, and someone it's still neutral to is none: three men took on twenty.
            if hunts:
                copy["lw_if"] = list(d.get("lw_if") or []) + [{"outnumbered": 0}]
            copy["chance"] = 100 if hunts else min(d.get("chance", 100), 40)
        elif i.startswith("gm_"):
            copy["score"] = 20                       # over vanilla's own attack: the point is that this band lets the squad pass
        copy["if"] = conds
        return copy

    # What a stranger remarks on, a friend does too: titles, gifts, news, gear, what someone carries (SWEEP.md F41). Left out: the wary,
    # the cold, tolls, and whatever is only said below a relation of 50.
    ALLIES_TOO = re.compile(
        r"^(rm_\w+|wn_\w+|on_\w+|nt_(liked|town|legend|drifters)_\w+|nt_tm_\w+_admire|tm_\w+_(admire_once|gift)|ci_\w+|gq_\w+|gl_\w+|mm_\w+"
        r"|rv_\d_(sight|late)|hz_far_\w+|ev_(starve_(aid|skeleton|lawless|hn)|leg_(generic|shek|hn)|ko_(generic|shek|hn)|limbs_(tech|shek|uc|hive)|bounty_\w+"
        r"|escaped_free|shackles_free)|uc_(?!vault|gate)\w+|wc_(?!ally_|enemy_)\w+|wc_enemy_\w+_friends)$")

    # What our own code has the squad and the town criers call out, over and over in a long game. The game picks the wording at random and rests only a
    # whole line, so each wording gets a line and a rest of its own (bench, 2026-12-30: 14 repeats within six hours, and Mongrel's crier). A lookout's
    # warning is worth having, so it rests six hours; the others two days. With all of them resting, nothing is said.
    ONE_EACH = (("EV_SOUND_THE_ALARM", re.compile(r"^lk_"), 2), ("EV_I_SEE_PLAYER_NICE_BUILDING", re.compile(r"^cr_"), 3),
                ("EV_GET_UP_PEACE", re.compile(r"^sq_gu_"), 3), ("EV_GET_UP_FIGHT", re.compile(r"^sq_gu_"), 3), ("EV_GET_UP_UNNECCESSARY_FIGHT", re.compile(r"^sq_gu_"), 3))

    def one_each(self, d):
        """The dialogue's lines, each wording a line of its own with its own rest where the dialogue is one of those (ONE_EACH)."""
        rest = next((r for event, ids, r in self.ONE_EACH if d.get("event") == event and ids.match(str(d.get("id", "")))), 0)
        if not rest or getattr(self, "target", "kenshi") != "meitou":
            return d["lines"]
        return [dict(ln, say=[text], repeat=ln.get("repeat", rest)) for ln in d["lines"]
                for text in (ln.get("say") if isinstance(ln.get("say"), list) else [ln.get("say", "")])]

    def for_allies_too(self, d):
        """Whether an "I see a neutral squad" dialogue is also for allies of the speaker's faction."""
        if getattr(self, "target", "kenshi") != "meitou" or d.get("event") != "EV_I_SEE_NEUTRAL_SQUAD" or str(d.get("id", "")).endswith(("_stranger", "_reprisal")):
            return False
        if any("despised" in c or c.get("heat") == ">" for c in d.get("lw_if") or []):
            return False
        for c in list(d.get("if") or []) + ([{"cond": "DC_RELATIONS", "cmp": d["relation"][0], "value": d["relation"][1]}] if d.get("relation") else []):
            if c.get("cond") in ("DC_RELATIONS", "DC_REPUTATION") and c.get("cmp") in ("<", "=", "==") or c.get("cond") == "DC_IS_ALLY" and not c.get("value"):
                return False
        praise = any(e.get("relations", 0) > 0 for ln in d["lines"] for e in ln.get("lw_do", []) if "deed" in e)
        return bool(praise or self.ALLIES_TOO.match(str(d.get("id", ""))))

    def from_outside(self, d):
        """Whether a remark at or about the squad is for people who aren't in it. The squad's own see an ally in each other, and some have the
        same talk as townsfolk (the player's faction, recruits' packages): a player's leader told his own men "You're with the Headtakers,
        aren't you" twelve times in a week (Meitou #4406)."""
        return d.get("event") == "EV_I_SEE_ALLY_PLAYER" or self.for_allies_too(d) or d.get("event") == "EV_BAR_TALK" and str(d.get("id", "")).startswith("nt_bar_")

    def check_pause(self, spec, ctx):
        """The game's "repetition limit" is a code, not hours. Anything else is no pause at all (SWEEP.md: 154 dialogues said 24)."""
        if spec.get("repeat", 0) not in range(7):
            self.errors.append(f"{ctx}: repeat {spec['repeat']} is not a pause: 0 none, 6 twenty minutes, 1 two hours, 2 six hours, 3 two days, "
                               "4 a week, 5 once")
        for line in [*(spec.get("lines") or []), *(spec.get("then") or [])]:
            if isinstance(line, dict):
                self.check_pause(line, ctx)

    # What a squad member says of the road, a town, strangers or a won fight takes for granted that they walk where they like. Meitou asks
    # the enslaved for it too: one at work in Rebirth went on about skirting the place (Pengo1, Discord 2026-12-29).
    AT_LARGE = frozenset({"EV_ENTER_BIOME", "EV_ENTER_TOWN", "EV_I_SEE_NEUTRAL_SQUAD", "EV_I_SEE_ANIMAL_SQUAD", "EV_SOUND_THE_ALARM",
                          "EV_I_DEFEATED_SQUAD", "EV_LAUNCH_ATTACK", "EV_LOOTING_EVERYTHING", "EV_CROWD_TRIGGERED", "EV_WINDY",
                          "EV_GET_UP_FIGHT", "EV_GET_UP_UNNECCESSARY_FIGHT", "EV_GET_UP_PEACE"})   # "back on my feet", said on a guard's shoulder (bench, 2026-12-30)

    @classmethod
    def squad_at_large(cls, d):
        """Whether a dialogue is a squad member's talk that only somebody free would say."""
        if d.get("event") not in cls.AT_LARGE:
            return False
        if any(c.get("who") == "me" and c.get("value") == 1 and c.get("cond") in ("DC_IS_SLAVE", "DC_IS_IMPRISONED", "DC_IS_IN_LOCKED_CAGE")
               for c in d.get("if") or []):
            return False
        packages = d.get("packages") or []
        return bool(d.get("zones")) or bool(packages) and all(p.startswith(("player:", "Player ")) for p in packages)

    IN_IRONS = ("DC_IS_SLAVE", "DC_IS_ESCAPED_SLAVE", "DC_WEARING_LOCKED_SHACKLES", "DC_IS_IMPRISONED", "DC_IS_IN_LOCKED_CAGE")

    @classmethod
    def for_free_folk(cls, d):
        """Whether a remark at the player's people in passing is for travellers: it says nothing of shackles, so nobody makes it to a slave.
        Paladins told Rebirth's own that a woman shouldn't travel alone."""
        if d.get("event") not in cls.IN_PASSING or not d.get("player_only") or set(d.get("factions") or []) & cls.THE_ENSLAVED:
            return False
        return not cls.of_captivity(d)

    # everyday remarks, warnings for the road, where you've been, your women, your blade, a stranger's errand, a gang's harassment
    ON_THE_TRAVELLER = ("ev_", "uc_", "hz_", "gb_hn_", "gq_", "ds_", "nv_",
                        "ht_", "nt_hn_", "fv_", "hw_", "nm_", "bv_", "bd_", "fd_", "wc_", "bl_")   # these too: "Move along. Loitering is a fine." (review 2026-12-31)

    @classmethod
    def on_the_traveller(cls, d):
        """Whether it's a remark on or a word to whoever walks by (their face, blade, purse, road ahead), as against gossip. "Wash first" and
        "Keep out of the old roots after dusk" went to prisoners in the cages of Bad Teeth all day (bench, 2026-12-30)."""
        return str(d.get("id")).startswith(cls.ON_THE_TRAVELLER) and d.get("event") in cls.IN_PASSING and cls.for_free_folk(d)

    @classmethod
    def of_captivity(cls, d):
        """Whether a dialogue wants a captive in it. "The speaker is no slave" isn't that: it once let 778 remarks past (bench, 2026-12-30)."""
        return any(c.get("cond") in cls.IN_IRONS and c.get("value", 1) for c in d.get("if") or [])

    @staticmethod
    def with_check(d, cond):
        """The dialogue asking also that the listener isn't in this state, and whether that check is new (each one adds a point to its score)."""
        if any(c.get("cond") == cond and c.get("who") == "target" for c in d.get("if") or []):
            return d, False
        return dict(d, **{"if": [*(d.get("if") or []), {"cond": cond, "who": "target", "value": 0}]}), True

    # a price on the head too: a Holy Sentinel at Rebirth told a shackled runaway to settle their mark in the ledger (bench, 2026-12-30)
    IN_PASSING = {"EV_I_SEE_NEUTRAL_SQUAD", "EV_BOUNTY_SPOTTED", "EV_I_SEE_ALLY_PLAYER"}
    THE_ENSLAVED = {"Slaves", "Rebirth Slaves"}

    @classmethod
    def talk_with_the_free(cls, d):
        """Whether an answer to someone who walks up and talks is for somebody at liberty. A guard at Rebirth asked his own shackled slave for a gift
        to the temple (bench, 2026-12-30). The game's small talk asks the same. What speaks of captivity, and the enslaved among themselves, stay."""
        if d.get("event") != "EV_PLAYER_TALK_TO_ME" or set(d.get("factions") or []) & cls.THE_ENSLAVED:
            return False
        # "you're not in a cage" isn't talk of captivity: 44 answers of the great and the good were open to a slave for having asked it
        # nor is a bail desk or a buyer of captives: "Do you come to confess, to report, or to pay?" was for the guard's own slave (bench)
        return str(d.get("id")).startswith(("pc_buy_", "pc_bail_")) or not cls.of_captivity(d)

    WANTED_HEAT = 14   # Heat.cs HeatMap.Tier: "wanted" from 14

    @staticmethod
    def friendly(d):
        """Whether a dialogue is warmth from good standing: gated on relations or reputation above 20, or on the sight of an ally (50 and up)."""
        return d.get("event") == "EV_I_SEE_ALLY_PLAYER" or any(isinstance(c, dict) and c.get("cond") in ("DC_RELATIONS", "DC_REPUTATION") and c.get("cmp") in (">", ">=")
                   and isinstance(c.get("value"), (int, float)) and c["value"] >= 20 for c in d.get("if") or [])

    def build_dialogue(self, d):
        ctx = f"dialogue '{d.get('id')}'"
        self.check_pause(d, ctx)
        # Town criers (Meitou only, Criers.cs): every piece of news townsfolk pass on (rumours, outlaw news, war news, title talk) also gets a
        # crier's copy on EV_I_SEE_PLAYER_NICE_BUILDING, an event neither vanilla data nor Meitou uses, which the helper fires on a local
        # it picks as the town's crier: an opening call, then the news, always said when its conditions hold (same id prefix, so the gossip
        # slider still applies), each piece at most once a game day. Only news a town would call out (crier_news): no talk about the squad's
        # own titles or fights, no stale rumours, no idle outlaw gossip.
        if (getattr(self, "target", "kenshi") == "meitou" and d.get("event") == "EV_I_SEE_NEUTRAL_SQUAD" and not d.get("_cry")
                and self.crier_news(str(d.get("id", "")))):
            cry = {k: v for k, v in d.items() if k not in ("lines",)}
            facs = list(d.get("factions") or [])
            if facs:
                cry["factions"] = facs + [a for f in facs for a in self.CRIER_ALIASES.get(f, []) if a not in facs]
            cry.update({"id": f"{d['id']}_cry", "event": "EV_I_SEE_PLAYER_NICE_BUILDING", "chance": 100, "repeat": 3, "score": 10, "_cry": True,
                        "lines": [{"say": self.CRIER_OPENERS, "then": [dict(ln) for ln in d["lines"]]}]})
            self.build_dialogue(cry)
            self.stats["crier_news"] = self.stats.get("crier_news", 0) + 1
        # On Meitou, EV_I_SEE_PLAYER_NICE_BUILDING is the crier's alone (Criers.CrierEvent): nothing else fires it there, so any other
        # dialogue on it (the outpost compliments in base_reactions.json) could only come out when a crier calls, at someone with no
        # outpost (#2207: "That's how a proper outpost should look." at Sho-Battai on day 1). They stay in the Kenshi build.
        if (getattr(self, "target", "kenshi") == "meitou" and d.get("event") == "EV_I_SEE_PLAYER_NICE_BUILDING"
                and not d.get("_cry") and not str(d.get("id", "")).startswith("cr_")):
            self.stats["crier_event_kept_clear"] = self.stats.get("crier_event_kept_clear", 0) + 1
            return
        if d.get("while_leads") and getattr(self, "target", "kenshi") == "meitou" and not str(d["id"]).endswith("_stranger"):
            d = self.while_leads(d, ctx)
        if getattr(self, "target", "kenshi") == "meitou" and not str(d["id"]).endswith("_stranger"):
            d = self.just_now(d)
        if d.get("about") and getattr(self, "target", "kenshi") == "meitou" and not any("about" in c for c in d.get("lw_if") or []):
            d = dict(d, lw_if=list(d.get("lw_if") or []) + [{"about": self.look("character", d["about"], ctx)}])
        if stranger := self.for_strangers(d):
            self.build_dialogue(stranger)
            self.stats["for_strangers"] = self.stats.get("for_strangers", 0) + 1
        # Contraband (Meitou only): every DC_HAS_ILLEGAL_ITEM check that finds something posts "X has been discovered smuggling Y", so each
        # of our lines that checks is another public discovery (Discord 2026-12-08: UC nobles caught with their own Bloodrum again and
        # again). Lines from people who aren't the law ("I didn't see it") are left out, the rest go to the law's packages alone
        # (CONTRABAND_LAW, Discord 2026-12-19: townsfolk spotted it for free), the check goes after every other condition, the added
        # ones too (the conditions stop at the first that fails, below), and the law's remarks and bribes roll half as often. The heat lines keep their chance.
        if getattr(self, "target", "kenshi") == "meitou" and any(c.get("cond") == "DC_HAS_ILLEGAL_ITEM" for c in d.get("if") or []):
            if str(d.get("id", "")) in CONTRABAND_WITNESSES:
                self.stats["contraband_witnesses_left_out"] = self.stats.get("contraband_witnesses_left_out", 0) + 1
                return
            law = contraband_speakers(d)
            if not law:
                self.stats["contraband_not_law_left_out"] = self.stats.get("contraband_not_law_left_out", 0) + 1
                return
            # only the law says it: its packages alone, the factions kept as the "my faction" check (packages_only)
            d = dict(d, packages=law, packages_only=True)
            if str(d.get("id", "")).startswith(("ev_ill_", "gb_")) and d.get("chance"):
                d["chance"] = max(1, int(d["chance"]) // 2)
            self.stats["contraband_checks_quieted"] = self.stats.get("contraband_checks_quieted", 0) + 1
        # "lw_if": helper-answered conditions (Meitou only): {"title": id, "who": "target"} the subject holds a notoriety title;
        # {"heat": "<"|">"|"=", "value": n} the heat the speaker's town feels; {"outlaw": name, "doing": 1-4} and {"war": faction, "player": bool}
        # (WorldNews.cs). The Kenshi build has no helper, so it leaves such dialogues out.
        # "tip": advice about a shop or a service. Told one, the squad hears no other for a few hours (TipTurns.cs), so ordinary talk gets a turn:
        # tips have more conditions than most talk, the game says the best scoring line that passes, and one of twenty nearly always did (#4042's log)
        if d.get("tip") and getattr(self, "target", "kenshi") == "meitou":
            d = dict(d, lw_if=list(d.get("lw_if") or []) + [{"tip_due": 1}],
                     lines=[dict(l, lw_do=list(l.get("lw_do") or []) + [{"tip": 1}]) for l in d["lines"]])
        in_passing = getattr(self, "target", "kenshi") == "meitou" and self.for_free_folk(d)
        if in_passing:
            d, in_passing = self.with_check(d, "DC_IS_SLAVE")
            self.stats["for_free_folk"] = self.stats.get("for_free_folk", 0) + 1
        # gossip may be overheard from a cage, but a remark on the traveller is for one walking by: "Back so quickly. A crisis of faith, or a
        # crisis of boots?" went to a prisoner (bench, 2026-12-30)
        walking_by = False
        if getattr(self, "target", "kenshi") == "meitou" and self.on_the_traveller(d):
            d, walking_by = self.with_check(d, "DC_IS_IMPRISONED")
        if getattr(self, "target", "kenshi") == "meitou" and self.squad_at_large(d):
            d = dict(d, lw_if=list(d.get("lw_if") or []) + [{"unheld": 1}])
            self.stats["squad_at_large"] = self.stats.get("squad_at_large", 0) + 1
        if getattr(self, "target", "kenshi") == "meitou" and self.talk_with_the_free(d):
            d = dict(d, lw_if=list(d.get("lw_if") or []) + [{"unheld": 1, "who": "target"}])
            self.stats["talk_with_the_free"] = self.stats.get("talk_with_the_free", 0) + 1
        by_outsider = getattr(self, "target", "kenshi") == "meitou" and self.from_outside(d)
        if by_outsider:
            d = dict(d, **{"if": [*(d.get("if") or []), {"cond": "DC_IS_PLAYER", "who": "me", "value": 0}]})
            self.stats["from_outside"] = self.stats.get("from_outside", 0) + 1
        # A victory line is about people unless it says otherwise ("beasts": true, or its own check): "That one prayed." was for a goat too.
        over_people = (d.get("event") == "EV_I_DEFEATED_SQUAD" and not d.get("beasts") and not d.get("target_races") and not d.get("target_factions")
                       and not d.get("player_only") and not any(c.get("cond") in ("DC_SQUAD_ONLY_ANIMALS", "DC_IS_PLAYER") for c in d.get("if") or []))
        if over_people:
            d = dict(d, **{"if": list(d.get("if") or []) + [{"cond": "DC_SQUAD_ONLY_ANIMALS", "who": "target", "value": 0}]})
        kinds = self.race_kinds(d, ctx) if getattr(self, "target", "kenshi") == "meitou" else []
        if kinds:
            d = dict(d, lw_if=list(d.get("lw_if") or []) + kinds)
        lw_if = d.get("lw_if") or []
        # #3031: DC_CARRYING_SOMEONE_TO_ENSLAVE is true for any living person carried whom the speaker doesn't count as a friend, the squad's own
        # downed members too (Meitou DialogueSystem.Conditions.cs, case 46): Anti-Slavers called the squad slavers, with heat, for carrying
        # a squadmate. Every root that asks for someone carried also asks that it isn't one of the carrier's own (Meitou only).
        if getattr(self, "target", "kenshi") == "meitou":
            for c in d.get("if") or []:
                if c.get("cond") == "DC_CARRYING_SOMEONE_TO_ENSLAVE" and c.get("value", 1) == 1:
                    lw_if = list(lw_if) + [{"carrying_stranger": 1, "who": c.get("who", "me")}]
                    self.stats["carrying_stranger"] = self.stats.get("carrying_stranger", 0) + 1
        # Talk about a boss stays near the boss's home (Meitou only; the Atlas's people, content/_atlas.json): a line whose id belongs to a
        # person with a home town (or a town in their region) is said only within reach of that town; the nation heads are talked about
        # everywhere, and news of the squad's own deeds (rm_) is distance-gated by its own rules.
        if getattr(self, "target", "kenshi") == "meitou" and not str(d.get("id", "")).startswith("rm_"):
            anchor = self.boss_anchor(str(d.get("id", "")))
            if anchor:
                d = dict(d, lw_if=list(lw_if) + [{"near_place": anchor}])
                lw_if = d["lw_if"]
        # Warmth from good relations is not said by a town that has the squad marked wanted or hunted: relations stay high while unseen
        # burglaries heat a town (a player's log, #2188: a Bark shopkeeper said "You have a talent for this. The Empire could use you."
        # to a squad Bark was hunting). Added to every dialogue gated on good relations or reputation that has no heat condition of its own.
        if getattr(self, "target", "kenshi") == "meitou" and self.friendly(d) and not any("heat" in c for c in lw_if):
            d = dict(d, lw_if=list(lw_if) + [{"heat": "<", "value": self.WANTED_HEAT}])
            lw_if = d["lw_if"]
            self.stats["friendly_heat_gated"] = self.stats.get("friendly_heat_gated", 0) + 1
        if (lw_if or d.get("meitou_only")) and getattr(self, "target", "kenshi") != "meitou":
            self.stats["meitou_only_skipped"] = self.stats.get("meitou_only_skipped", 0) + 1
            return
        for c in lw_if:
            if "not_done" in c and c["not_done"] not in {t["id"] for t in getattr(self, "titles", [])}:
                self.errors.append(f"{ctx}: unknown title '{c['not_done']}'")
                return
            if "title" in c and c["title"] not in {t["id"] for t in getattr(self, "titles", [])}:
                self.errors.append(f"{ctx}: unknown title '{c['title']}'")
                return
            if "war" in c and not self.db.find("faction", c["war"]):
                self.errors.append(f"{ctx}: no faction named '{c['war']}'")
                return
        if d.get("event") not in B.EV:
            self.errors.append(f"{ctx}: unknown event {d.get('event')}")
            return
        if d.get("no_target_races"):
            # "no target race" is a field the FCS offers but neither Kenshi's exe nor Meitou ever reads (Meitou docs/game/dialogue.md), so the
            # exclusion silently does nothing. List the races that may be targeted with target_races instead.
            self.errors.append(f"{ctx}: no_target_races is never read by the game; use target_races with the allowed races")
            return
        if (d.get("target_has_item") or d.get("target_has_item_type")) and d["event"] != "EV_PLAYER_TALK_TO_ME":
            # BFrizz's checkConditions hook uses the speaker's platoon for item checks without a null check: on "I see" events a missing
            # speaker or platoon can null-read (see plugin/SESSION_LEARNINGS.md), so item checks are allowed on talk events only.
            self.errors.append(f"{ctx}: target_has_item is only allowed on EV_PLAYER_TALK_TO_ME, not {d['event']}")
            return
        facs = self.looks("faction", d.get("factions"), ctx)
        refs = self.refs_from(d, ctx, exact=True)
        extra = list(d.get("if", []))
        if d.get("player_only"):             # the line is aimed at the player, not at any passing NPC squad
            extra.append({"cond": "DC_IS_PLAYER", "who": "target", "value": 1})
        if d.get("relation"):                # shorthand: ["<", -20] is how the target stands with my faction
            extra.append({"cond": "DC_RELATIONS", "who": "target", "cmp": d["relation"][0], "value": d["relation"][1]})
        if d.get("personality"):             # one personality tag name of the speaker (see PERSONALITY below)
            tag = PERSONALITY.get(d["personality"])
            if tag is None:
                self.errors.append(f"{ctx}: unknown personality '{d['personality']}'")
            else:
                extra.append({"cond": "DC_PERSONALITY_TAG", "who": "me", "tag": tag, "value": 1})
        if getattr(self, "target", "kenshi") == "meitou":   # contraband last: on Meitou the check announces what it finds (above)
            extra = [c for c in extra if c.get("cond") != "DC_HAS_ILLEGAL_ITEM"] + [c for c in extra if c.get("cond") == "DC_HAS_ILLEGAL_ITEM"]
        conds = [x for x in (self.condition(c, ctx) for c in extra) if x]
        lines = [(self.build_line(l, ctx), l.get("pct", 0)) for l in self.one_each(d)]    # root lines are alternatives (0)
        if not lines:
            self.errors.append(f"{ctx}: no lines")
            return
        if d.get("packages_only"):           # keep the faction as a "my faction" check but do not attach to the faction's own packages
            facs = []
        unarmed = getattr(self, "target", "kenshi") == "meitou" and any(c.get("cond") == "DC_IM_UNARMED" and c.get("who") == "target" and c.get("value")
                                                                        for c in d.get("if", []))
        if unarmed and not hasattr(self, "lw_marks"):
            self.lw_marks = []
        chance, score = d.get("chance", 100.0), d.get("score", 0)
        forced_flag = False
        if d.get("event") == "EV_PLAYER_TALK_TO_ME" and chance < 100:
            chance = 100.0                      # see OFFER_TAGS: a random chance on a talk dialogue flickers the talk cursor
            # NOTE: never use a negative score. No vanilla dialogue has one, and a score of -1 crashed the game while it was
            # loading the data (null read in the game executable, right after the mod list loaded).
            self.forced_talk = getattr(self, "forced_talk", 0) + 1
            forced_flag = True
        if score < 0:
            self.errors.append(f"{ctx}: negative score {score} is not allowed (it crashed the game on load)")
            return
        if d.get("zones") and score > 0 and chance >= 100 and not d.get("repeat") and not conds and not lw_if \
                and not any(refs.values()) and not any(l.get("if") for l in d["lines"]):
            # Arrival banter runs the best-scoring dialogue (Meitou #2028, as the original game): a scored, certain, unlimited and
            # unconditional one would be said on every arrival in its zones and no other line there would ever be heard.
            self.errors.append(f"{ctx}: a zone dialogue with score {score} needs a chance below 100, a repeat limit or a condition")
            return
        sid = self.b.dialogue(d["id"], lines, conditions=conds, refs=refs, monologue=d.get("monologue", True),
                              repetition=d.get("repeat", 0), chance=chance,
                              one_at_a_time=d.get("one_at_a_time", d.get("event") in ("EV_I_SEE_NEUTRAL_SQUAD", "EV_I_SEE_ENEMY_PLAYER", "EV_I_SEE_ALLY_PLAYER")), locked=d.get("locked", False), score_bonus=score,
                              for_enemies=d.get("for_enemies", False), target_type=d.get("target_type", 0))
        if any("of_the_kingdom" in c for c in lw_if):       # the check adds a point, as below
            self.b.records[-1]["int"]["score bonus"] -= 1
        if in_passing:                                      # so does this one
            self.b.records[-1]["int"]["score bonus"] -= 1
        if by_outsider:                                     # so does this one
            self.b.records[-1]["int"]["score bonus"] -= 1
        if unarmed:                                         # "Buy a cudgel, at least", to somebody with no arms (bench, 2026-12-30)
            self.b.records[-1]["int"]["score bonus"] -= 1
            self.lw_marks.append((sid, "hashand", 1, 0, 1))
        if any("unheld" in c for c in lw_if):               # so does this one
            self.b.records[-1]["int"]["score bonus"] -= 1
        self.b.records[-1]["int"]["score bonus"] -= len(kinds) + over_people + walking_by   # and these
        if any("tip_due" in c for c in lw_if):              # so does this one
            self.b.records[-1]["int"]["score bonus"] -= 1
        if quest := d.get("until_taken"):                   # points at an errand: said until it's taken (make_quest adds the check)
            root = self.b.records[-1]
            root["int"]["score bonus"] -= 1                 # the check adds a point: keep the line's rank among its siblings
            self.hints.setdefault(quest, []).append(root)
        if d.get("zones"):                 # a zone's arrival dialogue (the player squad speaks when it enters the zone)
            for z in d["zones"]:
                zs = self.db.find("zone", z)
                if not zs:
                    self.errors.append(f"{ctx}: no zone named '{z}'")
                elif zs[-1]["bool"].get("REMOVED"):
                    self.warnings.append(f"{ctx}: zone '{z}' is flagged REMOVED in the game data: skipped")
                else:
                    self.b.attach_zone(zs[-1]["sid"], sid)
                    self.stats["attached"] += 1
        else:
            pkgs = self.packages_for(d, facs, ctx)
            if d.get("event") == "EV_PLAYER_TALK_TO_ME" and forced_flag:
                pkgs = self.not_trade(pkgs)
            for pkg in pkgs:
                self.b.attach(pkg, sid, d["event"])
                self.stats["attached"] += 1
            if self.for_allies_too(d):
                for pkg in pkgs:
                    self.b.attach(pkg, sid, "EV_I_SEE_ALLY_PLAYER")
                self.stats["for_allies_too"] = self.stats.get("for_allies_too", 0) + 1
        self.stats["dialogues"] += 1
        if feature := getattr(self, "feature", None):       # this whole pack goes by one of the helper's switches
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            self.lw_marks.append((sid, "feature:" + feature, 0, 0, 1))
        if lw_if:
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            for c in lw_if:
                who = {"me": 0, "target": 1}[c.get("who", "target" if "title" in c else "me")]
                cmp = {"=": 0, "<": 1, ">": 2}[c.get("cmp", "=")]
                if "title" in c:
                    self.lw_marks.append((sid, "title:" + c["title"], who, 0, int(c.get("value", 1))))
                elif "outlaw" in c:                  # {"outlaw": name, "doing": 1..4}: what that outlaw is up to (WorldNews.cs)
                    self.lw_marks.append((sid, "outlaw:" + c["outlaw"], 0, 0, int(c["doing"])))
                elif "war" in c:                     # {"war": faction, "player": false}: that faction is on campaign (against the player's towns)
                    self.lw_marks.append((sid, f"war:{c['war']}:{1 if c.get('player') else 0}", 0, 0, 1))
                elif "named" in c:                   # {"named": record name}: the squad killed that named character (bleed-outs included)
                    self.lw_marks.append((sid, "named:" + c["named"], 0, 0, 1))
                elif "named_days" in c:              # {"named_days": name, "cmp": "<"|">", "value": n}: game days since the squad killed them
                    self.lw_marks.append((sid, "nameddays:" + c["named_days"], 0, {"=": 0, "<": 1, ">": 2}[c["cmp"]], int(c["value"])))
                elif "not_done" in c:                # {"not_done": title, "kind": "bump"|"gift"}: the speaker's faction has not yet done that
                    self.lw_marks.append((sid, f"temperonce:{c['not_done']}:{c.get('kind', 'bump')}", 0, 0, 1))
                elif "despised" in c:                # {"despised": 1|0}: the target holds a title the speaker's faction despises
                    self.lw_marks.append((sid, "despised", 1, 0, int(c["despised"])))
                elif "fallen_target" in c:           # {"fallen_target": 1}: the target is a dead squadmate (memorials)
                    self.lw_marks.append((sid, "mourn", 1, 0, int(c["fallen_target"])))
                elif "scar_here" in c:               # {"scar_here": 1 arm | 2 leg | 3 knocked down | 4 knocked down again and again | 5 that, but not lately}: this town hurt the speaker before
                    self.lw_marks.append((sid, "scar", 0, 0, int(c["scar_here"])))
                elif "feud_target" in c:             # {"feud_target": 1}: the target's faction killed one of the squad (memorials)
                    self.lw_marks.append((sid, "feud", 1, 0, int(c["feud_target"])))
                elif "loss_days" in c:               # {"loss_days": "<"|">", "value": n}: game days since the squad last lost someone
                    self.lw_marks.append((sid, "lossdays", 0, {"=": 0, "<": 1, ">": 2}[c["loss_days"]], int(c["value"])))
                elif "squad_near" in c:              # {"squad_near": "<"|">"|"=", "value": n}: other standing squad members within 50 m of the speaker
                    self.lw_marks.append((sid, "squadnear", 0, {"=": 0, "<": 1, ">": 2}[c["squad_near"]], int(c["value"])))
                elif "voices_cover" in c:            # {"voices_cover": "AfterBattle"|"PatchingUp", "value": 0}: Living Voices voices that topic
                    if c["voices_cover"] not in ("AfterBattle", "PatchingUp"):   # (1) or not (0); the topics meitou_target.VOICES_CODES knows
                        self.errors.append(f"{ctx}: unknown voices_cover topic '{c['voices_cover']}'")
                    else:
                        self.lw_marks.append((sid, "voices:" + c["voices_cover"], 0, 0, int(c["value"])))
                elif "target_near" in c:             # {"target_near": "<"|">"|"=", "value": m}: metres between the speaker and the target
                    self.lw_marks.append((sid, "targetnear", 1, {"=": 0, "<": 1, ">": 2}[c["target_near"]], int(c["value"])))
                elif "raid" in c:                    # {"raid": name, "value": 1 out | 2 caught | 3 got away | 4 beaten by the squad}: a harassment raid's state (Raids.cs)
                    self.lw_marks.append((sid, "raid:" + c["raid"], 0, 0, int(c["value"])))
                elif "news" in c:                    # {"news": k}: news slot k (other mods' news, News.cs) is live near the speaker
                    self.lw_marks.append((sid, f"news:{int(c['news'])}", 0, 0, 1))
                elif "rival" in c:                  # {"rival": k, "cmp", "value"}: rival slot k (Rivals.cs): 0 none near, 1 about, 2 has beaten the squad
                    self.lw_marks.append((sid, f"rival:{int(c['rival'])}", 0, {"=": 0, "<": 1, ">": 2}[c.get("cmp", ">")], int(c.get("value", 0))))
                elif "successor" in c:              # {"successor": outlaw}: that outlaw's successor has taken over and is alive
                    self.lw_marks.append((sid, "successor:" + c["successor"], 0, 0, 1))
                elif "gear_level" in c:              # {"gear_level": "weapon"|"armour", "who": "target"|"me", "cmp", "value"}: the level of the best
                    kind = c["gear_level"]            # blade (Rusted Junk 5 .. Edge Type 3 80) or armour piece (Prototype 5 .. Masterwork 95) worn
                    if kind not in ("weapon", "armour"):
                        self.errors.append(f"{ctx}: gear_level must be weapon or armour, not {kind!r}")
                    else:
                        self.lw_marks.append((sid, "gear:" + kind, 0 if c.get("who") == "me" else 1,
                                              {"=": 0, "<": 1, ">": 2}[c.get("cmp", ">")], int(c["value"])))
                elif "animal" in c:                  # {"animal": 1|0, "who": "target"|"me"}: the character is an animal (beasts, not people)
                    self.lw_marks.append((sid, "animal", 0 if c.get("who") == "me" else 1, 0, int(c["animal"])))
                elif "race_kind" in c:               # {"race_kind": "prince", "who": "target"|"me"}: exactly that race, not its whole group
                    self.lw_marks.append((sid, "racekind:" + c["race_kind"], who, 0, 1))
                elif "carrying_stranger" in c:       # {"carrying_stranger": 1, "who": "target"|"me"}: carries someone not of their own faction
                    self.lw_marks.append((sid, "carryingstranger", 0 if c.get("who") == "me" else 1, 0, int(c["carrying_stranger"])))
                elif "unheld" in c:                  # {"unheld": 1, "who": "target"|"me"}: nobody holds them: not enslaved, caged or carried (squad_at_large)
                    self.lw_marks.append((sid, "unheld", 1 if c.get("who") == "target" else 0, 0, int(c["unheld"])))
                elif "own_rival" in c:               # {"own_rival": n}: the speaker is one of the squad's rivals: 1 square, 2 given up, 3 grudge still on
                    self.lw_marks.append((sid, "rivalself", 0, cmp, int(c["own_rival"])))
                elif "tip_due" in c:                 # the listener's people haven't been given a tip lately (from "tip", above)
                    self.lw_marks.append((sid, "tipdue", 1, 0, int(c["tip_due"])))
                elif "night" in c:                   # {"night": 1}: it is night by the game clock (sunset 23 to sunrise 5); {"night": 0}: day
                    self.lw_marks.append((sid, "night", 0, 0, int(c["night"])))
                elif "at_rebirth" in c:
                    self.lw_marks.append((sid, "atrebirth", 0, 0, int(c["at_rebirth"])))
                elif "lived_in" in c:                # {"lived_in": 1}: the speaker is in a town with people in it who'd have them, not a den or a ruin
                    self.lw_marks.append((sid, "livedin", 0, 0, int(c["lived_in"])))
                elif "of_the_kingdom" in c:          # {"of_the_kingdom": 0}: the speaker isn't one of the Shek Kingdom's own (or Kral's Chosen): an exile
                    self.lw_marks.append((sid, "kingdom", 0, 0, int(c["of_the_kingdom"])))
                elif "gave_job" in c:                # {"gave_job": quest id}: the speaker is the one who gave the squad that errand ("You have my coin")
                    self.lw_marks.append((sid, f"gavejob:Quest {c['gave_job']}", 0, 0, 1))
                elif "didnt_give_job" in c:          # {"didnt_give_job": quest id}: the speaker isn't that one ("Another told me of a hide")
                    self.lw_marks.append((sid, f"notgavejob:Quest {c['didnt_give_job']}", 0, 0, 1))
                elif "outnumbered" in c:             # {"outnumbered": 0}: the squad around the target isn't bigger than the speaker's own band
                    self.lw_marks.append((sid, "outnumbered", 1, 0, int(c["outnumbered"])))
                elif "been_in" in c:                 # {"been_in": "the north" | "bad country" | [zones], "days": n}: one of the squad was there less than n days ago
                    names = self.REGIONS.get(c["been_in"], []) if isinstance(c["been_in"], str) else c["been_in"]
                    ids = [z["sid"] for name in names for z in self.db.find("zone", name)[-1:]]
                    if not ids or len(ids) != len(names):
                        self.errors.append(f"{ctx}: been_in names a zone the game doesn't have: {c['been_in']}")
                    self.lw_marks.append((sid, "been:" + "|".join(ids), 0, 1, int(c["days"])))
                    if c.get("back"):                # and they're out of there: a whole day since ("Back from the north")
                        self.lw_marks.append((sid, "been:" + "|".join(ids), 0, 2, 0))
                elif "about" in c:                   # {"about": character}: that person is alive and hasn't joined the squad (SWEEP.md F19)
                    self.lw_marks.append((sid, f"about:{c['about']}", 0, 0, 1))
                elif "near_place" in c:              # {"near_place": town}: the speaker is near that town (talk about a boss, Atlas homes)
                    self.lw_marks.append((sid, "nearplace:" + c["near_place"], 0, 0, 1))
                    self.stats["near_place"] = self.stats.get("near_place", 0) + 1
                elif "carries" in c:                 # {"carries": item or [items], "who": "target"|"me", "cmp", "value"}: how many of them that
                    names = c["carries"] if isinstance(c["carries"], list) else [c["carries"]]   # character has on them (worn gear counts)
                    sids = []
                    for n in names:
                        found = next((s for s in (self.db.find(k, n) for k in ("item", "armour", "weapon")) if s), None)
                        if found:
                            sids += [r["sid"] for r in found]        # every record of that name (the base game repeats some)
                        else:
                            self.errors.append(f"{ctx}: carries: no item, armour or weapon named '{n}'")
                    maker = ""
                    if c.get("maker"):                # {"maker": "Cross"}: only items of that manufacturer (Cross: the bosses' Meitou blades)
                        found = self.db.find(51, c["maker"])
                        maker = found[-1]["sid"] if found else ""
                        if not found:
                            self.errors.append(f"{ctx}: carries: no manufacturer named '{c['maker']}'")
                            sids = []
                    if sids:
                        self.lw_marks.append((sid, "carried:" + "|".join(sorted(set(sids))) + ("@" + maker if maker else ""), 0 if c.get("who") == "me" else 1,
                                              {"=": 0, "<": 1, ">": 2}[c.get("cmp", ">")], int(c.get("value", 0))))
                        self.stats["carries"] = self.stats.get("carries", 0) + 1
                elif "far_place" in c:               # {"far_place": town}: the speaker is in that town's far ring (garbled news only)
                    self.lw_marks.append((sid, "farplace:" + c["far_place"], 0, 0, 1))
                    self.stats["far_place"] = self.stats.get("far_place", 0) + 1
                elif "marching" in c:                # {"marching": 1}: the target is in a nation's campaign on its way to a town (Marches.cs)
                    self.lw_marks.append((sid, "marching", 1, 0, int(c["marching"])))
                elif "tale" in c:                    # {"tale": title id}: someone of the squad (or the squad itself) holds that title (tavern tales)
                    self.lw_marks.append((sid, "tale:" + c["tale"], 0, 0, 1))
                elif "reprisal" in c:                # {"reprisal": outlaw}: the speaker is one of the outlaw's reprisal party
                    self.lw_marks.append((sid, "reprisal:" + c["reprisal"], 0, 0, 1))
                elif "bounty_tier" in c:             # {"bounty_tier": outlaw, "value": 1-3}: how far the outlaw's price has grown (growing bounties)
                    self.lw_marks.append((sid, "tier:" + c["bounty_tier"], 0, {"=": 0, "<": 1, ">": 2}[c.get("cmp", "=")], int(c["value"])))
                elif "camp" in c:                    # {"camp": outlaw}: the helper knows where that outlaw's camp is (OutlawCamps.cs)
                    self.lw_marks.append((sid, "camptown:" + c["camp"], 0, 2, 0))
                elif "cave" in c:                    # {"cave": outlaw}: a cave outlaw has a cave (the news reach below is never met without one)
                    pass
                elif "in_cave" in c:                 # {"in_cave": outlaw, "value": 1 or 0}: the speaker stands in that cave outlaw's cave, or doesn't
                    self.lw_marks.append((sid, "incave:" + c["in_cave"], 0, 0, int(c.get("value", 1))))
                elif "struck" in c:                  # {"struck": outlaw, "cmp": "<", "value": days}: days since the squad hit them and they lived
                    self.lw_marks.append((sid, "struck:" + c["struck"], 0, {"=": 0, "<": 1, ">": 2}[c.get("cmp", "<")], int(c["value"])))
                else:
                    self.lw_marks.append((sid, "heat", who, {"=": 0, "<": 1, ">": 2}[c["heat"]], int(c["value"])))
            # News of a named outlaw travels only so far: a line about one (what they are up to, where their camp is, their price, a fight
            # with the squad) is said only by someone within the "Outlaw news range" of the outlaw's ground (5 km by default: the map is
            # about 30 km across); bar talk and criers included (found in play: one town's bar filled the Atlas with
            # outlaws from across the map).
            for o in dict.fromkeys(c.get(k) for c in lw_if for k in ("outlaw", "camp", "cave", "struck", "bounty_tier", "successor") if isinstance(c.get(k), str)):
                self.lw_marks.append((sid, f"newsreach:{o}", 0, 0, 1))
                self.stats["news_reach"] = self.stats.get("news_reach", 0) + 1



    # ---- cloning and changing game records (new factions, camps, squads, leaders) -----------------------
    KEYKIND = {"relations": "faction", "faction": "faction", "bounty factions": "faction", "squad default": "squad",
               "residents": "squad", "bar squads": "squad", "roaming squads": "squad", "special squads": "squad",
               "housemates": "squad", "leader": "character", "squad": "character", "squad2": "character",
               "dialog squad": "package", "dialog leader": "package", "dialogue package": "package",
               "nests": "town", "biomes": "zone", "no-go zones": "zone", "homeless spawns": "squad", "AI packages": "ai_package", "dialogs": "dialogue",
               "weapons": "weapon", "clothing": "armour", "inventory": "item", "death items": "item", "campaigns": "campaign",
               "race": "race", "dialogue package player": "package", "dialogue": "dialogue",
               "town": "town", "faction relations": "faction", "force race": "race", "stats": "stats",
               "enable buildings": "building", "parts": "building_part", "construction": "item"}      # keys used by start records

    def resolve_entries(self, key, entries, ctx, kinds=None):
        kind = (kinds or {}).get(key) or self.KEYKIND.get(key)
        out = []
        for e in entries:
            name = e[0]
            vals = list(e[1:]) + [0] * (3 - len(e[1:]))
            if kind:
                sid = self.look(kind, name, ctx)
                if not sid:
                    continue
            else:
                sid = name
            out.append((sid, int(vals[0]), int(vals[1]), int(vals[2])))
        return out

    def make_clone(self, spec):
        """{"clone": {"kind", "from", "name", "bool"/"int"/"float"/"str": {...}, "ref": {key: [[name, v..]..]}, "drop": [keys]}}"""
        ctx = f"clone '{spec.get('name')}'"
        src = self.db.find(spec["kind"], spec["from"])
        if not src:
            self.errors.append(f"{ctx}: no {spec['kind']} named '{spec['from']}' to copy")
            return
        r = self.clone(src[-1], spec["name"])
        for sec in ("bool", "int", "float", "str", "file"):
            r[sec].update(spec.get(sec, {}))
        for k in spec.get("drop", []):
            r["ref"].pop(k, None)
        if spec.get("drop_instances"):         # a building's placed children (a campfire's light and flames)
            r["inst"] = []
        kinds = spec.get("ref_kinds")          # per-record override of what a ref key points at (a start's "squad" is a squad, not a character)
        for k, entries in spec.get("ref", {}).items():
            r["ref"][k] = self.resolve_entries(k, entries, ctx, kinds)
        for k, entries in spec.get("ref_add", {}).items():
            r["ref"].setdefault(k, []).extend(self.resolve_entries(k, entries, ctx, kinds))
        self.b.add(r)
        self.created[(spec["kind"], spec["name"])] = r["sid"]
        self.stats["clones"] = self.stats.get("clones", 0) + 1
        if spec["kind"] == "character":
            for key, is_ in (("killed", "dead"), ("imprisoned", "imprisoned")):
                if spec.get("states", True):
                    self.make_state({"name": f"{spec['name']} {key} by player", "npc": spec["name"], "is": is_, "player": True})

    def make_package(self, spec):
        """A new dialogue package (a list of dialogues an NPC type can say). `dialogues` are filled in as authors attach to it."""
        r = B._rec(73, self.b.sid(), spec["name"])
        for k in spec.get("inherits", []):
            sid = self.look("package", k, f"package '{spec['name']}'")
            if sid:
                r["ref"].setdefault("inheritsFrom", []).append((sid, 0, 0, 0))
        r["str"] = {"tag": spec.get("tag", "")}
        self.b.add(r)
        self.created[("package", spec["name"])] = r["sid"]

    def make_change(self, spec):
        """{"change": {"kind", "name", "int"/"float"/"bool": {...}, "ref_add": {key: [[name, v..]..]}}} on an existing record."""
        ctx = f"change '{spec.get('name')}'"
        made = self.created.get((spec["kind"], spec["name"]))
        if made:      # a record this build created: edit it in place
            rec = next(r for r in self.b.records if r["sid"] == made)
            for sec in ("bool", "int", "float", "str"):
                rec[sec].update(spec.get(sec, {}))
            for k, v in spec.get("ref_add", {}).items():
                rec["ref"].setdefault(k, []).extend(self.resolve_entries(k, v, ctx))
            self.stats["changes"] = self.stats.get("changes", 0) + 1
            return
        found = self.db.find(spec["kind"], spec["name"])
        if not found:
            self.errors.append(f"{ctx}: no {spec['kind']} named '{spec['name']}'")
            return
        refs = {k: self.resolve_entries(k, v, ctx) for k, v in spec.get("ref_add", {}).items()}
        self.b.add_change(found[-1], ints=spec.get("int"), floats=spec.get("float"), bools=spec.get("bool"), refs=refs)
        self.stats["changes"] = self.stats.get("changes", 0) + 1

    # ---- lore items: new books/notes cloned from a vanilla item, placed in vanilla item lists ----------
    def make_lore_item_lw(self, spec):
        """{"id": "li_x", "name": "...", "from": "vanilla item to copy", "description": "...", "int"/"float"/"bool": {...},
        "place": [["item list name", weight], ...]}. The copy keeps the template's icon, mesh, size and sound;
        "file": {"icon": ...} replaces the icon (a template with none, such as Coin, otherwise leaves the item invisible in the bag).
        A placement adds the item to an existing item list (type 49: shop stock, house contents, loot); the number is its
        weight against that list's other entries (vanilla books use 100; lower is rarer)."""
        name = spec["name"]
        ctx = f"lore item '{name}'"
        desc = spec.get("description", "")
        if not 40 <= len(desc) <= 400:
            self.warnings.append(f"{ctx}: description is {len(desc)} characters")
        kind = spec.get("kind", "item")                      # "item" (books, trinkets), "weapon" or "armour" (stats via int/float)
        src = self.db.find(kind, spec["from"])
        if not src:
            self.errors.append(f"{ctx}: no {kind} named '{spec['from']}' to copy")
            return
        r = self.clone(src[-1], name)
        for sec in ("bool", "int", "float"):
            r[sec].update(spec.get(sec, {}))
        r["str"] = dict(r["str"])
        r["str"].update(spec.get("str", {}))
        r["str"]["description"] = desc.replace("\r\n", "\n").replace("\n", "\r\n")
        if spec.get("file"):                                 # e.g. {"icon": ...}: Coin has no icon, so its copies showed blank
            r["file"] = dict(r["file"])
            r["file"].update(spec["file"])
            if spec["file"].get("icon"):                     # else the game draws the icon from the mesh (Coin's: nothing in Meitou)
                r["bool"]["auto icon image"] = 0
        self.b.add(r)
        self.created[("item", name)] = r["sid"]
        self.stats["clones"] = self.stats.get("clones", 0) + 1
        for lst, weight in spec.get("place", []):
            found = self.db.by_name.get((49, lst.lower()))
            if not found:
                self.errors.append(f"{ctx}: no item list named '{lst}'")
                continue
            self.b.add_ref_change(found[-1], "items", [(r["sid"], int(weight), 0, 0)])
            self.stats["changes"] = self.stats.get("changes", 0) + 1

    def make_item_list_lw(self, spec):
        """{"name", "count", "items": [[item, weight], ...], "squads": [[squad name, chance], ...]}: a new item list (type 49)
        made from a copy of an existing one, added to the `vendors` of the named squads (their buildings' contents)."""
        name = spec["name"]
        ctx = f"item list '{name}'"
        tmpl = self.db.by_name.get((49, "ancient lab"))
        if not tmpl:
            self.errors.append(f"{ctx}: template list 'ancient lab' not found")
            return
        r = self.clone(tmpl[-1], name)
        entries = []
        for item, weight in spec["items"]:
            sid = self.created.get(("item", item)) or (self.look("item", item, ctx))
            if sid:
                entries.append((sid, int(weight), 0, 0))
        r["ref"] = {"items": entries}
        r["int"]["items count"] = int(spec.get("count", 1))
        self.b.add(r)
        self.created[("item list", name)] = r["sid"]
        for sq, chance in spec.get("squads", []):
            found = self.db.by_name.get((52, sq.lower()))
            if not found:
                self.errors.append(f"{ctx}: no squad named '{sq}'")
                continue
            self.b.add_ref_change(found[-1], "vendors", [(r["sid"], int(chance), 0, 0)])
            self.stats["changes"] = self.stats.get("changes", 0) + 1

    # ---- named outlaws ------------------------------------------------------------------------------
    @staticmethod
    def b_ref_add(rec, key, entry):
        rec["ref"] = dict(rec.get("ref", {}))
        rec["ref"][key] = list(rec["ref"].get(key, [])) + [entry]

    def clone(self, rec, name, sid=None):
        import copy
        r = copy.deepcopy({k: v for k, v in rec.items() if k != "src"})
        r["name"] = name
        r["sid"] = sid or self.b.sid()
        r["id"] = 0
        r["flags"] = B.NEW
        r["tail"] = 0
        if r.get("type") == 52:  # squad
            # A squad with a world state that doesn't hold is made with nobody in it. Vanilla's templates carry them (Holy Nation Outlaws roam once
            # the Phoenix, Seta and Valtena are gone), so Hask Morrow, Ilsa Hearthmourn, Aldric Roane, Tchik and Veth could never appear.
            r["ref"].pop("world state", None)
        return r

    def _outlaw_token(self, template, holder, name, story, bounty, sid=None):
        token = self.clone(template, name, sid)
        token["int"] = dict(token["int"], **{"slot": 11, "stackable": 1, "value": max(50, bounty // 10)})
        token["str"] = dict(token["str"], description=story + "\r\n\r\nWorn in the neck slot.")
        self.b.add(token)
        self.created[("item", name)] = token["sid"]
        self.b_ref_add(holder, "inventory", (token["sid"], 1, 0, 0))
        return token["sid"]

    def without_trade(self, character, o, ctx):
        """The outlaw's template sells something the outlaw doesn't: leave those dialogue packages off the copy."""
        gone = {self.look("package", name, ctx) for name in o.get("drop_packages", [])}
        if gone:
            character["ref"]["dialogue package"] = [e for e in character["ref"].get("dialogue package", []) if e[0] not in gone]
        # someone who left the template's life behind: Hask Morrow, a deserter, went on preaching to "heretics" like a paladin (the test bench, 2026-12-23)
        if voice := [self.look("package", name, ctx) for name in o.get("voice", [])]:
            character["ref"]["dialogue package"] = [[sid, 0, 0, 0] for sid in voice if sid]

    HIRE_PACKAGE = "mercenary guild"       # the vanilla ones in it: "mercenary shop" and "merc contract betrayal"

    def outlaws_not_for_hire(self):
        """After everything is compiled: an outlaw made from a mercenary took the vanilla "Need a bodyguard?" talk along, and offered their services
        for 2,000 cats a day from a camp with a price on their head and from the player's cage (the real-world bench, 2026-12-27). They get a package
        of our own with everything we hang on the mercenaries' and without the hire. A squad's "dialog leader" replaces the leader's own talk, so
        it goes from the squads of the ones who have a voice of their own (Cuddy Pell, a mongrel loon who led a drifters' squad)."""
        shop = next((r for r in self.db.find("package", self.HIRE_PACKAGE)), None)
        camps = getattr(self, "camps", [])
        if not shop or not camps:
            return
        made = {r["sid"]: r for b in (getattr(self, "all_builders", None) or [self.b]) for r in b.records}
        chars = [c for camp in camps for c in (camp["character"], (camp.get("successor") or {}).get("character")) if c in made]
        led = {camp["name"] + " reprisal" for camp in camps}
        squads = [r for r in made.values() if r["type"] == 52 and (r["name"] in led or any(e[0] in chars for e in r["ref"].get("leader", [])))]
        hires = lambda r, key: any(e[0] == shop["sid"] for e in r["ref"].get(key, []))
        if not any(hires(made[c], "dialogue package") for c in chars) and not any(hires(s, "dialog leader") for s in squads):
            return
        b = getattr(self, "base_builder", None) or self.b
        pkg = B._rec(73, b.sid(), "LW outlaw mercenary")
        b.add(pkg)
        b.known_names[pkg["sid"]] = pkg["name"]
        for each in (getattr(self, "all_builders", None) or [self.b]):
            b._package_adds.setdefault(pkg["sid"], []).extend(each._package_adds.get(shop["sid"], []))
        swap = lambda entries: [(pkg["sid"], *e[1:]) if e[0] == shop["sid"] else e for e in entries]
        for c in chars:
            if hires(made[c], "dialogue package"):
                made[c]["ref"]["dialogue package"] = swap(made[c]["ref"]["dialogue package"])
        for s in squads:
            if not hires(s, "dialog leader"):
                continue
            leader = next((made[e[0]] for e in s["ref"].get("leader", []) if e[0] in made), None)
            if leader and leader["ref"].get("dialogue package"):
                s["ref"]["dialog leader"] = [e for e in s["ref"]["dialog leader"] if e[0] != shop["sid"]]
            else:
                s["ref"]["dialog leader"] = swap(s["ref"]["dialog leader"])
        self.stats["outlaws_not_for_hire"] = len(chars)

    def make_outlaw(self, o):
        """A named, unique character with a bounty, its roaming squad, and spawn entries in the zones' ground biomes."""
        ctx = f"outlaw '{o.get('name')}'"
        name = o["name"]
        tmpl = self.db.find("character", o["template"])
        sq_t = self.db.find("squad", o["squad_template"])
        if not tmpl or not sq_t:
            self.errors.append(f"{ctx}: template character '{o['template']}' or squad '{o['squad_template']}' not found")
            return
        ch = self.clone(tmpl[-1], name)
        ch["bool"].update({"unique": 1, "named": 0})
        ch["float"]["faction importance"] = float(o.get("importance", 0.4))
        bounty = int(o.get("bounty", 3000))
        ch["int"].update({"bounty amount": bounty, "bounty amount fuzz": 0, "bounty chance": 100})
        if "combat" in o:
            ch["int"]["combat stats"] = int(o["combat"])
        if o.get("female") is not None:
            ch["int"]["female chance"] = 100 if o["female"] else 0
        payers = self.looks("faction", o.get("bounty_factions", []), ctx)
        if payers:
            ch["ref"]["bounty factions"] = [(f, 0, 0, 0) for f in payers]
        for key, kind, field in (("weapons", "weapon", "weapons"), ("clothing", "armour", "clothing")):
            if o.get(field):
                sids = self.looks(kind, o[field], ctx)
                ch["ref"][key] = [(x, 1, 100, 0) for x in sids]
        self.without_trade(ch, o, ctx)
        self.b.add(ch)
        self.created[("character", name)] = ch["sid"]
        if page := (getattr(self, "atlas", None) or {}).get("people", {}).get(name):
            page.setdefault("id", ch["sid"])
        squad = self.clone(sq_t[-1], f"{name} squad")
        squad["ref"]["leader"] = [(ch["sid"], 1, 0, 0)]
        if o.get("henchmen"):
            hs = []
            for hname, lo, hi in o["henchmen"]:
                h = self.look("character", hname, ctx)
                if h:
                    hs.append((h, lo, hi, 0))
            squad["ref"]["squad"] = hs
        if o.get("animals"):                         # [[name, least, most], ...]: beasts and machines that walk with them
            squad["ref"]["animals"] = [(a, lo, hi, 100) for aname, lo, hi in o["animals"] if (a := self.look("animal", aname, ctx))]
        if o.get("faction"):
            f = self.look("faction", o["faction"], ctx)
            if f:
                squad["ref"]["faction"] = [(f, 0, 0, 0)]
        cave = bool(o.get("cave"))                   # lives in one of Excavation's caves: on no spawn list, placed only by the helper (OutlawCamps.Caves.cs)
        if cave:                                     # stays put and goes for whoever comes in: the patrols their kind walks took them out of the cave (seen on the bench)
            squad["ref"]["AI packages"] = [(self.look("ai_package", "robot static aggressive", ctx), 0, 0, 0)]
        if o.get("well_fed"):
            squad["bool"] = dict(squad["bool"], malnourished=0)
        self.b.add(squad)
        self.created[("squad", f"{name} squad")] = squad["sid"]
        for bname in o.get("biomes", []):
            b = self.db.find("biome", bname)
            if not b:
                self.errors.append(f"{ctx}: no ground biome named '{bname}'")
                continue
            # Meitou never reads terrain-biome spawn lists; Quest Log & Town Map would list them as places the outlaw roams. Kenshi keeps them.
            if getattr(self, "target", "kenshi") != "meitou":
                self.b.add_ref_change(b[-1], "homeless spawns", [(squad["sid"], int(o.get("weight", 2)), 100, 0)])
        # Zones (biome groups, Kenshi's named regions). The wild-squad draw reads "homeless spawns" from these: Meitou never reads the
        # terrain-biome lists above, and its docs (decompile-verified) describe the original exe's draw per zone too, so the outlaw is
        # added to its zones on both targets. The terrain-biome entries stay (harmless if unread).
        zone_recs = []
        for zname in o.get("zones", []):
            zs = self.db.find("zone", zname)
            if not zs:
                self.errors.append(f"{ctx}: no zone named '{zname}'")
            elif zs[-1]["bool"].get("REMOVED"):
                self.warnings.append(f"{ctx}: zone '{zname}' is flagged REMOVED in the game data: skipped")
            else:
                zone_recs.append(zs[-1])
        zone_sids = [z["sid"] for z in zone_recs]
        if not zone_recs:
            self.warnings.append(f"{ctx}: no zones, so it probably never spawns (zones carry the wild-squad spawn lists)")
        for z in [] if cave else zone_recs:
            self.b.add_ref_change(z, "homeless spawns", [(squad["sid"], int(o.get("weight", 2)), 0, 0)])
        # for the Meitou helper's moving camps (OutlawCamps.cs): the outlaw, its squad and its zones
        if not hasattr(self, "camps"):
            self.camps = []
        camp = {"name": name, "character": ch["sid"], "squad": squad["sid"], "biomes": zone_sids}
        if cave:
            camp["cave"] = True
            # what stands in the cave, the lamp by the way in, the note on the floor and what else lies about (CaveDressing.cs)
            for key, names in (("furniture", o.get("furniture", [])), ("lamp", [o["lamp"]] if o.get("lamp") else [])):
                found = [self.look("building", b, ctx) for b in names]
                if found:
                    camp[key] = found if key == "furniture" else found[0]
            if o.get("note"):
                self.make_lore_item_lw(dict(o["note"], id=f"note {name}"))
                camp["note"] = self.created.get(("item", o["note"]["name"]))
            if o.get("guests"):                              # [name, how many]: who they keep in their cages
                who, n = o["guests"]
                kept = self.clone(self.db.find("squad", o["guests_template"])[-1], f"{name}'s cages")
                person = self.look("character", who, ctx)
                kept["ref"]["leader"] = [(person, 1, 0, 0)]
                kept["ref"]["squad"] = [(person, int(n) - 1, int(n) - 1, 0)]
                self.b.add(kept)
                camp["guests"] = kept["sid"]
            for key in ("goods", "stores"):                  # what lies on the floor, and what is in their boxes and barrels
                if o.get(key):
                    camp[key] = [{"item": self.look("item", g, ctx), "count": int(n)} for g, n in o[key]]
        if getattr(self, "target", "kenshi") == "meitou":
            # whose talk they borrow in a cage when Recruitable Prisoners is loaded (RecruitablePrisoners.cs): the template's unless the content names
            # someone nearer (captive_talk), or null for one who would never join whoever caged them
            whose = o.get("captive_talk", o["template"])
            if whose:
                found = self.db.find("character", whose)
                if found:
                    camp["captive"] = found[-1]["sid"]
                else:
                    self.errors.append(f"{ctx}: captive_talk: no character '{whose}'")
            # the outlaw's token (trophies, Meitou only): in the outlaw's inventory (not death items: taking one of those off a downed
            # character kills them), worn in the helper's neck slot (FCS slot 11, ATTACH_NECK)
            src = self.db.find("item", "Animal Teeth")
            if src:
                legacy_name = f"{name}'s Token"
                details = o.get("token") or {}
                if not isinstance(details, dict):
                    self.errors.append(f"{ctx}: token must be an object with a name and description")
                    details = {}
                token_name = details.get("name") or legacy_name
                story = details.get("description") or (
                    f"A cord of teeth and stamped brass that {name} wore at the throat. Proof enough "
                    "for any bounty clerk, and a warning to anyone who sees it on you."
                )
                # Keep the same allocation point and slot so existing saves still refer to this item.
                self.created[("item", legacy_name)] = self._outlaw_token(
                    src[-1], ch, token_name, story, int(o.get("bounty", 1000)))
            else:
                self.errors.append(f"{ctx}: no item 'Animal Teeth' for the outlaw's token")
            # the men an outlaw sends after the squad (outlaw reprisals, OutlawCamps.cs): the outlaw's own squad without the outlaw, so
            # the unique character is never made twice; Meitou only (the Kenshi build is unchanged)
            if not cave:
                rep = self.clone(sq_t[-1], f"{name} reprisal")
                if squad["ref"].get("squad"):
                    rep["ref"]["squad"] = list(squad["ref"]["squad"])
                if squad["ref"].get("faction"):
                    rep["ref"]["faction"] = list(squad["ref"]["faction"])
                self.b.add(rep)
                camp["reprisal"] = rep["sid"]
            if name == "Sayo of the Grey Ribbon" and squad["ref"].get("faction"):
                # Reserved ids leave every previously shipped outlaw, dialogue and equipment id in place.
                scout = self.clone(tmpl[-1], "Grey Ribbon Infiltrator", f"950000-{self.b.file}")
                scout["bool"].update({"unique": 0, "named": 0})
                scout["float"]["faction importance"] = 0.0
                scout["int"].update({"combat stats": 52, "stealth stats": 65, "bounty amount": 0, "bounty chance": 0})
                scout["ref"].pop("stats", None)
                self.b.add(scout)
                cell = self.clone(sq_t[-1], "Grey Ribbon Recovery Cell", f"950001-{self.b.file}")
                cell["ref"] = {
                    "faction": list(squad["ref"]["faction"]),
                    "leader": [(scout["sid"], 1, 0, 0)],
                    "squad": [(scout["sid"], 0, 1, 0)],
                }
                cell["bool"] = {"dont multiply": 1}
                cell["int"] = {}
                self.b.add(cell)
                camp["infiltrators"] = cell["sid"]
            # the successor (Meitou only, OutlawCamps.cs): some days after the outlaw dies or is jailed, one of the gang takes over the same
            # ground under their own name. A unique character and squad of its own, never in a spawn list: only the helper places it.
            if o.get("successor"):
                sc = o["successor"]
                sch = self.clone(tmpl[-1], sc["name"])
                sch["bool"].update({"unique": 1, "named": 0})
                sch["float"]["faction importance"] = float(o.get("importance", 0.4))
                sb = max(500, int(bounty * 0.6) // 100 * 100)
                sch["int"].update({"bounty amount": sb, "bounty amount fuzz": 0, "bounty chance": 100, "female chance": 100 if sc.get("female") else 0})
                if "combat" in o:
                    sch["int"]["combat stats"] = max(1, int(o["combat"]) - 5)
                if payers:
                    sch["ref"]["bounty factions"] = [(f, 0, 0, 0) for f in payers]
                for key in ("weapons", "clothing"):
                    if ch["ref"].get(key):
                        sch["ref"][key] = list(ch["ref"][key])
                self.without_trade(sch, o, ctx)
                self.b.add(sch)
                self.created[("character", sc["name"])] = sch["sid"]
                if src and (token := sc.get("token")) is not None:
                    number = token.get("id") if isinstance(token, dict) else None
                    if type(number) is not int or not (951100 <= number < 952000) or not token.get("name"):
                        self.errors.append(f"{ctx}: successor token requires a name and an id from 951100 to 951999")
                    else:
                        sid = f"{number}-{self.b.file}"
                        if any(record["sid"] == sid for record in self.b.records):
                            self.errors.append(f"{ctx}: duplicate successor token id '{sid}'")
                        else:
                            story = token.get("description") or sc.get("story") or f"{sc['name']} carried it after taking over the gang."
                            self._outlaw_token(src[-1], sch, token["name"], story, sb, sid)
                ssq = self.clone(sq_t[-1], f"{sc['name']} squad")
                ssq["ref"]["leader"] = [(sch["sid"], 1, 0, 0)]
                for key in ("squad", "faction"):
                    if squad["ref"].get(key):
                        ssq["ref"][key] = list(squad["ref"][key])
                self.b.add(ssq)
                camp["successor"] = {"name": sc["name"], "character": sch["sid"], "squad": ssq["sid"], "bounty": sb}
                for key, is_ in (("killed", "dead"), ("imprisoned", "imprisoned")):
                    self.make_state({"name": f"{sc['name']} {key} by player", "npc": sc["name"], "is": is_, "player": True})
        self.camps.append(camp)
        for key, is_ in (("killed", "dead"), ("imprisoned", "imprisoned")):
            self.make_state({"name": f"{name} {key} by player", "npc": name, "is": is_, "player": True})
        self.stats["outlaws"] = self.stats.get("outlaws", 0) + 1

    # ---- contracts (a quest chain made of dialogue unlocks) -------------------------------------------
    def guard_holy_offer(self, spec, conditions, ctx):
        # Bric3d, cy. The Paladin package includes the dissent errand without a faction filter.
        # Check the target on the whole opening, including refusals. Never gate a report or hand-in.
        if getattr(self, "target", "kenshi") != "meitou":
            return 0
        if spec.get("factions") != ["The Holy Nation"] and "Holy Nation Paladin" not in spec.get("packages", []):
            return 0
        conditions.append(self.condition({"cond": "DC_IS_SAME_RACE_AS_ME", "who": "target", "value": 1}, ctx))
        return -1  # cancel the condition's extra point for eligible travellers

    def make_contract(self, c):
        """An offer the player can accept from a contract giver, and a report-back that pays when the target's
        world state is true. Progress is a persistent variable (BFrizz Extra Extensions): dialogue locks are stored
        per character, so they cannot carry a quest from one NPC to another."""
        ctx = f"contract '{c.get('id')}'"
        meitou = getattr(self, "target", "kenshi") == "meitou"
        difficulty = c.get("difficulty") if meitou else None
        target_outlaw = c["state"].removesuffix(" killed by player") if c["state"].endswith(" killed by player") else None
        target = None
        if meitou and (difficulty or c.get("successor_of")):
            for camp in getattr(self, "camps", []):
                actual = camp.get("successor", {}) if c.get("successor_of") else camp
                if actual.get("name") == target_outlaw:
                    target = actual["character"]
                    break
            if not target or difficulty and difficulty not in CONTRACT_DIFFICULTY:
                self.errors.append(f"{ctx}: a named contract needs its outlaw record and any difficulty must be supported")
                return
        if meitou and not target and target_outlaw:
            # A contract on a named character with no roaming camp (the cannibal leaders): the hand-in must still check the carried
            # body is that character, or any carried bounty closes the contract at the desk (found in the 1.35 hand-in sweep).
            target = getattr(self, "created", {}).get(("character", target_outlaw))
        if difficulty:
            band, risk = CONTRACT_DIFFICULTY[difficulty]
        state = self.state_sid(c["state"], ctx)
        if not state:
            return
        reward = int(c.get("reward", 1000))
        need = c.get("trust_rank", rank_needed(reward))
        if type(need) is not int or not 0 <= need <= RANK_CAP:
            self.errors.append(f"{ctx}: trust_rank must be an integer from 0 to {RANK_CAP}")
            return
        facs = self.looks("faction", c.get("factions"), ctx)
        # "also_paid_by": whoever offered it in an earlier build still pays a job taken from them, and never offers it again
        former = self.looks("faction", c.get("also_paid_by"), ctx) if c.get("also_paid_by") else []
        var = self.new_var(f"Contract {c['id']}")
        jobs = self.jobs_var()
        report_line = self.b.line(c["report"], effects=[("DA_GIVE_MONEY", reward)] + [tuple(e) for e in c.get("report_effects", [])],
                                  refs={"set variable": [(var, 2)], "add to variable": [(jobs, -1)]})
        report_refs = {"world state": [(state, 1)], "variable equals": [(var, 1)]}
        if target and facs:
            report_refs["my faction"] = [(f, 1) for f in dict.fromkeys(facs + former)]
        report = self.b.dialogue(f"{c['id']} - report", [(report_line, 0)], monologue=True, refs=report_refs, score_bonus=10)
        accept = self.b.line(c["accept"], speaker="T_TARGET_IF_PLAYER", children=[(self.b.line(c["accepted"]), 100)],
                             refs={"set variable": [(var, 1)], "add to variable": [(jobs, 1)]})
        decline = self.b.line(c.get("decline", ["Not now."]), speaker="T_TARGET_IF_PLAYER")
        offer_text = with_reward(c["offer"], reward)
        if difficulty:
            offer_text = [f"{line} {c.get('risk', risk)}" for line in offer_text]
        offer_line = self.b.line(offer_text, children=[(accept, 0), (decline, 0)])
        refs = {"my faction": [(f, 1) for f in facs]} if facs else {}
        dead = self.dead_state(state)
        refs["world state"] = [(state, 0)] + ([(dead, 0)] if dead else [])
        refs["variable equals"] = [(var, 0)]
        refs["variable less than"] = [(jobs, JOB_CAP)]
        for k, field, kind in (("in town of", "in_town_of", "faction"),):
            sids = self.looks(kind, c.get(field), ctx)
            if sids:
                refs[k] = [(x, 1) for x in sids]
        if not meitou:
            tagcs = [self.condition({"cond": "DC_PERSONALITY_TAG", "who": "me", "tag": offer_tag(c["id"]), "value": 1}, ctx)]
        elif difficulty == "starter":
            tagcs = []
        else:
            tagcs = [self.condition({"cond": "DC_PERSONALITY_TAG", "who": "me", "tag": t, "value": 1}, ctx) for t in contract_offer_tags(c["id"])]
        notrader = self.condition({"cond": "DC_IS_A_TRADER", "who": "me", "value": 0}, f"contract '{c['id']}'")   # barmen and shopkeepers never offer work
        # Faction rank (native DC 10 / DA 35, vanilla uses it only for the Shinobi Thieves): every paid contract raises the player's rank with
        # the giver's faction, up to RANK_CAP, and the dangerous contracts are only offered once the player has a rank there.
        conds = [x for x in (*tagcs, notrader) if x]
        adjustment = self.guard_holy_offer(c, conds, ctx)
        roots = [(offer_line, 0)]
        if need:
            # the gate lives on the lines, not the dialogue, so the same talk slot shows a refusal instead of silently vanishing
            rc_ok = self.condition({"cond": "DC_FACTION_RANK", "who": "me", "cmp": ">", "value": need - 1}, ctx)
            rc_no = self.condition({"cond": "DC_FACTION_RANK", "who": "me", "cmp": "<", "value": need}, ctx)
            for r in self.b.records:
                if r["sid"] == offer_line and rc_ok:
                    r["ref"]["conditions"] = list(r["ref"].get("conditions", [])) + [(rc_ok[0], rc_ok[1], 0, 0)]
            roots += self.turned_down("gate", need, RANK_GATE_TEXT, [rc_no] if rc_no else (), 0)
        if getattr(self, "target", "kenshi") == "meitou" and target_outlaw:
            # distance (Meitou helper, OutlawCamps.cs): only givers within reach of the outlaw's ground offer the job, and the report pays
            # a bonus that grows with the distance from the giver to it
            if not hasattr(self, "lw_effects"):
                self.lw_effects = []
            self.lw_effects.append((report_line, f"distpay:{target_outlaw}", reward))
            self.pending_reach = getattr(self, "pending_reach", []) + [target_outlaw]
        if getattr(self, "target", "kenshi") == "meitou":
            # a faction does not hire someone holding a title it despises (TITLES_BY_FACTION.md): the offer line needs "not despised",
            # and a refusal takes its slot otherwise
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            self.lw_marks.append((offer_line, "despised", 1, 0, 0))
            roots += self.turned_down("despised", 0, REFUSE_TEXT, (), 1)
        # Meitou scores each required tag +2 (docs/game/dialogue.md "Score"): keep every contract offer at the one-tag score it always had,
        # so it neither wins nor loses more often against the other talk the giver has
        offer = self.b.dialogue(f"{c['id']} - offer", roots, monologue=True, refs=refs, chance=100.0, conditions=conds,
                                score_bonus=(adjustment + 1 - 2 * len([t for t in tagcs if t]) if meitou else 0) - (2 if dead else 0))      # 1: "unheld", below, adds one
        if getattr(self, "target", "kenshi") == "meitou":    # only someone with standing offers work (Meitou helper, GiverRules.cs)
            self.lw_marks.append((offer, "giver", 0, 0, 1))
            self.lw_marks.append((offer, "unheld", 1, 0, 1))        # nor to a slave: Rebirth's guards hired their own (bench, 2026-12-30)
        if difficulty:
            self.lw_marks.append((offer, "contractoffer", 1, 0, band + (4 if c.get("stretch") else 0)))
        if c.get("successor_of"):                  # a successor's contract: only once they have taken over (OutlawCamps.cs)
            self.lw_marks.append((offer, "successor:" + c["successor_of"], 0, 0, 1))
        for o in getattr(self, "pending_reach", []):
            self.lw_marks.append((offer, f"reach:{o}", 0, 0, 1))
        self.pending_reach = []
        rank_effect = None
        for r in self.b.records:
            if r["sid"] == report_line:
                rank_effect = (self.b.action("DA_INCREASE_FACTION_RANK"), RANK_CAP, 0, 0)
                r["ref"]["effects"].append(rank_effect)
        # Native body hand-in (the vanilla bounty desks' DC 4/5 + DA 10 + DA 30): a contract holder who carries the target, alive or dead,
        # to a giver of a faction that posted the bounty gets the bounty paid (half for a corpse), the body taken, and the contract closed.
        # The giver's faction must be in the outlaw's `bounty_factions`, else the condition never passes and only the report pays.
        # Meitou: the giver's faction thinks better of the squad through the helper's favour effect, which stops short of alliance (FAVOUR_CAP):
        # +4 for a reported kill, +5 for a body handed in. Kenshi: the hand-in's native +5 as before.
        handin_line = self.b.line(c.get("handin", HANDIN_TEXT), effects=[("DA_PAY_BOUNTY", 0), ("DA_ARREST_TARGETS_CARRIED_PERSON", 0)]
                                  + ([] if meitou else [("DA_AFFECT_RELATIONS", 5)]),
                                  refs={"set variable": [(var, 2)], "add to variable": [(jobs, -1)]})
        if meitou:
            if not hasattr(self, "lw_effects"):
                self.lw_effects = []
            self.lw_effects += [(report_line, "favour", 4), (handin_line, "favour", 5)]
        hconds = [x for x in (self.condition({"cond": c_, "who": "target", "value": 1}, ctx) for c_ in ("DC_CARRYING_BOUNTY_DEAD",)) if x]
        handin_dead = self.b.dialogue(f"{c['id']} - handin dead", [(handin_line, 0)], monologue=True, score_bonus=12, conditions=hconds,
                                      refs={"variable equals": [(var, 1)], "my faction": [(f, 1) for f in facs]} if facs else {"variable equals": [(var, 1)]})
        hconds2 = [x for x in (self.condition({"cond": "DC_CARRYING_BOUNTY_ALIVE", "who": "target", "value": 1}, ctx),) if x]
        handin_alive = self.b.dialogue(f"{c['id']} - handin alive", [(handin_line, 0)], monologue=True, score_bonus=12, conditions=hconds2,
                                       refs={"variable equals": [(var, 1)], "my faction": [(f, 1) for f in facs]} if facs else {"variable equals": [(var, 1)]})
        if target:
            self.lw_marks.extend((root, f"contracttarget:{target}", 1, 0, 1) for root in (handin_dead, handin_alive))
            if rank_effect is not None:
                next(r for r in self.b.records if r["sid"] == handin_line)["ref"]["effects"].append(rank_effect)
        self.stats["lines"] += 1
        self.stats["dialogues"] += 2
        cpk = self.packages_for({"factions": c.get("factions"), "packages": c.get("packages", []), "event": "EV_PLAYER_TALK_TO_ME"}, facs, ctx)
        if meitou:
            cpk = sorted(set(cpk) | {sid for f in (c.get("factions") or []) if (sid := self.law_package(f))})
        offer_pk = set(self.not_trade(cpk))
        for pkg in cpk:
            if pkg in offer_pk:                       # offers never go to shop and bar staff (they keep their trade menu)
                self.b.attach(pkg, offer, "EV_PLAYER_TALK_TO_ME")
            self.b.attach(pkg, report, "EV_PLAYER_TALK_TO_ME")
            self.b.attach(pkg, handin_dead, "EV_PLAYER_TALK_TO_ME")
            self.b.attach(pkg, handin_alive, "EV_PLAYER_TALK_TO_ME")
            self.stats["attached"] += 3
        if former:
            fpk = set(self.packages_for({"factions": c["also_paid_by"], "event": "EV_PLAYER_TALK_TO_ME"}, former, ctx))
            if meitou:
                fpk |= {sid for f in c["also_paid_by"] if (sid := self.law_package(f))}
            for pkg in sorted(fpk - set(cpk)):
                self.b.attach(pkg, report, "EV_PLAYER_TALK_TO_ME")
                self.stats["attached"] += 1
        if meitou:
            self.job_details[f"Contract {c['id']}"] = {
                "title": target_outlaw, "target": target_outlaw, "targetRecord": target, "pay": reward, "payers": c.get("factions", []),
                "standingLoss": {"regular": 1, "dangerous": 2}.get(difficulty, 0),
            }
        self.stats["contracts"] = self.stats.get("contracts", 0) + 1

    # ---- rumours: talk about what actually happened ------------------------------------------------
    def make_rumour(self, spec):
        """{"state", "name", "factions", "fresh": [...], "lasting": [...], "fresh_days", "chance"}: sighting barks about a world state that is true.
        Kenshi build: only the `lasting` lines, gated on the state alone (Kenshi cannot tell how long ago it became true). Meitou build: `fresh`
        lines while the state has been true for under `fresh_days` game days, `lasting` lines after that; the helper keeps when each state
        first turned true and answers the recency conditions (meitou_target turns the marks below into condition codes)."""
        ctx = f"rumour '{spec['state']}'"
        state = self.state_sid(spec["state"], ctx)
        if not state:
            return
        days = int(spec.get("fresh_days", 4))
        tiers = [("lasting", 2, days)]                       # compare by 2 '>': at least `days` old (the helper never-seen counts as very old)
        if getattr(self, "target", "kenshi") == "meitou" and spec.get("fresh"):
            tiers.insert(0, ("fresh", 1, days))             # compare by 1 '<': under `days` days old
        for tier, compare_by, value in tiers:
            lines = spec.get(tier)
            if not lines:
                continue
            for t in lines:
                self.check_text(t, ctx)
            d = {"id": f"rm_{re.sub(r'[^a-z0-9]+', '_', spec['state'].lower()).strip('_')}_{tier}", "event": "EV_I_SEE_NEUTRAL_SQUAD",
                 "factions": spec["factions"], "player_only": True, "chance": spec.get("chance", 14), "repeat": 3, "one_at_a_time": True,
                 "states": [[spec["state"], True]],
                 "if": [{"cond": "DC_IN_A_NON_PLAYER_TOWN", "who": "me", "value": 1}, {"cond": "DC_IN_COMBAT", "who": "me", "value": 0},
                        {"cond": "DC_IS_SLAVE", "who": "me", "value": 0}],
                 "lines": [{"say": lines}]}
            before = len(self.b.records)
            self.build_dialogue(d)
            # The crier's copy too: without the age it called a death 36 days old "Fresh news!" (Bric3d's log, 2026-12-30).
            made = [r for r in self.b.records[before:] if r["type"] == 18 and r["name"] in (d["id"], d["id"] + "_cry")]
            if getattr(self, "target", "kenshi") == "meitou":
                if not hasattr(self, "recent_marks"):
                    self.recent_marks = []
                self.recent_marks += [(r["sid"], state, spec["state"], compare_by, value) for r in made]
            self.stats["rumours"] = self.stats.get("rumours", 0) + 1
            # Meitou: the same lines when our record says the squad killed them but the game's "killed by player" state is false (Meitou
            # credits only a killing blow; our record credits the last striker of a bleed-out). Freshness from the record's kill time.
            if getattr(self, "target", "kenshi") == "meitou" and spec["state"].endswith("killed by player") and spec.get("name"):
                d2 = dict(d, id=d["id"] + "_rec", states=[[spec["state"], False]],
                          lw_if=[{"named": spec["name"]}, {"named_days": spec["name"], "cmp": "<" if compare_by == 1 else ">", "value": value}])
                self.build_dialogue(d2)
                self.stats["rumours"] += 1

    def make_word_swap(self, spec):
        """{"name": "LWWAR_HOLY", "lines": [{"say": "Stack", "wartown": "Stack", "faction": "The Holy Nation"}, {"say": "someone's town"}]}.
        A WORD_SWAPS record (type 84): a line says /NAME/ and the game puts in the best line of this record whose conditions hold (more
        conditions score higher, so a matched town beats the plain fallback). Meitou only: the conditions are the helper's (meitou_target)."""
        if getattr(self, "target", "kenshi") != "meitou":
            return
        name = spec["name"]
        sids = []
        for ln in spec["lines"]:
            lsid = self.build_line({"say": ln["say"]}, f"word swap '{name}'")
            sids.append(lsid)
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            if ln.get("wartown"):
                self.lw_marks.append((lsid, f"wartown:{ln['wartown']}|{ln['faction']}", 0, 0, 1))
            elif ln.get("camptown"):             # the outlaw's camp is nearest this town (value: 1 + the town's place, meitou_target)
                self.lw_marks.append((lsid, f"camptownline:{ln['outlaw']}|{ln['camptown']}", 0, 0, 1))
            elif ln.get("raidtown"):             # the raid is (or was) near this town (value: 1 + its place in campNews.towns)
                self.lw_marks.append((lsid, f"raidtownline:{ln['raid']}|{ln['raidtown']}", 0, 0, 1))
            elif ln.get("losstown"):             # the squad's last loss was at this town (value: 1 + its place in campNews.towns)
                self.lw_marks.append((lsid, f"losstownline:{ln['losstown']}", 0, 0, 1))
            elif ln.get("campdir"):              # the camp lies this way from that town (1-8 from north, clockwise; 9 right by it)
                self.lw_marks.append((lsid, f"campdir:{ln['outlaw']}", 0, 0, int(ln['campdir'])))
        sid = self.b.sid()
        r = B._rec(84, sid, name)
        r["int"] = {"repetition limit": 0, "score bonus": 0, "speaker": 0, "target is type": 0}
        r["float"] = {"chance permanent": 100.0, "chance temporary": 100.0}
        r["bool"] = {"persistent use": 0}
        r["ref"]["lines"] = [(x, 100, 0, 0) for x in sids]
        self.b.add(r)
        self.tokens.add(name)
        self.stats["word_swaps"] = self.stats.get("word_swaps", 0) + 1

    def jobs_var(self):
        sid = self.created.get(("variable", JOB_VAR))
        if sid:
            return sid
        cur = self.b                                   # shared by all our mods, so it lives in the base mod (the others depend on it)
        self.b = getattr(self, "base_builder", None) or cur
        try:
            return self.new_var(JOB_VAR)
        finally:
            self.b = cur

    def new_var(self, name):
        sid = self.b.variable(name, 0)
        self.created[("variable", name)] = sid
        return sid

    # ---- quest chains (offer -> steps -> report), each link a locked dialogue unlocked by the one before ----------
    def make_quest(self, q):
        """{"id", "offer": {...}, "steps": [{...}], "report": {...}}. Offer: factions/packages/narrow/in_town_of/states/chance,
        say/accept/accepted/decline. Step (locked until the one before is done): the same targeting fields plus characters,
        races, vars, target_has_item, take_items, say (NPC), reply (player; locks this step, unlocks the next, applies
        take_items/relations/effects), after (NPC). Report (locked; needs the world state `state`): say, reward, effects, and
        optionally its own targeting/take_items/target_has_item (default: the offer giver). Offer, steps and report also take
        "if": [{"cond": "DC_IS_FEMALE", "who": "me", "value": 1}] style conditions on the speaker or the player."""
        qid = q["id"]
        ctx = f"quest '{qid}'"
        offer, steps, rep = q["offer"], q.get("steps", []), q["report"]
        state = self.state_sid(rep["state"], ctx) if rep.get("state") else None
        if rep.get("state") and not state:
            return
        ev = "EV_PLAYER_TALK_TO_ME"
        var = self.new_var(f"Quest {qid}")      # 0 = not taken, 1..n+1 = on that step, 99 = paid
        for hint in self.hints.pop(qid, ()):     # "until_taken": talk that points at this errand stops once it's taken
            hint["ref"].setdefault("variable equals", []).append((var, 0, 0, 0))

        def targeting(spec):
            facs = self.looks("faction", spec.get("factions"), ctx)
            pk = self.packages_for({"factions": [] if spec.get("narrow") else spec.get("factions"), "packages": spec.get("packages", []),
                                    "characters": spec.get("characters", []), "event": ev}, [] if spec.get("narrow") else facs, ctx)
            return facs, pk

        def dlg_refs(spec, facs, extra_states=()):
            r = {}
            sp = {k: spec[k] for k in ("in_town_of", "races", "characters", "target_has_item", "vars") if k in spec}
            sp["states"] = list(spec.get("states", [])) + list(extra_states)
            r.update(self.refs_from(sp, ctx))
            if facs and (spec.get("narrow") or not spec.get("packages")):
                r["my faction"] = [(f, 1) for f in facs]
            return r

        def conds_of(spec):
            return [x for x in (self.condition(c, ctx) for c in spec.get("if", [])) if x]

        def add_lock(line_sid, key, target):
            for r in self.b.records:
                if r["sid"] == line_sid:
                    r["ref"].setdefault(key, []).append((target, 0, 0, 0))

        # report (at the giver unless the report names its own people)
        keys = ("factions", "packages", "characters", "narrow", "in_town_of", "races", "target_has_item")
        own = any(rep.get(k) for k in ("factions", "packages", "characters"))
        rspec = {k: (rep if own else offer)[k] for k in keys if k in (rep if own else offer)}
        for k in ("in_town_of", "races", "target_has_item"):
            if k in rep:
                rspec[k] = rep[k]
        rfacs, rpk = targeting(rspec)
        rspec["states"] = list(rep.get("states", []))
        rrefs = dlg_refs(rspec, rfacs, extra_states=[(rep["state"], True)] if state else [])
        rline_refs = self.refs_from({"take_items": rep["take_items"]}, ctx) if rep.get("take_items") else {}
        if rep.get("give_items"):                                   # a reward item handed over on the report line
            rline_refs.update(self.refs_from({"give_items": rep["give_items"]}, ctx))
        rline_refs["set variable"] = [(var, 99)]
        rline_refs["add to variable"] = [(self.jobs_var(), -1)]
        rrefs["variable equals"] = [(var, len(steps) + 1)]
        for t in rep["say"]:
            self.check_text(t, ctx)
        rl = self.b.line(rep["say"], effects=[("DA_GIVE_MONEY", int(rep.get("reward", 1000)))] + [tuple(e) for e in rep.get("effects", [])], refs=rline_refs)
        self.quest_leg(rl, qid, int(rep.get("reward", 1000)), pay=True)   # Meitou: the long road pays (from the start through every step to here)
        self.stats["lines"] += 1
        self.stats["variants"] += len(rep["say"])
        # "giver_pays": an errand run for one person is reported to that person, not to whoever of their kind is asked (Meitou #3428: a
        # Shinobi Guard paid for the Undertaker's cut name and swore not to forget it). JobGivers.cs says who may stand in, and when.
        in_person = bool(q.get("giver_pays")) and getattr(self, "target", "kenshi") == "meitou"
        report = self.b.dialogue(f"{qid}_report", [(rl, 0)], monologue=True, refs=rrefs, score_bonus=10 - in_person, conditions=conds_of(rep))
        if in_person:                                               # the check adds a point: keep the report's rank
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            self.lw_marks.append((report, f"jobgiver:Quest {qid}", 0, 0, 1))
        for pkg in rpk:
            self.b.attach(pkg, report, ev)
            self.stats["attached"] += 1
        self.stats["dialogues"] += 1
        # A job on a named outlaw ("X killed by player") also pays when the squad took them alive: the "X imprisoned by player" state
        # (play test 2026-12-05: the squad brought Rennik Salt in, then was asked to kill him). Its own lines, as the report's speak of a death.
        held_state = held_sid = None
        if state and rep["state"].endswith(" killed by player"):
            held_state = rep["state"].removesuffix(" killed by player") + " imprisoned by player"
            held_sid = self.states.get(held_state) or (self.db.find("world_state", held_state) or [{}])[-1].get("sid")
        if held_sid:
            who = held_state.removesuffix(" imprisoned by player")
            held_say = rep.get("say_held") or [f"{who} in a cage? That'll do nicely. Here's the coin.",
                                               f"Taken alive, was {who}? Even better. Here's what we owe you.",
                                               f"So {who} is in chains now. That settles it. Take the cats."]
            for t in held_say:
                self.check_text(t, ctx)
            hrefs = dlg_refs(rspec, rfacs, extra_states=[(held_state, True), (rep["state"], False)])
            hrefs["variable equals"] = [(var, len(steps) + 1)]
            hl = self.b.line(held_say, effects=[("DA_GIVE_MONEY", int(rep.get("reward", 1000)))] + [tuple(e) for e in rep.get("effects", [])],
                             refs=dict(rline_refs))
            self.quest_leg(hl, qid, int(rep.get("reward", 1000)), pay=True)
            held = self.b.dialogue(f"{qid}_report_held", [(hl, 0)], monologue=True, refs=hrefs, score_bonus=10, conditions=conds_of(rep))
            taken = [e[0] for e in (self._our_states.get(held_sid) or self.db.recs.get(held_sid) or {"ref": {}})["ref"].get("NPC is", ())]
            who_held = (self.db.recs.get(taken[0]) or next((r for r in self.b.records if r["sid"] == taken[0]), None)) if len(taken) == 1 else None
            # one of many (a Fog Prince) has no state to doubt: meitou_target asks about the squad's cages instead
            if getattr(self, "target", "kenshi") == "meitou" and who_held and who_held["bool"].get("unique"):
                # the state turns true when anyone picks them up and stays true after they walk off (HeldTruth.cs)
                if not hasattr(self, "lw_marks"):
                    self.lw_marks = []
                self.lw_marks.append((held, f"held:{taken[0]}", 0, 0, 1))
            for pkg in rpk:
                self.b.attach(pkg, held, ev)
                self.stats["attached"] += 1
            self.stats["dialogues"] += 1
            self.stats["lines"] += 1
            self.stats["variants"] += len(held_say)
        nxt = report
        for i in range(len(steps) - 1, -1, -1):
            st = steps[i]
            sfacs, spk = targeting(st)
            srefs = dlg_refs(st, sfacs)
            for t in st["say"] + st["reply"] + st.get("after", []):
                self.check_text(t, ctx)
            lrefs = {"set variable": [(var, i + 2)]}
            srefs["variable equals"] = [(var, i + 1)]
            lrefs.update(self.refs_from({k: st[k] for k in ("take_items",) if k in st}, ctx))
            if st.get("relations"):
                lrefs["change relations"] = [(self.look("faction", n, ctx), v) for n, v in st["relations"].items() if self.look("faction", n, ctx)]
            kids = []
            if st.get("after"):
                kids = [(self.b.line(st["after"]), 100)]
                self.stats["lines"] += 1
                self.stats["variants"] += len(st["after"])
            reply = self.b.line(st["reply"], speaker="T_TARGET_IF_PLAYER", children=kids, refs=lrefs,
                                effects=[tuple(e) for e in st.get("effects", [])])
            self.quest_leg(reply, qid, 0)                          # Meitou: a leg of the route, where this step was done
            line = self.b.line(st["say"], children=[(reply, 100)])
            self.stats["lines"] += 2
            self.stats["variants"] += len(st["say"]) + len(st["reply"])
            # "not_giver": the giver sends the squad to someone else of a kind they may be themselves ("A worker will tell you", and the same
            # drone answered as the worker a minute later: Meitou #3772)
            another = bool(st.get("not_giver")) and getattr(self, "target", "kenshi") == "meitou"
            sd = self.b.dialogue(st.get("id") or f"{qid}_step{i + 2}", [(line, 0)], monologue=True, refs=srefs, score_bonus=10 - another, conditions=conds_of(st))
            if another:                                             # the check adds a point: keep the step's rank
                if not hasattr(self, "lw_marks"):
                    self.lw_marks = []
                self.lw_marks.append((sd, f"notgavejob:Quest {qid}", 0, 0, 1))
            for pkg in spk:
                self.b.attach(pkg, sd, ev)
                self.stats["attached"] += 1
            self.stats["dialogues"] += 1
            nxt = sd
        # offer
        for t in offer["say"] + offer["accept"] + offer["accepted"] + offer.get("decline", []):
            self.check_text(t, ctx)
        ofacs, opk = targeting(offer)
        orefs = dlg_refs(offer, ofacs, extra_states=([(rep["state"], False)] if state else []) + ([(held_state, False)] if held_sid else []))
        # everyone the offer needs not to have been killed must not be dead by someone else's hand either
        dead = sorted({d for sid, value, *_ in orefs.get("world state", ()) if not value and (d := self.dead_state(sid))})
        if dead:
            orefs["world state"] = list(orefs["world state"]) + [(d, 0) for d in dead]
        accepted = self.b.line(offer["accepted"], refs=self.refs_from({"give_items": offer["give_items"]}, ctx) if offer.get("give_items") else None)
        self.quest_leg(accepted, qid, 1)                           # Meitou: the route starts where the job was taken
        jobs = self.jobs_var()
        accept = self.b.line(offer["accept"], speaker="T_TARGET_IF_PLAYER", children=[(accepted, 100)], refs={"set variable": [(var, 1)], "add to variable": [(jobs, 1)]})
        orefs["variable equals"] = orefs.get("variable equals", []) + [(var, 0)]   # beside the offer's own ("RC flag dace": Dace rides with you)
        orefs["variable less than"] = [(jobs, JOB_CAP)]
        decline = self.b.line(offer.get("decline", ["Not now."]), speaker="T_TARGET_IF_PLAYER")
        offer_line = self.b.line(with_reward(offer["say"], int(rep.get("reward", 1000))), children=[(accept, 0), (decline, 0)])
        self.stats["lines"] += 4
        self.stats["variants"] += len(offer["say"]) + len(offer["accept"]) + len(offer["accepted"]) + len(offer.get("decline", [1]))
        ocs = conds_of(offer)
        if ev == "EV_PLAYER_TALK_TO_ME":         # spread talk offers over characters by a stable personality tag, not by chance
            tags = job_offer_tags(qid) if getattr(self, "target", "kenshi") == "meitou" else [offer_tag(qid)]
            tagcs = [self.condition({"cond": "DC_PERSONALITY_TAG", "who": "me", "tag": t, "value": 1}, ctx) for t in tags]
            ocs = ocs + [t for t in tagcs if t]
            notrader = self.condition({"cond": "DC_IS_A_TRADER", "who": "me", "value": 0}, ctx)   # barmen and shopkeepers never offer work
            if notrader:
                ocs = ocs + [notrader]
            ochance = 100.0
        else:
            ochance = min(float(offer.get("chance", 40.0)), 25.0)
        adjustment = self.guard_holy_offer(offer, ocs, ctx) if ev == "EV_PLAYER_TALK_TO_ME" else 0
        if ev == "EV_PLAYER_TALK_TO_ME":
            adjustment -= 2 * (len(tags) - 1)            # each tag scores +2: keep the rank one tag gave
        kingdom = "of_the_kingdom" in offer and getattr(self, "target", "kenshi") == "meitou"    # the check adds a point: keep the offer's rank
        od = self.b.dialogue(f"{qid}_offer", [(offer_line, 0)], monologue=True, refs=orefs, chance=ochance,
                             conditions=ocs, score_bonus=adjustment - 2 * len(dead) - (1 if kingdom else 0) - (1 if getattr(self, "target", "kenshi") == "meitou" else 0))   # "unheld", below, adds a point; a world state scores +2: keep the offer's rank
        if getattr(self, "target", "kenshi") == "meitou":       # no offers to a holder of a title the giver's faction despises
            if not hasattr(self, "lw_marks"):
                self.lw_marks = []
            self.lw_marks.append((od, "despised", 1, 0, 0))
            self.lw_marks.append((od, "unheld", 1, 0, 1))         # nor to a slave
            self.lw_marks.append((od, "giver", 0, 0, 1))          # errands too: never from a vagrant (GiverRules.cs)
            if kingdom:                                           # an exile's errand isn't offered by someone who still serves the Kingdom
                self.lw_marks.append((od, "kingdom", 0, 0, int(offer["of_the_kingdom"])))
        for pkg in (self.not_trade(opk) if ev == "EV_PLAYER_TALK_TO_ME" else opk):    # offers never go to shop and bar staff
            self.b.attach(pkg, od, ev)
            self.stats["attached"] += 1
        self.stats["dialogues"] += 1
        if offer.get("give_items") and ev == "EV_PLAYER_TALK_TO_ME":
            # The item is handed over on the accept line. With a full inventory the game gives nothing but the quest is still taken,
            # so the giver hands out another while the quest is on its first step (talk to them again).
            rrefs2 = dict(orefs)
            rrefs2.pop("variable less than", None)
            rrefs2["variable equals"] = [(var, 1)]
            rtext = ["You said you lost it? Here. Another. Keep it somewhere that is not full.", "Your hands were full, I think. Take it again. Do not drop it.",
                     "I thought so. Here, once more. Make room first.", "Another, then. Do not make me ask a third time."]
            rl2 = self.b.line(rtext, refs=self.refs_from({"give_items": offer["give_items"]}, ctx))
            rd = self.b.dialogue(f"{qid}_again", [(rl2, 0)], monologue=True, refs=rrefs2, chance=100.0, score_bonus=10 - in_person,
                                 conditions=[x for x in (self.condition({"cond": "DC_IS_A_TRADER", "who": "me", "value": 0}, ctx),) if x])
            if getattr(self, "target", "kenshi") == "meitou":
                # only when nobody in the squad carries the item any more: this line outranks the speaker's own talk, so without the
                # check every possible giver opened with it (and handed out another) for as long as the job was open (TWR issue #31)
                if not hasattr(self, "lw_marks"):
                    self.lw_marks = []
                if in_person:
                    self.lw_marks.append((rd, f"jobgiver:Quest {qid}", 0, 0, 1))
                for name, _count in offer["give_items"]:
                    if (isid := self.look("item", name, ctx)):
                        self.lw_marks.append((rd, "squaditem:" + isid, 0, 0, 0))
            for pkg in self.not_trade(opk):
                self.b.attach(pkg, rd, ev)
                self.stats["attached"] += 1
            self.stats["dialogues"] += 1
            self.stats["lines"] += 1
        self.stats["quests"] = self.stats.get("quests", 0) + 1
        if getattr(self, "target", "kenshi") == "meitou":
            def destinations(spec):
                return spec.get("characters") or spec.get("factions") or spec.get("packages") or []

            self.job_details[f"Quest {qid}"] = {
                "title": q.get("job_title"), "steps": q.get("job_steps", [destinations(st) for st in steps]),
                "payers": q.get("job_payers", destinations(rspec)), "pay": int(rep.get("reward", 1000)),
                "rewardItems": [name for name, _ in rep.get("give_items", [])],
                "replacement": bool(offer.get("give_items")),
                "giverPays": in_person,
                "reportState": rep.get("state"),
                "targetRecord": self.killed_npc(self.state_sid(rep["state"], ctx)) if state else None,
                "reportHeldState": held_state if held_sid else None,
                "reportStateId": self.state_sid(rep["state"], f"quest '{qid}'") if rep.get("state") else None,
                "reportHeldStateId": held_sid,
                "requiredItems": [[{"item": name, "count": count} for name, count in step.get("take_items", [])]
                                  for step in [*steps, rep]],
            }

    def make_consignment(self, q):
        """Each choice delegates the entire transaction to the helper."""
        if getattr(self, "target", "kenshi") != "meitou":
            return
        qid = q["id"]
        ctx = f"consignment '{qid}'"
        issuer, recipient = q["issuer"], q["recipient"]
        issuer_id = self.look("faction", issuer, ctx)
        recipient_id = self.look("faction", recipient, ctx)
        item = self.look("item", q["item"], ctx)
        if not (issuer_id and recipient_id and item):
            return
        name = f"Quest {qid}"
        key = f"cargo:{name}"
        reward, value, standing = q["pay"], q["reimbursement"], q["standing_loss"]
        self.job_details[name] = {
            "title": q["title"], "pay": reward, "payers": [recipient], "steps": [[recipient]],
            "cargo": {"item": item, "issuer": issuer_id, "issuerName": issuer, "recipient": recipient_id,
                      "reimbursement": value, "standingLoss": standing},
        }
        if not hasattr(self, "lw_effects"):
            self.lw_effects = []
        if not hasattr(self, "lw_marks"):
            self.lw_marks = []
        event = "EV_PLAYER_TALK_TO_ME"
        for op, label in enumerate(("offer", "deliver", "return", "repay"), 1):
            who, faction_sid = (recipient, recipient_id) if label == "deliver" else (issuer, issuer_id)
            text = q[label]
            self.check_text(text["say"], ctx)
            self.check_text(text["reply"], ctx)
            reply = self.b.line([text["reply"]], speaker="T_TARGET_IF_PLAYER")
            decline = self.b.line(["Another time."], speaker="T_TARGET_IF_PLAYER")
            line = self.b.line([text["say"]], children=[(reply, 0), (decline, 0)])
            tags = [self.condition({"cond": "DC_PERSONALITY_TAG", "who": "me", "tag": t, "value": 1}, ctx) for t in job_offer_tags(qid)] if label == "offer" else []
            dialogue = self.b.dialogue(f"{qid}_{label}", [(line, 0)], monologue=True,
                                       refs={"my faction": [(faction_sid, 1)]}, chance=100.0, conditions=[t for t in tags if t],
                                       score_bonus=-2 * (len(tags) - 1) - 1 if label == "offer" else 12 if label != "repay" else 11)
            for pkg in self.not_trade(self.packages_for({"factions": [who], "event": event}, [faction_sid], ctx)):
                self.b.attach(pkg, dialogue, event)
                self.stats["attached"] += 1
            self.lw_marks.append((dialogue, key, 1, 0, op))
            if label == "offer":
                self.lw_marks.append((dialogue, "giver", 0, 0, 1))
                self.lw_marks.append((dialogue, "unheld", 1, 0, 1))       # nor to a slave (the check adds the point taken off above)
            self.lw_effects.append((reply, key, op))
            self.stats["lines"] += 3
            self.stats["dialogues"] += 1

    def quest_leg(self, line_sid, qid, value, pay=False):
        """Meitou only: the helper notes where a quest's line was said (value 1 starts the route) or, with pay, pays the route's distance
        bonus on a reward of `value` (QuestRoutes in LwMod.cs; the Distance pay setting)."""
        if getattr(self, "target", "kenshi") != "meitou":
            return
        if not hasattr(self, "lw_effects"):
            self.lw_effects = []
        self.lw_effects.append((line_sid, f"{'questpay' if pay else 'questleg'}:{qid}", value))

    def fix_self_lock(self, line_sid, dialogue_sid):
        for r in self.b.records:
            if r["sid"] == line_sid:
                r["ref"]["locks"] = [(dialogue_sid, 0, 0, 0)]

    @staticmethod
    def alone_or_not(d, company):
        """A lookout with nobody beside them gives no orders ("Hold together!"): every line becomes two, one for a squad of two or more with all
        its ways to say it, one for somebody alone with those that don't match `company` (the pack's "alone_leaves_out")
        and the line's own "alone" ones."""
        lines = []
        for ln in d["lines"]:
            size = lambda by, n: {"if": ln.get("if", []) + [{"cond": "DC_SQUAD_SIZE", "who": "me", "cmp": by, "value": n}]}
            lines.append(dict({k: v for k, v in ln.items() if k != "alone"}, **size(">", 1)))
            if own := [t for t in ln["say"] if not re.search(company, t, re.I)] + ln.get("alone", []):
                lines.append(dict({k: v for k, v in ln.items() if k not in ("then", "alone")}, say=own, **size("==", 1)))
        return dict(d, lines=lines)

    def compile(self, pack):
        if pack.get("meitou_only") and getattr(self, "target", "kenshi") != "meitou":
            return True                              # a pack only the Meitou helper uses (bounty crews): left out of the Kenshi build
        for v in pack.get("variables", []):
            self.created[("variable", v["name"])] = self.b.variable(v["name"], v.get("initial", 0))
            if v.get("moment"):                       # Meitou: a Recap moment when the variable first goes from 0 to another value
                if not hasattr(self, "var_moments"):
                    self.var_moments = {}
                self.var_moments[v["name"]] = {"caption": v["moment"], "place": v.get("moment_place", "the wastes"),
                                               "weight": int(v.get("moment_weight", 60))}
        for spec in pack.get("world_states", []):
            self.make_state(spec)
        for spec in pack.get("lua_scripts", []):
            lm = spec.get("mod") or pack.get("lua_mod", "LivingWastelandLua")
            self.created[("lua", spec["name"])] = self.b.lua_script(
                spec["name"], f"./mods/{lm}/scripts/dialogue/{spec['file']}", spec.get("description", ""))
        for spec in pack.get("packages_new", []):
            self.make_package(spec)
        for spec in pack.get("clones", []):
            if spec.get("test_only") and getattr(self, "release", False):
                continue                       # play-test helpers (the Play Test Squad starts): left out of a release build
            try:
                self.make_clone(spec)
            except Exception as e:
                self.errors.append(f"clone '{spec.get('name')}': {type(e).__name__}: {e}")
        if pack.get("alone_leaves_out"):
            pack = dict(pack, dialogues=[self.alone_or_not(d, pack["alone_leaves_out"]) for d in pack.get("dialogues", [])])
        lore_items = list(pack.get("lore_items", []))
        # keepsake slots (Trophies.cs KeepsakeBook): copies of the keepsake whose name and description the helper rewrites for each fallen
        if pack.get("keepsake") and int(pack.get("keepsake_slots", 1)) > 1:
            base = next((x for x in lore_items if x.get("name") == pack["keepsake"]), None)
            if base is not None:
                lore_items += [dict(base, name=f"{pack['keepsake']} ({k})") for k in range(2, int(pack["keepsake_slots"]) + 1)]
        for spec in lore_items:
            try:
                self.make_lore_item_lw(spec)
            except Exception as e:
                self.errors.append(f"lore item '{spec.get('name')}': {type(e).__name__}: {e}")
        for spec in pack.get("item_lists", []):
            try:
                self.make_item_list_lw(spec)
            except Exception as e:
                self.errors.append(f"item list '{spec.get('name')}': {type(e).__name__}: {e}")
        for spec in pack.get("changes", []):
            try:
                self.make_change(spec)
            except Exception as e:
                self.errors.append(f"change '{spec.get('name')}': {type(e).__name__}: {e}")
        for o in pack.get("outlaws", []):
            try:
                self.make_outlaw(o)
            except Exception as e:
                self.errors.append(f"outlaw '{o.get('name')}': {type(e).__name__}: {e}")
        for q in pack.get("quests", []):
            try:
                self.make_quest(q)
            except Exception as e:
                self.errors.append(f"quest '{q.get('id')}': {type(e).__name__}: {e}")
        for q in pack.get("consignments", []):
            try:
                self.make_consignment(q)
            except Exception as e:
                self.errors.append(f"consignment '{q.get('id')}': {type(e).__name__}: {e}")
        for t in pack.get("titles", []):              # notoriety titles (Meitou helper; lw_titles in lw_codes.json)
            if not hasattr(self, "titles"):
                self.titles = []
            missing = [k for k in ("id", "name", "scope", "stat", "at") if k not in t]
            if t.get("kind") and t.get("kind") not in ("weapons", "armour", "crossbows", "robotics", "items"):
                missing.append("kind (weapons|armour|crossbows|robotics|items)")
            if missing or t["scope"] not in ("member", "squad"):
                self.errors.append(f"title '{t.get('id')}': needs id, name, scope (member|squad), stat, at")
                continue
            companion = t.get("required_record")
            companion_missing = companion is not None and companion not in self.db.recs
            if t.get("faction") and not companion_missing and not self.db.find("faction", t["faction"]):
                self.errors.append(f"title '{t['id']}': no faction named '{t['faction']}'")
                continue
            groups = t.get("targets") or ([t["target"]] if t.get("target") else [])
            bad = [x for x in groups if not any(self.db.find("character", n.strip()) for n in x.split("|"))]
            if bad and not companion_missing:    # the helper matches a named kill by its CHARACTER record's name
                self.errors.append(f"title '{t['id']}': no character named {bad}")
                continue
            for txt in (t.get("name", ""),):
                self.check_text(txt, f"title '{t['id']}'")
            self.titles.append(t)
        if pack.get("hunters"):                      # the bounty crew squad the helper sends (Hunters.cs); resolved after the pack's clones
            sid = self.created.get(("squad", pack["hunters"]["squad"]))
            if not sid:
                self.errors.append(f"hunters: no squad '{pack['hunters']['squad']}' made by this pack's clones")
            else:
                self.hunters = {"squad": sid}
        if pack.get("atlas"):                        # the Atlas tab's data (gen_atlas.py): people get their CHARACTER record ids for the helper
            atlas = pack["atlas"]
            for name, p in atlas["people"].items():
                sid = self.created.get(("character", name))
                if not sid:
                    found = self.db.find("character", name)
                    sid = found[-1]["sid"] if found else None
                if sid:
                    p["id"] = sid
                elif not p.get("cave"):              # (their pack comes later: make_outlaw fills in the id)
                    self.warnings.append(f"atlas: no character named '{name}' (shown without fate or bounty)")
            self.atlas = atlas
        for r in pack.get("raids", []):              # harassment raids (Raids.cs): the raiding squad (made by this pack's clones) and its target
            sid = self.created.get(("squad", r["squad"]))
            if not sid or not self.db.find("faction", r["target"]):
                self.errors.append(f"raid '{r['name']}': no squad '{r['squad']}' made by this pack, or no faction '{r['target']}'")
                continue
            if not hasattr(self, "raids"):
                self.raids = []
            self.raids.append({"name": r["name"], "squad": sid, "target": r["target"], "raider": r.get("raider", "")})
        if pack.get("keepsake"):                     # the keepsake the helper hands a fallen squadmate's mourner (Trophies.cs)
            sid = self.created.get(("item", pack["keepsake"]))
            if not sid:
                self.errors.append(f"keepsake: no item '{pack['keepsake']}' made by this pack")
            else:
                self.trophies = {"keepsake": sid}
                slots = [sid] + [self.created.get(("item", f"{pack['keepsake']} ({k})")) for k in range(2, int(pack.get("keepsake_slots", 1)) + 1)]
                self.trophies["keepsakes"] = [x for x in slots if x]
        if pack.get("warrant"):                      # what a beaten bounty hunters' crew drops (Hunters.cs)
            sid = self.created.get(("item", pack["warrant"]))
            if not sid:
                self.errors.append(f"warrant: no item '{pack['warrant']}' made by this pack")
            else:
                self.trophies = dict(getattr(self, "trophies", None) or {}, warrant=sid)
        if pack.get("title_views"):                  # faction -> the titles it admires, despises, fears (the Atlas's faction pages)
            if not hasattr(self, "title_views"):
                self.title_views = {}
            self.title_views.update(pack["title_views"])
        if pack.get("temperaments"):                 # faction -> titles it despises (gen_title_temperaments.py), for the helper's job gate
            if not hasattr(self, "temperaments"):
                self.temperaments = {}
            self.temperaments.update(pack["temperaments"])
        for w in pack.get("word_swaps", []):        # Meitou only: a /NAME/ token whose text the helper's conditions pick (make_word_swap)
            try:
                self.make_word_swap(w)
            except Exception as e:
                self.errors.append(f"word swap '{w.get('name')}': {type(e).__name__}: {e}")
        for r in pack.get("rumours", []):
            try:
                self.make_rumour(r)
            except Exception as e:
                self.errors.append(f"rumour '{r.get('state')}': {type(e).__name__}: {e}")
        if getattr(self, "target", "kenshi") == "meitou":
            pack = dict(pack, contracts=list(pack.get("contracts", [])) + successor_contracts(pack))
        for c in pack.get("contracts", []):
            try:
                self.make_contract(c)
            except Exception as e:
                self.errors.append(f"contract '{c.get('id')}': {type(e).__name__}: {e}")
        self.feature = pack.get("feature") if getattr(self, "target", "kenshi") == "meitou" else None
        for d in pack.get("dialogues", []):
            try:
                self.build_dialogue(d)
            except Exception as e:      # keep going so one bad entry does not hide the rest
                self.errors.append(f"dialogue '{d.get('id')}': {type(e).__name__}: {e}")
        return not self.errors


def load_pack(path):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


if __name__ == "__main__":
    print(__doc__)
    sys.exit(0)
