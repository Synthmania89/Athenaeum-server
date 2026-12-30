"""After "npm i && node build.js ./out" in this folder: python3 export.py ./out
Puts the logo, the mascot and the icons where the web app, the program and the installers read them."""
import glob, os, sys
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); R = os.path.join(HERE, '..', '..', '..') + '/'; O = sys.argv[1].rstrip('/') + '/'
if '--avatars' in sys.argv:  # after "node avatars.js ./out": the owls people pick as their picture
    os.makedirs(R + 'web/public/avatars', exist_ok=True)
    for f in glob.glob(O + '*.png'):
        if os.path.basename(f) != 'sheet.png': Image.open(f).save(R + 'web/public/avatars/' + os.path.basename(f)[:-4] + '.webp', quality=82, alpha_quality=90, method=6)
    sys.exit()
if '--mascots' in sys.argv:  # after "node mascots.js ./out": the mascots of Enhanced
    T = R + 'plugins/Athenaeum.Enhanced/logos'; os.makedirs(T, exist_ok=True)
    for f in glob.glob(O + 'mascot-*.png'): Image.open(f).save(T + '/' + os.path.basename(f)[7:-4] + '.webp', quality=84, alpha_quality=90, method=6)
    sys.exit()
if '--icons' not in sys.argv:
    os.makedirs(R + 'web/public/logo', exist_ok=True)
    for f in [f for f in glob.glob(O + '*-[ab]-*.png') if not f.endswith('-b-small.png')] + glob.glob(O + 'owl-*.png'):
        Image.open(f).save(R + 'web/public/logo/' + os.path.basename(f)[:-4] + '.webp', quality=88, method=6)
for f in ('icon-192.png', 'icon-512.png', 'apple-touch-icon.png', 'icon-maskable.png'):
    Image.open(O + f).convert('RGB').save(R + 'web/public/' + f, optimize=True)
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
ims = [Image.open(O + f'ico-{s}.png') for s in sizes]
for p in ('web/public/favicon.ico', 'src/AthenaeumServer/athenaeum.ico', 'deploy/windows/assets/athenaeum.ico'):
    ims[-1].save(R + p, format='ICO', sizes=[(s, s) for s in sizes], append_images=ims[:-1])
Image.open(O + 'rainbow-a-mark.png').save(os.path.join(HERE, 'rainbow-a-mark.png'))
Image.open(O + 'purple-haze-b-word.png').save(os.path.join(HERE, 'royal-word.png'))
