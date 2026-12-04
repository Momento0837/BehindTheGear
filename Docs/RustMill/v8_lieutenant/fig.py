"""Tiny pixel figure kit in the gang's style: flat 2-3 tone blocks, light from the front-left, no outlines."""
from PIL import Image, ImageDraw
P = {'hair': (67, 41, 3), 'hair_d': (48, 29, 2), 'hair_h': (92, 60, 16),
     'w': (242, 229, 213), 's': (230, 213, 194), 'd': (206, 188, 168),
     'k': (216, 190, 159), 'm': (206, 178, 145), 'n': (189, 163, 132), 'nd': (160, 134, 104),
     'red': (130, 52, 52), 'red_d': (94, 36, 36), 'red_h': (156, 70, 66),
     'p': (59, 59, 59), 'q': (43, 44, 43), 'bl': (30, 30, 30), 'ch': (78, 76, 74),
     'boot': (79, 55, 19), 'boot_d': (57, 38, 9), 'lace': (84, 71, 57), 'tan': (114, 97, 78), 'tan_h': (138, 120, 98),
     'lea_h': (98, 68, 36), 'lea': (74, 50, 24), 'lea_d': (52, 34, 14),
     'iron_h': (150, 146, 140), 'iron': (112, 108, 104), 'iron_d': (72, 70, 68),
     'brass': (176, 137, 63), 'brass_d': (138, 106, 46),
     'wood_h': (132, 94, 54), 'wood': (104, 72, 40), 'wood_d': (76, 50, 24),
     'fur_h': (128, 112, 92), 'fur': (100, 86, 70), 'fur_d': (72, 60, 48),
     'oliv_h': (104, 100, 78), 'oliv': (82, 78, 60), 'oliv_d': (60, 57, 44)}


class Fig:
    def __init__(self, w=120, h=112):
        self.W, self.H = w, h
        self.im = Image.new('RGBA', (w, h), (0, 0, 0, 0))
        self.p = self.im.load()

    def _m(self, draw):
        m = Image.new('L', (self.W, self.H), 0); draw(ImageDraw.Draw(m)); return m

    def px(self, x, y, c):
        if 0 <= x < self.W and 0 <= y < self.H: self.p[x, y] = P[c] + (255,)

    def get(self, x, y):
        return self.p[x, y] if 0 <= x < self.W and 0 <= y < self.H else (0, 0, 0, 0)

    def fill(self, pts, c):
        self.im.paste(P[c] + (255,), (0, 0), self._m(lambda d: d.polygon(pts, fill=255)))

    def ell(self, box, c):
        self.im.paste(P[c] + (255,), (0, 0), self._m(lambda d: d.ellipse(box, fill=255)))

    def line(self, a, b, c, w=1):
        self.im.paste(P[c] + (255,), (0, 0), self._m(lambda d: d.line([a, b], fill=255, width=w)))

    def rect(self, x0, y0, x1, y1, c):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1): self.px(x, y, c)

    def shade(self, pts, light, mid, dark, lf=.30, rf=.28):
        """Fill a shape in three vertical bands per row: lit front (left), body, shaded back (right)."""
        m = self._m(lambda d: d.polygon(pts, fill=255)); mp = m.load()
        bb = m.getbbox()
        if not bb: return
        for y in range(bb[1], bb[3]):
            xs = [x for x in range(bb[0], bb[2]) if mp[x, y]]
            if not xs: continue
            x0, x1 = xs[0], xs[-1]; n = x1 - x0 + 1
            for x in xs:
                t = (x - x0) / max(1, n - 1)
                self.px(x, y, light if (t < lf and light) else dark if (t > 1 - rf and dark) else mid)

    def recolor(self, box, src, dst):
        x0, y0, x1, y1 = box
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                if self.get(x, y)[:3] == P[src]: self.px(x, y, dst)


def mosin(f, butt, muzzle, back=None):
    """Mosin-style rifle from butt to muzzle: wood stock and long forestock, iron receiver with the bolt knob,
    barrel bands, the bare barrel and its front sight. Thickness 3-5 px."""
    import math
    (x0, y0), (x1, y1) = butt, muzzle
    L = math.hypot(x1 - x0, y1 - y0); ux, uy = (x1 - x0) / L, (y1 - y0) / L; nx, ny = -uy, ux
    if ny < 0 or (ny == 0 and nx < 0): nx, ny = -nx, -ny             # 'down' side of the rifle
    def at(t, o): return x0 + ux * L * t + nx * o, y0 + uy * L * t + ny * o
    def band(t0, t1, o0, o1, c):
        f.fill([at(t0, o0), at(t1, o0), at(t1, o1), at(t0, o1)], c)
    band(0, .035, -3.6, 4.6, 'wood_d')                            # butt plate
    f.fill([at(.035, -3.4), at(.21, -2.0), at(.21, 2.2), at(.035, 4.6)], 'wood')
    f.fill([at(.035, -3.4), at(.21, -2.0), at(.21, -.8), at(.035, -1.8)], 'wood_h')
    f.fill([at(.035, 3.0), at(.21, 1.2), at(.21, 2.2), at(.035, 4.6)], 'wood_d')
    band(.21, .28, -1.8, 1.9, 'wood')                              # wrist
    band(.21, .28, .9, 1.9, 'wood_d')
    band(.28, .39, -2.0, 1.6, 'iron')                              # receiver
    band(.28, .39, -2.0, -.8, 'iron_h')
    band(.31, .37, 1.6, 3.6, 'iron_d')                             # magazine
    k = at(.30, 3.4); f.ell([k[0] - 1.6, k[1] - 1.0, k[0] + 1.6, k[1] + 2.2], 'iron_h')   # bolt knob
    band(.39, .86, -.8, 2.0, 'wood')                               # forestock
    band(.39, .86, .9, 2.0, 'wood_d')
    band(.39, 1.0, -2.0, -.6, 'iron_d')                            # barrel
    band(.86, 1.0, -.6, .4, 'iron_d')
    for t in (.55, .84): band(t, t + .022, -2.1, 2.1, 'iron')       # bands
    s = at(.985, -3.0); f.rect(round(s[0]), round(s[1]), round(s[0]), round(s[1]) + 1, 'iron_d')
