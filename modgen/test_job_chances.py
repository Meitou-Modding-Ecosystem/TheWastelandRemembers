"""Every job and contract has somebody who can offer it (Sonsee, 2026-12-23: who gives Tora's duel? 2.153, 2.154).

An offer waits for one of its personality tags, the game rolls a person's tag from their own PERSONALITY record or their faction's, and one person a squad
makes the offers (OfferGivers.cs). This works out each offer's chance in every squad that carries it, from the built mod and the game's own records."""
import json
import os
import re
import unittest
from pathlib import Path

import gamedb

T = gamedb.T
PERSONALITY_TAG = 26           # DC_PERSONALITY_TAG
ROLLED = (1, 2, 5, 6, 9, 10)   # the tags anyone may roll (Meitou's Personality.Roll); Maniacal only where a record names it
NO_STANDING = re.compile(r"\b(vagrant|drifter|beggar|homeless|refugee|escapee|starving|hungry)s?\b"
                         r"|\bslaves?\b(?!\s+(guard|hunter|master|mistress|trader|trade|market|patron))", re.I)    # WorldKinds.CanOfferWork


def tag_chances(personality):
    """Tag -> chance of rolling it. "Always" leaves nothing else, "common" counts 3, "rare" 0.2, the others 1, "never" 0."""
    if personality is None:
        return {t: 1 / len(ROLLED) for t in ROLLED}

    def listed(kind):
        out, i = [], 0
        while f"tags {kind}{i}" in personality["int"]:
            out.append(personality["int"][f"tags {kind}{i}"])
            i += 1
        return [t for t in out if t]

    always = listed("always")
    if always:
        return {t: always.count(t) / len(always) for t in always}
    never = listed("never")
    weight = {t: 1 for t in ROLLED if t not in never}
    weight.update({t: 0.2 for t in listed("rare")})
    weight.update({t: 3 for t in listed("common")})
    total = sum(weight.values())
    return {t: w / total for t, w in weight.items()}


class Census:
    """Who could offer what: `chances[offer name]` lists, for every squad the game places that carries it, its giver's chance of the right tag."""

    def __init__(self, recs, business):
        self.recs = recs
        self.trade = [set(business[k]) for k in ("speakers", "leaderSquads", "memberSquads")]
        self.offers = {s: r for s, r in recs.items() if r["type"] == 18 and r["name"].endswith((" - offer", "_offer"))}
        self.packages = {}
        self.chances = {r["name"]: [] for r in self.offers.values()}
        self.givers = []                                       # how many people each squad needs for its offers
        for squad, factions in self.placed().items():
            for faction in factions:
                self.count(squad, faction)

    def refs(self, sid, *lists):
        return [v[0] for name in lists for v in self.recs[sid]["ref"].get(name, ()) if v[0] in self.recs]

    def placed(self):
        """Squad -> the factions it turns up as: its own, else those of whatever places it."""
        hosts = {}
        for sid, r in self.recs.items():
            if r["type"] == 52:
                continue
            for listed in r["ref"].values():
                for target, *_ in listed:
                    if self.recs.get(target, {"type": 0})["type"] == 52:
                        hosts.setdefault(target, set()).update([sid] if r["type"] == T["faction"] else self.refs(sid, "faction")[:1])
        return {s: self.refs(s, "faction")[:1] or sorted(f) for s, f in hosts.items()}

    def said_by(self, package):
        """Every offer in a dialogue package and those it inherits from."""
        if package not in self.packages:
            seen, todo, out = set(), [package], set()
            while todo:
                p = todo.pop()
                if p not in seen:
                    seen.add(p)
                    out.update(self.offers.keys() & {v[0] for listed in self.recs[p]["ref"].values() for v in listed})
                    todo += self.refs(p, "inheritsFrom")
            self.packages[package] = out
        return self.packages[package]

    def count(self, squad, faction):
        leaders = self.refs(squad, "leader")
        others = self.refs(squad, "squad", "squad2", "choosefrom list")
        people = [(c, True) for c in leaders or others[:1]] + [(c, False) for c in (others if leaders else others[1:])]
        found = []
        for who, leads in people:
            r = self.recs[who]
            if r["type"] != T["character"]:
                continue
            own = self.refs(who, "dialogue package")
            packages = self.refs(squad, "dialog leader") or own or self.refs(squad, "dialog squad") if leads else self.refs(squad, "dialog squad") or own
            sells = who in self.trade[0] or squad in self.trade[1 if leads else 2] or r.get("bool", {}).get("is trader")
            carries = set() if sells or NO_STANDING.search(r["name"]) else {
                o for p in packages for o in self.said_by(p)
                if all(not self.refs(o, wants) or set(self.refs(o, wants)) & has for wants, has in
                       (("my faction", {faction}), ("is character", {who}), ("my race", set(self.refs(who, "race")))))}
            personality = (self.refs(who, "personality") or self.refs(faction, "personality"))[:1]
            found.append((carries, tag_chances(self.recs[personality[0]] if personality else None)))
        taken, needed = set(), 0
        for carries, chance in sorted(found, key=lambda f: -len(f[0])):           # GiverRules.Share
            if carries - taken:
                needed += 1
            for o in carries - taken:
                tags = self.tags(o)
                self.chances[self.recs[o]["name"]].append(min(1, sum(chance.get(t, 0) for t in tags)) if tags else 1)
            taken |= carries
        if needed:
            self.givers.append(needed)

    def tags(self, offer):
        conditions = [(self.recs[c]["int"], value) for c, value, *_ in self.recs[offer]["ref"].get("conditions", ()) if c in self.recs]
        return {c.get("tag") for c, value in conditions if c.get("condition name") == PERSONALITY_TAG and value == 1}


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class EveryJobHasAGiver(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        mod = os.environ["TWR_TALK_MOD"]
        cls.codes = json.loads(next(Path(mod).parent.rglob("lw_codes.json")).read_text(encoding="utf-8"))
        cls.census = Census(gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[mod]).recs, cls.codes["business"])

    def test_every_offer_has_a_fair_chance_among_the_squads_that_carry_it(self):
        # Half a giver at least where three squads or fewer carry it, a quarter of the squads elsewhere.
        self.assertGreater(len(self.census.chances), 100)
        rare = {name: (len(c), round(sum(c), 2)) for name, c in self.census.chances.items()
                if sum(c) < len(c) * (0.5 if len(c) <= 3 else 0.25) - 1e-6 or not c}
        self.assertEqual({}, rare)

    def test_toras_duel_can_be_found(self):
        self.assertGreater(sum(self.census.chances["qc_duel_offer"]), 3)

    def test_one_person_a_squad_is_enough_almost_everywhere(self):
        self.assertGreater(len(self.census.givers), 200)
        self.assertLess(sum(n > 1 for n in self.census.givers), 5)

    def test_the_helper_knows_every_offer_and_asks_who_makes_it_first(self):
        listed, code = self.codes["temperaments"]["offers"], self.codes["temperaments"]["giver"]
        recs = self.census.recs
        for sid, r in self.census.offers.items():
            if r["name"] == "gt_hush_meat_offer":              # Warden Hush's own, on nobody else's lips
                continue
            with self.subTest(offer=r["name"]):
                self.assertIn(sid, listed)
                first, number, *_ = r["ref"]["conditions"][0]
                self.assertEqual((code, listed.index(sid) + 1), (recs[first]["int"]["condition name"], number))


if __name__ == "__main__":
    unittest.main()
