#!/usr/bin/env python3
"""Builds the Athenaeum Server .msi with wixl (msitools), one package per language.

    python3 build-msi.py --src out/win-x64 --version 1.3.0 --lang fr --out dist/AthenaeumServer-1.3.0-x64-fr.msi

The texts of athenaeum.wxs ({{T_...}}) come from strings.json. Both languages of one version share the
same ProductCode (they are the same product); every version gets a new one, so an older .msi is
replaced by a newer one (major upgrade).
"""
import argparse, json, os, re, shutil, subprocess, sys, tempfile, uuid
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, '..', 'assets')
NAMESPACE = uuid.UUID('d6e1a006-2926-428e-8663-eee7c0f4c8c4')  # the UpgradeCode


def render(lang):
    strings = json.load(open(os.path.join(HERE, 'strings.json'), encoding='utf-8'))[lang]
    text = open(os.path.join(HERE, 'athenaeum.wxs'), encoding='utf-8').read()

    def value(m):
        key = m.group(1)
        if key not in strings:
            sys.exit(f'missing text {key} for {lang}')
        v = escape(strings[key], {'"': '&quot;'})
        v.encode('cp1252')  # the package codepage: fail early on a character it cannot hold
        return v.replace('\n', '&#13;&#10;')

    return re.sub(r'\{\{(\w+)\}\}', value, text)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True, help='published win-x64 server folder')
    ap.add_argument('--version', required=True)
    ap.add_argument('--lang', default='fr', choices=['fr', 'en'])
    ap.add_argument('--out', required=True)
    a = ap.parse_args()

    src = os.path.abspath(a.src)
    out = os.path.abspath(a.out)
    if not os.path.isfile(os.path.join(src, 'AthenaeumServer.exe')):
        sys.exit(f'{src}/AthenaeumServer.exe not found')
    product = str(uuid.uuid5(NAMESPACE, f'athenaeum-server-{a.version}')).upper()

    work = tempfile.mkdtemp(prefix='athmsi-')
    try:
        os.symlink(src, os.path.join(work, 'src'))
        os.symlink(os.path.abspath(ASSETS), os.path.join(work, 'assets'))
        os.symlink(HERE, os.path.join(work, 'here'))
        with open(os.path.join(work, 'product.wxs'), 'w', encoding='utf-8') as f:
            f.write(render(a.lang))
        # Every published file except the two programs, which have their own components (service control, custom actions).
        files = []
        for root, _, names in os.walk(src, followlinks=True):
            for n in names:
                rel = os.path.relpath(os.path.join(root, n), src).replace(os.sep, '/')
                if rel not in ('AthenaeumServer.exe', 'AthenaeumTray.exe'):
                    files.append('src/' + rel)
        heat = subprocess.run(['wixl-heat', '-p', 'src/', '--directory-ref', 'INSTALLDIR', '--var', 'var.SRC',
                               '--component-group', 'ServerFiles', '--win64'],
                              input='\n'.join(sorted(files)) + '\n', capture_output=True, text=True, cwd=work, check=True)
        with open(os.path.join(work, 'files.wxs'), 'w', encoding='utf-8') as f:
            f.write(heat.stdout)
        cmd = ['wixl', '-a', 'x64', '--ext', 'ui', '-D', 'Win64=yes', '-D', f'Version={a.version}', '-D', 'SRC=src',
               '-D', f'ProductCode={product}', '-D', 'Assets=assets', '-D', 'Here=here',
               'product.wxs', 'files.wxs', '-o', 'out.msi']
        r = subprocess.run(cmd, cwd=work, capture_output=True, text=True)
        log = (r.stdout + r.stderr).strip()
        if r.returncode != 0 or 'CRITICAL' in log or 'libmsi_query_execute' in log or not os.path.isfile(os.path.join(work, 'out.msi')):
            sys.exit('wixl failed:\n' + log)
        # Properties set in the windows must be "secure" to reach the elevated part of the install.
        secure = 'OLDERFOUND;NEWERFOUND;EXISTINGDIR;EXISTINGVERSION;EXISTINGKIND;LEGACYIMAGE;DATADIR;PORT;BASEURL;FIREWALL;ATH_MODE;INSTALLDIR'
        subprocess.run(['msibuild', 'out.msi', '-q', f"UPDATE `Property` SET `Value` = '{secure}' WHERE `Property` = 'SecureCustomProperties'"],
                       cwd=work, check=True)
        # The icon next to the clock keeps its own file open: closed before Windows Installer looks for files in use (1400).
        # 98: a program of Windows, whose result does not matter.
        for q in ("INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES ('CloseTray', 98, 'TARGETDIR', '\"[SystemFolder]taskkill.exe\" /F /IM AthenaeumTray.exe')",
                  "INSERT INTO `InstallExecuteSequence` (`Action`, `Condition`, `Sequence`) VALUES ('CloseTray', 'EXISTINGDIR OR Installed', 1390)"):
            subprocess.run(['msibuild', 'out.msi', '-q', q], cwd=work, check=True)
        os.makedirs(os.path.dirname(out), exist_ok=True)
        shutil.move(os.path.join(work, 'out.msi'), out)
        print(f'{out}  ({os.path.getsize(out) / 1048576:.1f} MB, ProductCode {product})')
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == '__main__':
    main()
