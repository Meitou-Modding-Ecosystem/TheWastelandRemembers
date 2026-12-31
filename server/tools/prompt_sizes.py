"""Worst-case prompt size per voice pool (needs flask and requests; no network or model is used).

Builds the world blocks for every voice pool with a deliberately loaded scenario (rich, armed, uniformed player,
remembered deeds, a message that trips anchors, services, challenges, gossip and lore) and prints, per pool, the
block size in normal and lite mode and which blocks the budget drops. Use it to see what small models lose.
Run from server/tools:  python prompt_sizes.py        (discard server/campaigns, debug.log and config changes after)
"""
import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "scripts"))
os.chdir(os.path.join(os.path.dirname(HERE), "scripts"))
import kenshi_llm_server as S  # noqa: E402
import memory_flags  # noqa: E402
import prompt_budget  # noqa: E402

S.load_configs()
S.call_llm = lambda *a, **k: ""
CONFIG = os.path.join(os.path.dirname(HERE), "config")
voices = json.load(open(os.path.join(CONFIG, "voices.json"), encoding="utf-8"))
FACTION = {m["pool"]: m["keys"][0] for m in voices["match"]}
RACE = {"hive": "Hive", "hive_southern": "Hive", "skeleton": "Skeleton", "shek": "Shek", "fogman": "Fogman",
        "skeleton_bandit": "Skeleton", "gurgler": "Fishman"}
MSG = ("I'll buy you a round. How much for a bribe and safe passage? Take these prisoners as slaves. Where is the "
       "nearest pacifier, and a robot leg? Tell me about the Phoenix, Cat-Lon and any news from the Hub. "
       "I challenge you to a duel; will you join me?")
PLAYER = {"race": "Greenlander", "gender": "male", "money": 90000, "faction": "Nameless", "hour": 22,
          "character_state": "enslaved", "medical": {"hunger": 40},
          "environment": {"biome": "Border Zone", "town_name": "Stack", "in_town": True},
          "inventory": [{"name": "Meitou Paladin's Cross", "equipped": True},
                        {"name": "[Masterwork] Holy Chest Plate", "equipped": True},
                        {"name": "Robotic Left Arm", "equipped": True}, {"name": "Gurgler Head", "equipped": False}]}
S.PLAYER_CONTEXT = PLAYER
tmp = tempfile.mkdtemp()
memory_flags._PATH = None
memory_flags.use(tmp)
dropped_log = {}
_assemble = prompt_budget.assemble


def _spy(blocks, mode=None):
    text, dropped = _assemble(blocks, mode)
    dropped_log["last"] = dropped
    return text, dropped


prompt_budget.assemble = _spy
print(f"{'pool':16s} {'normal':>7s} {'lite':>6s}  dropped in lite")
core_over = []
for pool in voices["pools"]:
    faction = FACTION.get(pool, pool.replace("_", " ").title())
    name = f"Test {pool}"
    ctx = {"faction": faction, "race": RACE.get(pool, "Greenlander"), "gender": "male",
           "environment": {"biome": "Border Zone", "town_name": "Stack", "in_town": True},
           "inventory": [{"name": "Meitou Horse Chopper", "equipped": True}], "relation": -10}
    S.LIVE_CONTEXTS[name] = ctx
    for flag in ("lifesaver", "captor"):
        memory_flags.note_event("X", "Hero", name, {"lifesaver": "bandaged", "captor": "captured"}[flag],
                                "Nameless", faction, "Hero", "Nameless")
    sizes = {}
    for mode in ("normal", "lite"):
        prompt_budget._CFG["mode"] = mode
        data = {"Race": ctx["race"], "Faction": faction, "ConversationHistory": []}
        r = S.build_dynamics_for_reply(name, data, MSG, "", None)
        sizes[mode] = len(r["prompt_blocks"])
    print(f"{pool:16s} {sizes['normal']:7d} {sizes['lite']:6d}  {', '.join(dropped_log.get('last') or []) or '-'}")
    if sizes["lite"] > prompt_budget.limit("lite") + 1500:
        core_over.append(pool)
print("limits:", prompt_budget.limit("normal"), prompt_budget.limit("lite"))
print("lite over limit by core blocks alone:", core_over or "none")
