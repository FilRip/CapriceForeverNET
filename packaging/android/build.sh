#!/bin/sh
# Builds the Android version from Linux or macOS: dist/CapriceForever-<version>-android.apk (arm64 and x64
# phones in one file), signed with the key packaging/android/capriceforever.keystore (made at the first build).
#   packaging/android/build.sh              .apk (to install directly, to put on a web site...)
#   packaging/android/build.sh aab          .apk and .aab (Google Play)
# Prerequisites: .NET 11 SDK (or newer: CoreCLR, the emulation at full speed), the android workload (dotnet workload install android) and the Android SDK and Java
# (dotnet build src/CapriceForever.Android -t:InstallAndroidDependencies -p:AcceptAndroidSDKLicenses=True
#  -p:AndroidSdkDirectory=$HOME/android-sdk -p:JavaSdkDirectory=$HOME/jdk).
# The password of the key: variable CAPRICE_KEYSTORE_PASS, or asked.
set -e
root=$(cd "$(dirname "$0")/../.." && pwd)
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
project="$root/src/CapriceForever.Android/CapriceForever.Android.csproj"
keystore="$root/packaging/android/capriceforever.keystore"
alias=capriceforever
out="$root/dist/publish/android"

if ! dotnet workload list | grep -Eiq '^(android|maui)'; then
    echo "La charge de travail android de .NET n'est pas installée : sudo dotnet workload install android" >&2
    exit 1
fi

# version: that of the application; the version code of Android (which must grow from one publication to the
# next) is made from it: 1.3 -> 10300, 1.3.2 -> 10302
version=$(dotnet msbuild "$project" -getProperty:ApplicationDisplayVersion | tr -d '\r')
code=$(echo "$version" | awk -F. '{ print $1 * 10000 + $2 * 100 + $3 }')

if [ -z "$CAPRICE_KEYSTORE_PASS" ]; then
    printf "Mot de passe de la clé de signature (6 caractères ou plus) : "
    stty -echo 2>/dev/null || true
    read -r CAPRICE_KEYSTORE_PASS
    stty echo 2>/dev/null || true
    echo
fi
[ -n "$CAPRICE_KEYSTORE_PASS" ] || { echo "Mot de passe vide." >&2; exit 1; }
export CAPRICE_KEYSTORE_PASS

# the key: made once, then always the same (Android refuses an update signed with another key)
if [ ! -f "$keystore" ]; then
    keytool=$(command -v keytool || true)
    if [ -z "$keytool" ] && [ -n "$JAVA_HOME" ] && [ -x "$JAVA_HOME/bin/keytool" ]; then keytool="$JAVA_HOME/bin/keytool"; fi
    [ -n "$keytool" ] || { echo "keytool (Java) introuvable : installez un JDK ou définissez JAVA_HOME." >&2; exit 1; }
    echo "== Création de la clé de signature : $keystore"
    "$keytool" -genkeypair -v -keystore "$keystore" -alias "$alias" -keyalg RSA -keysize 2048 -validity 10000 \
        -dname "CN=Caprice Forever .NET" -storepass "$CAPRICE_KEYSTORE_PASS" -keypass "$CAPRICE_KEYSTORE_PASS"
    echo
    echo "IMPORTANT : sauvegardez cette clé et son mot de passe (hors du dépôt git). Sans elle, les versions"
    echo "suivantes ne pourront pas mettre à jour celle-ci sur les téléphones."
    echo
fi

formats="-p:AndroidPackageFormat=apk -p:AndroidPackageFormats=apk"
[ "$1" = "aab" ] && formats="-p:AndroidPackageFormat=aab -p:AndroidPackageFormats=aab%3Bapk"

rm -rf "$out"
echo "== android $version (code $code) : publication"
# shellcheck disable=SC2086
dotnet publish "$project" -c Release -o "$out" -p:DebugType=None \
    -p:ApplicationVersion="$code" $formats \
    -p:AndroidKeyStore=true -p:AndroidSigningKeyStore="$keystore" -p:AndroidSigningKeyAlias="$alias" \
    -p:AndroidSigningStorePass=env:CAPRICE_KEYSTORE_PASS -p:AndroidSigningKeyPass=env:CAPRICE_KEYSTORE_PASS

dist="$root/dist"
mkdir -p "$dist"
apk=$(ls "$out"/*-Signed.apk 2>/dev/null | head -n 1)
[ -n "$apk" ] || { echo "Aucun .apk signé dans $out" >&2; exit 1; }
cp "$apk" "$dist/CapriceForever-$version-android.apk"
aab=$(ls "$out"/*-Signed.aab 2>/dev/null | head -n 1)
[ -z "$aab" ] || cp "$aab" "$dist/CapriceForever-$version-android.aab"
cp "$root/packaging/android/LISEZMOI.txt" "$dist/CapriceForever-$version-android-LISEZMOI.txt"
echo "== $dist/CapriceForever-$version-android.apk"
