#!/usr/bin/env python3
"""Builds the Athenaeum Server .msi with wixl (msitools), one package per language.

    python3 build-msi.py --src out/win-x64 --version 1.3.0 --lang fr --out dist/AthenaeumServer-1.3.0-x64-fr.msi

The texts of athenaeum.wxs ({{T_...}}) come from strings.json. All the languages of one version share the
same ProductCode (they are the same product); every version gets a new one, so an older .msi is
replaced by a newer one (major upgrade).

A package holds one Windows code page. wixl writes the western one (1252); for the other alphabets the package
is made with marks in place of the texts, its code page is set, then the texts take the place of the marks.
"""
import argparse, json, os, re, shutil, subprocess, sys, tempfile, uuid
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, '..', 'assets')
CODEPAGES = {'ru': 1251, 'ja': 932, 'ar': 1256}  # every other language: 1252
NAMESPACE = uuid.UUID('d6e1a006-2926-428e-8663-eee7c0f4c8c4')  # the UpgradeCode


def render(strings, codepage):
    text = open(os.path.join(HERE, 'athenaeum.wxs'), encoding='utf-8').read()

    def value(m):
        key = m.group(1)
        if key not in strings:
            sys.exit(f'missing text {key}')
        strings[key].encode(f'cp{codepage}')  # fail early on a character that the package cannot hold
        if codepage != 1252 and key != 'Lang':
            return f'~{key}~'
        v = escape(strings[key], {'"': '&quot;'})
        return v.replace('\n', '&#13;&#10;')

    return re.sub(r'\{\{(\w+)\}\}', value, text)


def translate(msi, strings, codepage, lang, work):
    """Sets the code page of the package, then puts the texts where the marks are."""
    tables = subprocess.run(['msiinfo', 'tables', msi], capture_output=True, text=True, check=True).stdout.split()
    found = {}
    for table in tables:  # (exporting "Binary" and "Icon" also writes their pictures in the current folder: the work folder)
        raw = subprocess.run(['msiinfo', 'export', msi, table], capture_output=True, check=True, cwd=work).stdout.lstrip(b'\0')
        if b'~T_' in raw or lang == 'ar' and table in ('Dialog', 'Control'):
            found[table] = raw.decode('utf-8')
    idt = os.path.join(work, 'table.idt')

    def load(text):
        with open(idt, 'w', encoding='utf-8', newline='') as f:
            f.write(text)
        subprocess.run(['msibuild', msi, '-i', idt], check=True)

    load(f'\r\n\r\n{codepage}\t_ForceCodepage\r\n')
    for table, text in found.items():
        names, types, key, body = text.split('\r\n', 3)
        names = names.split('\t')
        rows, row = [], ''
        for line in body.split('\r\n'):  # a text of several lines is written as it is: put its lines together again
            row = f'{row}\x11\x19{line}' if row else line
            if row.count('\t') >= len(names) - 1:
                rows.append(row.split('\t'))
                row = ''
        for n, cells in enumerate(rows):
            cells[:] = [re.sub(r'~(T_\w+)~', lambda m: strings[m.group(1)].replace('\n', '\x11\x19'), c) for c in cells]
            if table == 'Shortcut':  # short name | long name
                i = names.index('Name')
                cells[i] = f'ATHEN{n}|{cells[i].split("|")[-1]}'
            if lang == 'ar':  # written from right to left; the paths, the port and the pictures stay as they are
                if table == 'Dialog':
                    i = names.index('Attributes')
                    cells[i] = str(int(cells[i]) | 896)
                elif table == 'Control' and cells[names.index('Type')] in ('Text', 'PushButton', 'CheckBox'):
                    i = names.index('Attributes')
                    cells[i] = str(int(cells[i]) | 224)
        load('\r\n'.join(['\t'.join(names), types, key] + ['\t'.join(c) for c in rows]) + '\r\n')


def main():
    languages = json.load(open(os.path.join(HERE, 'strings.json'), encoding='utf-8'))
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True, help='published win-x64 server folder')
    ap.add_argument('--version', required=True)
    ap.add_argument('--build', help='the version with the number of a release that was made again, such as 1.3.0.1: it replaces the first one')
    ap.add_argument('--lang', default='en', choices=list(languages))
    ap.add_argument('--out', required=True)
    a = ap.parse_args()

    src = os.path.abspath(a.src)
    out = os.path.abspath(a.out)
    if not os.path.isfile(os.path.join(src, 'AthenaeumServer.exe')):
        sys.exit(f'{src}/AthenaeumServer.exe not found')
    product = str(uuid.uuid5(NAMESPACE, f'athenaeum-server-{a.build or a.version}')).upper()

    work = tempfile.mkdtemp(prefix='athmsi-')
    try:
        os.symlink(src, os.path.join(work, 'src'))
        os.symlink(os.path.abspath(ASSETS), os.path.join(work, 'assets'))
        os.symlink(HERE, os.path.join(work, 'here'))
        with open(os.path.join(work, 'product.wxs'), 'w', encoding='utf-8') as f:
            f.write(render(languages[a.lang], CODEPAGES.get(a.lang, 1252)))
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
        if a.lang in CODEPAGES:
            translate(os.path.join(work, 'out.msi'), languages[a.lang], CODEPAGES[a.lang], a.lang, work)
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
