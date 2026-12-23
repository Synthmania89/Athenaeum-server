#!/usr/bin/env bash
# Builds the Windows and Linux apps into dist/apps/, on Linux.
#   apps/desktop/build.sh                    everything
#   apps/desktop/build.sh --only windows|linux
#   BUNDLES=deb,rpm,appimage apps/desktop/build.sh      (AppImage downloads its tools from GitHub)
# Needs: rust, node, libwebkit2gtk-4.1-dev, libayatana-appindicator3-dev, librsvg2-dev; for Windows also
#   rustup target add x86_64-pc-windows-gnu, gcc-mingw-w64-x86-64, nsis, zip.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
DIST="$HERE/../../dist/apps"
TARGET="${CARGO_TARGET_DIR:-$HERE/target}"
VERSION="$(sed -n 's/^version = "\(.*\)"/\1/p' "$HERE/Cargo.toml" | head -n 1)"
ONLY=""; [ "${1:-}" = --only ] && ONLY="$2"
mkdir -p "$DIST"; DIST="$(cd "$DIST" && pwd)"
cd "$HERE"
[ -d node_modules ] || npm ci

if [ "$ONLY" != windows ]; then
  npx tauri build --bundles "${BUNDLES:-deb,rpm}"
  find "$TARGET/release/bundle" -maxdepth 2 -type f \( -name "*_${VERSION}_*.deb" -o -name "*-${VERSION}-*.rpm" -o -name "*_${VERSION}_*.AppImage" \) -exec cp {} "$DIST/" \;
fi

if [ "$ONLY" != linux ]; then
  npx tauri build --no-bundle --target x86_64-pc-windows-gnu
  stage="$(mktemp -d)"; trap 'rm -rf "$stage"' EXIT
  cp "$TARGET/x86_64-pc-windows-gnu/release/athenaeum.exe" "$TARGET/x86_64-pc-windows-gnu/release/WebView2Loader.dll" "$stage/"
  makensis -INPUTCHARSET UTF8 -V2 -DVERSION="$VERSION" -DSRC="$stage" -DOUTFILE="$DIST/Athenaeum-$VERSION-windows-setup.exe" windows/installer.nsi
  rm -f "$DIST/Athenaeum-$VERSION-windows-portable.zip"
  (cd "$stage" && zip -q "$DIST/Athenaeum-$VERSION-windows-portable.zip" athenaeum.exe WebView2Loader.dll)
fi
ls -la "$DIST"
