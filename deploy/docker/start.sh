#!/bin/bash
# Entry point of the Docker image: runs the server as PUID:PGID (1000:1000 unless told otherwise), never as root.
set -e
port() { sed -n 's/.*"Urls"[^:]*:[^"]*"[^"]*:\([0-9]\{1,5\}\)[/";].*/\1/p' "$ATHENAEUM_CONFIG" 2>/dev/null | head -n 1; }

if [ "$1" = healthy ]; then
  p="$(port)"
  exec 3<> "/dev/tcp/127.0.0.1/${p:-8100}"
  printf 'GET /api/auth/state HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3
  read -r -t 4 line <&3
  [[ "$line" == *" 200 "* ]]
  exit
fi

mkdir -p "$ATHENAEUM_DATA"
if [ "$(id -u)" != 0 ]; then exec /app/AthenaeumServer "$@"; fi  # started with --user

uid="${PUID:-1000}"; gid="${PGID:-1000}"
# Once, or when the numbers change: the folder of the volume belongs to whoever runs the server.
if [ "$(stat -c %u:%g "$ATHENAEUM_DATA")" != "$uid:$gid" ]; then chown -R "$uid:$gid" "$ATHENAEUM_DATA"; fi
export HOME="$ATHENAEUM_DATA"
exec setpriv --reuid="$uid" --regid="$gid" --clear-groups /app/AthenaeumServer "$@"
