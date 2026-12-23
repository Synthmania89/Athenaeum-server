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

case "${LANG:-}${LC_ALL:-}${LC_MESSAGES:-}" in fr*|*:fr*|*fr_*) FR=1 ;; *) FR=0 ;; esac
t() { if [ "$FR" = 1 ]; then printf '%s' "$1"; else printf '%s' "$2"; fi; }
say() { printf '%s\n' "$*"; }
step() { printf '\n\033[1;36m== %s\033[0m\n' "$*"; }
warn() { printf '\033[1;33m%s\033[0m\n' "$*" >&2; }
die() { printf '\033[1;31m%s\033[0m\n' "$*" >&2; exit 1; }

usage() {
  cat <<EOF
Athenaeum Server $VERSION ($ARCH)

  sudo sh $(basename "$SELF") [options]

  -y, --yes            $(t "aucune question : met à jour une installation existante, sinon installe avec les valeurs par défaut" "no questions: updates an existing install, else installs with the defaults")
  --update             $(t "mettre à jour sans rien changer aux réglages" "update and keep every setting")
  --reconfigure        $(t "réinstaller en choisissant le dossier de données, le port et la Base URL" "install again choosing the data folder, the port and the Base URL")
  --data-dir DIR       $(t "dossier de données (défaut" "data folder (default") $DEFAULT_DATA)
  --port N             $(t "port HTTP (défaut 8100)" "HTTP port (default 8100)")
  --base-url /PREFIX   $(t "Base URL derrière un proxy, ex. /srv" "Base URL behind a reverse proxy, e.g. /srv")
  --no-firewall        $(t "ne pas ouvrir le port (ufw / firewalld)" "do not open the port (ufw / firewalld)")
  --no-start           $(t "ne pas démarrer le service" "do not start the service")
  --uninstall          $(t "désinstaller (données et réglages conservés)" "uninstall (data and settings kept)")
  --uninstall --purge  $(t "désinstaller et supprimer les données, les réglages et l'utilisateur athenaeum" "uninstall and delete the data, the settings and the athenaeum user")
  --extract DIR        $(t "extraire le programme seulement (installation portable)" "only extract the program (portable install)")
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
    *) die "$(t "Option inconnue" "Unknown option"): $1" ;;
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
  if [ "$def" = Y ]; then hint="$(t "O/n" "Y/n")"; else hint="$(t "o/N" "y/N")"; fi
  if ! interactive; then [ "$def" = Y ]; return; fi
  printf '%s [%s] ' "$q" "$hint" > /dev/tty
  read -r a < /dev/tty || a=""
  case "${a:-$def}" in [YyOo]*) return 0 ;; *) return 1 ;; esac
}

payload() { # writes the program archive (after the marker line) to stdout
  local line
  line=$(awk '/^__ATHENAEUM_PAYLOAD__$/ { print NR + 1; exit 0 }' "$SELF")
  [ -n "$line" ] || die "$(t "Archive du programme introuvable dans ce fichier" "Program archive not found in this file")"
  tail -n +"$line" "$SELF"
}

have() { command -v "$1" >/dev/null 2>&1; }
systemd_up() { [ -d /run/systemd/system ] && have systemctl; }
cfg_get() { ATHENAEUM_CONFIG="$CONF" "$PREFIX/AthenaeumServer" config get "$1" 2>/dev/null | tail -n 1; }

# ------------------------------------------------------------------ portable extract
if [ -n "$EXTRACT" ]; then
  mkdir -p "$EXTRACT"
  payload | tar -xz -C "$EXTRACT" --strip-components=1 server
  say "$(t "Programme extrait dans" "Program extracted to") $EXTRACT"
  say "$(t "Lancez" "Run") $EXTRACT/AthenaeumServer  ($(t "réglages dans" "settings in") ~/.config/athenaeum/athenaeum.json)"
  exit 0
fi

# ------------------------------------------------------------------ root
if [ "$(id -u)" -ne 0 ]; then
  if have sudo; then exec sudo -E bash "$SELF" "${ARGS[@]}"; fi
  die "$(t "Lancez l'installateur en root (sudo)." "Run the installer as root (sudo).")"
fi

# ------------------------------------------------------------------ uninstall
if [ "$MODE" = uninstall ]; then
  step "$(t "Désinstallation d'Athenaeum Server" "Removing Athenaeum Server")"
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
    if have ufw && ufw status 2>/dev/null | grep -q "^Status: active"; then ufw delete allow "$port/tcp" >/dev/null 2>&1 || true; fi
    if have firewall-cmd && firewall-cmd --state >/dev/null 2>&1; then firewall-cmd --permanent --remove-port="$port/tcp" >/dev/null 2>&1 && firewall-cmd --reload >/dev/null 2>&1 || true; fi
  fi
  rm -rf "$PREFIX" /usr/local/bin/athenaeum
  if [ "$PURGE" = 1 ]; then
    if [ -n "$data" ] && { [ -f "$data/athenaeum.db" ] || [ -f "$data/token-secret.txt" ]; }; then rm -rf "$data"; say "$(t "Données supprimées" "Data deleted"): $data"; fi
    rm -rf "$CONF_DIR"
    id "$SVC_USER" >/dev/null 2>&1 && userdel "$SVC_USER" 2>/dev/null || true
  else
    say "$(t "Données et réglages conservés" "Data and settings kept"): ${data:-$DEFAULT_DATA}, $CONF_DIR"
  fi
  say "$(t "Athenaeum Server est désinstallé." "Athenaeum Server is removed.")"
  exit 0
fi

# ------------------------------------------------------------------ checks
case "$(uname -m)" in
  x86_64|amd64) machine=x64 ;;
  aarch64|arm64) machine=arm64 ;;
  *) machine="$(uname -m)" ;;
esac
[ "$machine" = "$ARCH" ] || die "$(t "Ce paquet est pour" "This package is for") linux-$ARCH, $(t "cette machine est" "this machine is") $(uname -m)."
if have dpkg-query && dpkg-query -W -f='${Status}' athenaeum-server 2>/dev/null | grep -q "install ok installed"; then
  die "$(t "Athenaeum Server est installé avec le paquet .deb : mettez-le à jour avec le .deb (sudo apt install ./athenaeum-server_${VERSION}_amd64.deb)." "Athenaeum Server is installed from the .deb package: update it with the .deb (sudo apt install ./athenaeum-server_${VERSION}_amd64.deb).")"
fi

say "Athenaeum Server $VERSION (linux-$ARCH)"

# ------------------------------------------------------------------ existing install
OLD_VERSION=""
if [ -x "$PREFIX/AthenaeumServer" ]; then
  OLD_VERSION="$(cat "$PREFIX/VERSION" 2>/dev/null || echo "?")"
fi
if [ -n "$OLD_VERSION" ] && [ -z "$MODE" ]; then
  if [ "$OLD_VERSION" = "$VERSION" ]; then
    q="$(t "Athenaeum Server $VERSION est déjà installé dans $PREFIX. Le réinstaller (réglages et données conservés) ?" "Athenaeum Server $VERSION is already installed in $PREFIX. Install it again (settings and data kept)?")"
  else
    q="$(t "Athenaeum Server $OLD_VERSION est installé dans $PREFIX. Le mettre à jour vers $VERSION (réglages, bibliothèques et données conservés) ?" "Athenaeum Server $OLD_VERSION is installed in $PREFIX. Update it to $VERSION (settings, libraries and data kept)?")"
  fi
  if yesno "$q" Y; then MODE=update
  elif yesno "$(t "Réinstaller en choisissant d'autres réglages (dossier de données, port, Base URL) ?" "Install again with other settings (data folder, port, Base URL)?")" N; then MODE=configure
  else say "$(t "Rien n'a été modifié." "Nothing was changed.")"; exit 0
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
  if [ -z "$DATA_DIR" ]; then ask "$(t "Dossier de données (base, réglages, plugins, couvertures) :" "Data folder (database, settings, plugins, covers):")" "${cur_data:-$DEFAULT_DATA}"; DATA_DIR="$REPLY"; fi
  case "$DATA_DIR" in /*) ;; *) die "$(t "Le dossier de données doit être un chemin absolu" "The data folder must be an absolute path"): $DATA_DIR" ;; esac
  if [ -f "$DATA_DIR/athenaeum.db" ]; then say "  $(t "Données d'un Athenaeum Server précédent trouvées : elles seront utilisées." "Data of an earlier Athenaeum Server found: it will be used.")"; fi
  if [ -z "$PORT" ]; then ask "$(t "Port HTTP :" "HTTP port:")" "${cur_port:-8100}"; PORT="$REPLY"; fi
  case "$PORT" in ''|*[!0-9]*) die "$(t "Port invalide" "Invalid port"): $PORT" ;; esac
  [ "$PORT" -ge 1 ] && [ "$PORT" -le 65535 ] || die "$(t "Port invalide" "Invalid port"): $PORT"
  if [ "$BASE_SET" = 0 ]; then ask "$(t "Base URL (vide sans proxy, ex. /srv) :" "Base URL (empty without a proxy, e.g. /srv):")" "${cur_base:-}"; BASE_URL="$REPLY"; fi
fi

# ------------------------------------------------------------------ dependencies
step "$(t "Dépendances" "Dependencies")"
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
if ! ldconfig -p 2>/dev/null | grep -q "libicuuc\.so"; then
  if [ -n "$pm" ] && yesno "$(t "La bibliothèque ICU (langues, tri) manque. L'installer avec $pm ?" "The ICU library (languages, sorting) is missing. Install it with $pm?")" Y; then
    case "$pm" in apt-get) apt-get update -qq || true; pkg_install libicu-dev || pkg_install 'libicu[0-9]*' || true ;;
                  apk) pkg_install icu-libs || true ;; *) pkg_install libicu || pkg_install icu || true ;; esac
  fi
  ldconfig -p 2>/dev/null | grep -q "libicuuc\.so" || { INVARIANT=1; warn "$(t "ICU absente : le serveur tournera en mode invariant (tri sans règles de langue)." "No ICU: the server runs in invariant mode (sorting without language rules).")"; }
else say "ICU: ok"; fi
if have ffprobe; then say "ffprobe: $(command -v ffprobe)"
elif [ -x /usr/lib/jellyfin-ffmpeg/ffprobe ]; then say "ffprobe: /usr/lib/jellyfin-ffmpeg/ffprobe"
else
  if [ -n "$pm" ] && yesno "$(t "ffprobe (chapitres et durées des livres audio) manque. Installer ffmpeg ?" "ffprobe (audiobook chapters and durations) is missing. Install ffmpeg?")" Y; then pkg_install ffmpeg || warn "ffmpeg: $(t "échec, à installer plus tard" "failed, install it later")"; fi
fi

# ------------------------------------------------------------------ user
if ! id "$SVC_USER" >/dev/null 2>&1; then
  nologin="$(command -v nologin || echo /usr/sbin/nologin)"
  if have useradd; then useradd --system --home-dir "$DEFAULT_DATA" --no-create-home --shell "$nologin" "$SVC_USER"
  else adduser -S -D -H -h "$DEFAULT_DATA" -s "$nologin" "$SVC_USER"; fi
  say "$(t "Utilisateur système créé" "System user created"): $SVC_USER"
fi

# ------------------------------------------------------------------ program
step "$(t "Programme" "Program") -> $PREFIX"
if systemd_up && systemctl is-active --quiet "$UNIT" 2>/dev/null; then
  say "$(t "Arrêt du service..." "Stopping the service...")"; systemctl stop "$UNIT"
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
step "$(t "Configuration" "Configuration")"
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

# ------------------------------------------------------------------ firewall
if [ "$MODE" != update ] && [ "$FIREWALL" = 1 ]; then
  if have ufw && ufw status 2>/dev/null | grep -q "^Status: active"; then
    ufw allow "$PORT/tcp" comment 'Athenaeum Server' >/dev/null && say "ufw: $PORT/tcp $(t "ouvert" "open")"
  elif have firewall-cmd && firewall-cmd --state >/dev/null 2>&1; then
    firewall-cmd --permanent --add-port="$PORT/tcp" >/dev/null && firewall-cmd --reload >/dev/null && say "firewalld: $PORT/tcp $(t "ouvert" "open")"
  fi
fi

# ------------------------------------------------------------------ service
step "$(t "Service" "Service")"
if systemd_up; then
  sed -e "s#/opt/athenaeum#$PREFIX#g" "$tmp/athenaeum.service" > "$UNIT_FILE"
  if [ "$INVARIANT" = 1 ]; then sed -i 's#^Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1#&\nEnvironment=DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1#' "$UNIT_FILE"; fi
  # The data folder may live outside /var/lib: let the service write there.
  case "$DATA_DIR" in /etc/*|/usr/*|/boot/*) sed -i "s#^ReadWritePaths=.*#& $DATA_DIR#" "$UNIT_FILE" ;; esac
  systemctl daemon-reload
  systemctl enable "$UNIT" >/dev/null 2>&1
  if [ "$START" = 1 ]; then systemctl restart "$UNIT" || true; fi
  say "$(t "Service systemd « athenaeum » installé (démarre avec la machine)." "systemd service \"athenaeum\" installed (starts at boot).")"
else
  warn "$(t "systemd absent : pas de service. Lancez le serveur avec :" "No systemd: no service. Start the server with:")"
  warn "  sudo -u $SVC_USER ATHENAEUM_CONFIG=$CONF $PREFIX/AthenaeumServer"
  START=0
fi

# ------------------------------------------------------------------ check
if [ "$START" = 1 ]; then
  ok=0
  for _ in $(seq 1 60); do
    if have curl; then curl -fsS "http://127.0.0.1:$PORT/api/health" 2>/dev/null | grep -q Athenaeum && { ok=1; break; }
    elif have wget; then wget -qO- "http://127.0.0.1:$PORT/api/health" 2>/dev/null | grep -q Athenaeum && { ok=1; break; }
    else sleep 5; ok=1; break; fi
    sleep 1
  done
  if [ "$ok" = 1 ]; then
    ip="$(hostname -I 2>/dev/null | awk '{print $1}')"
    printf '\n\033[1;32m%s\033[0m\n' "$(t "Athenaeum Server $VERSION est en marche." "Athenaeum Server $VERSION is running.")"
    say "  $(t "Sur cette machine" "On this machine"): $URL/"
    [ -n "$ip" ] && say "  $(t "Depuis le réseau" "From the network"): ${URL/localhost/$ip}/"
    [ "$MODE" = new ] && say "  $(t "Un nouveau serveur affiche l'assistant : compte administrateur, bibliothèques." "A new server shows the wizard: administrator account, libraries.")"
    say "  $(t "Le compte « athenaeum » doit pouvoir lire vos dossiers de livres et de BD." "The \"athenaeum\" account must be able to read your book and comic folders.")"
  else
    warn "$(t "Le serveur ne répond pas. Voir : journalctl -u athenaeum -n 50" "The server is not answering. See: journalctl -u athenaeum -n 50")"
    [ -f "$CONF_DIR/startup-error.txt" ] && head -n 30 "$CONF_DIR/startup-error.txt" >&2
    exit 5
  fi
fi
say "$(t "Désinstaller" "Uninstall"): sudo sh $PREFIX/athenaeum-installer.run --uninstall"
exit 0
__ATHENAEUM_PAYLOAD__
