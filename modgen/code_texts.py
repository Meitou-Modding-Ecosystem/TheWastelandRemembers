"""The texts TWR's C# builds for the player, for the line catalogue (line_catalogue.py code).

Interpolated strings become templates with {0} holes (LineLanguage.Shown matches the built text to them at display time and translates what
each hole held), plain strings stay as they are, and a string joined to more text with + gets a hole on that side. Log notes, play-test rows
and data keys stay English: their files, prefixes and texts are listed below.
"""
import re, glob, os

LOG = re.compile(r'\b(Log|LogError|LogWarning|Warn|Trace|Debug|Diag\w*|Control|Exception|Throw\w*|Fail|Note(?=\s*\(\s*r\b)|Journal\w*|Console\.Write\w*|PlaytestLog\.\w+|RecordHost\.Log|Problem)\s*\(')
NOT_TEXT_BEFORE = re.compile(r'(==|!=|\bcase|StartsWith\(|EndsWith\(|Contains\(|Replace\(|IndexOf\(|Equals\(|GetMethod\(|GetProperty\(|GetField\(|GetType\(|TryParse\(|nameof\(|Key\(|Split\(|Trim\w*\(|\bis|[\w\])]\[|Get\w*Value\w*\(|TryGetValue\(|Remove\(|Has\w*\(|Find\w*\(|Count\(|Matches\(|FileName|Path\.Combine\(|Prefix\s*=|\bwhen|\bor|\band)\s*$')
HOLE = re.compile(r'\{(\d+)(:[^}]*)?\}')


# Files that only log, test or report to the play-test rows.
SKIP_FILES = {'PlaytestLog.cs', 'PlayTestShortcuts.cs', 'TestCaptive.cs', 'LogTally.cs', 'ObserverEmit.cs', 'AiCompat.cs', 'PlayTestHighlights.cs',
              'PlaytestJournal.cs', 'NetBridge.cs', 'UiInput.cs', 'TransportLink.cs', 'RecapLink.cs', 'SparringLink.cs', 'UiLanguage.cs',
              'DialogueLanguage.cs', 'LineLanguage.cs', 'RecordLanguage.cs', 'FightResume.cs', 'TrophyLooks.cs', 'SettingsFile.cs',
              'PrisonerEscorts.cs', 'Thefts.cs', 'CameraWatch.cs', 'NativeHudButton.cs', 'NightlyHooks.cs', 'RecordHotkey.cs', 'Published.cs',
              'RivalOffers.cs', 'Rivals.Recovery.cs', 'GraveRules.cs'}

# Log and play-test row openings.
SKIP_PREFIXES = ('sent after the squad', '{0} was sent after', 'graves:', 'no enquiry', 'outlaw news:', 'kindness reunion lines:', 'lifecycle notices:', 'panels:', 'outlaw camp:',
                 'outpost history:', 'rivals:', 'thefts:', 'WARNING:', 'calling Rivalry Core', 'kindness remembered:', 'type a town',
                 'type the job', 'reporting a siege', 'giving up', 'build {0}', 'could not be read', ';', ', about ', ', sent ', ', in the world',
                 ', not found', ', on the road (off', ', back in', ', due back', ', waiting outside', ', arriving', ', {0} placed')

# Status words of the play-test rows, data keys and errors nobody reads in play.
SKIP_TEXTS = {
    'the journey ended before delivery', 'report delivered', 'the route was refused', 'the party could not be marked', 'the outpost is closed or gone',
    'Invalid fight progress.', 'The saved fight has no fighters.', 'Invalid fight participant count.', "WorldSnapshot.Buildings' element",
    'the enquiry reached the squad', 'ambiguous envoy party', 'the enquiry was withdrawn', 'the captive or outpost is no longer available',
    'the captive was moved to another outpost', 'envoy travelling to {0}', 'from {0} to {1}, quote {2}', 'the envoy withdrew after a lawful claim',
    'the ransom was paid and the Queen was handed over', 'The shortcut is available in play-test builds.',
    'Turn on prisoner cases, outpost history and Hive envoys first.', 'An envoy is already underway.',
    'Checking the Queen’s envoy now. The Hive envoy row shows its status.', 'no crews hunting you', 'a crew from {0}{1}{2}{3}',
    'Sequence contains no elements', 'Kindness record exceeds its saved limit.', 'A kindness deed needs a line.', '{0} came round', 'no fixture',
    '{0}{1}: {2} to {3} at {4}{5}', '(after {0} quick changes not logged)', 'held state changed', '{0}. {1} step {2}', 'LW open jobs', 'no world yet',
    'is trader', '{0} is dead, caught or with the squad', "{0}'s ground is {1:0.0} km away (reach {2} km)",
    'build {0}, but the data is {1}: reinstall the folder', 'record window closed', 'record window open (also written to log.txt)',
    'not ready yet (a moment after loading)', 'not ready yet', 'none of {0} (jailed)', 'bar lines', 'setting changed', 'save section written',
    'save section read', 'F10 test', 'news heard', 'no place', 'no text for this kind', 'already reported', 'relation turns', 'arena blows',
    "camps are off (the Squad record window's Settings tab)", 'is gone too', 'takes over in {0:0.0} days', '{0} camps for {1} living outlaws{2}',
    'in the world, {0} standing', 'in the world, no squad', 'being made by the game', 'not loaded yet', 'to be made afresh by the game',
    'held back by the game until the squad leaves (its people could not be made)', 'has taken over', 'could not be placed', 'not noticed yet',
    'no outlaw is gone yet', 'killed off screen', 'wiped out off screen', 'outlaw reprisal', 'restored after removal', 'links together',
    'is wall gate', 'power output', 'power capacity', 'gun turret', 'is interior furniture', 'is exterior furniture', 'is node',
    '{0} recorded, {1} with shelter, {2}', '{0}{1} with a first defence', 'prisoner cases are off', '{0} foreground, {1} recorded{2}',
    '{0} / {1} at {2}, cage {3}', '{0}: none yet', '{0}: out near {1}', '{0}: last {1} near {2}', 'got away',
    'raids stand aside: Kenshi Ultimate Overhaul runs raids and ambushes', 'rival offers', 'rivals recruited', 'rival recruitment',
    'defeat verified', '{0}, defeats {1}, barred {2}', 'before announcement', 'no faction', 'in a party of another faction ({0}, not {1})',
    'being carried', 'the party holds captives', 'some of their crew were taken', 'between encounters', 'no order issued',
    'none yet: no party of their own', 'waiting for a verified party', 'off screen, {0}', 'no rivals',
    'no rival yet: the first won fight that leaves someone notable alive makes one', '{0}: not told yet (the squad must walk away)',
    'rosters with their id: {0}; by name only: {1}', 'is gone', 'is to be made afresh by the game (its people are gone)',
    'is in the world without them', 'is off screen without them', 'has no matching living rival in its saved party', 'has no known roster',
    'saved, gone', 'grudge settled', 'limb lost', 'Center VCenter', 'Right VCenter', 'Top, beside',
    '{0} ({1}): {2} {3:0}  [crime {4:0}, blood {5:0}]{6}', '.ctor(string, string)', 'reputation-priced buys', 'shop reputation',
    'purchase completed', 'trader remarked', 'shop remarks', '{0}: {1} ×{2}, {3} cats paid, TWR terms at receipt {4}%',
    '{0} town owners have remarked on the squad', '{0} in {1}; buy modifier {2}% at remark', 'witness memories', '{0} recognised {1}',
    'town remarks', 'squad memory', 'shared with Living Voices', 'story status', 'cage beast talk', 'kindness reunions', 'kindness deeds',
    'Recovery diagnostics are available in play-test builds.', 'Choose a named outlaw with a recovery route and a successor.',
    '{0}: no open case in a squad cage. Switches: {1}.', '{0}. Party claims and the engine’s route are checked at dispatch.',
    '{0}; {1}, {2}; outpost {3}, {4} recorded passages{5}', 'thefts seen', 'thefts unseen', 'multiplayer', 'no open jobs',
    'player marked test point', 'Test point marked.', 'Export playtest log', 'Mark test point', 'the squad look', 'save loaded', 'new game',
    'faction roster', 'hostile faction', 'open case', 'unclaimed bounty', 'free recovery slot', 'supported faction and approach',
    'no reprisal already out', 'successor can send', 'cage at founded outpost', 'new attempt or a follow-up lead', 'source outside sight',
    'valid origin', '24 hours held', 'prisoner recovery', 'hostile slot', 'held by another party', 'release requested',
    'dialog leader', 'health unavailable', 'is taken by section', 'no bone meshes here', 'English fallback', 'bounty amount',
}
# PrisonerRecovery.cs's own status words: everything it says that starts in lower case.
LOWER_STATUS_FILES = {'PrisonerRecovery.cs', 'HiveEnvoys.cs', 'Couriers.cs', 'OutlawCamps.cs'}


# Texts built from a choice joined to more text with +, which the harvest can't put together: (a ? "x " : "y ") + more.
EXTRA = {
    'features': 'StatsPanel.cs:841',
    'A year since {0}.': 'Anniversaries.cs:56', 'Another year since {0}.': 'Anniversaries.cs:56',
    'Last reported {0}, {1}.': 'AtlasBook.cs:22', 'Last seen {0}, {1}.': 'AtlasBook.cs:22',
    '{0} (whole squad)': 'Deeds.cs:107', '{0} (outgrown)': 'Deeds.cs:1094', '{0} Not yet avenged.': 'KeepsakeText.cs:74',
    '{0} Avenged by {1}.': 'KeepsakeText.cs:74', 'Whereabouts unknown.': 'Rivals.cs:1173', 'Hunting your squad': 'Rivals.cs:1174',
    'Yours alone in multiplayer.': 'StatsPanel.cs:1419', '{0} (twice)': 'ChronicleRules.cs:18', '{0} ({1} times)': 'ChronicleRules.cs:18',
    'Everyone': 'StatsPanel.cs:847',
    'Since you last looked: {0}.': 'StatsPanel.cs', 'Day {0:0}': 'StatsPanel.cs', '{0:0} named': 'StatsPanel.cs', '{0:0} won': 'StatsPanel.cs',
    'on your map': 'Atlas.cs', 'Combat:': 'StatsPanel.cs', 'Wounds:': 'StatsPanel.cs', 'Travel:': 'StatsPanel.cs', 'Time spent:': 'StatsPanel.cs',
    'Teaching:': 'StatsPanel.cs', 'First aid:': 'StatsPanel.cs', 'Food and crafting:': 'StatsPanel.cs', 'nothing yet': 'StatsPanel.cs',
    'kill {0}': 'Deeds.cs', '{0:0} {1} killed': 'Deeds.cs', '{0:0} {1} crafted': 'Deeds.cs', '{0:0} hours {1}': 'Deeds.cs', '{0:0} days': 'Deeds.cs',
    'downed {0:0} times': 'StatsPanel.cs', 'Titles: {0}': 'PanelLines.cs', 'Sort: {0}': 'StatsPanel.cs', 'Owed: {0}': 'StatsPanel.cs', 'near {0}': 'AtlasBook.cs',
    'visited, {0}': 'Atlas.cs', 'on your map, {0}': 'Atlas.cs', 'only heard of, {0}': 'Atlas.cs', 'survive {0:0} fights with the squad': 'Notoriety.cs',
    'fighting': 'Deeds.cs', 'hauling': 'Deeds.cs', 'first aid': 'Deeds.cs', 'sneak attacks': 'Deeds.cs', 'working': 'Deeds.cs', 'learning': 'Deeds.cs',
    'teaching': 'Deeds.cs', 'looting': 'Deeds.cs', 'building': 'Deeds.cs', 'weapons': 'Deeds.cs', 'armour': 'Deeds.cs', 'the wilds': 'Deeds.cs',
    'today': 'AtlasBook.cs', 'titles': 'StatsPanel.cs', 'history': 'StatsPanel.cs', 'The squad': 'StatsPanel.cs', 'Animal companions': 'Notoriety.cs',
    'Battle-tested Companion': 'Notoriety.cs', 'Grieving': 'StatsPanel.cs', 'Recorded': 'StatsPanel.cs', 'Full': 'StatsPanel.cs', 'Light': 'StatsPanel.cs',
    'Standard': 'StatsPanel.cs', 'Roles:': 'StatsPanel.cs', 'Talk': 'StatsPanel.cs',
    # what PZA's Supply Lines sends the news board
    "Gate guards at {0} seized a smuggler's contraband shipment.": 'News.cs', 'A supply caravan carrying {0} near {1} was raided': 'News.cs',
    'A supply caravan carrying {0} near {1} was raided ({2:0} lost)': 'News.cs', 'contraband': 'News.cs', 'food': 'News.cs',
    # section heads, one-word tabs and buttons
    'Members': 'Deeds.cs', 'Squad': 'Deeds.cs', 'Legendary': 'Deeds.cs', 'new': 'StatsPanel.cs', 'Closed': 'Atlas.cs',
    'Table': 'StatsPanel.cs', 'Text': 'StatsPanel.cs', 'First': 'StatsPanel.cs', 'Last': 'StatsPanel.cs', 'Next >': 'StatsPanel.cs',
    '< Back': 'StatsPanel.cs', '< Atlas': 'StatsPanel.cs', 'Squads': 'StatsPanel.cs', 'Defaults': 'StatsPanel.cs',
}


def skipped(text, name=''):
    return text in SKIP_TEXTS or text.startswith(SKIP_PREFIXES) or (name in LOWER_STATUS_FILES and text[:1].islower())


class Lit:
    def __init__(self, parts, holes, start, end):
        self.parts, self.holes, self.start, self.end = parts, holes, start, end


def lex(s):
    """Every regular or interpolated string literal in C# source s (raw and verbatim ones skipped), nested ones included."""
    out, i, n = [], 0, len(s)
    while i < n:
        c = s[i]
        if s.startswith('//', i):
            i = s.find('\n', i); i = n if i < 0 else i; continue
        if s.startswith('/*', i):
            j = s.find('*/', i + 2); i = n if j < 0 else j + 2; continue
        if c == "'":
            j = i + 1
            while j < n and s[j] != "'":
                j += 2 if s[j] == '\\' else 1
            i = j + 1; continue
        m = re.match(r'(\$+)?"""', s[i:i + 5]) if c in '$"' else None
        if m:
            j = s.find('"""', i + m.end())
            i = n if j < 0 else j + 3
            while i < n and s[i] == '"': i += 1
            continue
        if s.startswith('@"', i) or s.startswith('$@"', i) or s.startswith('@$"', i):
            j = s.find('"', i) + 1
            while j < n:
                if s[j] == '"' and s[j + 1:j + 2] == '"': j += 2; continue
                if s[j] == '"': break
                j += 1
            i = j + 1; continue
        if s.startswith('$"', i):
            lit, i = interp(s, i, out)
            out.append(lit); continue
        if c == '"':
            j, buf = i + 1, ''
            while j < n and s[j] != '"':
                if s[j] == '\\': buf += unescape(s[j:j + 2]); j += 2; continue
                buf += s[j]; j += 1
            out.append(Lit([buf], [], i, j + 1)); i = j + 1; continue
        i += 1
    return out


def unescape(e):
    return {'\\n': '\n', '\\t': '\t', '\\"': '"', '\\\\': '\\', "\\'": "'"}.get(e, e[1:])


def interp(s, i, out):
    j, buf, parts, holes = i + 2, '', [], []
    while True:
        c = s[j]
        if c == '\\': buf += unescape(s[j:j + 2]); j += 2; continue
        if c == '{' and s[j + 1] == '{': buf += '{'; j += 2; continue
        if c == '}' and s[j + 1] == '}': buf += '}'; j += 2; continue
        if c == '"': parts.append(buf); return Lit(parts, holes, i, j + 1), j + 1
        if c == '{':
            parts.append(buf); buf = ''
            depth, k = 1, j + 1
            while depth:
                ch = s[k]
                if ch == '"' or s.startswith('$"', k):
                    sub = lex_one(s, k); out.extend(sub[0]); k = sub[1]; continue
                if ch == "'":
                    k += 1
                    while s[k] != "'": k += 2 if s[k] == '\\' else 1
                    k += 1; continue
                if ch == '{': depth += 1
                elif ch == '}': depth -= 1
                k += 1
            expr = s[j + 1:k - 1]
            fmt = ''
            m = re.search(r'(?<![:?]):([A-Za-z0-9.#]+)$', expr)
            if m and '?' not in expr.replace('?.', '').replace('??', ''): fmt = ':' + m.group(1)
            holes.append(fmt); j = k; continue
        buf += c; j += 1


def lex_one(s, k):
    """The literal starting at k (and any nested in it), and where it ends."""
    found = []
    if s.startswith('$"', k):
        lit, end = interp(s, k, found)
    else:
        j, buf = k + 1, ''
        while s[j] != '"':
            if s[j] == '\\': buf += unescape(s[j:j + 2]); j += 2; continue
            buf += s[j]; j += 1
        lit, end = Lit([buf], [], k, j + 1), j + 1
    found.append(lit)
    return found, end


def numbered(text, start=0):
    """text with its named placeholders ({town}, {outpost}) as numbered holes, in order of first appearance, from start."""
    names = []

    def number(m):
        if m.group(1) not in names:
            names.append(m.group(1))
        return '{%d}' % (names.index(m.group(1)) + start)

    return re.sub(r'\{([a-z][A-Za-z]*)\}', number, text)


def template(lit, s):
    """The literal as a catalogue text: holes numbered, a '+' joined piece before or after it as one more hole."""
    before = s[:lit.start].rstrip()
    after = s[lit.end:].lstrip()
    pre = before.endswith('+') and not before.endswith('++')
    post = after.startswith('+') and not after.startswith(('++', '+='))
    n, text = (1 if pre else 0), ('{0}' if pre else '')
    for k, p in enumerate(lit.parts):
        text += p.replace('{', '{{').replace('}', '}}') if False else p
        if k < len(lit.holes):
            text += '{%d%s}' % (n, lit.holes[k]); n += 1
    if post: text += '{%d}' % n
    if not lit.holes:                     # a plain string's own {town} placeholders, filled by Replace
        text = numbered(text, n)
    text = re.sub(r'^(!!#?|@@[^|]*\|)', '', text)
    m = re.fullmatch(r'-- (.*) --', text.strip(), re.S)
    if m: text = m.group(1)
    return text, bool(m)


def line_of(s, pos):
    a = s.rfind('\n', 0, pos) + 1
    b = s.find('\n', pos)
    return s[a:b if b >= 0 else len(s)]


# One-word texts the window or panels show on their own.
WORDS = {'Fell', 'Record', 'Places', 'Outposts', 'Prisoners', 'Rivals', 'People', 'Factions', 'News', 'twice', 'kill', 'kills', 'Titles',
         'History', 'Atlas', 'Fallen', 'visited'}

KEYLIKE = re.compile(r"^(@|[\w.-]+[:/]\S|.*\.(cs|json|txt|html|dds|glb|mesh|mod|base)\b)|[|=<>\\]|^\W*$")


def harvest(folder, skip_files=SKIP_FILES):
    found = {}
    for path in sorted(glob.glob(os.path.join(folder, '*.cs'))):
        name = os.path.basename(path)
        if name in skip_files: continue
        s = open(path, encoding='utf-8').read()
        for lit in lex(s):
            line = line_of(s, lit.start)
            head = line[:line.find(s[lit.start:lit.start + 2]) if s[lit.start:lit.start + 2] in line else 0]
            if line.lstrip().startswith(('[', '//', '///', '#')) or LOG.search(line) or 'Regex' in line: continue
            if NOT_TEXT_BEFORE.search(s[max(0, lit.start - 40):lit.start].rstrip()): continue
            if s[lit.end:].lstrip().startswith(('=>', '==', '!=')) and not lit.holes: continue
            text, framed = template(lit, s)
            text = text.strip()
            literal = HOLE.sub('', text)
            if sum(ch.isalpha() for ch in literal) < 3: continue
            if KEYLIKE.search(text) and not HOLE.fullmatch(text): continue
            if ' ' not in literal.strip() and not framed and text not in WORDS: continue
            if skipped(text, name): continue
            found.setdefault(text, f'code {name}:{s.count(chr(10), 0, lit.start) + 1}')
        # a count and its word: N(m.Kills, "kill", "kills")
        for m in re.finditer(r'\bN\([^"\n]*"([^"]+)", "([^"]+)"', s):
            for word in m.groups():
                found.setdefault('{0:0} ' + word, f'code {name}:{s.count(chr(10), 0, m.start()) + 1}')
    for text, where in EXTRA.items():
        found.setdefault(text, 'code ' + where)
    return found


