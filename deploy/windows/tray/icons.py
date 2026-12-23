"""The three icons next to the clock, from the icon of the program: python3 icons.py
running: the owl. busy: the owl with an orange dot. stopped: a grey owl with a red dot."""
import os
from PIL import Image, ImageDraw, ImageEnhance
HERE = os.path.dirname(os.path.abspath(__file__))
source = Image.open(os.path.join(HERE, '..', 'assets', 'athenaeum.ico'))
sizes = [16, 20, 24, 32, 40, 48, 64]
def frame(size, colour, grey):
    im = source.ico.getimage((size, size)).convert('RGBA')
    if grey:
        a = im.getchannel('A'); im = ImageEnhance.Brightness(im.convert('L').convert('RGB')).enhance(1.05).convert('RGBA'); im.putalpha(a)
    if colour:
        k = 8; dot = Image.new('RGBA', (size * k, size * k)); d = ImageDraw.Draw(dot); r = size * k * .25; c = size * k - r - k * .2
        d.ellipse((c - r, c - r, c + r, c + r), fill='#14101f'); r *= .72; d.ellipse((c - r, c - r, c + r, c + r), fill=colour)
        im.alpha_composite(dot.resize((size, size), Image.LANCZOS))
    return im
for name, colour, grey in (('running', None, False), ('busy', '#ffab1f', False), ('stopped', '#ff3b45', True)):
    frames = [frame(s, colour, grey) for s in sizes]
    frames[-1].save(os.path.join(HERE, name + '.ico'), format='ICO', sizes=[(s, s) for s in sizes], append_images=frames[:-1])
