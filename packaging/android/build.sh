#!/bin/sh
# Builds the Android version from Linux or macOS: dist/CapriceForever-<version>-android.apk (arm64 and x64
# phones in one file).
#   packaging/android/build.sh          .apk signed with the debug key of .NET, without password: to try it, or
#                                       for oneself
#   packaging/android/build.sh signe    .apk signed with the key of the publications (password asked)
#   packaging/android/build.sh aab      .apk and .aab (Google Play), signed with that key
# The key of the publications: packaging/android/capriceforever.keystore, made at its first use (password asked
# twice), then checked at each build (a wrong password stops the build). Variable CAPRICE_KEYSTORE_PASS: the
# password without asking it. Android refuses to update an application with an .apk signed by another key.
# Prerequisites: .NET 11 SDK (or newer: CoreCLR, the emulation at full speed), the android workload (dotnet
# workload install android) and the Android SDK and Java (dotnet build src/CapriceForever.Android
# -t:InstallAndroidDependencies -p:AcceptAndroidSDKLicenses=True -p:AndroidSdkDirectory=$HOME/android-sdk
# -p:JavaSdkDirectory=$HOME/jdk).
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

mode=debug
[ "$1" = "signe" ] && mode=release
[ "$1" = "aab" ] && mode=aab

ask() { printf "%s" "$1"; stty -echo 2>/dev/null || true; read -r answer; stty echo 2>/dev/null || true; echo; }

if [ "$mode" != debug ]; then
    keytool=$(command -v keytool || true)
    if [ -z "$keytool" ] && [ -n "$JAVA_HOME" ] && [ -x "$JAVA_HOME/bin/keytool" ]; then keytool="$JAVA_HOME/bin/keytool"; fi
    if [ -f "$keystore" ]; then
        if [ -z "$CAPRICE_KEYSTORE_PASS" ]; then ask "Mot de passe de la clé de signature : "; CAPRICE_KEYSTORE_PASS=$answer; fi
        [ -n "$CAPRICE_KEYSTORE_PASS" ] || { echo "Mot de passe vide." >&2; exit 1; }
        # a wrong password stops here, before the build
        if [ -n "$keytool" ] && ! "$keytool" -list -keystore "$keystore" -storepass "$CAPRICE_KEYSTORE_PASS" >/dev/null 2>&1; then
            echo "Mot de passe incorrect pour la clé $keystore." >&2; exit 1
        fi
    else
        [ -n "$keytool" ] || { echo "keytool (Java) introuvable : installez un JDK ou définissez JAVA_HOME." >&2; exit 1; }
        echo "Première publication signée : création de la clé $keystore"
        if [ -z "$CAPRICE_KEYSTORE_PASS" ]; then
            ask "Choisissez son mot de passe (6 caractères ou plus) : "; CAPRICE_KEYSTORE_PASS=$answer
            ask "Retapez-le : "
            [ "$answer" = "$CAPRICE_KEYSTORE_PASS" ] || { echo "Les deux mots de passe sont différents." >&2; exit 1; }
        fi
        [ -n "$CAPRICE_KEYSTORE_PASS" ] || { echo "Mot de passe vide." >&2; exit 1; }
        "$keytool" -genkeypair -v -keystore "$keystore" -alias "$alias" -keyalg RSA -keysize 2048 -validity 10000 \
            -dname "CN=Caprice Forever .NET" -storepass "$CAPRICE_KEYSTORE_PASS" -keypass "$CAPRICE_KEYSTORE_PASS"
        echo
        echo "IMPORTANT : sauvegardez cette clé et son mot de passe (hors du dépôt git). Sans elle, les versions"
        echo "suivantes ne pourront pas mettre à jour celle-ci sur les téléphones."
        echo
    fi
    export CAPRICE_KEYSTORE_PASS
fi

formats="-p:AndroidPackageFormat=apk -p:AndroidPackageFormats=apk"
[ "$mode" = aab ] && formats="-p:AndroidPackageFormat=aab -p:AndroidPackageFormats=aab%3Bapk"

rm -rf "$out"
if [ "$mode" = debug ]; then echo "== android $version (code $code), clé de débogage : publication"
else echo "== android $version (code $code), clé des publications : publication"; fi
# shellcheck disable=SC2086
if [ "$mode" = debug ]; then
    dotnet publish "$project" -c Release -o "$out" -p:DebugType=None -p:ApplicationVersion="$code" $formats
else
    dotnet publish "$project" -c Release -o "$out" -p:DebugType=None -p:ApplicationVersion="$code" $formats \
        -p:AndroidKeyStore=true -p:AndroidSigningKeyStore="$keystore" -p:AndroidSigningKeyAlias="$alias" \
        -p:AndroidSigningStorePass=env:CAPRICE_KEYSTORE_PASS -p:AndroidSigningKeyPass=env:CAPRICE_KEYSTORE_PASS
fi

dist="$root/dist"
mkdir -p "$dist"
apk=$(ls "$out"/*-Signed.apk 2>/dev/null | head -n 1)
[ -n "$apk" ] || { echo "Aucun .apk signé dans $out" >&2; exit 1; }
cp "$apk" "$dist/CapriceForever-$version-android.apk"
aab=$(ls "$out"/*-Signed.aab 2>/dev/null | head -n 1)
[ -z "$aab" ] || cp "$aab" "$dist/CapriceForever-$version-android.aab"
cp "$root/packaging/android/LISEZMOI.txt" "$dist/CapriceForever-$version-android-LISEZMOI.txt"
echo "== $dist/CapriceForever-$version-android.apk"
