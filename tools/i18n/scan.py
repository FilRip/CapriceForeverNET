# Lists the texts of the interface found in the C# code (candidates for the language files).
# python3 tools/i18n/scan.py [rows.json]   (from the root of the repository): one line per text found
import os, re, sys, json
sys.path.insert(0, os.path.dirname(__file__))
import cslex

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
DIRS = ['src/CapriceForever.Desktop', 'src/CapriceForever.Core', 'src/CapriceForever.Android']
SKIP = ('/obj/', '/bin/', '/Generated/')

FRENCH = re.compile(r"[éèêëàâäùûüçôöîïœÉÈÊÀÂÇÔÎ«»]|\b(le|la|les|de|des|du|un|une|est|sont|pas|et|ou|sur|dans|pour|avec|sans|au|aux|en|à|ce|cette|ces|il|elle|on|ne|plus|que|qui|par|son|sa|ses|leur|nouveau|nouvelle|fichier|fichiers|disquette|cassette|lecteur|aucun|aucune|impossible|introuvable|erreur|ouvrir|enregistrer|fermer|annuler|choisir|vitesse|touche|touches|clavier|manette|écran|ligne|lignes|octets|mémoire|adresse|valeur|taille|piste|secteur|secteurs|face|nom|type|tout|tous|aide|réglages|machine|son|pause|arrêter|lancer|démarrer)\b", re.I)

def template(lit):
    out = []; args = []
    for p in lit.parts:
        if p[0] == 'text':
            out.append(p[1])
        else:
            out.append('{%d%s}' % (len(args), p[2]))
            args.append(p[1].strip())
    return ''.join(out), args

def is_candidate(t, is_core):
    plain = re.sub(r'\{\d+[^}]*\}', '', t)
    if not re.search(r'[A-Za-zÀ-ÿ]{2}', plain): return False
    if re.match(r'^(avares|https?|file)://', t): return False
    if re.match(r'^[\w.\-*]+\.[A-Za-z0-9*]{1,4}$', t): return False                 # file names, *.dsk
    if re.match(r'^\*\.', t): return False
    if is_core:
        return bool(FRENCH.search(plain))
    if FRENCH.search(plain): return True
    if re.search(r'[a-zà-ÿ] [a-zà-ÿA-Z]', plain) and re.search(r'[a-z]', plain): return True
    if re.match(r'^[A-ZÀ-Ý][a-zà-ÿ]{2,}[ .:!?…]*$', plain): return True               # "Pause", "Annuler"
    return False

def main():
    rows = []
    for d in DIRS:
        for dp, dn, fn in os.walk(os.path.join(ROOT, d)):
            for f in fn:
                if not f.endswith('.cs'): continue
                p = os.path.join(dp, f)
                rel = os.path.relpath(p, ROOT).replace('\\', '/')
                if any(x in '/' + rel for x in SKIP): continue
                s = open(p, encoding='utf-8-sig').read()
                for lit in cslex.literals(s):
                    if re.search(r'Lang\.[TF]\(\s*$', s[max(0, lit.start - 12):lit.start]): continue   # a key
                    t, args = template(lit)
                    if is_candidate(t, 'Core' in rel):
                        line = s.count('\n', 0, lit.start) + 1
                        nested = any(p[0] == 'expr' and '"' in p[1] for p in lit.parts)
                        rows.append(dict(file=rel, line=line, start=lit.start, end=lit.end, kind=lit.kind, text=t, args=args, nested=nested))
    json.dump(rows, open(sys.argv[1] if len(sys.argv) > 1 else '/tmp/i18n_rows.json', 'w'), ensure_ascii=False, indent=0)
    for r in rows: print('%s:%d: %s' % (r['file'], r['line'], r['text'][:120].replace('\n', '\\n')))
    print(len(rows), 'textes')

main()
