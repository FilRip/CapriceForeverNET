#!/bin/sh
# Removal of Caprice Forever .NET (Linux), installed by install.sh.
#   ./uninstall.sh   or   sudo ./uninstall.sh --system
# The settings (~/CapriceForever.NET) are kept: delete this folder by hand to remove them too.
set -e
if [ "$1" = "--system" ]; then
    if [ "$(id -u)" != "0" ]; then echo "--system : à lancer avec sudo."; exit 1; fi
    app=/opt/capriceforever
    bin=/usr/local/bin
    share=/usr/local/share
else
    share=${XDG_DATA_HOME:-$HOME/.local/share}
    app=$share/capriceforever
    bin=$HOME/.local/bin
fi

rm -rf "$app"
[ -L "$bin/capriceforever" ] && rm -f "$bin/capriceforever"
rm -f "$share/applications/capriceforever.desktop" "$share/mime/packages/capriceforever.xml"
for size in 32 64 128 256; do rm -f "$share/icons/hicolor/${size}x${size}/apps/capriceforever.png"; done
command -v update-mime-database >/dev/null 2>&1 && update-mime-database "$share/mime" >/dev/null 2>&1 || true
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$share/applications" || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$share/icons/hicolor" || true
echo "Caprice Forever .NET est désinstallé (réglages gardés dans ~/CapriceForever.NET)."
