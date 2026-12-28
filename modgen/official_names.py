"""Kenshi's own names for its towns, factions and races in our translated lines, so a line names the place the player's map does.

    python modgen/official_names.py check      lists lines that still use another name (exit 1)
    python modgen/official_names.py apply      puts the official names in

Our translations were first made without Kenshi's translation files at hand and called Mongrel "Mongrel" in Spanish, where the map says "Chuchox"
(found on the test bench, 2026-12-27). locale/official_names.json holds, for each language, the English name, the name we used and the game's.
A name is only changed in a line whose English has it. Left out: official names that are cut short or repeat another town's (French calls both Port
North and Port South "Port du Nord"), and singular ones that don't fit a sentence. Italian has no translation of the game, so its names stay English.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
NAMES = os.path.join(HERE, "locale", "official_names.json")
LINES = os.path.join(HERE, "meitou", "LivingWastelandMeitou", "lines_%s.json")
CJK = ("zh_CN", "ja_JP", "ko_KR")

# Russian names change their endings. Each: our stem, then ending -> the official word. "" after в, на or через takes the "acc" form when there is one.
HARD = {"": "", "а": "а", "у": "у", "ом": "ом", "е": "е"}


def _hard(ours, stem):
    return ours, {k: stem + v for k, v in HARD.items()}


def _soft(ours, stem):       # Стопка, Мочалка, Акула
    k = stem[-1] in "кгх"
    return ours, {"": stem + "а", "acc": stem + "у", "а": stem + ("и" if k else "ы"), "у": stem + "е", "ом": stem + "ой", "е": stem + "е"}


def _adj(ours, first, second=("", {})):
    a = {"": "ый", "а": "ого", "у": "ому", "ом": "ым", "е": "ом"}
    return ours, {k: first + a[k] + (f" {second}{HARD[k]}" if isinstance(second, str) else "") for k in a}


RUSSIAN = dict([
    _hard("Хефт", "Груз"), _hard("Стоут", "Стоат"), _hard("Сквин", "Скуин"), _hard("Хенг", "Хэн"), _hard("Морн", "Траур"),
    _soft("Стак", "Стопк"), _soft("Баст", "Мочалк"), _soft("Шарк", "Акул"), _adj("Монгрел", "Безродн"), _adj("Блистер-Хилл", "Бугрист", "Холм"),
    ("Бринк", {"": "Грань", "а": "Грани", "у": "Грани", "ом": "Гранью", "е": "Грани"}),
    ("Спринг", {"": "Скачок", "а": "Скачка", "у": "Скачку", "ом": "Скачком", "е": "Скачке"}),
    ("Порт-Норт", {"": "Порт Север", "а": "Порта Север", "у": "Порту Север", "ом": "Портом Север", "е": "Порту Север"}),
    ("Порт-Саут", {"": "Порт Юг", "а": "Порта Юг", "у": "Порту Юг", "ом": "Портом Юг", "е": "Порту Юг"}),
])
# whole phrases whose endings carry over
RUSSIAN_PHRASES = [
    ("Holy Nation", r"Священн(ая|ой|ую|ою) (Наци[а-я]*)", r"Свят\1 \2"),
    ("United Cities", r"Объедин[её]нн(ые|ых|ым|ыми) (Город[а-я]*)", r"Союзн\1 \2"),
    ("Anti-Slaver", r"\b([Бб])орц(ы|ов|ам|ами|ах) с рабством", lambda m: ("П" if m[1] == "Б" else "п") + "ротивник" + {"ы": "и"}.get(m[2], m[2]) + " рабства"),
    ("Sho-Battai", r"Шо-Батта(?:й|я|ю|ем|е)\b", "Шо-Баттаи"),
]


def _russian(english, text):
    for name, pattern, new in RUSSIAN_PHRASES:
        if name in english:
            text = re.sub(pattern, new, text)
    return text


def _batchim(ch):
    code = ord(ch) - 0xAC00
    return code % 28 if 0 <= code < 11172 else 0


PARTICLES = [("을", "를"), ("은", "는"), ("이", "가"), ("과", "와"), ("으로", "로"), ("이랑", "랑"), ("이나", "나"), ("이야", "야"), ("이라는", "라는"), ("이라고", "라고")]


def _particle(word, after):
    """The Korean particle after a changed name, for the way the new name ends."""
    for closed, opened in PARTICLES:
        for p in (closed, opened):
            if re.match(re.escape(p) + r"(?=[\s.,!?…)]|$)", after):
                end = _batchim(word[-1])
                right = closed if end and not (closed == "으로" and end == 8) else opened
                return right, len(p)
    return "", 0


# Names of another gender or number than ours: the article before them changes too.
_TO_M = {"es_ES": [(r"\bde la $", "del "), (r"\bDe la $", "Del "), (r"\bA la $", "Al "), (r"\ba la $", "al "), (r"\bla $", "el "), (r"\bLa $", "El ")],
         "fr_FR": [(r"\bde la $", "du "), (r"\bà la $", "au "), (r"\bÀ la $", "Au "), (r"\bla $", "le "), (r"\bLa $", "Le ")],
         "pt_BR": [(r"\bda $", "do "), (r"\bna $", "no "), (r"\ba $", "o "), (r"\bA $", "O ")],
         "de_DE": [(r"\b(?:der|den) $", "das "), (r"\b(?:Der|Den) $", "Das ")]}
_ONE = [(r"\bdas $", "da "), (r"\bnas $", "na "), (r"\bàs $", "à "), (r"\bas $", "a "), (r"\bAs $", "A ")]
ARTICLES = {("es_ES", "Enjambre del Sur"): _TO_M["es_ES"], ("es_ES", "Enjambre Occidental"): _TO_M["es_ES"], ("fr_FR", "Cachot de Tengu"): _TO_M["fr_FR"],
            ("fr_FR", "Gang des Crânes"): _TO_M["fr_FR"], ("pt_BR", "Ferro-velho"): _TO_M["pt_BR"], ("de_DE", "Zentrum"): _TO_M["de_DE"],
            ("pt_BR", "União das Cidades"): _ONE,
            ("es_ES", "Gancho"): [(r"\bde $", "del "), (r"\ba $", "al "), (r"(^|[.!?] )$", r"\1El "), (r"$", "el ")],
            ("es_ES", "Fosos"): [(r"(^|[.!?] )$", r"\1Los "), (r"$", "los ")],
            ("de_DE", "Haken"): [(r"\b(I|i)n $", r"\1m "), (r"\b(B|b)ei $", r"\1eim "), (r"\bnach $", "zum "), (r"\bvon $", "vom "), (r"(^|[.!?] )$", r"\1Der "),
                                 (r"\bhält $", "hält den "), (r"$", "der ")]}


def _before(lang, text, new):
    """The text before a changed name, its article made to fit."""
    if lang == "fr_FR" and text.endswith("d'") and new[0] not in "AEÉIOUHaeéiou":
        return text[:-2] + "du "
    if lang == "fr_FR" and re.search(r"\b(?:[Dd]|[Qq]u)e $", text) and new[0] in "AEÉIOUaeéiou":
        return text[:-2] + "'"                              # la route d'Envol, parce qu'Envol
    for pattern, article in ARTICLES.get((lang, new), ()):
        changed = re.sub(pattern, article, text, count=1)
        if changed != text:
            return changed
    return text


def fix(lang, english, text, names):
    """text with the official names in place of ours, for the names its English has."""
    if lang == "ru_RU":
        text = _russian(english, text)
    here = {}
    for en, (ours, official) in names.items():
        if ours in text and re.search(r"(?<![A-Za-z])" + re.escape(en) + r"(?![a-z])", english):
            here.setdefault(ours, official)
    if not here:
        return text
    known = sorted(set(here) | set(here.values()), key=len, reverse=True)
    if lang in CJK:
        pattern = "(" + "|".join(map(re.escape, known)) + ")"
    elif lang == "ru_RU":
        pattern = r"(?<![\w-])(" + "|".join(map(re.escape, known)) + r")(ом|а|у|е)?(?![\w-])"
    else:
        pattern = r"(?<!\w)(" + "|".join(map(re.escape, known)) + r")(?!\w)"
    out, at = "", 0
    while m := re.compile(pattern).search(text, at):
        word, end = m[1], m.end()
        out += text[at:m.start()]
        if word not in here or word in here.values():
            out += m[0]
            at = end
            continue
        new = here[word]
        if lang == "ru_RU" and word in RUSSIAN:
            forms, ending = RUSSIAN[word], m[2] or ""
            if not ending and "acc" in forms and re.search(r"(?:^|\s)(?:в|на|через|про|за)\s$", text[:m.start()], re.I):
                ending = "acc"
            out += forms[ending]
        elif lang == "ru_RU" and m[2]:
            out += m[0]                                   # an ending we have no form for: left as it was
        else:
            out = _before(lang, out, new) + new
            if lang == "zh_CN" and new[-1] in "城镇村" and text[end:end + 1] in tuple("城镇村"):
                end += 1                                  # 赫夫特镇 -> 赫夫特城, not 赫夫特城镇
            if lang == "ko_KR":
                particle, length = _particle(new, text[end:])
                out += particle
                end += length
        at = end
    return out + text[at:]


def main(argv):
    if argv not in (["check"], ["apply"]):
        print(__doc__)
        return 2
    left = 0
    for lang, names in json.load(open(NAMES, encoding="utf-8")).items():
        raw = open(LINES % lang, encoding="utf-8").read()
        lines = json.loads(raw)
        fixed = {k: fix(lang, k, v, names) for k, v in lines.items()}
        changed = [k for k in lines if fixed[k] != lines[k]]
        left += len(changed)
        print(f"{lang}: {len(changed)} lines")
        if argv == ["check"]:
            for k in changed[:5]:
                print(f"  {k} | {lines[k]} | {fixed[k]}")
        elif changed:
            for indent in (0, 1, 2, None):
                if json.dumps(lines, ensure_ascii=False, indent=indent) == raw.rstrip("\n"):
                    break
            with open(LINES % lang, "w", encoding="utf-8") as fh:
                fh.write(json.dumps(fixed, ensure_ascii=False, indent=indent) + ("\n" if raw.endswith("\n") else ""))
    return 1 if argv == ["check"] and left else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
