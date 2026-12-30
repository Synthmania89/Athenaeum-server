#!/usr/bin/env bash
# Athenaeum Server @VERSION@ - Linux installer (self-extracting: this script + the program after the marker line).
#
#   sudo sh athenaeum-server-@VERSION@-linux-@ARCH@.run            install, or update an existing install
#   sudo sh athenaeum-server-@VERSION@-linux-@ARCH@.run --help     options (unattended install, uninstall...)
#
# Layout: program /opt/athenaeum, settings /etc/athenaeum/athenaeum.json, data /var/lib/athenaeum (by default),
# systemd service "athenaeum" running as the "athenaeum" user.
# Started with "sh" (dash): go on with bash.
if [ -z "${BASH_VERSION:-}" ]; then exec bash "$0" "$@"; fi
set -euo pipefail

VERSION="@VERSION@"
ARCH="@ARCH@"
PREFIX=/opt/athenaeum
CONF_DIR=/etc/athenaeum
CONF="$CONF_DIR/athenaeum.json"
DEFAULT_DATA=/var/lib/athenaeum
SVC_USER=athenaeum
UNIT=athenaeum
UNIT_FILE=/etc/systemd/system/athenaeum.service
SELF="$(readlink -f "$0" 2>/dev/null || echo "$0")"
ARGS=("$@")

YES=0; MODE=""; PORT=""; DATA_DIR=""; BASE_URL=""; BASE_SET=0; FIREWALL=1; START=1; PURGE=0; EXTRACT=""

#@TEXTS@
locale="${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}"
words "${locale%%[_.@]*}"
t() { # t name -> the text in the language of the system
  local s="${TEXT[$1]}"
  s="${s//\{version\}/$VERSION}"; s="${s//\{old_version\}/${OLD_VERSION:-}}"; s="${s//\{prefix\}/$PREFIX}"; s="${s//\{pm\}/${pm:-}}"
  printf '%s' "$s"
}
say() { printf '%s\n' "$*"; }
step() { printf '\n\033[1;36m== %s\033[0m\n' "$*"; }
warn() { printf '\033[1;33m%s\033[0m\n' "$*" >&2; }
die() { printf '\033[1;31m%s\033[0m\n' "$*" >&2; exit 1; }

usage() {
  cat <<EOF
Athenaeum Server $VERSION ($ARCH)

  sudo sh $(basename "$SELF") [options]

  -y, --yes            $(t yes)
  --update             $(t update)
  --reconfigure        $(t reconfigure)
  --data-dir DIR       $(t datadir) $DEFAULT_DATA)
  --port N             $(t port)
  --base-url /PREFIX   $(t baseurl)
  --no-firewall        $(t nofirewall)
  --no-start           $(t nostart)
  --uninstall          $(t uninstall)
  --uninstall --purge  $(t purge)
  --extract DIR        $(t extract)
EOF
}

while [ $# -gt 0 ]; do
  case "$1" in
    -y|--yes) YES=1 ;;
    --update) MODE=update ;;
    --reconfigure) MODE=configure ;;
    --data-dir) DATA_DIR="${2:?}"; shift ;;
    --data-dir=*) DATA_DIR="${1#*=}" ;;
    --port) PORT="${2:?}"; shift ;;
    --port=*) PORT="${1#*=}" ;;
    --base-url) BASE_URL="${2-}"; BASE_SET=1; shift ;;
    --base-url=*) BASE_URL="${1#*=}"; BASE_SET=1 ;;
    --no-firewall) FIREWALL=0 ;;
    --no-start) START=0 ;;
    --uninstall) MODE=uninstall ;;
    --purge) PURGE=1 ;;
    --extract) EXTRACT="${2:?}"; shift ;;
    -h|--help) usage; exit 0 ;;
    *) die "$(t unknown): $1" ;;
  esac
  shift
done

# Questions go to the terminal, so that "curl ... | sudo bash" style runs can still answer them.
interactive() { [ "$YES" = 0 ] && { : < /dev/tty; } 2>/dev/null; }
ask() { # ask "question" default -> answer in $REPLY
  local q="$1" def="$2"
  REPLY="$def"
  interactive || return 0
  printf '%s [%s] ' "$q" "$def" > /dev/tty
  read -r REPLY < /dev/tty || REPLY=""
  [ -n "$REPLY" ] || REPLY="$def"
}
yesno() { # yesno "question" Y|N -> 0 for yes
  local q="$1" def="$2" hint a
  if [ "$def" = Y ]; then hint="$(t yesno_y)"; else hint="$(t yesno_n)"; fi
  if ! interactive; then [ "$def" = Y ]; return; fi
  printf '%s [%s] ' "$q" "$hint" > /dev/tty
  read -r a < /dev/tty || a=""
  case "${a:-$def}" in [YyOoSsJj]*) return 0 ;; *) return 1 ;; esac
}

payload() { # writes the program archive (after the marker line) to stdout
  local line
  line=$(awk '/^__ATHENAEUM_PAYLOAD__$/ { print NR + 1; exit 0 }' "$SELF")
  [ -n "$line" ] || die "$(t noarchive)"
  tail -n +"$line" "$SELF"
}

have() { command -v "$1" >/dev/null 2>&1; }
systemd_up() { [ -d /run/systemd/system ] && have systemctl; }
cfg_get() { ATHENAEUM_CONFIG="$CONF" "$PREFIX/AthenaeumServer" config get "$1" 2>/dev/null | tail -n 1; }

# ------------------------------------------------------------------ portable extract
if [ -n "$EXTRACT" ]; then
  mkdir -p "$EXTRACT"
  payload | tar -xz -C "$EXTRACT" --strip-components=1 server
  say "$(t extracted) $EXTRACT"
  say "$(t run) $EXTRACT/AthenaeumServer  ($(t settingsin) ~/.config/athenaeum/athenaeum.json)"
  exit 0
fi

# ------------------------------------------------------------------ root
if [ "$(id -u)" -ne 0 ]; then
  if have sudo; then exec sudo -E bash "$SELF" "${ARGS[@]}"; fi
  die "$(t needroot)"
fi

# ------------------------------------------------------------------ uninstall
if [ "$MODE" = uninstall ]; then
  step "$(t removing)"
  data=""; port=""
  if [ -x "$PREFIX/AthenaeumServer" ]; then data="$(cfg_get DataDir || true)"; port="$(cfg_get port || true)"; fi
  # Program already gone (second run, --purge): read the settings file itself.
  [ -n "$data" ] || data="$(sed -n 's/.*"DataDir"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$CONF" 2>/dev/null | head -n 1)"
  [ -n "$data" ] || data="$DEFAULT_DATA"
  [ -n "$port" ] || port="$(sed -n 's/.*"Urls"[[:space:]]*:[[:space:]]*"[^"]*:\([0-9][0-9]*\).*/\1/p' "$CONF" 2>/dev/null | head -n 1)"
  if systemd_up; then
    systemctl disable --now "$UNIT" 2>/dev/null || true
    rm -f "$UNIT_FILE"; systemctl daemon-reload || true
  fi
  if [ -n "$port" ]; then
    if have ufw && ufw status 2>/dev/null | grep "^Status: active" > /dev/null; then ufw delete allow "$port/tcp" >/dev/null 2>&1 || true; fi
    if have firewall-cmd && firewall-cmd --state >/dev/null 2>&1; then firewall-cmd --permanent --remove-port="$port/tcp" >/dev/null 2>&1 && firewall-cmd --reload >/dev/null 2>&1 || true; fi
  fi
  rm -rf "$PREFIX" /usr/local/bin/athenaeum
  if [ "$PURGE" = 1 ]; then
    if [ -n "$data" ] && { [ -f "$data/athenaeum.db" ] || [ -f "$data/token-secret.txt" ]; }; then rm -rf "$data"; say "$(t deleted): $data"; fi
    rm -rf "$CONF_DIR"
    id "$SVC_USER" >/dev/null 2>&1 && userdel "$SVC_USER" 2>/dev/null || true
  else
    say "$(t kept): ${data:-$DEFAULT_DATA}, $CONF_DIR"
  fi
  say "$(t removed)"
  exit 0
fi

# ------------------------------------------------------------------ checks
case "$(uname -m)" in
  x86_64|amd64) machine=x64 ;;
  aarch64|arm64) machine=arm64 ;;
  *) machine="$(uname -m)" ;;
esac
[ "$machine" = "$ARCH" ] || die "$(t packagefor) linux-$ARCH, $(t machineis) $(uname -m)."
if have dpkg-query && dpkg-query -W -f='${Status}' athenaeum-server 2>/dev/null | grep "install ok installed" > /dev/null; then
  die "$(t isdeb)"
fi

say "Athenaeum Server $VERSION (linux-$ARCH)"

# ------------------------------------------------------------------ existing install
OLD_VERSION=""
if [ -x "$PREFIX/AthenaeumServer" ]; then
  OLD_VERSION="$(cat "$PREFIX/VERSION" 2>/dev/null || echo "?")"
fi
if [ -n "$OLD_VERSION" ] && [ -z "$MODE" ]; then
  if [ "$OLD_VERSION" = "$VERSION" ]; then
    q="$(t same)"
  else
    q="$(t older)"
  fi
  if yesno "$q" Y; then MODE=update
  elif yesno "$(t again)" N; then MODE=configure
  else say "$(t nothing)"; exit 0
  fi
fi
[ -n "$MODE" ] || MODE=new
if [ "$MODE" = update ] && [ -z "$OLD_VERSION" ]; then MODE=new; fi
# Options given on the command line are settings to apply.
if [ "$MODE" = update ] && { [ -n "$PORT" ] || [ -n "$DATA_DIR" ] || [ "$BASE_SET" = 1 ]; }; then MODE=configure; fi

# ------------------------------------------------------------------ settings
if [ "$MODE" != update ]; then
  cur_data=""; cur_port=""; cur_base=""
  if [ -f "$CONF" ] && [ -x "$PREFIX/AthenaeumServer" ]; then
    cur_data="$(cfg_get DataDir)"; cur_port="$(cfg_get port)"; cur_base="$(cfg_get BaseUrl)"
  fi
  if [ -z "$DATA_DIR" ]; then ask "$(t askdata)" "${cur_data:-$DEFAULT_DATA}"; DATA_DIR="$REPLY"; fi
  case "$DATA_DIR" in /*) ;; *) die "$(t absolute): $DATA_DIR" ;; esac
  if [ -f "$DATA_DIR/athenaeum.db" ]; then say "  $(t founddata)"; fi
  if [ -z "$PORT" ]; then ask "$(t askport)" "${cur_port:-8100}"; PORT="$REPLY"; fi
  case "$PORT" in ''|*[!0-9]*) die "$(t badport): $PORT" ;; esac
  [ "$PORT" -ge 1 ] && [ "$PORT" -le 65535 ] || die "$(t badport): $PORT"
  if [ "$BASE_SET" = 0 ]; then ask "$(t askbase)" "${cur_base:-}"; BASE_URL="$REPLY"; fi
fi

# ------------------------------------------------------------------ dependencies
step "$(t deps)"
pm=""
for p in apt-get dnf yum zypper pacman apk; do if have "$p"; then pm="$p"; break; fi; done
pkg_install() {
  case "$pm" in
    apt-get) DEBIAN_FRONTEND=noninteractive apt-get install -y "$@" ;;
    dnf|yum) "$pm" install -y "$@" ;;
    zypper) zypper --non-interactive install "$@" ;;
    pacman) pacman -S --noconfirm "$@" ;;
    apk) apk add "$@" ;;
    *) return 1 ;;
  esac
}
INVARIANT=0
# (Never "| grep -q" here: with pipefail, grep leaving early makes the whole line fail, and what is there looks missing.)
has_icu() { ldconfig -p 2>/dev/null | grep "libicuuc\.so" > /dev/null; }
if ! has_icu; then
  if [ -n "$pm" ] && yesno "$(t askicu)" Y; then
    case "$pm" in apt-get) apt-get update -qq || true; pkg_install libicu-dev || pkg_install 'libicu[0-9]*' || true ;;
                  apk) pkg_install icu-libs || true ;; *) pkg_install libicu || pkg_install icu || true ;; esac
  fi
  has_icu || { INVARIANT=1; warn "$(t noicu)"; }
else say "ICU: ok"; fi

# ------------------------------------------------------------------ user
if ! id "$SVC_USER" >/dev/null 2>&1; then
  nologin="$(command -v nologin || echo /usr/sbin/nologin)"
  if have useradd; then useradd --system --home-dir "$DEFAULT_DATA" --no-create-home --shell "$nologin" "$SVC_USER"
  else adduser -S -D -H -h "$DEFAULT_DATA" -s "$nologin" "$SVC_USER"; fi
  say "$(t usercreated): $SVC_USER"
fi

# ------------------------------------------------------------------ program
step "$(t program) -> $PREFIX"
if systemd_up && systemctl is-active --quiet "$UNIT" 2>/dev/null; then
  say "$(t stopping)"; systemctl stop "$UNIT"
fi
pkill -x AthenaeumServer 2>/dev/null || true
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
payload | tar -xz -C "$tmp"
rm -rf "$PREFIX.new"; mkdir -p "$PREFIX.new"
cp -a "$tmp/server/." "$PREFIX.new/"
# The script part alone (no program inside): enough to uninstall later.
sed '/^__ATHENAEUM_PAYLOAD__$/q' "$SELF" > "$PREFIX.new/athenaeum-installer.run"
echo "$VERSION" > "$PREFIX.new/VERSION"
chown -R root:root "$PREFIX.new"; chmod -R go-w "$PREFIX.new"; chmod 755 "$PREFIX.new/AthenaeumServer"
if [ -d "$PREFIX" ]; then rm -rf "$PREFIX.old"; mv "$PREFIX" "$PREFIX.old"; fi
mv "$PREFIX.new" "$PREFIX"; rm -rf "$PREFIX.old"
cat > /usr/local/bin/athenaeum <<EOF
#!/bin/sh
# Athenaeum Server commands with the machine settings: athenaeum setup --port 8200, athenaeum config get url...
ATHENAEUM_CONFIG=$CONF exec $PREFIX/AthenaeumServer "\$@"
EOF
chmod 755 /usr/local/bin/athenaeum

# ------------------------------------------------------------------ configuration
step "$(t config)"
mkdir -p "$CONF_DIR"
args=(setup --log "$CONF_DIR/setup.log")
if [ "$MODE" != update ]; then args+=(--data-dir "$DATA_DIR" --port "$PORT" --base-url "$BASE_URL"); fi
[ -f "$CONF" ] || [ "$MODE" != update ] || args+=(--data-dir "$DEFAULT_DATA")
ATHENAEUM_CONFIG="$CONF" "$PREFIX/AthenaeumServer" "${args[@]}"
DATA_DIR="$(cfg_get DataDir)"; PORT="$(cfg_get port)"; URL="$(cfg_get url)"
mkdir -p "$DATA_DIR"
# The service account owns its settings and its data (not the libraries: give it read access to them).
chown -R "$SVC_USER:$SVC_USER" "$CONF_DIR"
if [ "$(stat -c %U "$DATA_DIR")" != "$SVC_USER" ] || [ "$MODE" != update ]; then chown -R "$SVC_USER:$SVC_USER" "$DATA_DIR"; fi
for d in MetadataDir CacheDir; do v="$(cfg_get "$d")"; if [ -n "$v" ]; then mkdir -p "$v"; chown "$SVC_USER:$SVC_USER" "$v"; fi; done
chmod 750 "$CONF_DIR"
# The accounts, the key of the sessions and the keys of the sources are in there: not for everybody on this machine.
chmod o-rwx "$DATA_DIR"

# ------------------------------------------------------------------ firewall
if [ "$MODE" != update ] && [ "$FIREWALL" = 1 ]; then
  if have ufw && ufw status 2>/dev/null | grep "^Status: active" > /dev/null; then
    ufw allow "$PORT/tcp" comment 'Athenaeum Server' >/dev/null && say "ufw: $PORT/tcp $(t open)"
  elif have firewall-cmd && firewall-cmd --state >/dev/null 2>&1; then
    firewall-cmd --permanent --add-port="$PORT/tcp" >/dev/null && firewall-cmd --reload >/dev/null && say "firewalld: $PORT/tcp $(t open)"
  fi
fi

# ------------------------------------------------------------------ service
step "$(t service)"
if systemd_up; then
  sed -e "s#/opt/athenaeum#$PREFIX#g" "$tmp/athenaeum.service" > "$UNIT_FILE"
  if [ "$INVARIANT" = 1 ]; then sed -i 's#^Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1#&\nEnvironment=DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1#' "$UNIT_FILE"; fi
  # The data folder may live outside /var/lib: let the service write there.
  case "$DATA_DIR" in /etc/*|/usr/*|/boot/*) sed -i "s#^ReadWritePaths=.*#& $DATA_DIR#" "$UNIT_FILE" ;; esac
  systemctl daemon-reload
  systemctl enable "$UNIT" >/dev/null 2>&1
  if [ "$START" = 1 ]; then systemctl restart "$UNIT" || true; fi
  say "$(t systemd)"
else
  warn "$(t nosystemd)"
  warn "  sudo -u $SVC_USER ATHENAEUM_CONFIG=$CONF $PREFIX/AthenaeumServer"
  START=0
fi

# ------------------------------------------------------------------ check
if [ "$START" = 1 ]; then
  ok=0
  n=0
  while [ "$n" -lt 60 ]; do
    if have curl; then said="$(curl -fsS "http://127.0.0.1:$PORT/api/health" 2>/dev/null || true)"
    elif have wget; then said="$(wget -qO- "http://127.0.0.1:$PORT/api/health" 2>/dev/null || true)"
    else sleep 5; ok=1; break; fi
    case "$said" in
      *'"status":"updating"'*) n=0 ;;  # the database of an older version is being updated: that takes the time it takes
      *Athenaeum*) ok=1; break ;;
      *) n=$((n + 1)) ;;
    esac
    sleep 1
  done
  if [ "$ok" = 1 ]; then
    ip="$(hostname -I 2>/dev/null | awk '{print $1}')"
    printf '\n\033[1;32m%s\033[0m\n' "$(t running)"
    say "  $(t thismachine): $URL/"
    [ -n "$ip" ] && say "  $(t network): ${URL/localhost/$ip}/"
    [ "$MODE" = new ] && say "  $(t wizard)"
    say "  $(t canread)"
  else
    warn "$(t noanswer)"
    [ -f "$CONF_DIR/startup-error.txt" ] && head -n 30 "$CONF_DIR/startup-error.txt" >&2
    exit 5
  fi
fi
say "$(t howtoremove): sudo sh $PREFIX/athenaeum-installer.run --uninstall"
exit 0
__ATHENAEUM_PAYLOAD__
