"""녹슨 제재소 (#8_RustMill) 배경: '강변 제재소 (노을)'. 구성은 승인된 시안 Docs/RustMill/v4_candidates (O3_Riverside) 그대로.

    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_riverside.py            # 검수용 -> Docs/RustMill/riverside_review/
    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_riverside.py --install  # Assets/!Map/#8_RustMill/ 에 덮어쓰기
    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_edenview.py             # 이든 시점(인게임 카메라) 미리보기

v2 (2026-12-04): 인게임 카메라 기준으로 다시 그림. 게임 화면에서 근경(L2) 한 픽셀은 약 13px, 전경(L1)은 약 15px,
이든 한 픽셀은 약 5px로 보인다. 그래서 숲(#1)·가베지(#2) 레이어처럼 그린다:
- 직선·직사각형 대신 불규칙한 외곽(울퉁불퉁한 윗선, 깨진 모서리, 기울기, 옹이, 밑동의 흙과 풀).
- 밝은 테두리 선을 칠하지 않는다. 물체는 바탕 톤 한 가지 + 그늘진 면만 어두운 톤. 가장자리 빛은 마스크·노멀맵과 조명이 만든다.
- 근경은 2px, 전경은 3px보다 작은 점 디테일(징, 리벳, 짧은 물결)을 쓰지 않는다. 판자·지붕의 규칙적인 줄무늬도 쓰지 않는다.
- 하늘은 점묘 격자 대신 여러 단계 회색으로 부드럽게(숲 #1_Layer5처럼). 강 물결은 길고 불규칙한 띠.
- 실루엣 안에 아주 약한 투명도 차이(숲 레이어의 붓 질감). 색 수는 그대로 3톤.
- 소품 크기는 이든 기준: 통·상자는 이든 키의 0.6~0.7배, 통나무 더미는 1.3배 이하.
색은 조명이 입힌다. 깃발 천(#8_Flag)만 색이 있고 L2 위에 한 장 더 그린다.
"""
import math, os, random, sys
from PIL import Image, ImageDraw
import rustmill_layers as RL

W, H, GROUND = RL.W, RL.H, RL.GROUND
ROOT = RL.ROOT
SRC = os.path.join(ROOT, 'Docs', 'RustMill', 'v4_candidates', 'layers', 'O3_Riverside_')
REVIEW = os.path.join(ROOT, 'Docs', 'RustMill', 'riverside_review')
INSTALL = RL.INSTALL
SUN = (296, 64, 14)          # centre x, centre y, radius (L5 pixels); Sunset Sun / Fill lights sit here (RustMillSceneBuilder)
LANTERN = (544, 60)          # #8_L2 lantern glass; the Lamp lights sit here


# ---------------------------------------------------------------- helpers

def vnoise(seed, cell):
    """Smooth value noise in [0, 1]: bumps about `cell` pixels wide, so roughness comes in chunks, not salt."""
    rng = random.Random(seed)
    gw, gh = W // cell + 3, H // cell + 3
    g = [[rng.random() for _ in range(gw)] for _ in range(gh)]

    def f(x, y):
        fx, fy = x / cell, y / cell
        ix, iy = int(math.floor(fx)), int(math.floor(fy))
        tx, ty = fx - ix, fy - iy
        tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
        ix, iy = max(0, min(gw - 2, ix + 1)), max(0, min(gh - 2, iy + 1))
        a = g[iy][ix] + (g[iy][ix + 1] - g[iy][ix]) * tx
        b = g[iy + 1][ix] + (g[iy + 1][ix + 1] - g[iy + 1][ix]) * tx
        return a + (b - a) * ty
    return f


class Canvas:
    """A layer as tones 'b' (base), 'd' (shade), 'l' (lit face) before they become greys."""

    def __init__(self):
        self.t = [[None] * W for _ in range(H)]

    def get(self, x, y):
        return self.t[y][x] if 0 <= x < W and 0 <= y < H else None

    def set(self, x, y, v):
        if 0 <= x < W and 0 <= y < H: self.t[y][x] = v

    def _mask(self, draw):
        m = Image.new('L', (W, H), 0)
        draw(ImageDraw.Draw(m))
        bb = m.getbbox()
        if not bb: return []
        p = m.load()
        return [(x, y) for y in range(bb[1], bb[3]) for x in range(bb[0], bb[2]) if p[x, y]]

    def poly(self, pts, v='b'):
        for x, y in self._mask(lambda d: d.polygon([tuple(map(round, p)) for p in pts], fill=255)): self.set(x, y, v)

    def ell(self, cx, cy, rx, ry, v='b'):
        for x, y in self._mask(lambda d: d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=255)): self.set(x, y, v)

    def line(self, p0, p1, v='b', w=1):
        for x, y in self._mask(lambda d: d.line([tuple(map(round, p0)), tuple(map(round, p1))], fill=255, width=w)): self.set(x, y, v)

    def rect(self, x0, y0, x1, y1, v='b'):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1): self.set(x, y, v)

    def tone_where(self, cond, v):
        for y in range(H):
            for x in range(W):
                if self.t[y][x] is not None and cond(x, y, self.t[y][x]): self.t[y][x] = v

    def rough(self, seed, cell=3, add=.16, cut=.16, keep=lambda x, y: False):
        """Break straight edges: grow or bite the silhouette by a pixel where smooth noise says so."""
        f = vnoise(seed, cell)
        rng = random.Random(seed)
        t = self.t
        grow, bite = [], []

        def thick(x, y):                                           # thin parts (poles, spokes, blades) stay clean
            run = []
            for dx, dy in ((1, 0), (0, 1)):
                n = 1
                for sgn in (1, -1):
                    k = 1
                    while k < 6 and self.get(x + sgn * dx * k, y + sgn * dy * k) is not None: n += 1; k += 1
                run.append(n)
            return min(run)
        for y in range(H):
            for x in range(W):
                if keep(x, y): continue
                inside = t[y][x] is not None
                nb = [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)]
                if inside and any(self.get(a, b) is None for a, b in nb):
                    if f(x, y) < cut and rng.random() < .8 and thick(x, y) >= 6: bite.append((x, y))
                elif not inside:
                    near = [(a, b) for a, b in nb if self.get(a, b) is not None]
                    if near and f(x, y) > 1 - add and rng.random() < .8 and thick(*near[0]) >= 6:
                        grow.append((x, y, self.get(*near[0])))
        for x, y in bite: t[y][x] = None
        for x, y, v in grow: t[y][x] = v if v != 'l' else 'b'

    def image(self, tones, seed=None, grain=0):
        im = RL.layer()
        p = im.load()
        f = vnoise(seed, 2) if grain else None
        rng = random.Random(seed)
        for y in range(H):
            for x in range(W):
                v = self.t[y][x]
                if v is None: continue
                a = 255
                if grain:
                    edge = any(self.get(a2, b2) is None for a2, b2 in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
                    a = 255 - int(grain * (f(x, y) if not edge else .6 + .4 * rng.random()))
                p[x, y] = tones[v] + (a,)
        return im


def source(key):
    """A candidate layer lifted 1 px (the candidates stand on row 96, the scenes' ground line is row 95)."""
    im = Image.open(SRC + key + '.png').convert('RGBA')
    out = RL.layer()
    out.paste(im.crop((0, 1, W, H)), (0, 0))
    return out


# ---------------------------------------------------------------- L5 sky, sun, far bank

def sky_far():
    im = Image.new('RGBA', (W, H), RL.L5 + (255,))
    p = im.load()
    f = vnoise('rustmill-sky', 9)
    cx, cy, r = SUN
    for y in range(H):
        for x in range(W):
            t = min(1.0, y / 84)
            v = 135 + 50 * t * t ** .3 + (f(x, y) - .5) * 4                # many greys, no dot grid
            d = math.hypot(x - cx, y - cy)
            if d <= r: v = 230
            elif d <= r + 12: v = max(v, 230 - (d - r) / 12 * (230 - v) * 1.0 - 0)
            g = int(round(v))
            p[x, y] = (g, g, g, 255)
    src = source('BG').load()
    bottom = [None] * W
    for y in range(40, 86):
        for x in range(W):
            g = src[x, y]
            if g[3] and g[:3] in ((104, 104, 104), (120, 120, 120)):
                t = 98 if g[0] == 104 else 112
                p[x, y] = (t, t, t, 255)
                bottom[x] = y
    for x in range(W):
        for y in range((bottom[x] or 84) + 1, H): p[x, y] = (98, 98, 98, 255)
    return im


# ---------------------------------------------------------------- L4 river

def river():
    c = Canvas()
    rng = random.Random('rustmill-river-v2')
    top = 85
    c.rect(0, top, W - 1, H - 1, 'b')
    for x in range(W):                                             # the far bank's waterline, broken
        if rng.random() < .85: c.set(x, top, 'd')
    for _ in range(90):                                            # long soft ripples, thicker nearer the near bank
        y = rng.randrange(top + 2, H - 1)
        n = rng.randint(10, 34) if y > 94 else rng.randint(6, 18)
        x = rng.randrange(-10, W)
        v = 'l' if rng.random() < .5 else 'd'
        th = 2 if y > 96 else 1
        for i in range(n):
            yy = y + (1 if i > n * .6 and rng.random() < .3 else 0)
            for k in range(th):
                if c.get(x + i, yy + k) == 'b': c.set(x + i, yy + k, v)
    sx = SUN[0]                                                    # the sun's path: broad glints straight below it
    for y in range(top + 2, H, 2):
        half = 3 + (y - top) // 2
        n = rng.randint(2, 4)
        for _ in range(n):
            w = rng.randint(4, 9)
            x = sx + rng.randint(-half, half) - w // 2
            for i in range(w):
                c.set(x + i, y, 'l')
                if y > 96: c.set(x + i, y + 1, 'l')
    return c.image({'b': RL.L4, 'd': RL.DARK[RL.L4], 'l': RL.LIGHT[RL.L4]}, 'rustmill-river-grain', grain=18)


# ---------------------------------------------------------------- L3 mill, wheel, crane, log shed

def mill():
    c = Canvas()
    rng = random.Random('rustmill-mill-v2')
    G = GROUND
    # log shed on the west bank: a lean-to roof over a stack of log ends
    c.poly([(4, 63), (90, 70), (90, 74), (4, 67)])
    for x in (10, 11, 12, 81, 82, 83): c.line((x, 66), (x + rng.choice((-1, 0)), G), 'b')
    for row, y in enumerate(range(G - 4, 71, -7)):                 # log ends: rounds with dark gaps between them
        off = 0 if row % 2 else 4
        for x in range(14 + off, 80, 8):
            r = rng.choice((3, 4, 4))
            c.ell(x, y, r, r, 'b')
            c.set(x, y, 'd'); c.set(x + 1, y, 'd')
        for x in range(14 + off - 4, 82, 8):
            c.set(x, y - 3, 'd'); c.set(x, y + 3, 'd')
    # crane: a sagging beam on three uneven posts, a rope and a hook load
    for i in range(73):
        x = 300 + i
        y = 34 + i * 4 / 72 + math.sin(i / 72 * math.pi) * 1.5
        for k in range(4): c.set(x, round(y) + k, 'b')
    for x0, lean in ((312, 0), (340, 1), (364, -1)):
        for y in range(37, G + 1):
            w = 3 if (y // 9) % 3 else 4
            xo = x0 + round(lean * (y - 37) / 60)
            for k in range(w): c.set(xo + k, y, 'b')
    c.line((303, 38), (303, 62), 'd', 1)
    c.rect(300, 63, 306, 68, 'b'); c.rect(300, 66, 306, 68, 'd')   # a bundle of boards on the hook
    # water wheel
    cx, cy, r = 388, 64, 27
    for x, y in c._mask(lambda d: d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=255, width=3)): c.set(x, y, 'b')
    rr = r - 9
    for x, y in c._mask(lambda d: d.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], outline=255, width=2)): c.set(x, y, 'b')
    for k in range(8):
        a = k * math.pi / 4 + .2
        if k != 5: c.line((cx, cy), (cx + math.cos(a) * r, cy + math.sin(a) * r), 'b', 2)
        b = a + math.pi / 8
        px_, py_ = cx + math.cos(b) * (r + 2), cy + math.sin(b) * (r + 2)
        c.poly([(px_ - 3, py_ - 2), (px_ + 2, py_ - 3), (px_ + 3, py_ + 2), (px_ - 2, py_ + 3)])
    c.ell(cx, cy, 4, 4, 'b'); c.ell(cx, cy, 1, 1, 'd')
    # stone race under the wheel: rounded stones, dark joints
    c.rect(356, 87, 420, H - 1, 'd')
    y = 87
    while y < H:
        x = 356 + rng.randint(-2, 2)
        while x < 421:
            w, h = rng.randint(6, 10), rng.randint(4, 6)
            c.ell(x + w / 2, y + h / 2, w / 2 - .5, h / 2 - .5, 'b')
            x += w + 1
        y += 5
    c.poly([(354, 87), (358, 85), (418, 85), (422, 87), (422, 89), (354, 89)])
    # the mill: sagging roof, chimney, plank walls with a few broken boards, lit window, dark door
    roof = [(414, 41), (424, 36), (446, 26), (470, 15), (494, 26), (516, 35), (531, 40), (531, 43), (414, 44)]
    c.poly(roof)
    c.poly([(420, 42), (524, 42), (524, G), (420, G)])
    c.poly([(506, 22), (514, 23), (515, 34), (506, 31)])
    c.rect(505, 20, 515, 22, 'b')
    for y in range(44, 47):                                        # the eave's shadow on the wall
        for x in range(421, 524): c.set(x, y, 'd')
    for _ in range(7):                                             # missing shingles
        x = rng.randrange(428, 516); y = rng.randrange(24, 38)
        if c.get(x, y - 3) is None: continue
        c.rect(x, y, x + rng.randint(2, 4), y + 1, 'd')
    for x0, y0, h in ((428, 60, 9), (462, 50, 7), (506, 64, 11), (433, 80, 8), (514, 48, 6)):   # gaps between boards
        c.rect(x0, y0, x0 + 1, y0 + h, 'd')
    c.rect(438, 55, 457, 75, 'd')                                  # window: deep frame, lit panes, cross
    c.rect(440, 57, 455, 73, 'l')
    c.rect(447, 57, 448, 73, 'd'); c.rect(440, 64, 455, 65, 'd')
    c.poly([(476, 61), (488, 58), (500, 61), (500, G), (476, G)], 'd')
    for y in range(86, G + 1):                                     # damp, dirty foot of the walls
        for x in range(420, 524):
            if c.get(x, y) == 'b' and rng.random() < (y - 84) / 14: c.set(x, y, 'd')
    # sawdust shed against the mill
    c.poly([(524, 56), (576, 47), (576, 52), (524, 60)])
    c.rect(524, 58, 575, G, 'b')
    c.rect(540, 70, 556, G, 'd')
    for x0, y0 in ((530, 64), (563, 72)): c.rect(x0, y0, x0 + 1, y0 + 8, 'd')

    c.rough('rustmill-mill-rough', 3, .14, .12, keep=lambda x, y: y >= G - 1 or (436 <= x <= 459 and 53 <= y <= 77) or (356 <= x <= 422 and y < 87))
    for x in range(W):                                             # structures run to the bottom row
        v = c.get(x, G)
        if v is not None:
            for y in range(G + 1, H):
                if c.get(x, y) is None: c.set(x, y, 'd' if v == 'd' else 'b')
    return c.image({'b': RL.L3, 'd': RL.DARK[RL.L3], 'l': RL.LIGHT[RL.L3]}, 'rustmill-mill-grain', grain=16)


# ---------------------------------------------------------------- L2 props + ground

RED = {(130, 52, 52): 0, (94, 36, 36): 1}
CREAM = (206, 188, 168)


def log(c, rng, x0, x1, cy, r, slope=0.0, face=True):
    """A log lying along x: bumpy bark on top, shaded underside, a cut end (lit face, dark heart, a crack) on the right."""
    f = vnoise(f'log-{x0}-{cy}', 5)
    for x in range(x0, x1 + 1):
        yc = cy + slope * (x - x0)
        top = round(yc - r + (1 if f(x, cy) > .7 else 0))
        bot = round(yc + r)
        e = min(x - x0, x1 - x)
        if e < 2: top += 2 - e; bot -= 2 - e                       # rounded ends: the stack reads as round logs
        for y in range(top, bot + 1): c.set(x, y, 'b')
        for y in (bot, bot - 1): c.set(x, y, 'd')
    for _ in range((x1 - x0) // 9):                                # bark cracks: long, dark, at least 2 px
        x = rng.randrange(x0 + 3, x1 - 6)
        y = round(cy + slope * (x - x0)) + rng.randint(-r + 2, r - 3)
        for i in range(rng.randint(4, 8)): c.set(x + i, y, 'd')
    if face:
        ex, ey = x1, round(cy + slope * (x1 - x0))
        rx = max(3, r - 1)
        c.ell(ex, ey, rx, r, 'b')
        c.ell(ex, ey, rx - 1, r - 1, 'l')
        c.rect(ex - 1, ey - 1, ex, ey, 'd')
        c.line((ex, ey), (ex + rx - 1, ey - r + 2), 'd', 1)


def props_and_ground():
    c = Canvas()
    rng = random.Random('rustmill-props-v2')
    G = GROUND
    # ground band with a lumpy top (no painted lip)
    f = vnoise('rustmill-ground', 7)
    for x in range(W):
        h = 1 if f(x, 0) > .66 else 0
        if f(x, 0) > .84: h = 2
        for y in range(G - h, H): c.set(x, y, 'b')
    for _ in range(80):
        x = rng.randrange(W - 4); y = rng.randrange(G + 2, H - 1)
        c.rect(x, y, x + rng.randint(1, 3), y + rng.choice((0, 1)), 'd')

    # log pile (west): three uneven tiers, staggered ends, one log leaning on it, chips at the foot
    log(c, rng, 96, 156, 89.5, 5, -.015)
    log(c, rng, 103, 146, 80, 5, .02)
    log(c, rng, 113, 136, 71.5, 4, -.03)
    for x, r in ((168, 4), (177, 3)):                              # two short rounds stood on end at the foot
        c.ell(x, G - r - 1, r, r, 'b'); c.ell(x, G - r - 1, r - 1, r - 1, 'l'); c.rect(x, G - r - 1, x, G - r, 'd')
    for cx, rx in ((100, 6), (150, 5)):                            # chips and sawdust at the foot
        c.ell(cx, G, rx, 1, 'b')

    # saw horse with a round saw: splayed legs, a rough beam, the blade
    for xa, xb in ((192, 201), (205, 197), (220, 228), (231, 223)):
        c.line((xa, G), (xb, G - 12), 'b', 2)
    for x in range(187, 235):
        top = G - 14 + (1 if x in (187, 234) else 0)
        for y in range(top, G - 11): c.set(x, y, 'b')
    c.rect(188, G - 11, 233, G - 11, 'd')
    bx, by, br = 211, G - 17, 7
    for k in range(20):                                            # teeth
        a = k / 20 * 2 * math.pi
        c.set(round(bx + math.cos(a) * (br + 1)), round(by + math.sin(a) * (br + 1)), 'b')
    c.ell(bx, by, br, br, 'b')
    c.ell(bx - 1, by - 1, br - 3, br - 3, 'l')
    c.ell(bx, by, 2, 2, 'd')

    # flag pole on a cairn (the cloth is #8_Flag over the grey banner)
    for y in range(24, G):
        w = 3 if (y % 17) else 4
        for k in range(w): c.set(247 + k - (1 if w == 4 else 0), y, 'b')
    c.ell(248, 22, 2, 2, 'b')
    for (x, y, rx, ry) in ((243, G - 2, 4, 3), (252, G - 2, 4, 3), (248, G - 5, 3, 2)):
        c.ell(x, y, rx, ry, 'b')
    c.rect(240, G - 1, 256, G - 1, 'd')

    # stores outside the mill: a slumped sack, two crates, a barrel, a rifle rack, the lantern post
    c.poly([(425, G), (426, G - 6), (430, G - 9), (434, G - 8), (437, G - 10), (439, G - 7), (441, G - 2), (442, G)])
    c.rect(431, G - 12, 433, G - 9, 'b')
    for y in range(G - 3, G):
        for x in range(426, 442):
            if c.get(x, y) == 'b' and x < 431: c.set(x, y, 'd')
    # crate 1 (leans a little), crate 2 lower
    c.poly([(444, G), (444, G - 13), (458, G - 14), (459, G)])
    c.poly([(460, G), (460, G - 9), (471, G - 9), (471, G)])
    for x in range(445, 459): c.set(x, G - 7, 'd')
    c.line((446, G - 2), (457, G - 12), 'd', 1)
    c.rect(461, G - 5, 470, G - 5, 'd')
    for (x, y) in ((444, G - 13), (458, G - 14), (460, G - 9), (471, G - 9)): c.set(x, y, None)
    # barrel
    for y in range(G - 15, G):
        t = (y - (G - 15)) / 14
        half = 5 + round(math.sin(t * math.pi) * 1.2)
        for x in range(478 - half, 478 + half + 1): c.set(x, y, 'b')
        if y in (G - 12, G - 11, G - 4, G - 3):
            for x in range(478 - half, 478 + half + 1): c.set(x, y, 'd')
        for x in range(478 + half - 2, 478 + half + 1):
            if c.get(x, y) == 'b': c.set(x, y, 'd')               # the shaded side
    # rifle rack: two posts, a crossbar, three rifles leaning
    for x in (500, 520):
        c.rect(x, G - 20, x + 1, G - 1, 'b')
    c.rect(499, G - 16, 523, G - 15, 'b')
    for x0, top in ((504, 67), (509, 66), (514, 67)):
        c.line((x0 + 1, G - 2), (x0 - 1, top), 'b', 2)
        c.ell(x0 + 2, G - 3, 2, 3, 'b')                           # the stock on the ground
    # lantern post: a crooked post, an arm, the lantern (its glass is where the Lamp lights are)
    lx, ly = LANTERN
    for y in range(50, G):
        xo = 537 + (1 if y > 80 else 0)
        for k in range(3): c.set(xo + k, y, 'b')
    c.line((537, 51), (lx + 1, 51), 'b', 2)
    c.line((540, 53), (537, 58), 'b', 2)                          # a brace under the arm
    c.rect(lx, 53, lx, 54, 'b')
    c.poly([(lx - 3, 56), (lx - 1, 54), (lx + 1, 54), (lx + 3, 56)])
    c.rect(lx - 3, 57, lx + 3, 63, 'b')
    c.rect(lx - 2, 57, lx + 2, 62, 'l')
    c.rect(lx - 3, 63, lx + 3, 64, 'd')

    # weeds: tapered blades in clumps at the foot of things (Forest-style), small stones
    def blade(x, h, lean):
        for i in range(h):
            t = i / h
            xx = round(x + lean * t * t)
            c.set(xx, G - 1 - i, 'b')
            if t < .35: c.set(xx + 1, G - 1 - i, 'b')
    for cx in (20, 70, 90, 178, 186, 238, 262, 300, 352, 418, 443, 491, 527, 560):
        for _ in range(rng.randint(2, 4)):
            blade(cx + rng.randint(-4, 4), rng.randint(3, 7), rng.choice((-3, -2, 2, 3)))
    for x in (60, 276, 330, 395, 548):
        c.ell(x, G - 1, rng.randint(2, 3), 2, 'b'); c.rect(x - 1, G, x + 2, G, 'd')

    # the banner from the candidate (grey here, crimson in #8_Flag)
    src = source('Mid').load()
    flag = RL.layer()
    fp = flag.load()
    for y in range(H):
        for x in range(240, 280):
            g = src[x, y]
            if g[3] and (g[:3] in RED or g[:3] == CREAM):
                c.set(x, y, 'b')
                fp[x, y] = (RL.FLAG[RED[g[:3]]] if g[:3] in RED else CREAM) + (255,)
    for x in range(240, 280):
        for y in range(H):
            if fp[x, y][3]:
                if fp[x, y][:3] == RL.FLAG[0]: fp[x, y] = RL.FLAG[2] + (255,)
                break

    c.rough('rustmill-props-rough', 2, .10, .10,
            keep=lambda x, y: y >= GROUND - 2 or (88 <= x <= 184) or (240 <= x <= 280 and y < 62) or (lx - 4 <= x <= lx + 4 and 52 <= y <= 65))
    for x in range(W):                                            # nothing may bite the ground band itself
        for y in range(GROUND, H):
            if c.get(x, y) is None: c.set(x, y, 'b')
    im = c.image({'b': RL.L2, 'd': RL.DARK[RL.L2], 'l': RL.LIGHT[RL.L2]}, 'rustmill-props-grain', grain=20)
    normal = RL.normal_map(im)
    mask = RL.light_mask(im, random.Random('rustmill-riverside-mask'))
    return im, normal, mask, flag


# ---------------------------------------------------------------- L1 front

def foreground():
    c = Canvas()
    rng = random.Random('rustmill-front-v2')
    G = H - 1
    # bushy mounds at both ends (cloud-like edges, like #1_Layer1)
    for (x0, x1, h) in ((-6, 44, 14), (528, 582, 11), (300, 326, 5)):
        for _ in range(26):
            x = rng.uniform(x0 + 4, x1 - 4)
            t = 1 - abs((x - x0) / (x1 - x0) * 2 - 1)
            r = rng.uniform(3, 4 + h * .4 * t)
            c.ell(x, G - r * .6 + 1, r, r * .8, 'b')
    # curved, tapering blades and two cattails
    def blade(x, h, lean, base=3):
        for i in range(h):
            t = i / h
            xx = x + lean * t * t
            w = max(1, round(base * (1 - t) + .4))
            for k in range(w): c.set(round(xx) + k, G - i, 'b')
    for x, h, lean in ((52, 22, 9), (60, 16, -6), (66, 12, 5), (214, 18, 8), (222, 12, -5), (362, 22, -9), (370, 14, 6),
                       (450, 20, 10), (458, 13, -5), (512, 16, -7)):
        blade(x, h, lean)
    for x, h, lean in ((46, 28, 3), (365, 26, -2)):
        blade(x, h, lean, 2)
        tx = round(x + lean)
        c.ell(tx, G - h + 3, 2, 4, 'b')
    # a broken fence post and its rail at the west edge
    for y in range(G - 26, G + 1):
        w = 5 if y > G - 20 else 4
        for k in range(w): c.set(6 + k + (1 if y < G - 22 else 0), y, 'b')
    for x, y in ((6, G - 26), (7, G - 27), (9, G - 26)): c.set(x, y, 'b')
    c.set(10, G - 26, None)
    for x in range(0, 40):
        y = G - 18 + round(x * .12 + math.sin(x / 9) * .8)
        for k in range(3): c.set(x, y + k, 'b')
    # hanging leaves at the top left (the Forest's front layer has the same)
    for _ in range(36):
        x = rng.uniform(0, 70) ** 1.0
        y = rng.uniform(-4, 10 - x * .1)
        r = rng.uniform(2, 5)
        c.ell(x, y, r, r * .8, 'b')
    for x in (12, 26, 41):
        for i in range(rng.randint(8, 16)): c.set(x + (i // 6), 6 + i, 'b'); c.set(x + 1 + (i // 6), 6 + i, 'b')
    c.rough('rustmill-front-rough', 2, .18, .12, keep=lambda x, y: y >= G - 1)
    return c.image({'b': RL.L1, 'd': RL.L1, 'l': RL.L1})


def build():
    near, near_n, near_m, flag = props_and_ground()
    mid = mill()
    return {
        '#8_L1': foreground(), '#8_L2': near, '#8_L3': mid, '#8_L4': river(), '#8_L5': sky_far(), '#8_Flag': flag,
        '#8_L2_Normal': near_n, '#8_L2_Mask': near_m,
        '#8_L3_Normal': RL.normal_map(mid), '#8_L3_Mask': RL.light_mask(mid, random.Random('rustmill-riverside-mask-l3')),
    }


def check(files):
    ok = True
    for name, base in (('#8_L1', RL.L1), ('#8_L2', RL.L2), ('#8_L3', RL.L3), ('#8_L4', RL.L4), ('#8_L5', RL.L5)):
        im = files[name]
        colours = {q[:3] for q in im.getdata() if q[3]}
        allowed = {base, RL.DARK.get(base, base), RL.LIGHT.get(base, base)}
        problems = []
        if im.size != (W, H): problems.append(f'size {im.size}')
        if not all(r == g == b for r, g, b in colours): problems.append('not grey')
        if name != '#8_L5' and not colours <= allowed: problems.append(f'colours {sorted(colours - allowed)}')
        print(f'{name}: {len(colours)} colour(s) ' + ('OK' if not problems else 'FAIL ' + ', '.join(problems)))
        ok &= not problems
    if not all(files['#8_L2'].getpixel((x, y))[3] for x in range(W) for y in range(GROUND, H)): print('ground band has holes'); ok = False
    lx, ly = LANTERN
    if files['#8_L2'].getpixel((lx, ly))[:3] != RL.LIGHT[RL.L2]: print('lantern glass moved'); ok = False
    return ok


if __name__ == '__main__':
    files = build()
    ok = check(files)
    out = INSTALL if '--install' in sys.argv[1:] else REVIEW
    os.makedirs(out, exist_ok=True)
    for name, im in files.items(): im.save(os.path.join(out, name + '.png'))
    print('->', out, '' if ok else '(check failed)')
    sys.exit(0 if ok else 1)
