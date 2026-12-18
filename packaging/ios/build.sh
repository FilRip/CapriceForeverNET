#!/bin/bash
# iOS version of Caprice Forever .NET (iPhone, iPad): dist/CapriceForever-ios-<version>.ipa
# On a Mac only (Xcode and the "ios" workload of .NET): run by GitHub (.github/workflows/ios.yml), see LISEZMOI.txt.
#   packaging/ios/build.sh
# Without signature (default): the .ipa is signed at its installation (Sideloadly, AltStore... with an Apple ID).
# Signed: the identity and the provisioning profile installed on the Mac, given by
#   CODESIGN_KEY="Apple Development: Nom (ABCDE12345)" CODESIGN_PROVISION="Nom du profil" packaging/ios/build.sh
# APP_ID=com.exemple.caprice changes the identifier of the application (that of the profile).
set -e
cd "$(dirname "$0")/../.."

proj=src/CapriceForever.iOS/CapriceForever.iOS.csproj
version=$(sed -n 's:.*<ApplicationDisplayVersion>\(.*\)</ApplicationDisplayVersion>.*:\1:p' "$proj" | head -1)
out=dist/ios
rm -rf "$out" src/CapriceForever.iOS/bin/Release
mkdir -p "$out"

args=(-c Release -r ios-arm64 -p:BuildIpa=false)
[ -n "$APP_ID" ] && args+=("-p:ApplicationId=$APP_ID")
if [ -n "$CODESIGN_KEY" ]; then
    echo "Signature : $CODESIGN_KEY / ${CODESIGN_PROVISION:-profil automatique}"
    args+=("-p:CodesignKey=$CODESIGN_KEY")
    [ -n "$CODESIGN_PROVISION" ] && args+=("-p:CodesignProvision=$CODESIGN_PROVISION")
    suffix=""
else
    echo "Sans signature : l'application sera signée à son installation (LISEZMOI.txt)."
    args+=(-p:EnableCodeSigning=false -p:CodesignRequireProvisioningProfile=false)
    suffix="-nonsignee"
fi

echo "== Caprice Forever .NET $version pour iOS (NativeAOT, ios-arm64)"
dotnet publish "$proj" "${args[@]}"

# the application (CapriceForever.app), put in an .ipa: a zip with Payload/CapriceForever.app
app=$(find src/CapriceForever.iOS/bin/Release -type d -name "*.app" -path "*ios-arm64*" | head -1)
if [ -z "$app" ]; then echo "Application .app introuvable." >&2; exit 1; fi
echo "Application : $app ($(du -sh "$app" | cut -f1))"
mkdir -p "$out/Payload"
ditto "$app" "$out/Payload/$(basename "$app")"
ipa="dist/CapriceForever-ios-$version$suffix.ipa"
rm -f "$ipa"
(cd "$out" && ditto -c -k --sequesterRsrc --keepParent Payload "../$(basename "$ipa")")
echo "== $ipa ($(du -h "$ipa" | cut -f1))"
