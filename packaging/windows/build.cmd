@echo off
rem Builds the Windows version: dist\CapriceForever-<version>-win-x64.zip and dist\CapriceForever-<version>-win-arm64.zip
rem   packaging\windows\build.cmd                 x64 and ARM64
rem   packaging\windows\build.cmd win-arm64       one of them
setlocal enabledelayedexpansion
set ROOT=%~dp0..\..
for %%i in ("%ROOT%") do set ROOT=%%~fi
set AVALONIA_TELEMETRY_OPTOUT=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set PROJECT=%ROOT%\src\CapriceForever.Desktop\CapriceForever.Desktop.csproj
for /f "delims=" %%v in ('dotnet msbuild "%PROJECT%" -getProperty:Version') do set VERSION=%%v
set LICENSE=%ROOT%\LICENSE
if not exist "%LICENSE%" set LICENSE=%ROOT%\LICENSE.txt
set RIDS=%*
if "%RIDS%"=="" set RIDS=win-x64 win-arm64

for %%r in (%RIDS%) do (
    set OUT=%ROOT%\dist\publish\%%r
    if exist "!OUT!" rmdir /s /q "!OUT!"
    echo == %%r : publication
    dotnet publish "%PROJECT%" -c Release -r %%r --self-contained -p:DebugType=None -o "!OUT!" || exit /b 1
    dotnet run --project "%ROOT%\tools\PackWindows" -c Release -- "!OUT!" "%ROOT%\packaging\windows\LISEZMOI.txt" "%LICENSE%" "%ROOT%\dist\CapriceForever-%VERSION%-%%r.zip" "CapriceForever-%VERSION%-%%r" || exit /b 1
)
endlocal
