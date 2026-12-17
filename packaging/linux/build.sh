#!/bin/sh
# Builds the Linux version: dist/CapriceForever-<version>-linux-x64.tar.gz (and linux-arm64).
#   packaging/linux/build.sh                 x64 and arm64
#   packaging/linux/build.sh linux-x64       one of them
set -e
root=$(cd "$(dirname "$0")/../.." && pwd)
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
project="$root/src/CapriceForever.Desktop/CapriceForever.Desktop.csproj"
version=$(dotnet msbuild "$project" -getProperty:Version | tr -d '\r')
license="$root/LICENSE"; [ -f "$license" ] || license="$root/LICENSE.txt"
[ $# -gt 0 ] || set -- linux-x64 linux-arm64

for rid in "$@"; do
    out="$root/dist/publish/$rid"
    rm -rf "$out"
    echo "== $rid : publication"
    dotnet publish "$project" -c Release -r "$rid" --self-contained -p:DebugType=None -o "$out"
    dotnet run --project "$root/tools/PackLinux" -c Release -- "$out" "$root/packaging/linux" "$license" \
        "$root/dist/CapriceForever-$version-$rid.tar.gz" "CapriceForever-$version-$rid"
done
