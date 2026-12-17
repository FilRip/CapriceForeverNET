@echo off
rem Builds the Linux version from Windows: dist\CapriceForever-<version>-linux-x64.tar.gz (and linux-arm64).
rem   packaging\linux\build.cmd                 x64 and arm64
rem   packaging\linux\build.cmd linux-x64       one of them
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
if "%RIDS%"=="" set RIDS=linux-x64 linux-arm64

for %%r in (%RIDS%) do (
    set OUT=%ROOT%\dist\publish\%%r
    if exist "!OUT!" rmdir /s /q "!OUT!"
    echo == %%r : publication
    dotnet publish "%PROJECT%" -c Release -r %%r --self-contained -p:DebugType=None -o "!OUT!" || exit /b 1
    dotnet run --project "%ROOT%\tools\PackLinux" -c Release -- "!OUT!" "%ROOT%\packaging\linux" "%LICENSE%" "%ROOT%\dist\CapriceForever-%VERSION%-%%r.tar.gz" "CapriceForever-%VERSION%-%%r" || exit /b 1
)
endlocal
