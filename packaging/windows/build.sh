#!/bin/sh
# Builds the Windows version from Linux or macOS: dist/CapriceForever-<version>-win-x64.zip (and win-arm64).
# Built outside Windows, CapriceForever.exe has no icon nor version in its properties (the .NET SDK can only
# write them on Windows): for a version to distribute, prefer packaging\windows\build.cmd on Windows.
#   packaging/windows/build.sh                 x64 and ARM64
#   packaging/windows/build.sh win-arm64       one of them
set -e
root=$(cd "$(dirname "$0")/../.." && pwd)
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
project="$root/src/CapriceForever.Desktop/CapriceForever.Desktop.csproj"
version=$(dotnet msbuild "$project" -getProperty:Version | tr -d '\r')
license="$root/LICENSE"; [ -f "$license" ] || license="$root/LICENSE.txt"
[ $# -gt 0 ] || set -- win-x64 win-arm64

for rid in "$@"; do
    out="$root/dist/publish/$rid"
    rm -rf "$out"
    echo "== $rid : publication"
    dotnet publish "$project" -c Release -r "$rid" --self-contained -p:DebugType=None -o "$out"
    dotnet run --project "$root/tools/PackWindows" -c Release -- "$out" "$root/packaging/windows/LISEZMOI.txt" "$license" \
        "$root/dist/CapriceForever-$version-$rid.zip" "CapriceForever-$version-$rid"
done
