"""After "node scenes.js <out folder>": python3 export.py <out folder>
Puts the scenes in ../web/art as small WebP files, the hats too, and the places of the eyes and lights in ../web/marks.js."""
import glob, json, os, sys
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); O = sys.argv[1].rstrip('/') + '/'; W = os.path.join(HERE, '..', 'web')
os.makedirs(os.path.join(W, 'art'), exist_ok=True)
total = 0
for f in sorted(glob.glob(O + '*.png')):
    name = os.path.basename(f)[:-4]; im = Image.open(f).convert('RGBA')
    if name == 'sheet': continue
    if name.startswith('hat-'): im = im.crop(im.getbbox()); im.thumbnail((96, 96), Image.LANCZOS)
    else: im = im.resize((280, 280), Image.LANCZOS)
    out = os.path.join(W, 'art', name + '.webp'); im.save(out, quality=74, alpha_quality=80, method=6); total += os.path.getsize(out)
marks = json.load(open(O + 'marks.json', encoding='utf-8'))
with open(os.path.join(W, 'marks.js'), 'w', encoding='utf-8', newline='\n') as f:
    f.write('// Made by art/export.py: where the eyes and the lights of each scene are [x, y, size, colour], in hundredths of the picture.\nconst MARKS = {\n')
    for k, m in marks.items(): f.write(f"  {json.dumps(k)}: {json.dumps(m, separators=(',', ':'))},\n")
    f.write('}\n')
print(len(marks), 'scenes,', total // 1024, 'KB')
