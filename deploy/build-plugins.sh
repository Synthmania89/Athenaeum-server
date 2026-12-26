#!/usr/bin/env bash
# Builds the plugins of this repository into dist/: one zip each, and manifest.json, the list the server's catalogue
# reads (Administration > Plugins > Repositories). Also Athenaeum-plugin-template.zip, the blank plugin.
#   deploy/build-plugins.sh [address of the folder where the zips will be]
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BASE="${1:-http://localhost}"
mkdir -p "$ROOT/dist"
for project in "$ROOT"/plugins/*/*.csproj; do
  name="$(basename "$project" .csproj)"
  version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project" | head -n 1)"
  echo "== $name $version"
  dotnet build "$project" -c Release -nologo -v quiet "-p:PathMap=$ROOT=/_"
  zip="$ROOT/dist/$name-$version.zip"
  rm -f "$zip"
  here="$(dirname "$project")"
  # In the zip: the DLL, its list of dependencies, the logo, and plugin.json with the version.
  stage="$(mktemp -d)"
  cp "$here/bin/Release/net10.0/$name.dll" "$here/bin/Release/net10.0/$name.deps.json" "$stage/"
  cp "$here"/logo.* "$stage/" 2>/dev/null || true
  python3 -c 'import json, sys; d = json.load(open(sys.argv[1], encoding="utf-8")); d["version"] = sys.argv[2]; json.dump(d, open(sys.argv[3], "w", encoding="utf-8"), indent=2, ensure_ascii=False)' \
    "$here/plugin.json" "$version" "$stage/plugin.json"
  (cd "$stage" && zip -q "$zip" ./*)
  rm -r "${stage:?}"
done
# The blank plugin, for those who make their own, with the contracts that it is built against.
echo "== Athenaeum-plugin-template"
stage="$(mktemp -d)"
mkdir "$stage/my-plugin"
(cd "$ROOT/templates/BlankPlugin" && tar c --exclude=./bin --exclude=./obj --exclude=./dist --exclude=./lib .) | tar x -C "$stage/my-plugin"
dotnet build "$ROOT/src/Athenaeum.Plugins" -c Release -nologo -v quiet -p:GenerateDocumentationFile=true "-p:NoWarn=CS1591%3BCS1573" "-p:PathMap=$ROOT=/_" -o "$stage/lib"
mkdir "$stage/my-plugin/lib"
cp "$stage"/lib/Athenaeum.Plugins.{dll,xml} "$stage/my-plugin/lib/"
rm -f "$ROOT/dist/Athenaeum-plugin-template.zip"
(cd "$stage" && zip -qr "$ROOT/dist/Athenaeum-plugin-template.zip" my-plugin)
rm -r "${stage:?}"
python3 - "$ROOT" "$BASE" <<'PY'
import datetime, hashlib, json, pathlib, shutil, sys
root, base = pathlib.Path(sys.argv[1]), sys.argv[2].rstrip('/')
out = []
for p in sorted((root / 'plugins').glob('*/plugin.json')):
    info = json.loads(p.read_text(encoding='utf-8'))
    project = next(p.parent.glob('*.csproj'))
    version = project.read_text(encoding='utf-8').split('<Version>')[1].split('</Version>')[0]
    zip_ = root / 'dist' / f'{project.stem}-{version}.zip'
    changelog = info.pop('changelog', '')
    for logo in p.parent.glob('logo.*'):
        name = f'{project.stem}{logo.suffix}'
        shutil.copy(logo, root / 'dist' / name)
        info['imageUrl'] = f'{base}/{name}'
    info['versions'] = [{
        'version': version, 'changelog': changelog, 'targetAbi': info.pop('targetAbi'),
        'sourceUrl': f'{base}/{zip_.name}', 'checksum': hashlib.md5(zip_.read_bytes()).hexdigest(), 'sha256': hashlib.sha256(zip_.read_bytes()).hexdigest(),
        'timestamp': datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'),
    }]
    out.append(info)
(root / 'dist' / 'manifest.json').write_text(json.dumps(out, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
print('manifest.json:', ', '.join(f"{i['name']} {i['versions'][0]['version']}" for i in out))
PY
