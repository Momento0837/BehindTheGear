# Front-view room backdrops (same framing as the current BedScene backdrop, 320x180) drawn with the
# designer's palette and rules: no black outlines, flat 2-3 tone faces, 1px light top edge, muted colours.
import sys
from PIL import Image
from gen import H, Scn, TUBE, TPAL, LIQ, SHADOW, PAPER, INK, light

YT = 54                                     # top of the visible crop (camera pulled in: 224x126 window)
FL = 128                                    # y of the wall/floor line
PIPE = (H("8d5940"), H("754f3f"), H("583626"))
def hsh(x, y): return (x * 73856093 ^ y * 19349663) & 0xffff

class F(Scn):
    def R(s, x, y, w, h, c):
        for py in range(int(y), int(y + h)):
            for px in range(int(x), int(x + w)): s.put(px, py, c)
    def E(s, cx, cy, rx, ry, c):
        for py in range(int(cy - ry), int(cy + ry) + 1):
            for px in range(int(cx - rx), int(cx + rx) + 1):
                if ((px - cx) / rx) ** 2 + ((py - cy) / ry) ** 2 <= 1: s.put(px, py, c)
    def line(s, pts, c):
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            n = max(abs(x1 - x0), abs(y1 - y0), 1)
            for i in range(n + 1): s.put(round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n), c)

def wall(s, stains=(), cracks=(), brick=None):
    s.R(0, 0, 320, FL, H("aa9d98"))
    s.R(0, YT, 320, 3, H("7e7977")); s.R(0, YT + 3, 320, 4, H("928782")); s.R(0, YT + 7, 320, 1, H("9f918c"))
    s.R(0, 92, 320, FL - 92, H("9f918c")); s.R(0, 92, 320, 1, H("b7a8a1"))
    for cx, cy, rx, ry in stains: s.E(cx, cy + (28 if cy < 92 else 0), rx * .8, ry * .7, H("a29590") if cy < 92 else H("978a85"))
    if brick:                                # plaster fallen away, brick showing
        bx, by, bw, bh = brick
        for j in range(bh):
            for i in range(bw):
                e = ((i - bw / 2) / (bw / 2)) ** 2 + ((j - bh / 2) / (bh / 2)) ** 2
                if e > 1 - (hsh(i // 3, j // 2) % 5) * .07: continue
                row = j // 4; off = 4 if row % 2 else 0
                mortar = (j % 4 == 3) or ((i + off) % 9 == 8)
                c = H("928782") if mortar else (H("856d66") if hsh((i + off) // 9, row) % 3 else H("795f57"))
                s.put(bx + i, by + j, c)
    for pts in cracks: s.line([(x, y + 42) for x, y in pts], H("89807c"))
    s.R(0, FL - 4, 320, 1, H("7d6a61")); s.R(0, FL - 3, 320, 3, H("5c4a42"))

def floor(s):
    s.R(0, FL, 320, 180 - FL, H("4a4543")); s.R(0, FL, 320, 1, H("3d3937"))
    ys = [FL, FL + 7, FL + 16, FL + 27, FL + 40, 180]
    for k in range(len(ys) - 1):
        if k: s.R(0, ys[k], 320, 1, H("423e3c"))
        for x in range((k * 29) % 53, 320, 53 + k * 6): s.R(x, ys[k] + 1, 1, ys[k + 1] - ys[k] - 1, H("423e3c"))

def litter(s, pts):
    for x, y, k in pts:
        if k == 'p':
            s.R(x, y, 5, 2, H("cbc1bc")); s.R(x + 1, y + 2, 5, 1, H("a9968d")); s.put(x + 5, y - 1, H("cbc1bc"))
        else:
            s.R(x, y, 3, 1, H("5f5a58")); s.put(x + 3, y + 1, H("5f5a58"))

def pipes(s, drops=()):
    s.R(0, YT + 9, 320, 1, PIPE[0]); s.R(0, YT + 10, 320, 1, PIPE[1]); s.R(0, YT + 11, 320, 1, PIPE[2])
    for x in range(34, 320, 78):
        s.R(x, YT + 8, 6, 1, PIPE[0]); s.R(x, YT + 9, 6, 2, PIPE[1]); s.R(x, YT + 11, 6, 2, PIPE[2])
    for x, y1 in drops:
        T = YT + 12; s.R(x, T, 1, y1 - T, PIPE[0]); s.R(x + 1, T, 1, y1 - T, PIPE[1]); s.R(x + 2, T, 1, y1 - T, PIPE[2])
        s.R(x - 1, T, 5, 3, PIPE[1]); s.R(x - 1, T, 5, 1, PIPE[0])

def fshadow(s, x, yb, w): s.R(x + 2, yb - 1, w + 5, 3, SHADOW)

def crate(s, x, yb, w, h):
    fshadow(s, x, yb, w)
    s.R(x, yb - h, w, h, H("877459"))
    for j in range(4, h, 5): s.R(x, yb - h + j, w, 1, H("72614b"))
    s.R(x + w - 1, yb - h, 1, h, H("635541")); s.R(x, yb - h - 2, w, 2, H("988365")); s.R(x, yb - h - 2, w, 1, H("c1a47b"))

def dresser(s, x, yb, w=42, h=24):
    fshadow(s, x, yb, w)
    s.R(x + 1, yb - 2, 2, 2, H("5c4a42")); s.R(x + w - 3, yb - 2, 2, 2, H("5c4a42"))
    s.R(x, yb - h, w, h - 2, H("856d66")); s.R(x + w - 1, yb - h, 1, h - 2, H("795f57"))
    s.R(x, yb - h // 2 - 1, w, 1, H("5c4a42")); s.R(x, yb - 3, w, 1, H("5c4a42"))
    for ky in (yb - h * 3 // 4, yb - h // 4 - 1): s.R(x + w // 2 - 1, ky, 3, 1, H("c7895f"))
    s.R(x - 1, yb - h - 3, w + 2, 3, H("8f7973")); s.R(x - 1, yb - h - 3, w + 2, 1, H("a58f84"))
    return yb - h - 3

def bed(s, x, yb, w=94):
    fshadow(s, x, yb, w)
    for px, hh in ((x, 34), (x + w - 2, 22)):        # head and foot posts, edge on
        s.R(px, yb - hh, 2, hh, H("828282")); s.R(px, yb - hh, 1, hh, H("b5b5b5")); s.R(px - 1, yb - hh - 2, 4, 2, H("9e9e9e")); s.R(px - 1, yb - hh - 2, 4, 1, H("cecece"))
    s.R(x + 2, yb - 11, w - 4, 4, H("828282")); s.R(x + 2, yb - 11, w - 4, 1, H("b5b5b5")); s.R(x + 2, yb - 8, w - 4, 1, H("6c6c6c"))
    s.R(x + 4, yb - 7, 2, 7, H("5a5a5a")); s.R(x + w - 6, yb - 7, 2, 7, H("5a5a5a"))
    s.R(x + 2, yb - 16, w - 4, 5, H("cbc1bc")); s.R(x + 2, yb - 12, w - 4, 1, H("a9968d"))
    s.R(x + 5, yb - 21, 18, 5, H("cdb9ad")); s.R(x + 6, yb - 22, 16, 1, H("ddcdc3")); s.R(x + 5, yb - 17, 18, 1, H("b7a8a1"))
    bx, bw = x + 26, w - 30
    s.R(bx, yb - 19, bw, 3, H("bca598")); s.R(bx, yb - 19, bw, 1, H("cbb5a8"))
    for i in range(bw):
        for j in range(10):
            if j == 9 and i % 7 in (0, 1): continue
            if j == 8 and i % 7 == 0: continue
            c = H("9e7d6b") if (i % 17 == 9 and j > 2) else (H("937e78") if j > 7 else H("a58f84"))
            s.put(bx + i, yb - 16 + j, c)
    s.R(bx, yb - 19, 3, 11, H("ddcdc3")); s.R(bx + 3, yb - 19, 1, 11, H("b7a8a1"))

def glow(s, cx, cy, r=9):
    for py in range(cy - r, cy + r + 1):
        for px in range(cx - r, cx + r + 1):
            d = ((px - cx) ** 2 + (py - cy) ** 2) ** .5
            if d <= r: s.put(px, py, H("ffded3", int(70 * (1 - d / r) ** 1.2) + 8))

def floor_lamp(s, x, yb, lit):
    s.R(x - 3, yb - 2, 8, 2, PIPE[1]); s.R(x - 3, yb - 2, 8, 1, H("ad7860"))
    s.R(x, yb - 34, 1, 32, H("ad7860")); s.R(x + 1, yb - 34, 1, 32, PIPE[1])
    g = (H("f3e6e0"), H("ffded3"), H("d2b8aa")) if lit else (H("8f8580"), H("7e7570"), H("6b625e"))
    s.R(x - 2, yb - 44, 6, 10, g[1]); s.R(x - 2, yb - 44, 2, 10, g[0]); s.R(x + 3, yb - 44, 1, 10, g[2])
    s.R(x - 1, yb - 46, 4, 2, PIPE[1]); s.R(x - 1, yb - 46, 4, 1, H("ad7860"))
    if lit: s.R(x, yb - 40, 1, 3, H("e08a3a")); glow(s, x, yb - 39, 11)
    return x, yb - 39

def bulb(s, x, y, lit):
    s.R(x, YT + 12, 1, y - YT - 12, H("5c4a42")); s.R(x - 1, y, 3, 2, PIPE[1])
    s.R(x - 1, y + 2, 3, 4, H("ffded3") if lit else H("7e7570")); s.put(x, y + 6, H("f3e6e0") if lit else H("6b625e"))
    if lit: glow(s, x, y + 4, 12)
    return x, y + 4

def desk_lamp(s, x, ys, lit):
    s.R(x, ys - 1, 5, 1, PIPE[1]); s.R(x + 2, ys - 3, 1, 2, H("ad7860"))
    s.R(x + 1, ys - 8, 3, 5, H("ffded3") if lit else H("7e7570")); s.R(x + 1, ys - 8, 1, 5, H("f3e6e0") if lit else H("8f8580")); s.R(x + 1, ys - 9, 3, 1, PIPE[1])
    if lit: glow(s, x + 2, ys - 6, 10)
    return x + 2, ys - 6

def bench(s, x, yb, w, h=22, back=True):
    fshadow(s, x, yb, w)
    for lx in (x + 1, x + w - 4):
        s.R(lx, yb - h, 3, h, H("5e2e17")); s.R(lx + 2, yb - h, 1, h, H("45200e"))
    s.R(x + 4, yb - 6, w - 8, 2, H("4f2410"))
    s.R(x, yb - h, w, 6, H("6b3a23")); s.R(x, yb - h + 5, w, 1, H("45200e")); s.R(x + w // 2, yb - h, 1, 5, H("45200e"))
    for kx in (x + w // 4, x + w * 3 // 4): s.R(kx, yb - h + 2, 2, 1, H("c7895f"))
    if back:
        s.R(x, yb - h - 11, w, 8, H("784128")); s.R(x, yb - h - 11, w, 1, H("ad7860"))
        for i in range(0, w, 13): s.R(x + i + 3, yb - h - 8 + (i // 13) % 3, 7, 1, H("8d5940"))
    s.R(x - 2, yb - h - 3, w + 4, 3, H("88543c")); s.R(x - 2, yb - h - 3, w + 4, 1, H("ad7860"))
    for i in range(0, w, 11): s.R(x + i, yb - h - 2 + (i // 11) % 2, 6, 1, H("8d5940") if (i // 11) % 3 else H("834f38"))
    return yb - h - 3

def stool(s, x, yb):
    fshadow(s, x, yb, 12)
    s.R(x + 1, yb - 7, 2, 7, H("78594f")); s.R(x + 9, yb - 7, 2, 7, H("78594f")); s.R(x + 3, yb - 4, 6, 1, H("78594f"))
    s.R(x, yb - 9, 12, 2, H("a28577")); s.R(x, yb - 9, 12, 1, H("b7a8a1"))

def shelf(s, x, yb, w, h, tiers):
    fshadow(s, x, yb, w)
    s.R(x, yb - h, w, h, H("c4c4c4")); s.R(x + w - 2, yb - h, 2, h, H("a9a9a9")); s.R(x, yb - h, w, 1, H("d1d1d1"))
    s.R(x + 2, yb - h + 2, w - 4, h - 3, H("8c8c8c"))
    ys = []
    for t in tiers:
        ty = yb - t
        s.R(x + 2, ty, w - 4, 2, H("cecece")); s.R(x + 2, ty + 2, w - 4, 1, H("707070")); s.R(x + 2, ty - 26 if ty - 26 > yb - h + 2 else yb - h + 2, w - 4, 2, H("979797"))
        ys.append(ty)
    return ys

def cart(s, x, yb, w=66, h=28):
    fshadow(s, x, yb, w)
    for lx in (x, x + w - 2):
        s.R(lx, yb - h, 2, h - 2, H("b1b1b1")); s.R(lx, yb - h, 1, h - 2, H("d4d4d4")); s.R(lx - 1, yb - 3, 4, 3, H("3f3f3f"))
    s.R(x + 2, yb - 10, w - 4, 3, H("707070")); s.R(x + 2, yb - 10, w - 4, 1, H("828282")); s.R(x + 2, yb - 8, w - 4, 1, H("5a5a5a"))
    s.R(x - 2, yb - h - 3, w + 4, 3, H("797979")); s.R(x - 2, yb - h - 3, w + 4, 1, H("979797")); s.R(x - 2, yb - h - 1, w + 4, 1, H("5a5a5a"))
    return yb - h - 3, yb - 10

def rack(s, x, ys, n, filled):
    w = n * 10 + 2
    s.R(x, ys - 2, w, 2, H("6c6c6c")); s.R(x, ys - 2, w, 1, H("979797"))
    for i in range(n):
        cx = x + 6 + i * 10
        if i < filled: s.sprite(TUBE, dict(TPAL, L=LIQ["red"]), cx, ys - 2)
        else: s.R(cx - 3, ys - 3, 6, 1, H("3f3f3f"))
    s.R(x, ys - 8, w, 1, H("d4d4d4")); s.R(x, ys - 7, w, 1, H("979797"))
    s.R(x, ys - 9, 1, 9, H("b1b1b1")); s.R(x + w - 1, ys - 9, 1, 9, H("b1b1b1"))

def jar(s, x, ys, w, h, c=("65534b", "7d6a61", "4a403b")):
    s.R(x, ys - h, w, h, H(c[0])); s.R(x, ys - h, 1, h, H(c[1])); s.R(x + w - 1, ys - h, 1, h, H(c[2])); s.R(x + 1, ys - h - 1, w - 2, 1, H(c[2]))

def medbox(s, x, ys, w=14, h=9):
    s.R(x, ys - h, w, h, H("ededed")); s.R(x, ys - h, w, 1, H("f7f7f7")); s.R(x + w - 1, ys - h, 1, h, H("b9b9b9")); s.R(x, ys - 1, w, 1, H("b9b9b9"))
    s.R(x + w // 2 - 1, ys - h + 2, 2, 5, H("567952")); s.R(x + w // 2 - 3, ys - h + 4, 6, 2, H("567952")); s.R(x + w // 2 - 2, ys - h - 2, 4, 1, H("d4d4d4"))

def note(s, x, y, w=9, h=11):
    s.R(x, y, w, h, PAPER); s.R(x + w - 1, y, 1, h, H("b7a8a1")); s.R(x, y + h - 1, w, 1, H("b7a8a1"))
    for j in range(3, h - 2, 2): s.R(x + 2, y + j, w - 4 - (j % 3), 1, INK)
    s.put(x + w // 2, y, PIPE[1])

def book(s, x, ys, open_):
    if open_:
        s.R(x, ys - 1, 11, 1, H("cbc1bc")); s.R(x, ys - 2, 5, 1, H("ddcdc3")); s.R(x + 6, ys - 2, 5, 1, H("ddcdc3")); s.put(x + 5, ys - 1, INK)
    else:
        s.R(x + 1, ys - 2, 8, 2, H("8c4d32")); s.R(x + 1, ys - 2, 8, 1, H("ad7860")); s.R(x + 1, ys - 1, 1, 1, H("cbc1bc"))

def floor_book(s, x, y, open_):
    if open_:
        s.R(x, y, 7, 4, H("cbc1bc")); s.R(x + 8, y, 7, 4, H("cbc1bc")); s.R(x + 7, y, 1, 4, INK)
        for j in (1, 2): s.R(x + 1, y + j, 5, 1, H("a9968d") if j == 2 else INK); s.R(x + 9, y + j, 5, 1, H("a9968d") if j == 2 else INK)
    else:
        s.R(x + 3, y, 9, 4, H("8c4d32")); s.R(x + 3, y, 9, 1, H("ad7860")); s.R(x + 3, y + 4, 9, 1, H("cbc1bc"))

def cloak(s, x, y):
    s.put(x, y - 1, PIPE[1]); s.put(x, y - 2, PIPE[0])
    for j in range(24):
        hw = min(7, 2 + j * .3)
        for i in range(int(-hw), int(hw) + 1):
            if j > 20 and hsh(i + x, j) % 3 == 0: continue
            c = H("4a3a33") if i > 2 else (H("6f5d55") if i == -2 else H("5a463d"))
            if i == 1 and j > 4: c = H("4a3a33")
            s.put(x + i, y + j, c)

def stove(s, x, yb, lit):
    fshadow(s, x, yb, 30)
    T = YT + 12; s.R(x + 13, T, 1, yb - 24 - T, PIPE[0]); s.R(x + 14, T, 1, yb - 24 - T, PIPE[1]); s.R(x + 15, T, 1, yb - 24 - T, PIPE[2])
    s.R(x + 2, yb - 2, 3, 2, H("312926")); s.R(x + 25, yb - 2, 3, 2, H("312926"))
    s.R(x, yb - 22, 30, 20, H("65534b")); s.R(x + 29, yb - 22, 1, 20, H("5a463d")); s.R(x - 1, yb - 24, 32, 2, H("6f5d55")); s.R(x - 1, yb - 24, 32, 1, H("7d6a61"))
    for j in range(11):
        for i in range(18):
            c = H("29201d")
            if (i + j) % 3 == 0: c = (H("e08a3a") if j > 5 else H("8c4d32")) if lit else H("4c382f")
            s.put(x + 6 + i, yb - 18 + j, c)
    jar(s, x + 4, yb - 24, 7, 6, ("5a5a5a", "767676", "363636"))
    if lit: glow(s, x + 15, yb - 12, 13)
    return x + 15, yb - 12

def window(s, x, y, w, h):       # boarded-up window
    s.R(x - 2, y - 2, w + 4, h + 4, H("5c4a42")); s.R(x - 2, y - 2, w + 4, 1, H("7d6a61")); s.R(x, y, w, h, H("15100d"))
    s.R(x + w // 2, y, 1, h, H("5c4a42")); s.R(x + 3, y + 4, 6, 9, H("2a2a33")); s.R(x + w - 12, y + h - 14, 7, 8, H("2a2a33"))
    for k, by in enumerate((y + 5, y + h // 2, y + h - 9)):
        o = (-2, 1, -1)[k]
        s.R(x - 4, by + o, w + 8, 5, H("877459")); s.R(x - 4, by + o, w + 8, 1, H("988365")); s.R(x - 4, by + o + 4, w + 8, 1, H("635541"))
        s.put(x - 2, by + o + 2, H("3d3937")); s.put(x + w + 1, by + o + 2, H("3d3937"))

# ------------------------------- bed scenes (arg: saved) -------------------------------
def bed_a(saved):      # A. the designer's own bedroom pieces: bed, standing lamp, dresser, diary on the floor
    s = F(); wall(s, stains=[(92, 52, 26, 13), (236, 110, 22, 8)], cracks=[[(150, 22), (152, 30), (150, 37), (153, 46), (152, 54)], [(210, 70), (214, 76), (213, 84)]])
    pipes(s, drops=[(216, FL - 4)]); floor(s)
    cloak(s, 200, 74)
    top = dresser(s, 140, 143); jar(s, 147, top, 6, 7, ("8f7973", "a58f84", "5c4a42")); note(s, 164, 74)
    bed(s, 34, 145)
    lx, ly = floor_lamp(s, 18, 148, not saved)
    floor_book(s, 112, 158, not saved); litter(s, [(60, 166, 'p'), (190, 160, 'g'), (228, 170, 'g'), (150, 172, 'g')])
    light(s, lx + 50, ly + 24, .34 if saved else .56, 150 if saved else 200)
    return s.im

def bed_b(saved):      # B. writing desk with the diary next to the bed
    s = F(); wall(s, stains=[(190, 44, 22, 12), (40, 110, 20, 8)], cracks=[[(118, 24), (120, 33), (118, 41), (121, 50)]])
    window(s, 46, 70, 40, 26)
    pipes(s, drops=[(304, FL - 4)]); floor(s)
    note(s, 140, 76); note(s, 152, 72, 8, 9); note(s, 166, 78, 10, 12)
    cloak(s, 208, 74)
    bed(s, 14, 145, 92)
    top = bench(s, 132, 145, 62, 20, back=False)
    book(s, 146, top, not saved); lx, ly = desk_lamp(s, 178, top, not saved); jar(s, 136, top, 5, 6, ("8f7973", "a58f84", "5c4a42"))
    stool(s, 154, 162)
    crate(s, 256, 143, 30, 16)
    litter(s, [(96, 164, 'p'), (210, 168, 'g'), (40, 172, 'g'), (238, 158, 'g')])
    light(s, lx - 30, ly + 30, .34 if saved else .56, 150 if saved else 200)
    return s.im

def bed_c(saved):      # C. bed beside the stove, crate as bedside table
    s = F(); wall(s, stains=[(110, 50, 24, 12), (250, 108, 20, 8)], cracks=[[(228, 24), (231, 32), (229, 40), (232, 50)]], brick=(150, 70, 40, 20))
    pipes(s, drops=[(306, FL - 4)]); floor(s)
    cloak(s, 206, 74)
    lx, ly = stove(s, 18, 145, not saved)
    bed(s, 62, 145, 96)
    crate(s, 166, 143, 22, 14); book(s, 171, 127, not saved)
    crate(s, 254, 143, 32, 18)
    stool(s, 28, 166)
    litter(s, [(110, 164, 'p'), (200, 170, 'g'), (150, 158, 'g'), (236, 164, 'g')])
    light(s, lx + 40, ly + 10, .32 if saved else .54, 150 if saved else 200)
    return s.im

# ------------------------------- potion scenes (arg: filled count) -------------------------------
def pot_a(n):          # A. the potion icon's steel cart in the middle
    s = F(); wall(s, stains=[(70, 48, 24, 12), (240, 110, 22, 8)], cracks=[[(160, 24), (162, 32), (160, 40), (163, 48)]])
    pipes(s, drops=[(8, FL - 4), (14, 96)]); floor(s)
    note(s, 140, 78)
    lx, ly = bulb(s, 112, 72, True)
    crate(s, 20, 143, 36, 18); crate(s, 26, 123, 24, 12)
    ys = shelf(s, 172, 143, 44, 62, (2, 22, 42))
    jar(s, 178, ys[0], 7, 9); crate(s, 190, ys[0], 16, 8); medbox(s, 177, ys[1]); jar(s, 198, ys[1], 6, 8, ("9ba476", "b6bf91", "7d875c")); jar(s, 180, ys[2], 6, 8, ("8f7973", "a58f84", "5c4a42")); jar(s, 192, ys[2], 5, 6, ("7b78a9", "9a98c4", "625f8c"))
    top, low = cart(s, 80, 152); jar(s, 90, low, 7, 8, ("8f7973", "a58f84", "5c4a42")); crate(s, 116, low, 16, 7)
    rack(s, 88, top, 4, n); s.R(134, top - 1, 8, 1, PAPER)
    litter(s, [(60, 166, 'p'), (166, 164, 'g'), (230, 170, 'g'), (40, 158, 'g')])
    light(s, lx, ly + 30, .56, 190)
    return s.im

def pot_b(n):          # B. Selena's wooden workbench
    s = F(); wall(s, stains=[(40, 50, 22, 12), (250, 108, 22, 8)], cracks=[[(196, 24), (198, 32), (196, 40)]])
    pipes(s, drops=[(304, FL - 4)]); floor(s)
    note(s, 58, 78); note(s, 70, 74, 8, 9); note(s, 150, 80, 10, 12)
    lx, ly = bulb(s, 108, 72, True)
    top = bench(s, 44, 145, 124, 22)
    jar(s, 50, top, 7, 9, ("8f7973", "a58f84", "5c4a42")); jar(s, 60, top, 5, 6); rack(s, 78, top, 4, n)
    s.R(128, top - 1, 9, 1, PAPER); jar(s, 146, top, 6, 8, ("9ba476", "b6bf91", "7d875c")); jar(s, 155, top, 5, 6, ("7b78a9", "9a98c4", "625f8c"))
    stove(s, 184, 145, True)
    stool(s, 96, 164)
    crate(s, 256, 143, 30, 16)
    litter(s, [(60, 168, 'p'), (150, 166, 'g'), (230, 170, 'g'), (20, 160, 'g')])
    light(s, lx, ly + 30, .56, 190)
    return s.im

def pot_c(n):          # C. the white shelf of the current potion room, enlarged
    s = F(); wall(s, stains=[(200, 50, 22, 12), (20, 110, 16, 8)], cracks=[[(180, 24), (182, 32), (180, 40), (183, 50)]], brick=(176, 84, 34, 18))
    pipes(s, drops=[(8, FL - 4)]); floor(s)
    lx, ly = bulb(s, 164, 70, True)
    ys = shelf(s, 38, 143, 112, 78, (2, 27, 52))
    crate(s, 46, ys[0], 26, 12); jar(s, 80, ys[0], 8, 11); jar(s, 92, ys[0], 6, 8, ("8f7973", "a58f84", "5c4a42")); crate(s, 112, ys[0], 28, 10)
    jar(s, 46, ys[1], 6, 8, ("9ba476", "b6bf91", "7d875c")); rack(s, 64, ys[1], 4, n); medbox(s, 122, ys[1])
    crate(s, 48, ys[2], 30, 10); jar(s, 90, ys[2], 6, 8, ("7b78a9", "9a98c4", "625f8c")); jar(s, 100, ys[2], 7, 10); jar(s, 126, ys[2], 6, 7, ("8f7973", "a58f84", "5c4a42"))
    top = bench(s, 172, 145, 38, 16, back=False); s.R(180, top - 1, 9, 1, PAPER); jar(s, 198, top, 5, 6)
    crate(s, 256, 143, 30, 16)
    litter(s, [(170, 166, 'p'), (110, 164, 'g'), (230, 170, 'g'), (20, 160, 'g')])
    light(s, lx - 40, ly + 30, .56, 190)
    return s.im

if __name__ == "__main__":
    out = sys.argv[1]; ims = []
    for name, fn, states in (("bed_a", bed_a, (0, 1)), ("bed_b", bed_b, (0, 1)), ("bed_c", bed_c, (0, 1)),
                             ("pot_a", pot_a, (2, 0)), ("pot_b", pot_b, (2, 0)), ("pot_c", pot_c, (2, 0))):
        for i, st in enumerate(states):
            im = fn(st).crop((0, YT, 224, 180)); im.save(f"{out}/f_{name}{i}.png")
            if i == 0: ims.append(im)
    sheet = Image.new("RGB", (224 * 4 * 3, 126 * 4 * 2))
    for i, im in enumerate(ims): sheet.paste(im.resize((896, 504), Image.NEAREST).convert("RGB"), ((i % 3) * 896, (i // 3) * 504))
    sheet.save(f"{out}/f_preview.png")
