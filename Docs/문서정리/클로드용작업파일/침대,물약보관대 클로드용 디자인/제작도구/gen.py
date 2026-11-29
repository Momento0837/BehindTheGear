# Potion room concept mockups drawn with the designer's isometric technique and palette
# (sampled from Assets/!UI/Base/아이소메트릭.aseprite.sprites and Icons/Potion.png).
import math, base64, io, sys
from PIL import Image

Wd, Ht = 320, 180
def H(h, a=255): return (int(h[0:2],16), int(h[2:4],16), int(h[4:6],16), a)
VOID = H("15100d")
WALL_L, WALL_R, FLOOR = H("aa9d98"), H("9f918c"), H("4a4543")
SHADOW = H("15100d", 57)

class Scn:
    def __init__(s, OX=100, OY=66):
        s.im = Image.new("RGBA", (Wd, Ht), VOID); s.p = s.im.load(); s.OX, s.OY = OX, OY
    def put(s, px, py, c):
        if c is None or not (0 <= px < Wd and 0 <= py < Ht): return
        if c[3] < 255:
            o = s.p[px, py]; a = c[3] / 255
            c = tuple(int(o[i] + (c[i] - o[i]) * a) for i in range(3)) + (255,)
        s.p[px, py] = c
    def P(s, x, y, z=0): return (round(s.OX + 2 * (x - y)), round(s.OY + x + y - z))
    def top(s, x0, x1, y0, y1, z, col):
        for py in range(int(s.OY + x0 + y0 - z) - 1, int(s.OY + x1 + y1 - z) + 2):
            for px in range(int(s.OX + 2 * (x0 - y1)) - 1, int(s.OX + 2 * (x1 - y0)) + 2):
                u = (px + .5 - s.OX) / 2; v = py + .5 - s.OY + z
                x = (u + v) / 2; y = (v - u) / 2
                if x0 <= x < x1 and y0 <= y < y1: s.put(px, py, col(x, y) if callable(col) else col)
    def lf(s, Y, x0, x1, z0, z1, col):      # face on plane y=Y (faces down-left)
        for px in range(int(s.OX + 2 * (x0 - Y)) - 1, int(s.OX + 2 * (x1 - Y)) + 2):
            x = (px + .5 - s.OX) / 2 + Y
            if not (x0 <= x < x1): continue
            for py in range(int(s.OY + x + Y - z1) - 1, int(s.OY + x + Y - z0) + 2):
                z = x + Y - (py + .5 - s.OY)
                if z0 <= z < z1: s.put(px, py, col(x, z) if callable(col) else col)
    def rf(s, X, y0, y1, z0, z1, col):      # face on plane x=X (faces down-right)
        for px in range(int(s.OX + 2 * (X - y1)) - 1, int(s.OX + 2 * (X - y0)) + 2):
            y = X - (px + .5 - s.OX) / 2
            if not (y0 <= y < y1): continue
            for py in range(int(s.OY + X + y - z1) - 1, int(s.OY + X + y - z0) + 2):
                z = X + y - (py + .5 - s.OY)
                if z0 <= z < z1: s.put(px, py, col(y, z) if callable(col) else col)
    def shadow(s, x0, x1, y0, y1, d=3):
        s.top(x0 + .5, x1 + d, y0 + .5, y1 + d * .6, 0, SHADOW)
    def box(s, x0, x1, y0, y1, z0, z1, t, l, r, hl=None, sh=False, edge=False):
        if sh: s.shadow(x0, x1, y0, y1)
        s.lf(y1, x0, x1, z0, z1, (lambda x, z: hl if x1 - x < .5 else (l(x, z) if callable(l) else l)) if (hl and edge) else l)
        s.rf(x1, y0, y1, z0, z1, r)
        s.top(x0, x1, y0, y1, z1, (lambda x, y: hl if (x1 - x < .5 or y1 - y < .5) else (t(x, y) if callable(t) else t)) if hl else t)
    def sprite(s, rows, pal, bx, by):
        h = len(rows); w = len(rows[0])
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch != '.': s.put(bx - w // 2 + i, by - h + 1 + j, pal[ch])

# ---- designer's test tube (pixel-for-pixel construction from Icons/Potion.png) ----
TUBE = ["..KKKK..", "..abcc..", ".dabccd.", "dfgbcgfd", ".dffffd.", ".dfggmd.", ".dfggmd.", ".dfggmd.",
        ".dfmmmd.", ".dfLLnd.", ".dfLLnd.", ".dfLLod.", ".dfLLpd.", ".dfLLpd.", ".deLLp..", "..eLL..."]
TPAL = {k: H(v) for k, v in dict(K="575757", a="4a4a4a", b="363636", c="2b2b2b", d="d4d4d4", f="f3f3f3", g="7a7a7a",
        m="b5b5b5", n="a1a1a1", o="a8a8a8", p="c6c6c6", e="dddddd").items()}
LIQ = dict(red=H("a87674"), olive=H("9ba476"), blue=H("7b78a9"))
def tube(s, x, y, z, liq="red"):
    px, py = s.P(x, y, z)
    s.put(px - 2, py, H("5a5a5a")); s.put(px - 1, py, H("5a5a5a")); s.put(px, py, H("5a5a5a"))
    s.sprite(TUBE, dict(TPAL, L=LIQ[liq]), px, py - 1)

# ---- shared pieces ----
GREY = dict(t=H("797979"), l=H("6c6c6c"), r=H("5a5a5a"), hl=H("979797"))
STEEL = dict(t=H("d4d4d4"), l=H("b1b1b1"), r=H("979797"))
WHITE = dict(t=H("d1d1d1"), l=H("c4c4c4"), r=H("a9a9a9"), inn=H("8c8c8c"), inn2=H("979797"), board=H("bababa"), lip=H("cecece"))
WOOD = dict(t=H("88543c"), g1=H("8d5940"), g2=H("834f38"), hl=H("ad7860"), l=H("6b3a23"), r=H("4f2410"), leg=H("5e2e17"), legd=H("45200e"))
TAN = dict(t=H("988365"), l=H("877459"), r=H("635541"), hl=H("c1a47b"))
PIPE = (H("8d5940"), H("754f3f"), H("583626"))
PAPER, INK = H("d7cfcb"), H("7e6c63")

def room(s, W=46, D=46, Hh=60):
    def lw(y, z):   # left wall, plane x=0
        if z > Hh - 1: return H("b7a8a1")
        if z < 1: return H("3d3937")
        return WALL_L
    def rw(x, z):   # right wall, plane y=0
        if z > Hh - 1: return H("ab9991")
        if z < 1: return H("3d3937")
        if x < .5: return H("928782")
        return WALL_R
    s.rf(0, 0, D, 0, Hh, lw); s.lf(0, 0, W, 0, Hh, rw)
    s.top(0, W, 0, D, 0, lambda x, y: H("3d3937") if (W - x < .5 or D - y < .5) else FLOOR)

def crack(s, wall, a, z, pts, col):   # thin hand-drawn crack on a wall: list of (da, dz) steps
    for da, dz in pts:
        a += da; z += dz
        px, py = s.P(0, a, z) if wall == 'L' else s.P(a, 0, z)
        s.put(px, py, col)

def stain(s, wall, a0, a1, z0, z1, col):
    f = (lambda a, z: col if ((a - (a0 + a1) / 2) / ((a1 - a0) / 2)) ** 2 + ((z - (z0 + z1) / 2) / ((z1 - z0) / 2)) ** 2 < 1 else None)
    (s.rf(0, a0, a1, z0, z1, f) if wall == 'L' else s.lf(0, a0, a1, z0, z1, f))

def pipe_v(s, wall, a, z0, z1):       # copper pipe running up a wall, 3px wide like the designer's heater pipes
    f = lambda q, z: PIPE[0] if q - a < .5 else (PIPE[1] if q - a < 1.5 else PIPE[2])
    if wall == 'L': s.rf(.01, a, a + 1.5, z0, z1, lambda y, z: PIPE[2] if y - a < .5 else (PIPE[1] if y - a < 1 else PIPE[0]))
    else: s.lf(.01, a, a + 1.5, z0, z1, lambda x, z: PIPE[0] if x - a < .5 else (PIPE[1] if x - a < 1 else PIPE[2]))
def pipe_h(s, wall, a0, a1, z):
    f = lambda q, zz: PIPE[0] if zz - z > 1.2 else (PIPE[1] if zz - z > .5 else PIPE[2])
    (s.rf(.01, a0, a1, z, z + 2, f) if wall == 'L' else s.lf(.01, a0, a1, z, z + 2, f))

def note(s, wall, a, z, w=5, h=6):
    f = lambda q, zz: INK if (int((zz - z) * 1) in (2, 4) and .8 < q - a < w - .8) else PAPER
    (s.rf(.01, a, a + w, z, z + h, f) if wall == 'L' else s.lf(.01, a, a + w, z, z + h, f))

def debris(s, pts):
    for x, y, kind in pts:
        px, py = s.P(x, y)
        if kind == 'p':   # paper scrap
            for dx, dy in ((0,0),(1,0),(2,0),(-1,1),(0,1),(1,1),(2,-1),(3,-1)): s.put(px + dx, py + dy, H("cbc1bc") if dy < 1 else H("a9968d"))
        else:             # grit
            for dx in range(4): s.put(px + dx, py + (dx // 2), H("5f5a58"))

def crate(s, x0, x1, y0, y1, z0, z1, sh=True):
    s.box(x0, x1, y0, y1, z0, z1, TAN['t'], lambda x, z: TAN['r'] if int(z - z0) % 4 == 3 else TAN['l'],
          lambda y, z: H("564a39") if int(z - z0) % 4 == 3 else TAN['r'], TAN['hl'], sh=sh)

def jar(s, x, y, z, w=3, h=7, c=(H("65534b"), H("4a403b"), H("312926"))):
    s.box(x, x + w, y, y + w, z, z + h, c[0], c[1], c[2], H("7d6a61"))
    s.top(x + .7, x + w - .7, y + .7, y + w - .7, z + h, c[2])

def medbox(s, x0, x1, y0, y1, z0, z1, face='r'):
    s.box(x0, x1, y0, y1, z0, z1, H("ededed"), H("d4d4d4"), H("b9b9b9"), H("f7f7f7"))
    g = H("567952")
    if face == 'r':
        cy, cz = (y0 + y1) / 2, (z0 + z1) / 2
        s.rf(x1 + .01, y0, y1, z0, z1, lambda y, z: g if (abs(y - cy) < .6 and abs(z - cz) < 2) or (abs(y - cy) < 1.6 and abs(z - cz) < .8) else None)
    else:
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        s.lf(y1 + .01, x0, x1, z0, z1, lambda x, z: g if (abs(x - cx) < .6 and abs(z - cz) < 2) or (abs(x - cx) < 1.6 and abs(z - cz) < .8) else None)

def lamp(s, wall, a, z):
    px, py = s.P(0, a, z) if wall == 'L' else s.P(a, 0, z)
    for dx, dy in ((0,-3),(0,-2),(0,-1)): s.put(px, py + dy, PIPE[2])
    for dx in (-1, 0, 1):
        s.put(px + dx, py, PIPE[0]); s.put(px + dx, py + 1, H("ffded3")); s.put(px + dx, py + 2, H("ffded3"))
    for r, a_ in ((2, 150), (3, 90), (4, 45)):
        for dx in range(-r, r + 1):
            for dy in range(-r, r + 1):
                if max(abs(dx), abs(dy)) == r and abs(dx) + abs(dy) < r * 2: s.put(px + dx, py + 1 + dy, H("ffded3", a_))
    return px, py

def rack(s, x0, x1, y, z, n, filled, face='l', liq="red"):
    # tubes stand in a low two-rail stand; tubes are drawn first, the front rail covers their feet
    if face == 'l':
        s.box(x0, x1, y - 1, y + 1, z, z + 1, GREY['t'], GREY['l'], GREY['r'])
        for i in range(n):
            x = x0 + (i + .5) * (x1 - x0) / n
            if i < filled: tube(s, x, y, z + 1, liq)
            else:
                px, py = s.P(x, y, z + 1)
                for dx in (-2, -1, 0, 1): s.put(px + dx, py, H("3f3f3f")); s.put(px + dx, py - 1, H("494949") if dx in (-2, 1) else H("2b2b2b"))
        s.lf(y + 1, x0, x1, z + 3, z + 4.5, lambda x, zz: STEEL['t'] if zz > z + 4 else STEEL['l'])
        for x in (x0, x1 - .5): s.lf(y + 1, x, x + .5, z, z + 4.5, STEEL['r'])
    else:
        s.box(y - 1, y + 1, x0, x1, z, z + 1, GREY['t'], GREY['l'], GREY['r'])   # here (x0,x1) is a y-range, y is the x position
        for i in range(n):
            yy = x0 + (i + .5) * (x1 - x0) / n
            if i < filled: tube(s, y, yy, z + 1, liq)
            else:
                px, py = s.P(y, yy, z + 1)
                for dx in (-2, -1, 0, 1): s.put(px + dx, py, H("3f3f3f")); s.put(px + dx, py - 1, H("494949") if dx in (-2, 1) else H("2b2b2b"))
        s.rf(y + 1, x0, x1, z + 3, z + 4.5, lambda q, zz: STEEL['t'] if zz > z + 4 else STEEL['r'])
        for q in (x0, x1 - .5): s.rf(y + 1, q, q + .5, z, z + 4.5, H("8a8a8a"))

def grain(x, y):
    k = int(y * 2) % 5
    if k == 0 and int(x * 1.5 + y) % 9 < 6: return WOOD['g1']
    if k == 2 and int(x * 1.5) % 11 < 4: return WOOD['g2']
    return WOOD['t']

def light(s, lx, ly, amb=.50, rad=120, warm=True):
    p = s.p
    for py in range(Ht):
        for px in range(Wd):
            c = p[px, py]
            if c[:3] == VOID[:3]: continue
            d = math.hypot(px - lx, (py - ly) * 1.25) / rad
            k = amb + (1.08 - amb) * max(0, 1 - d) ** 1.4
            r = min(255, c[0] * k * (1.03 if warm else 1)); g = min(255, c[1] * k); b = min(255, c[2] * k * (.96 if warm else 1))
            p[px, py] = (int(r), int(g), int(b), 255)

# ================= A. metal cart in the middle of the room =================
def scene_a(filled):
    s = Scn(); room(s)
    stain(s, 'L', 20, 34, 6, 22, H("a29590")); stain(s, 'R', 4, 16, 30, 50, H("978a85"))
    crack(s, 'L', 30, 52, [(0,-1),(0,-1),(.5,-1),(0,-1),(.5,-1),(.5,-1),(0,-1),(-.5,-1),(0,-1),(.5,-1),(.5,-1)], H("89807c"))
    crack(s, 'R', 12, 26, [(.5,-1),(0,-1),(.5,-1),(.5,0),(.5,-1),(0,-1),(1,-1),(.5,-1)], H("7e7977"))
    pipe_v(s, 'L', 40, 0, 60); pipe_v(s, 'L', 42.5, 0, 44); pipe_h(s, 'L', 34, 42.5, 44); pipe_v(s, 'L', 33, 44, 60)
    lx, ly = lamp(s, 'R', 22, 50)
    note(s, 'R', 8, 30)
    # white shelf unit against the right wall, open towards the viewer
    x0, x1, y0, y1 = 28, 42, 0, 6
    s.shadow(x0, x1, y0, y1, 2)
    s.lf(y0 + .5, x0, x1, 0, 44, WHITE['inn'])
    for zt in (2, 16, 30):
        s.top(x0, x1, y0, y1, zt, WHITE['board'])
        if zt == 2: crate(s, 31, 37, 1, 5, 2, 8, sh=False); jar(s, 38, 2, 2)
        if zt == 16: jar(s, 30, 2, 16, 3, 6, (H("8f7973"), H("7d6a61"), H("5c4a42"))); medbox(s, 34, 40, 1, 5, 16, 22, 'l')
        if zt == 30: jar(s, 31, 2, 30); jar(s, 35, 2.5, 30, 2.5, 5, (H("9ba476"), H("7d875c"), H("5f6846")))
        s.lf(y1, x0, x1, zt - 1, zt, WHITE['lip'])
    s.lf(y1, x0, x0 + 1, 0, 44, WHITE['l']); s.lf(y1, x1 - 1, x1, 0, 44, WHITE['l'])
    s.rf(x1, y0, y1, 0, 44, WHITE['r']); s.top(x0, x1, y0, y1, 44, lambda x, y: WHITE['lip'] if (x1 - x < .5 or y1 - y < .5) else WHITE['t'])
    # crates by the left wall
    crate(s, 2, 12, 6, 16, 0, 9); crate(s, 3, 10, 8, 15, 9, 15, sh=False)
    debris(s, [(8, 36, 'p'), (38, 20, 'g'), (14, 26, 'g'), (40, 38, 'p'), (26, 42, 'g')])
    # the cart: lower shelf, legs, top plate (designer's potion cart, redrawn as a room object)
    cx0, cx1, cy0, cy1 = 16, 36, 22, 34
    s.shadow(cx0, cx1, cy0, cy1, 4)
    for lx_, ly_ in ((cx0, cy0), (cx1 - 1, cy0)): s.box(lx_, lx_ + 1, ly_, ly_ + 1, 0, 18, STEEL['t'], STEEL['l'], STEEL['r'])
    s.box(cx0 + .5, cx1 - .5, cy0 + .5, cy1 - .5, 5, 6.5, H("707070"), H("5a5a5a"), H("494949"), H("828282"))
    jar(s, 20, 26, 6.5, 3, 5, (H("8f7973"), H("7d6a61"), H("5c4a42"))); crate(s, 27, 32, 25, 30, 6.5, 10, sh=False)
    for lx_, ly_ in ((cx0, cy1 - 1), (cx1 - 1, cy1 - 1)): s.box(lx_, lx_ + 1, ly_, ly_ + 1, 0, 18, STEEL['t'], STEEL['l'], STEEL['r'])
    s.box(cx0, cx1, cy0, cy1, 18, 20, GREY['t'], GREY['l'], GREY['r'], GREY['hl'])
    s.top(29.5, 34, 23.5, 27, 20.01, lambda x, y: INK if (int(y * 2) % 3 == 1 and int(x * 2) % 7 not in (0, 6)) else PAPER)   # Selena's note on the cart
    rack(s, 17, 35, 30, 20, 4, filled)
    light(s, lx - 20, ly + 34, .56, 140)
    return s.im

# ================= B. Selena's wooden workbench along the right wall =================
def scene_b(filled):
    s = Scn(); room(s)
    stain(s, 'R', 30, 44, 4, 20, H("978a85")); stain(s, 'L', 6, 18, 34, 52, H("a29590"))
    crack(s, 'L', 14, 30, [(0,-1),(.5,-1),(0,-1),(.5,-1),(.5,-1),(0,-1),(-.5,-1),(0,-1)], H("89807c"))
    # stove with copper pipes on the left wall (designer's Heating piece, same palette)
    pipe_v(s, 'L', 24, 14, 60); pipe_v(s, 'L', 27, 14, 40); pipe_h(s, 'L', 27, 31, 40); pipe_v(s, 'L', 31, 40, 60)
    s.box(1, 10, 21, 33, 0, 14, H("6f5d55"), H("65534b"), H("5a463d"), H("7d6a61"), sh=True)
    s.rf(10.01, 23, 31, 3, 11, lambda y, z: H("29201d") if int(z * 1 + y) % 3 else H("4c382f"))
    jar(s, 3, 24, 14, 4, 6, (H("5a5a5a"), H("494949"), H("363636")))
    lx, ly = lamp(s, 'R', 26, 48)
    note(s, 'R', 12, 32); note(s, 'R', 19, 34, 4, 5); note(s, 'R', 34, 30, 6, 7)
    pipe_h(s, 'R', 0, 46, 54)
    # workbench: back board, top with diagonal grain, drawers, legs
    bx0, bx1, by0, by1 = 6, 42, 1, 13
    s.shadow(bx0, bx1, by0, by1, 4)
    for lx_, ly_ in ((bx0, by0), (bx1 - 1.5, by0), (bx0, by1 - 1.5), (bx1 - 1.5, by1 - 1.5)):
        s.box(lx_, lx_ + 1.5, ly_, ly_ + 1.5, 0, 14, WOOD['leg'], WOOD['leg'], WOOD['legd'])
    s.box(bx0, bx1, by0, by0 + 1.5, 18, 26, WOOD['hl'], lambda x, z: WOOD['g1'] if int(z) % 3 == 0 else WOOD['t'], WOOD['r'], WOOD['hl'])
    def front(x, z):
        if z < 14.8 or abs(x - 24) < .4: return WOOD['legd']
        if 16 < z < 16.8 and (abs(x - 15) < 1 or abs(x - 33) < 1): return H("c7895f")
        return WOOD['l']
    s.lf(by1, bx0, bx1, 14, 18, front); s.rf(bx1, by0, by1, 14, 18, WOOD['r'])
    s.top(bx0, bx1, by0, by1, 18, lambda x, y: WOOD['hl'] if (bx1 - x < .5 or by1 - y < .5) else grain(x, y))
    # things on the bench
    jar(s, 9, 4, 18, 4, 8, (H("8f7973"), H("7d6a61"), H("5c4a42")))
    jar(s, 36, 3, 18, 3, 6, (H("9ba476"), H("7d875c"), H("5f6846"))); jar(s, 38, 7, 18, 2.5, 4, (H("7b78a9"), H("625f8c"), H("4a4870")))
    s.top(31, 35, 8, 11.5, 18.01, lambda x, y: INK if (int(y * 2) % 3 == 1 and int(x * 2) % 7 not in (0, 6)) else PAPER)        # Selena's note
    rack(s, 12, 30, 8, 18, 4, filled)
    # stool and floor litter
    s.box(20, 26, 26, 32, 0, 7, H("a28577"), H("856b62"), H("78594f"), H("b7a8a1"), sh=True)
    crate(s, 36, 44, 30, 38, 0, 8)
    debris(s, [(14, 38, 'p'), (30, 22, 'g'), (8, 42, 'g'), (40, 22, 'p')])
    light(s, lx - 20, ly + 34, .54, 140)
    return s.im

# ================= C. tall shelf unit on the left wall =================
def scene_c(filled):
    s = Scn(); room(s)
    stain(s, 'R', 22, 38, 8, 30, H("978a85")); stain(s, 'L', 34, 44, 20, 40, H("a29590"))
    crack(s, 'R', 30, 54, [(0,-1),(.5,-1),(.5,-1),(0,-1),(1,-1),(.5,-1),(0,-1),(.5,-1),(.5,-1),(0,-1),(-.5,-1),(.5,-1)], H("7e7977"))
    crack(s, 'R', 8, 20, [(.5,-1),(.5,0),(.5,-1),(0,-1),(.5,-1)], H("7e7977"))
    pipe_v(s, 'R', 40, 0, 60); pipe_v(s, 'R', 43, 0, 36); pipe_h(s, 'R', 36, 43, 36); pipe_v(s, 'R', 35, 36, 60)
    lx, ly = lamp(s, 'R', 8, 50)
    note(s, 'R', 16, 34, 6, 7)
    # crates by the right wall
    crate(s, 20, 31, 2, 12, 0, 10); crate(s, 22, 29, 3, 10, 10, 16, sh=False); jar(s, 14, 3, 0, 4, 9)
    # shelf: open towards +x, three tiers
    x0, x1, y0, y1, top = 0, 8, 7, 37, 54
    s.shadow(x0, x1, y0, y1, 3)
    s.rf(x0 + .5, y0, y1, 0, top, WHITE['inn']); s.lf(y0 + 1, x0, x1, 0, top, WHITE['inn2'])
    tiers = (2, 17, 37)
    for zt in tiers:
        s.top(x0, x1, y0, y1, zt, WHITE['board'])
        if zt == 2:
            crate(s, 1, 6, 9, 18, 2, 10, sh=False); jar(s, 2, 21, 2, 4, 9); jar(s, 2, 27, 2, 3.5, 7, (H("8f7973"), H("7d6a61"), H("5c4a42")))
        if zt == 17:
            jar(s, 1.5, 9.5, 17, 3, 6, (H("9ba476"), H("7d875c"), H("5f6846")))
            rack(s, 15, 33, 5, 17, 4, filled, face='r')
        if zt == 37:
            medbox(s, 1, 6, 10, 18, 37, 44); crate(s, 1.5, 6, 22, 30, 37, 43, sh=False); jar(s, 2, 32, 37, 3, 6)
        s.rf(x1, y0, y1, zt - 1, zt, WHITE['lip'])
    s.rf(x1, y0, y0 + 1, 0, top, WHITE['r']); s.rf(x1, y1 - 1, y1, 0, top, WHITE['r'])
    s.lf(y1, x0, x1, 0, top, WHITE['l']); s.top(x0, x1, y0, y1, top, lambda x, y: WHITE['lip'] if (x1 - x < .5 or y1 - y < .5) else WHITE['t'])
    # small table with Selena's note in front
    s.box(24, 32, 26, 34, 0, 9, H("a28577"), H("856b62"), H("78594f"), H("b7a8a1"), sh=True)
    s.top(26, 30.5, 28, 31.5, 9.01, lambda x, y: INK if (int(y * 2) % 3 == 1 and int(x * 2) % 7 not in (0, 6)) else PAPER)
    debris(s, [(40, 30, 'p'), (16, 40, 'g'), (36, 18, 'g'), (14, 22, 'p')])
    light(s, lx - 20, ly + 40, .56, 140)
    return s.im

if __name__ == "__main__":
    out = sys.argv[1]
    ims = {}
    for k, fn in (("a", scene_a), ("b", scene_b), ("c", scene_c)):
        for f in (2, 0):
            im = fn(f); ims[k + str(f)] = im; im.save(f"{out}/scene_{k}{f}.png")
    sheet = Image.new("RGB", (Wd * 3 * 3, Ht * 3 * 2))
    for i, k in enumerate("abc"):
        for j, f in enumerate((2, 0)):
            sheet.paste(ims[k + str(f)].resize((Wd * 3, Ht * 3), Image.NEAREST).convert("RGB"), (i * Wd * 3, j * Ht * 3))
    sheet.save(f"{out}/preview.png")
