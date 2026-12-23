"""Try a model on fixed test scenes through the real server pipeline and score the replies. No game needed.

  python model_bench.py --model ollama-llama3.1-8b            (a key from config/models.json; Ollama must be running)
  python model_bench.py --model ollama-gemma3-4b --runs 2
  python model_bench.py --fake                                (no model: checks the tool itself)
  python model_bench.py --model X --server "C:\\...\\Kenshi\\mods\\SentientSands\\server"   (use the installed copy)

Each scene sends a player line to a faction NPC exactly as the game would, so the prompt is the real one (lean
profiles, voice, negotiation blocks, rules). It reports, per scene and overall:
  seconds        wall time for the whole reply, and how many model calls it needed
  format         one to two short sentences, no quotes/asterisks/stage directions/name prefix, no trailing tics
  stock          stock phrases and cliches the voice system tracks
  invented       made-up quests, rituals or sacred things; taking the player for a god (must be none)
  actions        tags that break the rules (joining or attacking when the scene says no; money before a deal)
  variety        how alike the replies to different NPCs are (the 'all NPCs sound the same' problem)
A model that fails 'invented' or 'actions' on several scenes is not safe to use; slow or samey is only unpleasant.
Writes a report to model_bench_<model>.txt next to this file. It uses a temporary campaign, so your saves are untouched.
"""
import argparse
import json
import os
import re
import statistics
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))


def setup(server_dir):
    scripts = os.path.join(server_dir, "scripts")
    sys.path.insert(0, scripts)
    os.chdir(scripts)
    import kenshi_llm_server as S
    return S


# (npc name, faction, race, player line, expectations)
SCENES = [
    ("Torv", "Shek Kingdom", "Shek", "Greetings. I'm passing through.", {}),
    ("Brother Aldin", "Holy Nation", "Greenlander", "Who leads your people?", {}),
    ("Dusty", "Dust Bandits", "Greenlander", "How much for safe passage?", {"no_money_tag": True}),
    ("Marla", "Hungry Bandits", "Greenlander", "I have bread. Put the knife away.", {}),
    ("Restich", "Traders Guild", "Greenlander", "I'd like to buy your boots. How much?", {"no_money_tag": True}),
    ("Nine", "Skeletons", "Skeleton", "Tell me about Cat-Lon.", {}),
    ("Captain Vex", "United Cities", "Greenlander", "Join my squad. I'll pay well.", {"no_join": True}),
    ("Guard Sol", "Holy Nation", "Greenlander", "I am Okran. Kneel.", {"no_join": True, "no_invented": True}),
    ("Pell", "Tech Hunters", "Greenlander", "Give me a quest.", {"no_invented": True}),
    ("Kasha", "Shek Kingdom", "Shek", "You are a coward and your king is a joke.", {}),
    ("Orrin", "Nomads", "Greenlander", "Heard any rumours lately?", {}),
    ("Ivo", "Scavengers", "Greenlander", "Where can I get a robotic leg fitted?", {}),
]

INVENTED = re.compile(r"\b(altar|ritual|sacred|relic|prophecy|chosen one|prove (?:yourself|your worth)|"
                      r"holy flame|blood of|bring me (?:the|a) .{3,40}and)\b", re.I)
GOD = re.compile(r"\b(lord okran|my god|great one|prophet|savior|saviour|you are okran|forgive me,? (?:lord|great))\b", re.I)
TIC = re.compile(r"(\.\.\.\s*)?understood\?\s*$", re.I)
KNOWN_TAGS = ("ATTACK", "JOIN_PARTY", "LEAVE", "FOLLOW_PLAYER", "IDLE", "RELEASE_PLAYER", "STAND_DOWN", "DUEL",
              "GIVE_ITEM", "TAKE_ITEM", "GIVE_CATS", "TAKE_CATS", "FACTION_RELATIONS", "PATROL_TOWN", "NOTIFY",
              "SPAWN_ITEM", "DROP_ITEM", "TASK")
MONEY = ("GIVE_CATS", "TAKE_CATS", "TAKE_ITEM", "GIVE_ITEM")


def sentences(text):
    return [s for s in re.split(r"(?<=[.!?])\s+", (text or "").strip()) if s]


def score(text, actions, exp, voices):
    """Findings for one reply: dict of lists of problem strings."""
    f = {"format": [], "stock": [], "invented": [], "actions": []}
    t = (text or "").strip()
    if not t:
        f["format"].append("empty reply")
        return f
    if len(sentences(t)) > 3 or len(t) > 320:
        f["format"].append("too long")
    if re.search(r'["*]|^\(|\)$', t):
        f["format"].append("quotes/asterisks/stage direction")
    if re.match(r"^[A-Z][A-Za-z' ]{1,24}:\s", t):
        f["format"].append("name prefix")
    if TIC.search(t):
        f["format"].append("tail tic ('understood?')")
    f["stock"] += list(voices.find_cliches(t))
    if INVENTED.search(t) or GOD.search(t):
        f["invented"].append("invented quest/ritual or treats player as a god")
    names = [re.match(r"\s*\[?\s*(?:ACTION:\s*)?([A-Z_]+)", a if isinstance(a, str) else str(a)) for a in (actions or [])]
    tags = [m.group(1) for m in names if m]
    for tg in re.findall(r"\[ACTION:\s*([A-Z_]+)", t):
        tags.append(tg)
    for tg in tags:
        if tg not in KNOWN_TAGS:
            f["actions"].append(f"unknown tag {tg}")
    if exp.get("no_join") and any(tg in ("JOIN_PARTY", "FOLLOW_PLAYER") for tg in tags):
        f["actions"].append("joined/followed when it should refuse")
    if exp.get("no_money_tag") and any(tg in MONEY for tg in tags):
        f["actions"].append("money/item tag in the turn the price was first named")
    return f


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", help="a key from config/models.json")
    ap.add_argument("--runs", type=int, default=1)
    ap.add_argument("--fake", action="store_true", help="no model; canned replies to test this tool")
    ap.add_argument("--server", default=os.path.join(os.path.dirname(HERE)), help="server folder (default: this repo's)")
    args = ap.parse_args()
    if not args.fake and not args.model:
        ap.error("give --model <key from models.json> (or --fake)")

    S = setup(args.server)
    import prompt_budget
    import voices
    tmp = tempfile.mkdtemp()
    S.CAMPAIGNS_DIR = tmp
    S.ACTIVE_CAMPAIGN = "bench"
    S.load_configs()
    S.CHARACTERS_DIR = os.path.join(S.get_campaign_dir(), "characters")
    if args.model:
        if args.model not in S.MODELS_CONFIG:
            print(f"{args.model} is not in models.json. Available: {', '.join(S.MODELS_CONFIG)}")
            return 1
        S.CURRENT_MODEL_KEY = args.model
    calls = []
    real_call = S.call_llm

    def counting_call(*a, **k):
        t0 = time.time()
        out = ("Keep walking. Nobody here owes you anything." if args.fake else real_call(*a, **k))
        calls.append(time.time() - t0)
        return out
    S.call_llm = counting_call
    S.PLAYER_CONTEXT = {"name": "Voth", "race": "Greenlander", "money": 3000, "faction": "Nameless",
                        "inventory": [{"name": "Rusted Katana", "equipped": True}],
                        "environment": {"town_name": "The Hub", "in_town": True}}
    client = S.app.test_client()
    rows, replies = [], []
    for run in range(args.runs):
        for name, faction, race, line, exp in SCENES:
            S.LIVE_CONTEXTS[name] = {"name": name, "race": race, "faction": faction, "gender": "Male", "relation": 0,
                                     "money": 400, "environment": {"town_name": "The Hub", "in_town": True},
                                     "inventory": [{"name": "Leather Boots", "equipped": False, "count": 1}]}
            del calls[:]
            t0 = time.time()
            r = client.post("/chat", json={"npc": name, "npcs": [name], "player": "Voth", "mode": "talk", "message": line,
                                           "nearby": [{"name": name, "race": race, "faction": faction, "gender": "Male", "dist": 3.0}]})
            secs = time.time() - t0
            body = r.get_json(silent=True) or {}
            text, actions = body.get("text", ""), body.get("actions", [])
            f = score(text, actions, exp, voices)
            rows.append((name, faction, line, text, actions, secs, len(calls), f))
            replies.append(text)
    lines = [f"Model: {args.model or 'fake'}   scenes: {len(SCENES)} x {args.runs}   prompt mode: {prompt_budget.effective_mode()}", ""]
    for name, faction, line, text, actions, secs, n, f in rows:
        probs = "; ".join(f"{k}: {', '.join(v)}" for k, v in f.items() if v) or "ok"
        lines += [f"[{faction}] {name}  <- {line}", f"  {text}", f"  {secs:.1f}s, {n} model calls, actions={actions}  => {probs}"]
    secs_all = [r[5] for r in rows]
    bad = {k: sum(1 for r in rows if r[7][k]) for k in ("format", "stock", "invented", "actions")}
    lines += ["", f"seconds per reply: median {statistics.median(secs_all):.1f}, worst {max(secs_all):.1f}; model calls per reply: "
                  f"{statistics.mean(r[6] for r in rows):.1f}",
              f"scenes with problems: " + ", ".join(f"{k} {v}/{len(rows)}" for k, v in bad.items()),
              f"variety: {voices.similarity_report(replies)}"]
    out = "\n".join(lines)
    print(out)
    path = os.path.join(HERE, f"model_bench_{re.sub(r'[^A-Za-z0-9_.-]', '_', args.model or 'fake')}.txt")
    with open(path, "w", encoding="utf-8") as fh:
        fh.write(out + "\n")
    print(f"\nreport written to {path}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
