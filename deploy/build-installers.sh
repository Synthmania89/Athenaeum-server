#!/usr/bin/env bash
# Builds every Athenaeum Server installer into dist/ (run on Linux):
#   Windows: AthenaeumServer-<v>-win-x64-setup.exe (NSIS), AthenaeumServer-<v>-win-x64-<language>.msi (wixl)
#   Linux:   athenaeum-server-<v>-linux-x64.run (self-extracting), athenaeum-server_<v>_amd64.deb
# Needs: dotnet 10 SDK, node/npm, nsis (makensis), gcc-mingw-w64-x86-64 (the icon next to the clock), msitools (wixl, wixl-heat, msibuild), dpkg-deb, python3.
#   deploy/build-installers.sh            everything
#   deploy/build-installers.sh --no-web   keep the web interface already in src/AthenaeumServer/wwwroot
#   deploy/build-installers.sh --only windows|linux
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DIST="$ROOT/dist"
OUT="$ROOT/out"
WEB=1; ONLY=""
while [ $# -gt 0 ]; do
  case "$1" in --no-web) WEB=0 ;; --only) ONLY="$2"; shift ;; *) echo "unknown option $1" >&2; exit 2 ;; esac
  shift
done
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/src/AthenaeumServer/AthenaeumServer.csproj" | head -n 1)"
# 1.3.0.1 when the files of 1.3.0 were made again: what installs over what depends on it, the names of the files do not.
BUILD="$(sed -n 's:.*<AssemblyVersion>\(.*\)</AssemblyVersion>.*:\1:p' "$ROOT/src/AthenaeumServer/AthenaeumServer.csproj" | head -n 1)"
BUILD="${BUILD:-$VERSION}"
echo "Athenaeum Server $VERSION ($BUILD)"
mkdir -p "$DIST"

if [ "$WEB" = 1 ]; then
  echo "== web interface"
  (cd "$ROOT/web" && npm run build)
fi

publish() { # publish <rid>
  echo "== dotnet publish $1"
  rm -rf "$OUT/$1"
  dotnet publish "$ROOT/src/AthenaeumServer" -c Release -r "$1" --self-contained true -p:DebugType=none -o "$OUT/$1" >/dev/null
  rm -f "$OUT/$1"/*.pdb "$OUT/$1/web.config"
}

# ---------------------------------------------------------------- Windows
if [ "$ONLY" != linux ]; then
  publish win-x64
  "$ROOT/deploy/windows/tray/build.sh" "$VERSION" "$OUT/win-x64/AthenaeumTray.exe"
  echo "== setup.exe (NSIS)"
  makensis -INPUTCHARSET UTF8 -V2 -DVERSION="$VERSION" -DSRC="$OUT/win-x64" \
    -DOUTFILE="$DIST/AthenaeumServer-$VERSION-win-x64-setup.exe" "$ROOT/deploy/windows/installer.nsi"
  for lang in en fr es it pt de ru ja ar; do
    echo "== msi ($lang)"
    python3 "$ROOT/deploy/windows/msi/build-msi.py" --src "$OUT/win-x64" --version "$VERSION" --build "$BUILD" --lang "$lang" \
      --out "$DIST/AthenaeumServer-$VERSION-win-x64-$lang.msi"
  done
fi

# ---------------------------------------------------------------- Linux
if [ "$ONLY" != windows ]; then
  publish linux-x64
  chmod 755 "$OUT/linux-x64/AthenaeumServer"
  stage="$(mktemp -d)"; trap 'rm -rf "$stage"' EXIT

  echo "== .run"
  mkdir -p "$stage/run"
  cp -a "$OUT/linux-x64" "$stage/run/server"
  cp "$ROOT/deploy/linux/athenaeum.service" "$stage/run/"
  run="$DIST/athenaeum-server-$VERSION-linux-x64.run"
  sed -e "s/@VERSION@/$VERSION/g" -e "s/@ARCH@/x64/g" -e "/^#@TEXTS@/{r $ROOT/deploy/linux/texts.sh" -e 'd}' "$ROOT/deploy/linux/installer.sh" > "$run"
  tar -C "$stage/run" -czf - server athenaeum.service >> "$run"
  chmod 755 "$run"

  echo "== .deb"
  deb="$stage/deb"
  mkdir -p "$deb/DEBIAN" "$deb/opt" "$deb/lib/systemd/system" "$deb/usr/bin"
  cp -a "$OUT/linux-x64" "$deb/opt/athenaeum"
  echo "$VERSION" > "$deb/opt/athenaeum/VERSION"
  cp "$ROOT/deploy/linux/athenaeum.service" "$deb/lib/systemd/system/athenaeum.service"
  install -m 755 "$ROOT/deploy/linux/deb/athenaeum" "$deb/usr/bin/athenaeum"
  size="$(du -sk "$deb" | cut -f1)"
  sed -e "s/@VERSION@/$BUILD/" -e "s/@DEBARCH@/amd64/" -e "s/@SIZE@/$size/" "$ROOT/deploy/linux/deb/control" > "$deb/DEBIAN/control"
  install -m 755 "$ROOT/deploy/linux/deb/postinst" "$ROOT/deploy/linux/deb/prerm" "$ROOT/deploy/linux/deb/postrm" "$deb/DEBIAN/"
  find "$deb" -type d -exec chmod 755 {} +
  dpkg-deb --root-owner-group -Zxz --build "$deb" "$DIST/athenaeum-server_${VERSION}_amd64.deb" >/dev/null
fi

echo
ls -la "$DIST"
