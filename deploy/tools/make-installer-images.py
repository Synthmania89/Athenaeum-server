"""Installer bitmaps from the logo mask and the wordmark font (run once; the BMPs are kept in deploy/windows/assets).
NSIS: welcome/finish 164x314, header 150x57. MSI (WiX UI): dialog 493x312, banner 493x58."""
import os, sys
from PIL import Image, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'deploy', 'windows', 'assets')
LOGO = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'logo')
ACCENT = (155, 89, 182)
LIGHT = (205, 160, 230)
BG_TOP, BG_BOTTOM = (34, 18, 52), (12, 7, 20)

def gradient(w, h):
    im = Image.new('RGB', (w, h))
    px = im.load()
    for y in range(h):
        t = y / max(1, h - 1)
        c = tuple(int(BG_TOP[i] * (1 - t) + BG_BOTTOM[i] * t) for i in range(3))
        for x in range(w):
            px[x, y] = c
    return im

def art(name, width):
    """deploy/tools/logo/rainbow-a-*.png, made by logo/build.js."""
    m = Image.open(os.path.join(LOGO, name)).convert('RGBA')
    return m.resize((width, round(width * m.height / m.width)), Image.LANCZOS)

def mark(size, _=None): return art('rainbow-a-mark.png', size)

def welcome(w=164, h=314):
    im = gradient(w, h).convert('RGBA')
    im.alpha_composite(mark(150), (7, 52))
    im.alpha_composite(art('royal-word.png', 164), (0, 212))
    return im.convert('RGB')

def header(w=150, h=57):
    im = Image.new('RGBA', (w, h), (255, 255, 255, 255))
    im.alpha_composite(mark(54), (w - 56, 1))
    im.alpha_composite(art('royal-word.png', 94), (0, 17))
    return im.convert('RGB')

def msi_dialog(w=493, h=312):
    im = Image.new('RGB', (w, h), (255, 255, 255))
    im.paste(welcome(164, h), (0, 0))
    return im

def msi_banner(w=493, h=58):
    im = Image.new('RGBA', (w, h), (255, 255, 255, 255))
    im.alpha_composite(mark(54), (w - 60, 2))
    return im.convert('RGB')

os.makedirs(OUT, exist_ok=True)
welcome().save(os.path.join(OUT, 'welcome.bmp'))
header().save(os.path.join(OUT, 'header.bmp'))
msi_dialog().save(os.path.join(OUT, 'msi-dialog.bmp'))
msi_banner().save(os.path.join(OUT, 'msi-banner.bmp'))
print('ok', OUT)
