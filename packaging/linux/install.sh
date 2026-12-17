#!/bin/sh
# Installation of Caprice Forever .NET (Linux).
#   ./install.sh            for the user only (~/.local), no administrator rights needed
#   sudo ./install.sh --system   for all the users (/opt/capriceforever, /usr/local/bin, /usr/local/share)
# The settings (~/CapriceForever.NET) are not touched.
set -e
here=$(dirname "$(readlink -f "$0")")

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

echo "Installation dans $app"
rm -rf "$app"
mkdir -p "$app" "$bin" "$share/applications" "$share/mime/packages"
cp -R "$here/app/." "$app/"
chmod 755 "$app/CapriceForever"
[ -d "$here/Roms" ] && cp -R "$here/Roms" "$app/"
ln -sf "$app/CapriceForever" "$bin/capriceforever"

for size in 32 64 128 256; do
    mkdir -p "$share/icons/hicolor/${size}x${size}/apps"
    cp "$here/icons/capriceforever-$size.png" "$share/icons/hicolor/${size}x${size}/apps/capriceforever.png"
done

sed "s|@EXEC@|$app/CapriceForever|g" "$here/capriceforever.desktop" > "$share/applications/capriceforever.desktop"
cp "$here/capriceforever-mime.xml" "$share/mime/packages/capriceforever.xml"

# caches of the desktop (when the tools are there)
command -v update-mime-database >/dev/null 2>&1 && update-mime-database "$share/mime" >/dev/null 2>&1 || true
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$share/applications" || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$share/icons/hicolor" || true
# the .dsk, .cdt, .sna and .cpr files opened by the emulator (double-click)
if command -v xdg-mime >/dev/null 2>&1 && [ "$1" != "--system" ]; then
    xdg-mime default capriceforever.desktop application/x-amstrad-dsk application/x-amstrad-cdt \
        application/x-amstrad-sna application/x-amstrad-cpr || true
fi

echo "Caprice Forever .NET est installé : menu des applications (Jeux), ou la commande « capriceforever »."
case ":$PATH:" in
    *":$bin:"*) ;;
    *) echo "Remarque : $bin n'est pas dans le PATH (la commande « capriceforever » ne sera trouvée qu'après l'avoir ajouté)." ;;
esac
