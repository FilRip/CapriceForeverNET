@echo off
rem Régénère src\CapriceForever.Core\Generated depuis les sources C (dossier v26.10).
rem Prérequis : Python 3 + "pip install libclang==18.1.1"
cd /d "%~dp0"
if "%~1"=="" (set SRC=..\..\v26.10) else (set SRC=%~1)
python prepare_sources.py "%SRC%" ..\build\csrc || exit /b 1
python c2cs.py c2cs.json || exit /b 1
python macros.py c2cs.json || exit /b 1
python patches.py || exit /b 1
