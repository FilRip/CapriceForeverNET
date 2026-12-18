# Second pass of the move of the texts (those the first scan missed): /tmp/distinct2.json + /tmp/tr/c01.txt (by id),
# /tmp/tr/c02.txt (single words, by text). Merges into the language files written by apply.py.
import os, re, sys, json
sys.path.insert(0, os.path.dirname(__file__))
import cslex

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
LANGDIR = os.path.join(ROOT, 'src/CapriceForever.Core/Languages')
SEP = '‖'
CODES = ('fr', 'en', 'de', 'es')
NAMES = {'fr': 'Français', 'en': 'English', 'de': 'Deutsch', 'es': 'Español'}

def unescape_ini(s):
    out = []; i = 0
    while i < len(s):
        if s[i] == '\\' and i + 1 < len(s):
            out.append({'n': '\n', 't': '\t', 'r': '\r'}.get(s[i + 1], s[i + 1])); i += 2; continue
        out.append(s[i]); i += 1
    return ''.join(out)

def read_ini(code):
    d = {}
    sect = None
    for line in open(os.path.join(LANGDIR, code + '.ini'), encoding='utf-8').read().split('\n'):
        t = line.strip()
        if not t or t.startswith(';'): continue
        if t.startswith('['): sect = t; continue
        if sect != '[Texts]': continue
        k, v = line.split('=', 1)
        d[k.strip()] = unescape_ini(v)
    return d

values = {c: read_ini(c) for c in CODES}
by_french = {}
for k, v in values['fr'].items(): by_french.setdefault(v, k)
used = set(values['fr'])

def cs_unescape(s, verbatim=False):
    if verbatim: return s.replace('""', '"')
    out = []; i = 0
    while i < len(s):
        c = s[i]
        if c == '\\' and i + 1 < len(s):
            n = s[i + 1]
            if n == 'u': out.append(chr(int(s[i + 2:i + 6], 16))); i += 6; continue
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

def template(lit):
    out = []; args = []
    for p in lit.parts:
        if p[0] == 'text': out.append(p[1])
        else: out.append('{%d%s}' % (len(args), p[2])); args.append(p[1].strip())
    return ''.join(out), args

distinct2 = json.load(open('/tmp/distinct2.json'))
by_id = {}
for line in open('/tmp/tr/c01.txt', encoding='utf-8').read().split('\n'):
    if line.strip():
        p = line.split(SEP); by_id[distinct2[int(p[0]) - 3000]] = tuple(p[1:4])
by_word = {}
for line in open('/tmp/tr/c02.txt', encoding='utf-8').read().split('\n'):
    if line.strip():
        p = line.split(SEP); by_word[p[0]] = tuple(p[1:4])

replaced = 0
for d in ['src/CapriceForever.Desktop', 'src/CapriceForever.Core']:
    for dp, dn, fn in os.walk(os.path.join(ROOT, d)):
        if '/obj' in dp or '/bin' in dp or 'Generated' in dp: continue
        for f in fn:
            if not f.endswith('.cs') or f in ('Lang.cs', 'TrExtension.cs', 'PickedFiles.cs', 'CheatScript.cs'): continue
            path = os.path.join(dp, f)
            s = open(path, encoding='utf-8-sig').read(); raw = s
            lits = cslex.literals(s)
            for lit in sorted(lits, key=lambda l: -l.start):
                t, args = template(lit)
                pre = s[max(0, lit.start - 80):lit.start]; post = s[lit.end:lit.end + 15]
                if 'Lang.' in s[max(0, lit.start - 12):lit.start]: continue
                if t in by_id: tr = by_id[t]
                elif t in by_word and lit.kind == 'regular': tr = by_word[t]
                else: continue
                if f == 'FilesWindow.cs' and t in ('vide',): continue
                if re.search(r'\[\s*$', pre) and re.match(r'\s*\]', post): continue
                if re.search(r'WindowPlacement\.Attach\([^;]*$', pre): continue
                if re.search(r'\bcase\s+$', pre): continue
                if re.search(r'(==|!=)\s*$', pre) or re.match(r'\s*(==|!=)', post): continue
                if re.search(r'(StartsWith|EndsWith)\(\s*$', pre): continue
                verbatim = lit.kind in ('verbatim', 'interp_verbatim')
                fr = cs_unescape(t, verbatim)
                if lit.kind.startswith('interp') and not args:
                    fr = fr.replace('{{', '{').replace('}}', '}')
                if fr in by_french:
                    k = by_french[fr]
                else:
                    base = prefix_of(path) + '.' + slug(tr[0]); k = base; n = 2
                    while k in used: k = base + str(n); n += 1
                    used.add(k); by_french[fr] = k
                    values['fr'][k] = fr
                    for code, v in zip(('en', 'de', 'es'), tr):
                        values[code][k] = cs_unescape(v, verbatim)
                rep = ('Lang.F("%s", %s)' % (k, ', '.join(args))) if (lit.kind.startswith('interp') and args) else 'Lang.T("%s")' % k
                s = s[:lit.start] + rep + s[lit.end:]
                replaced += 1
            if s != raw: open(path, 'w', encoding='utf-8', newline='').write(s)
print(replaced, 'textes remplacés')

def escape(v): return v.replace('\\', '\\\\').replace('\r', '\\r').replace('\n', '\\n').replace('\t', '\\t')
for code, d in values.items():
    out = ['; Caprice Forever .NET - ' + NAMES[code],
           '; One line per text: key=text (\\n = new line). The spaces at the start and the end of a text count.',
           '; A new language: copy this file as <code>.ini (it.ini, nl.ini...), translate the texts and the name.',
           '', '[Language]', 'Name=' + NAMES[code], '', '[Texts]']
    last = None
    for k in sorted(d, key=lambda k: (k.split('.')[0], k)):
        p = k.split('.')[0]
        if p != last: out.append(''); out.append('; ' + p); last = p
        out.append(k + '=' + escape(d[k]))
    open(os.path.join(LANGDIR, code + '.ini'), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
print({c: len(d) for c, d in values.items()})
