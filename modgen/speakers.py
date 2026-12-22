"""Who speaks from which dialogue packages in a loaded record set, by Meitou's rule (docs/game/dialogue.md, DialogueDatabase.SetFor): a squad's
leader uses its `dialog leader`, else their own `dialogue package`, else its `dialog squad`; the others `dialog squad`, else their own. A squad that
names no leader is led by its first member. A faction's `dialog default` is not read for anyone but the player's people."""
import collections
import itertools

SQUAD, CHARACTER = 52, 1
MEMBERS = ("squad", "squad2", "choosefrom list")


def refs(record, key):
    return [e[0] for e in record["ref"].get(key, ())]


def voices(recs):
    """(squad record, character sid, whether they lead it, the packages they speak from) for everyone a squad template places."""
    for squad in recs.values():
        if squad.get("type") != SQUAD:
            continue
        of_leader, of_squad = refs(squad, "dialog leader"), refs(squad, "dialog squad")
        members = [c for key in MEMBERS for c in refs(squad, key)]
        named = refs(squad, "leader")
        for who, lead in [(c, True) for c in named or members[:1]] + [(c, False) for c in members]:
            if who in recs and recs[who].get("type") == CHARACTER:
                own = refs(recs[who], "dialogue package")
                yield squad, who, lead, tuple((of_leader or own or of_squad) if lead else (of_squad or own))


def placed_alone(recs):
    """The same for those a campaign or an army names as its leader: no squad template, so they speak from their own packages."""
    for r in recs.values():
        if r.get("type") not in (SQUAD, CHARACTER):
            for key in ("leader", "special leader"):
                for who in refs(r, key):
                    if recs.get(who, {}).get("type") == CHARACTER:
                        yield {"sid": None, "type": None, "ref": {}}, who, True, tuple(refs(recs[who], "dialogue package"))


def roots(recs, packages, memo):
    """{dialogue sid: its events} reached from the packages, `inheritsFrom` ancestors included."""
    if packages not in memo:
        out, seen, todo = collections.defaultdict(set), set(packages), list(packages)
        while todo:
            record = recs.get(todo.pop())
            if record is None or "Unfinished" in record.get("name", ""):
                continue
            for sid, *events in record["ref"].get("dialogs", ()):
                out[sid].update(events)
            fresh = set(refs(record, "inheritsFrom")) - seen
            seen |= fresh
            todo += fresh
        memo[packages] = out
    return memo[packages]


def heard(recs, waits=frozenset(), busy=lambda squad, who, lead: False):
    """Every dialogue some placed speaker can say, by faction, race and character; one in `waits` only counts for a speaker who is not `busy`."""
    memo, out = {}, set()
    for squad, who, lead, packages in itertools.chain(voices(recs), placed_alone(recs)):
        factions, races = set(refs(squad, "faction")), set(refs(recs[who], "race"))
        occupied = busy(squad["sid"], who, lead)
        for sid in set(roots(recs, packages, memo)) | set(refs(recs[who], "dialogue")):
            if sid in out or sid not in recs or (occupied and sid in waits):
                continue
            d = recs[sid]
            wanted = [(set(refs(d, "my faction")), factions), (set(refs(d, "my race")), races)]
            if any(need and have and not need & have for need, have in wanted):
                continue
            who_only = refs(d, "is character")
            if who_only and who not in who_only:
                continue
            out.add(sid)
    return out


# ---- who has words in the base game (roadmap 1.0) ----------------------------------------------------------------------------------------------
# The owner's rule (2026-12-22): someone without a single line in the base game gets none from us. Being able to talk is not a reason to.
SPOKEN_BY_RECORD = ("dialogue", "announcement dialogue", "contract end talk passive", "dialogue announce", "dialogue squad", "dialog announcement")
RAIDS = (71, 93)


def _reach(recs):
    """Every way someone comes to speak: (who opens, the squad's others who can cut in, packages, dialogues, factions). A raid's announcement
    is opened by the leader of each of its squads."""
    squads = {}
    for r in recs.values():
        if r.get("type") == CHARACTER:
            yield (r["sid"], frozenset(), tuple(refs(r, "dialogue package") + refs(r, "dialogue package player")),
                   frozenset(refs(r, "dialogue") + refs(r, "announcement dialogue")), frozenset())
    placed = list(voices(recs))
    for squad, who, lead, _ in placed:
        leaders, members = squads.setdefault(squad["sid"], (set(), set()))
        members.add(who)
        if lead:
            leaders.add(who)
    for squad, who, _, packages in placed:
        yield who, frozenset(squads[squad["sid"]][1]), packages, frozenset(refs(recs[who], "dialogue")), frozenset(refs(squad, "faction"))
    for _, who, _, packages in placed_alone(recs):
        yield who, frozenset(), packages, frozenset(), frozenset()
    for raid in recs.values():
        said = frozenset(d for key in SPOKEN_BY_RECORD for d in refs(raid, key)) if raid.get("type") in RAIDS else ()
        for sid in {e for key in raid["ref"] for e in refs(raid, key)} if said else ():
            leaders, members = squads.get(sid, ((sid,), (sid,)) if recs.get(sid, {}).get("type") == CHARACTER else ((), ()))
            for who in leaders:
                yield who, frozenset(members), (), said, frozenset()


def worded(recs, wordless):
    """{character sid: the dialogues in which they themselves say words}, whether they open it or cut in on a squadmate's (T_INTERJECTOR lines
    sit in the opener's dialogue, so people with no dialogue of their own can have words). `wordless` tells a scream from a word
    (content.wordless). Lines given to whoever is spoken to (T_TARGET) are nobody's own and don't count."""
    memo, parsed, out = {}, {}, {r["sid"]: set() for r in recs.values() if r.get("type") == CHARACTER}

    def parts(root):
        """(what the opener must be for its worded lines, the same for whoever cuts in): one set of (key, allowed) needs per line."""
        if root not in parsed:
            opener, others, todo, seen = set(), set(), [(root, frozenset())], set()
            while todo:
                sid, needs = todo.pop()
                line = recs.get(sid)
                if line is None or (sid, needs) in seen:
                    continue
                seen.add((sid, needs))
                speaker = line["int"].get("speaker", 0)
                needs |= {(speaker, key, frozenset(refs(line, key))) for key in ("is character", "my race", "my faction", "has package") if refs(line, key)}
                todo += [(e, needs) for e in refs(line, "lines")]
                if speaker in (0, 3, 4, 5, 6) and any(k.startswith("text") and v and not wordless(v) for k, v in line["str"].items()):
                    mine = frozenset((key, allowed) for of, key, allowed in needs if of == speaker)
                    if speaker in (0, 6):
                        opener.add(mine)
                    if speaker:
                        others.add(mine)
            parsed[root] = opener, others
        return parsed[root]

    def fits(who, needs, factions, packages):
        have = {"is character": {who}, "my race": set(refs(recs[who], "race")), "my faction": factions, "has package": set(packages)}
        return all(allowed & have[key] or (not have[key] and key in ("my race", "my faction")) for key, allowed in needs)

    for who, squad, packages, dialogues, factions in set(_reach(recs)):
        for sid in set(roots(recs, packages, memo)) | dialogues:
            if sid not in recs:
                continue
            opener, others = parts(sid)
            top = {(key, frozenset(refs(recs[sid], key))) for key in ("my race", "my faction") if refs(recs[sid], key)}
            if not fits(who, top, factions, packages):
                continue
            if sid not in out[who] and any(fits(who, needs, factions, packages) for needs in opener):
                out[who].add(sid)
            for other in squad - {who} if others else ():
                # `dumb` (Ray, Agnu): cuts in only on a line kept for them by name
                dumb = recs[other].get("bool", {}).get("dumb")
                if sid not in out[other] and any(fits(other, needs - top, factions, refs(recs[other], "dialogue package"))
                                                 and (not dumb or any(key == "is character" for key, _ in needs)) for needs in others):
                    out[other].add(sid)
    return out


def silent(vanilla, wordless):
    """Everyone in the base game who never says a word there. Lines the files hold but the game never plays don't count (the owner, 2026-12-22)."""
    return {who for who, said in worded(vanilla, wordless).items() if not said}


def given_words(vanilla, built, wordless):
    """{(character name, dialogue name)}: words our mod gives to people who have none in the base game. Must be empty."""
    mute = silent(vanilla, wordless)
    return {(vanilla[who]["name"], built[sid]["name"]) for who, said in worded(built, wordless).items() if who in mute for sid in said}
