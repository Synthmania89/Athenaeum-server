#!/usr/bin/env bash
# The icon next to the clock, AthenaeumTray.exe (needs gcc-mingw-w64-x86-64):
#   deploy/windows/tray/build.sh <version> <AthenaeumTray.exe>
set -euo pipefail
cd "$(dirname "$0")"
work="$(mktemp -d)"; trap 'rm -r "$work"' EXIT
x86_64-w64-mingw32-windres -DVERSION_NUMBERS="${1//./,},0" -DVERSION_TEXT="\\\"$1\\\"" tray.rc -O coff -o "$work/tray.res"
x86_64-w64-mingw32-gcc -municode -mwindows -Os -s -Wall -Wextra -Wno-missing-field-initializers -Wno-cast-function-type -static-libgcc -o "$work/tray.exe" tray.c "$work/tray.res" \
  -ladvapi32 -lshell32 -lshlwapi -lcomctl32 -lgdi32 -lole32 -luser32
mv "$work/tray.exe" "$2"
