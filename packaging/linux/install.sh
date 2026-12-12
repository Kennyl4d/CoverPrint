#!/bin/sh
# Installs CoverPrint for the current user (no root needed).
# Usage: ./install.sh            install into ~/.local
#        ./install.sh --uninstall
set -eu
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
prefix=${XDG_DATA_HOME:-$HOME/.local/share}
appdir="$prefix/coverprint"
bindir="$HOME/.local/bin"
id=io.github.kennyl4d.CoverPrint

if [ "${1:-}" = "--uninstall" ]; then
    rm -rf "$appdir"
    rm -f "$bindir/coverprint" "$prefix/applications/$id.desktop" \
          "$prefix/icons/hicolor/scalable/apps/$id.svg" "$prefix/metainfo/$id.metainfo.xml"
    echo "CoverPrint removed."
    exit 0
fi

mkdir -p "$appdir" "$bindir" "$prefix/applications" "$prefix/icons/hicolor/scalable/apps" "$prefix/metainfo"
cp "$here/coverprint" "$here"/*.so "$appdir/"
ln -sf "$appdir/coverprint" "$bindir/coverprint"
sed "s|^Exec=coverprint|Exec=$appdir/coverprint|" "$here/$id.desktop" > "$prefix/applications/$id.desktop"
cp "$here/$id.svg" "$prefix/icons/hicolor/scalable/apps/$id.svg"
cp "$here/$id.metainfo.xml" "$prefix/metainfo/$id.metainfo.xml"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q "$prefix/applications" || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$prefix/icons/hicolor" || true
echo "CoverPrint installed. Launch it from your applications menu or run: coverprint"
