#!/usr/bin/env python3
"""
Prépare une copie normalisée des sources C de Caprice Forever pour le traducteur :
  - conversion en UTF-8 (les sources sont en Latin-1 ou UTF-8 avec BOM), fins de ligne LF
  - #include "..\\x\\y.h" -> "../x/y.h"
  - reconstitution des sous-dossiers attendus par les #include relatifs
    (l'arborescence d'origine Sources/Engine/<sous-dossier> n'est plus disponible)
Usage : python prepare_sources.py <dossier v26.10> <dossier de sortie>
"""
import os, re, sys, shutil

src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst):
    shutil.rmtree(dst)

def norm(p_in, p_out):
    b = open(p_in, 'rb').read()
    if b.startswith(b'\xef\xbb\xbf'):
        b = b[3:]
    try:
        s = b.decode('utf-8')
    except UnicodeDecodeError:
        s = b.decode('latin1')
    s = s.replace('\r\n', '\n')
    s = re.sub(r'(#\s*include\s*")([^"]+)"', lambda m: m.group(1) + m.group(2).replace('\\', '/') + '"', s)
    os.makedirs(os.path.dirname(p_out), exist_ok=True)
    open(p_out, 'w', encoding='utf-8', newline='\n').write(s)

for sub in ('Engine', 'Common', 'Windows'):
    d = os.path.join(src, sub)
    if not os.path.isdir(d):
        continue
    for f in os.listdir(d):
        if f.endswith(('.c', '.h', '.cpp')):
            norm(os.path.join(d, f), os.path.join(dst, sub, f))

# Fichiers qui incluent "../Native_CPC.h" : ils vivaient dans un sous-dossier d'Engine
eng = os.path.join(dst, 'Engine')
os.makedirs(os.path.join(eng, 'sub'), exist_ok=True)
for f in os.listdir(eng):
    p = os.path.join(eng, f)
    if f.endswith('.c') and '"../Native_CPC.h"' in open(p, encoding='utf-8').read():
        shutil.copy(p, os.path.join(eng, 'sub', f))
# Common/sub : copie de Common (fichiers qui incluent "../../Engine/...")
com = os.path.join(dst, 'Common')
os.makedirs(os.path.join(com, 'sub'), exist_ok=True)
os.makedirs(os.path.join(com, 'Tables'), exist_ok=True)
for f in os.listdir(com):
    p = os.path.join(com, f)
    if os.path.isfile(p):
        shutil.copy(p, os.path.join(com, 'sub', f))
        if f.startswith('colours_'):
            shutil.copy(p, os.path.join(com, 'Tables', f))
            if f.endswith('.h'):
                shutil.copy(p, os.path.join(eng, f))
win = os.path.join(dst, 'Windows')
if os.path.exists(os.path.join(win, 'Keyboard.c')):
    os.makedirs(os.path.join(win, 'sub'), exist_ok=True)
    for f in ('Keyboard.c', 'Keyboard.h'):
        shutil.copy(os.path.join(win, f), os.path.join(win, 'sub', f))
# Tables définies dans des en-têtes inclus par l'hôte Windows (TEmulator.cpp)
open(os.path.join(com, 'sub', '__host_tables.c'), 'w').write(
    '/* Tables defined in headers included by the Windows host (TEmulator.cpp). */\n'
    '#include "../../Engine/Native_CPC.h"\n#include "z80daa.h"\n#include "fdc_command.h"\n'
    '#include "keyboard_FR.h"\n#include "keyboard_UK.h"\n#include "keyboard_SP.h"\n')
print('Sources préparées dans', dst)
