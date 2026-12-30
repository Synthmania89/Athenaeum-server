#!/bin/bash
# Installs Athenaeum Server on a real Linux with systemd, uses it, updates it and removes it. For the machine of the "Build" workflow.
#   sudo linux.sh athenaeum-server-x.run athenaeum-server_x.deb [older.run]
run="$1"; deb="$2"; old="$3"; url=http://localhost:8100; data=/var/lib/athenaeum; bad=0; jar="$(mktemp)"
ok() { if [ "$2" = 0 ]; then echo "ok    $1"; else echo "FAIL  $1  $3"; bad=$((bad+1)); fi; }
answers() { local h; for i in $(seq 60); do h="$(curl -fs "$url/api/health")" && [[ "$h" != *'"updating"'* ]] && { echo "$h"; return 0; }; sleep 1; done; return 1; }
sent() { curl -s -b "$jar" -c "$jar" -H 'Content-Type: application/json' -X "$1" "$url/$2" -d "$3"; }
account='{"username":"Ann","password":"ann-pass-1","name":"Test","language":"en"}'
if [ -n "$old" ]; then bash "$old" --yes > /dev/null; ok 'the older version installs' $?; was="$(answers | sed 's/.*"version":"\([^"]*\)".*/\1/')"; echo "      $was"; sent POST api/auth/setup "$account" > /dev/null; fi
bash "$run" --yes; ok 'the .run installs' $?
answers; ok ' and answers' $?
[ -n "$old" ] || sent POST api/auth/setup "$account" > /dev/null
curl -s -b "$jar" "$url/api/auth/state" | grep -q '"signedIn":true'; ok 'the administrator is signed in, also after an update' $?
[ "$(systemctl is-active athenaeum)" = active ]; ok 'the service runs' $?
if [ -n "$old" ] && [ "$was" != 3.0.1 ] && [ "$(printf '%s\n3.0.1\n' "$was" | sort -V | head -n 1)" = "$was" ]; then
  # The database of a version before 3.0.1 has to change: a copy is made first, which is for the server alone.
  copy="$(ls "$data"/backups/athenaeum-before-*.db 2> /dev/null)"; [ -s "$copy" ] && [ "$(stat -c %a "$copy")" = 600 ]; ok 'the database was copied before it changed' $? "$(ls -la "$data/backups" 2>&1)"
fi
sudo -u nobody ls "$data" > /dev/null 2>&1 && r=1 || r=0; ok 'the data folder is closed to the other accounts' $r "$(stat -c '%A %U' "$data")"
sudo -u nobody cat /etc/athenaeum/athenaeum.json > /dev/null 2>&1 && r=1 || r=0; ok 'the settings too' $r
[ "$(stat -c %a "$data/athenaeum.db")" = 640 ]; ok 'the database is for the server' $? "$(stat -c %a "$data/athenaeum.db")"
mkdir -p /srv/books/One && python3 - <<'P'
import zipfile,base64
j=base64.b64decode('/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/yQALCAABAAEBAREA/8wABgAQEAX/2gAIAQEAAD8A0s8g/9k=')
z=zipfile.ZipFile('/srv/books/One/One 001.cbz','w'); z.writestr('1.jpg',j); z.close()
P
sent POST api/admin/libraries '{"name":"Comics","kind":"comic","paths":["/srv/books"],"adult":false,"fetchMetadata":false,"visible":true}'; echo; sleep 8
curl -s -b "$jar" "$url/api/libraries/1/series?limit=0" | grep -q '"name":"One'; ok 'a library is made and read' $?
systemctl restart athenaeum; answers > /dev/null; ok 'it starts again' $?
bash "$run" --uninstall --yes > /dev/null; ok 'it is removed' $?; [ -f "$data/athenaeum.db" ]; ok 'the data stays' $?
apt-get install -y -q "$deb" > /dev/null; ok 'the .deb installs' $?
answers > /dev/null; ok ' and answers' $?
curl -s -b "$jar" "$url/api/auth/state" | grep -q '"signedIn":true'; ok ' with the same accounts' $?
systemd-analyze security athenaeum --no-pager | tail -1
if [ $bad != 0 ]; then echo "$bad problem(s)"; journalctl -u athenaeum --no-pager | tail -30; exit 1; fi
