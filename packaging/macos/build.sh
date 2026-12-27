#!/bin/sh
# Builds the macOS version: dist/CapriceForever-<version>-osx-arm64.dmg (Apple Silicon: M1, M2...) and
# dist/CapriceForever-<version>-osx-x64.dmg (Mac Intel). Run on a Mac (or by the GitHub workflow
# .github/workflows/macos.yml); elsewhere, the .app is made and put in a .tar.gz instead of a .dmg, not signed.
#   packaging/macos/build.sh                 arm64 and x64
#   packaging/macos/build.sh osx-arm64       one of them
set -e
root=$(cd "$(dirname "$0")/../.." && pwd)
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
project="$root/src/CapriceForever.Desktop/CapriceForever.Desktop.csproj"
version=$(dotnet msbuild "$project" -getProperty:Version | tr -d '\r')
license="$root/LICENSE"; [ -f "$license" ] || license="$root/LICENSE.txt"
app_name="Caprice Forever .NET.app"
[ $# -gt 0 ] || set -- osx-arm64 osx-x64

for rid in "$@"; do
    echo "== $rid : publication"
    out="$root/dist/publish/$rid"
    rm -rf "$out"
    dotnet publish "$project" -c Release -r "$rid" --self-contained -p:DebugType=None -o "$out"

    # the application bundle: Contents/MacOS (the program), Contents/Resources (icon), Contents/Info.plist
    stage="$root/dist/macos/$rid"
    app="$stage/$app_name"
    rm -rf "$stage"
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$out/." "$app/Contents/MacOS/"
    chmod 755 "$app/Contents/MacOS/CapriceForever"
    cp "$root/packaging/macos/CapriceForever.icns" "$app/Contents/Resources/"
    sed "s/@VERSION@/$version/g" "$root/packaging/macos/Info.plist" > "$app/Contents/Info.plist"
    printf 'APPL????' > "$app/Contents/PkgInfo"

    archive="$root/dist/CapriceForever-$version-$rid"
    if command -v codesign >/dev/null 2>&1 && command -v hdiutil >/dev/null 2>&1; then
        # ad hoc signature (needed by the Macs with Apple Silicon). Every file of Contents/MacOS is taken by codesign
        # for code, the .dll of .NET too (their signature goes in extended attributes): each one is signed, the
        # program last, then the bundle (as in the guide of Avalonia for macOS). No timestamp (--timestamp=none): an
        # ad hoc signature has no use for one, and asking the server of Apple fails when the clock of the runner is
        # off ("timestamps differ by ... seconds - check your system clock")
        find "$app/Contents/MacOS" -type f ! -name CapriceForever -print0 | xargs -0 -n 50 codesign --force --timestamp=none --sign -
        codesign --force --timestamp=none --sign - "$app/Contents/MacOS/CapriceForever"
        codesign --force --timestamp=none --sign - "$app"
        codesign --verify --verbose=2 "$app"
        # the disk image: the application, a link to /Applications (installation by drag and drop), the notes
        ln -s /Applications "$stage/Applications"
        cp "$root/packaging/macos/LISEZMOI.txt" "$stage/"
        [ -f "$license" ] && cp "$license" "$stage/LICENSE.txt"
        rm -f "$archive.dmg"
        hdiutil create -volname "Caprice Forever .NET" -srcfolder "$stage" -fs HFS+ -format UDZO -ov "$archive.dmg"
        echo "$archive.dmg"
    else
        echo "(pas de codesign / hdiutil : ce n'est pas un Mac, archive .tar.gz non signée)"
        cp "$root/packaging/macos/LISEZMOI.txt" "$stage/"
        tar -czf "$archive.tar.gz" -C "$stage" .
        echo "$archive.tar.gz"
    fi
done
