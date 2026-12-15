#!/bin/sh
# Régénère src/CapriceForever.Core/Generated depuis les sources C (dossier v26.10).
# Prérequis : Python 3 + 'pip install libclang==18.1.1'
set -e
cd "$(dirname "$0")"
python3 prepare_sources.py "${1:-../../v26.10}" ../build/csrc
python3 c2cs.py c2cs.json
python3 macros.py c2cs.json
python3 patches.py
