"""Smoke test of the whole prompt pipeline (needs flask and requests installed).

Imports the server, builds the world blocks for several scenarios, and prints their sizes. Run from
server/tools:  python integration_smoke.py   (no network or model is used; the persuasion judge gets an empty answer).
It creates server/campaigns/ and debug.log and may touch SentientSands_Config.ini; discard those afterwards (git checkout).
"""
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "scripts"))
os.chdir(os.path.join(os.path.dirname(HERE), "scripts"))
import kenshi_llm_server as S  # noqa: E402
import prompt_budget  # noqa: E402

S.load_configs()
S.call_llm = lambda *a, **k: ""  # the persuasion judge is replaced by an empty answer
SCENARIOS = [
    ("Guard", {"Race": "Shek", "Faction": "Shek Kingdom"}, "I'll buy you a drink.",
     {"faction": "Shek Kingdom", "race": "Shek", "environment": {"town_name": "Stack", "in_town": True},
      "inventory": [{"name": "Rusted Junk Katana", "equipped": True}]}),
    ("Dusty", {"Race": "Greenlander", "Faction": "Dust Bandits"}, "How much for safe passage?",
     {"faction": "Dust Bandits", "race": "Greenlander", "environment": {"biome": "Border Zone", "in_town": False}}),
    ("Nine", {"Race": "Skeleton", "Faction": "Skeletons"}, "Tell me about Cat-Lon.",
     {"faction": "Skeletons", "race": "Skeleton", "environment": {"town_name": "Black Desert City", "in_town": True}}),
    ("Beep", {"Race": "Hive", "Faction": "Mongrel"}, "Will you join me?",
     {"faction": "Mongrel", "race": "Hive", "environment": {"town_name": "Mongrel", "in_town": True}}),
]
S.PLAYER_CONTEXT = {"race": "Greenlander", "money": 5000, "faction": "Nameless",
                    "inventory": [{"name": "Edge Type 2 Katana", "equipped": True}],
                    "environment": {"biome": "Border Zone", "in_town": False}}
tmp = tempfile.mkdtemp()
for mode in ("normal", "lite"):
    prompt_budget._CFG["mode"] = mode
    for name, data, msg, ctx in SCENARIOS:
        S.LIVE_CONTEXTS[name] = ctx
        data = dict(data, ConversationHistory=[])
        r = S.build_dynamics_for_reply(name, data, msg, "", None)
        print(f"{mode:6s} {name:6s} pool={r['profile']['pool']:14s} chars={len(r['prompt_blocks'])}")
print("OK")
