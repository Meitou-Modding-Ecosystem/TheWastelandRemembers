#!/usr/bin/env python3
"""Offline test harness for Sentient Sands dialogue quality.

Runs the same scenarios through the ORIGINAL-style prompt ("baseline") and the
NEW prompt ("improved": voices, lore undercurrents, anti-repetition, new rules),
then reports how similar the replies are to each other. Needs no game.

Examples (run from server/tools/):
  python voice_harness.py --dry-run                       # just print prompts
  python voice_harness.py --model ollama-llama3           # call a model from models.json
  python voice_harness.py --model deepseek-v3.2 --mode improved --save out.json
  python voice_harness.py --analyze my_old_lines.txt      # score lines you pasted (one per line)

API keys: edit providers.json, or set SS_API_KEY to override the key for this run.
"""
import argparse
import json
import os
import random
import re
import sys

import requests

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER_DIR = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(SERVER_DIR, "scripts"))
import voices  # noqa: E402

CONFIG_DIR = os.path.join(SERVER_DIR, "config")
TEMPLATES_DIR = os.path.join(SERVER_DIR, "templates")

# Deliberately generic, as the original per-race profile generator tends to produce.
GENERIC_PROFILE = {
    "shek": ("Blunt, proud, honour-bound warrior.", "A bone-plated fighter of the Shek Kingdom."),
    "holy_nation": ("Devout, stern, suspicious of outsiders.", "Raised in the Holy Lands under the Flame."),
    "united_cities": ("Pragmatic, mercantile, status-conscious.", "Grew up under the Empire's rules."),
    "hive": ("Cooperative and curious about outsiders.", "Hive-born, shaped by the Queen's presence."),
    "skeleton": ("Ancient, weary, guarded.", "An old machine that remembers little."),
}
DEFAULT_PROFILE = ("Weary, cynical, pragmatic.", "A survivor of the wastes.")


def read(name):
    with open(os.path.join(TEMPLATES_DIR, name), "r", encoding="utf-8") as f:
        return f.read().strip()


def baseline_rules():
    """Original rules only (before rules 13+), for a fair A/B."""
    rules = read("response_rules.txt")
    return re.split(r"\n\s*13\.\s", rules)[0].strip()


def build_system(scn, improved, rng):
    pool = voices.resolve_pool(scn["race"], scn["faction"])
    personality, backstory = GENERIC_PROFILE.get(pool, DEFAULT_PROFILE)
    rules = read("response_rules.txt") if improved else baseline_rules()
    profile = (
        f"CHARACTER: {scn['name']}\nRACE: {scn['race']}\nFACTION: {scn['faction']}\n"
        f"PERSONALITY: {personality}\nBACKSTORY: {backstory}\n"
    )
    extra = ""
    if improved:
        profile += voices.build_voice_block(scn["name"], scn["race"], scn["faction"], "", scn.get("gender"), scn.get("force_voice"))
        extra += voices.build_recent_block()
        extra += voices.build_undercurrent_block(voices.pick_undercurrent(scn["race"], scn["faction"], rng=rng))
    situation = f"\nSITUATION: {scn['situation']}\n" if scn.get("situation") else ""
    return (
        f"{read('npc_base.txt')}\n\nWORLD LORE:\n{read('world_lore.txt')}\n{situation}\n"
        f"RESPONSE FORMAT RULES:\n{rules}\n\n[CURRENT CHARACTER: {scn['name']}]\n{profile}{extra}\n"
        f"[FINAL INSTRUCTION]\nRespond ONLY as {scn['name']}. Keep the response to 1-2 short sentences in a single paragraph."
    )


def call_model(model_key, system, user, temperature=None):
    with open(os.path.join(CONFIG_DIR, "models.json"), encoding="utf-8") as f:
        models = json.load(f)
    with open(os.path.join(CONFIG_DIR, "providers.json"), encoding="utf-8") as f:
        providers = json.load(f)
    entry = models[model_key]
    prov = providers[entry["provider"]]
    key = os.environ.get("SS_API_KEY") or prov.get("api_key", "")
    payload = {
        "model": entry["model"],
        "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
        "max_tokens": 200,
        "temperature": 0.8,
        "top_p": 0.9,
    }
    for k, v in (entry.get("sampling") or {}).items():
        payload[k] = v
    if temperature is not None:
        payload["temperature"] = temperature
    r = requests.post(
        prov["base_url"].rstrip("/") + "/chat/completions",
        headers={"Authorization": f"Bearer {key}", "Content-Type": "application/json"},
        json=payload,
        timeout=120,
    )
    r.raise_for_status()
    text = r.json()["choices"][0]["message"]["content"] or ""
    text = re.sub(r"<thought>.*?</thought>", "", text, flags=re.DOTALL | re.IGNORECASE)
    return text.strip().replace('"', "")


def print_report(title, replies):
    rep = voices.similarity_report(replies)
    print(f"\n=== {title}: diversity report ===")
    for k, v in rep.items():
        print(f"  {k}: {v}")
    print("  (lower jaccard / fewer repeats / fewer cliche hits = better)")


def run_mode(label, scenarios, improved, args):
    voices.init(CONFIG_DIR)
    rng = random.Random(args.seed)
    replies = []
    print(f"\n########## {label.upper()} ##########")
    for scn in scenarios:
        system = build_system(scn, improved, rng)
        user = f"Player: {scn['player']}"
        if args.dry_run:
            print(f"\n--- {scn['name']} ({scn['race']}, {scn['faction']}) ---\n{system}\n\n{user}")
            continue
        try:
            text = call_model(args.model, system, user, args.temperature)
        except Exception as e:  # keep going so one failure doesn't kill the run
            print(f"[{scn['name']}] ERROR: {e}")
            continue
        voices.record_lines(text) if improved else None
        flags = voices.find_cliches(text)
        leaks = voices.find_lore_leaks(text, voices.resolve_pool(scn["race"], scn["faction"]))
        print(f"[{scn['name']:<22}] {text}" + (f"   <cliche: {', '.join(flags)}>" if flags else "")
              + (f"   <LORE LEAK: {', '.join(leaks)}>" if leaks else ""))
        replies.append({"scenario": scn["name"], "player": scn["player"], "reply": text, "leaks": leaks})
    if not args.dry_run:
        print_report(label, [r["reply"] for r in replies])
        print(f"  lore leaks: {sum(1 for r in replies if r['leaks'])} of {len(replies)} replies")
    return replies


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--model", help="key from server/config/models.json")
    ap.add_argument("--mode", choices=["baseline", "improved", "both"], default="both")
    ap.add_argument("--scenarios", default=os.path.join(HERE, "scenarios.json"))
    ap.add_argument("--only", help="comma-separated scenario names to run")
    ap.add_argument("--temperature", type=float)
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--dry-run", action="store_true", help="print prompts, call nothing")
    ap.add_argument("--analyze", help="text file of replies (one per line); score and exit")
    ap.add_argument("--save", help="write all replies to this JSON file")
    args = ap.parse_args()

    if args.analyze:
        with open(args.analyze, encoding="utf-8") as f:
            lines = [l.strip() for l in f if l.strip()]
        voices.init(CONFIG_DIR)
        print_report(f"{args.analyze} ({len(lines)} lines)", lines)
        for l in lines:
            flags = voices.find_cliches(l)
            if flags:
                print(f"  cliche: {l}  -> {', '.join(flags)}")
        return

    if not args.dry_run and not args.model:
        ap.error("--model is required unless --dry-run or --analyze")

    with open(args.scenarios, encoding="utf-8") as f:
        scenarios = json.load(f)["scenarios"]
    if args.only:
        wanted = {n.strip().lower() for n in args.only.split(",")}
        scenarios = [s for s in scenarios if s["name"].lower() in wanted]

    out = {}
    if args.mode in ("baseline", "both"):
        out["baseline"] = run_mode("baseline", scenarios, False, args)
    if args.mode in ("improved", "both"):
        out["improved"] = run_mode("improved", scenarios, True, args)
    if args.save and not args.dry_run:
        with open(args.save, "w", encoding="utf-8") as f:
            json.dump(out, f, indent=2)
        print(f"\nSaved to {args.save}")


if __name__ == "__main__":
    main()
