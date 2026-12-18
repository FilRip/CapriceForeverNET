# One-time move of the texts of the code into the language files (kept for the record and for future batches).
# Input: /tmp/rows.json (scan.py), /tmp/distinct.json, translation batches /tmp/tr/*.txt (id‖en‖de‖es or id‖-),
# the XAML list /tmp/xaml.txt. Output: the code with Lang.T / Lang.F, src/CapriceForever.Core/Languages/*.ini.
import os, re, sys, json, glob
sys.path.insert(0, os.path.dirname(__file__))

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
LANGDIR = os.path.join(ROOT, 'src/CapriceForever.Core/Languages')
SEP = '‖'

rows = json.load(open('/tmp/rows.json'))
distinct = json.load(open('/tmp/distinct.json'))
tr = {}
for f in sorted(glob.glob('/tmp/tr/b*.txt')) + sorted(glob.glob('/tmp/tr/x*.txt')):
    for line in open(f, encoding='utf-8').read().split('\n'):
        if not line.strip(): continue
        parts = line.split(SEP)
        i = int(parts[0])
        tr[i] = None if parts[1] == '-' else (parts[1], parts[2], parts[3])

def cs_unescape(s, verbatim=False):
    if verbatim: return s.replace('""', '"')
    out = []; i = 0
    while i < len(s):
        c = s[i]
        if c == '\\' and i + 1 < len(s):
            n = s[i + 1]
            if n == 'u':
                out.append(chr(int(s[i + 2:i + 6], 16))); i += 6; continue
            out.append({'n': '\n', 't': '\t', 'r': '\r', '0': '\0', '"': '"', "'": "'", '\\': '\\'}.get(n, n)); i += 2; continue
        out.append(c); i += 1
    return ''.join(out)

def prefix_of(path):
    stem = os.path.basename(path)[:-3]
    if stem.startswith('MainWindow'): return 'Main'
    if stem.startswith('CpcMachine.'): stem = stem[len('CpcMachine.'):]
    stem = stem.replace('Window', '')
    return re.sub(r'[^A-Za-z0-9]', '', stem) or 'Text'

def slug(en):
    en = en.replace('_', '')
    en = re.sub(r'\{\d+[^}]*\}', ' ', en)
    words = re.findall(r'[A-Za-z0-9]+', en)
    words = [w for w in words if w.lower() not in ('the', 'a', 'an', 'of', 'to', 'in', 'on', 'at', 'and', 'or', 'for', 'is', 'by', 'it', 'its', 'be')] or words
    s = ''
    for w in words:
        if len(s) + len(w) > 36: break
        s += w[:1].upper() + w[1:]
    return s or 'Text'

# ------------------------------------------------------------------ keys
first_file = {}
first_kind = {}
for r in rows:
    t = r['text']
    first_file.setdefault(t, r['file']); first_kind.setdefault(t, r['kind'])

keys = {}          # id -> key
used = {}
def make_key(prefix, en, ident):
    k = prefix + '.' + slug(en)
    base = k; n = 2
    while k in used and used[k] != ident:
        k = base + str(n); n += 1
    used[k] = ident
    return k

for i, t in enumerate(distinct):
    if tr.get(i) is None and i not in tr and i != 15:
        print('pas de traduction pour', i, repr(t[:60])); continue
    if i == 15:
        keys[i] = make_key('ScriptInstructions', 'Help', i); continue
    if tr[i] is None: continue
    keys[i] = make_key(prefix_of(first_file[t]), tr[i][0], i)

# values per language
def decode(i, s):
    t = distinct[i]
    kind = first_kind[t]
    v = cs_unescape(s, verbatim=kind in ('verbatim', 'interp_verbatim'))
    # interpolated without hole: Lang.T, so {{ }} become plain braces
    if kind.startswith('interp') and not re.search(r'\{\d', t):
        v = v.replace('{{', '{').replace('}}', '}')
    return v

values = {'fr': {}, 'en': {}, 'de': {}, 'es': {}}
for i, k in keys.items():
    if i == 15:
        values['fr'][k] = decode(15, distinct[15])
        for code in ('en', 'de', 'es'):
            values[code][k] = open(f'/tmp/tr/help_{code}.txt', encoding='utf-8').read().rstrip('\n') + '\n'
        continue
    values['fr'][k] = decode(i, distinct[i])
    for code, s in zip(('en', 'de', 'es'), tr[i]):
        values[code][k] = decode(i, s)

# ------------------------------------------------------------------ C# code
text_id = {t: i for i, t in enumerate(distinct)}
by_file = {}
for r in rows: by_file.setdefault(r['file'], []).append(r)
replaced = 0
for f, rs in by_file.items():
    path = os.path.join(ROOT, f)
    raw = open(path, encoding='utf-8-sig').read()
    s = raw
    for r in sorted(rs, key=lambda r: -r['start']):
        i = text_id[r['text']]
        if i not in keys: continue
        pre = s[max(0, r['start'] - 80):r['start']]; post = s[r['end']:r['end'] + 15]
        if re.search(r'\[\s*$', pre) and re.match(r'\s*\]', post): continue                    # dictionary key
        if re.search(r'WindowPlacement\.Attach\([^;]*$', pre): continue                        # placement key
        if re.search(r'\bcase\s+$', pre) or re.search(r'\bIs\(\w+,\s*$', pre): continue        # command names
        if re.search(r'(==|!=)\s*$', pre) or re.match(r'\s*(==|!=)', post): continue
        if re.search(r'(StartsWith|EndsWith)\(\s*$', pre): continue
        k = keys[i]
        if r['kind'].startswith('interp') and r['args']:
            rep = 'Lang.F("%s", %s)' % (k, ', '.join(r['args']))
        else:
            rep = 'Lang.T("%s")' % k
        s = s[:r['start']] + rep + s[r['end']:]
        replaced += 1
    if s != raw:
        open(path, 'w', encoding='utf-8', newline='').write(s)
print(replaced, 'textes remplacés dans le code')

# ------------------------------------------------------------------ XAML
xaml_path = os.path.join(ROOT, 'src/CapriceForever.Desktop/Views/MainWindow.axaml')
xs = open(xaml_path, encoding='utf-8').read()
for line in open('/tmp/xaml.txt', encoding='utf-8').read().split('\n'):
    if not line.strip(): continue
    i, attr = line.split('|', 1)
    i = int(i)
    if tr.get(i) is None: continue
    name, value = attr.split('=', 1)
    value = value[1:-1]
    fr = value.replace('&amp;', '&')
    k = make_key('Menu', tr[i][0], 'x%d' % i)
    values['fr'][k] = fr
    for code, v in zip(('en', 'de', 'es'), tr[i]): values[code][k] = v
    xs = xs.replace('%s="%s"' % (name, value), '%s="{v:Tr %s}"' % (name, k))
open(xaml_path, 'w', encoding='utf-8', newline='').write(xs)

# ------------------------------------------------------------------ language files
names = {'fr': 'Français', 'en': 'English', 'de': 'Deutsch', 'es': 'Español'}
def escape(v): return v.replace('\\', '\\\\').replace('\r', '\\r').replace('\n', '\\n').replace('\t', '\\t')
os.makedirs(LANGDIR, exist_ok=True)
for code, d in values.items():
    out = ['; Caprice Forever .NET - ' + names[code],
           '; One line per text: key=text (\\n = new line). The spaces at the start and the end of a text count.',
           '; A new language: copy this file as <code>.ini (it.ini, nl.ini...), translate the texts and the name.',
           '', '[Language]', 'Name=' + names[code], '', '[Texts]']
    last = None
    for k in sorted(d, key=lambda k: (k.split('.')[0], k)):
        p = k.split('.')[0]
        if p != last:
            out.append(''); out.append('; ' + p); last = p
        out.append(k + '=' + escape(d[k]))
    open(os.path.join(LANGDIR, code + '.ini'), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
print({c: len(d) for c, d in values.items()})
