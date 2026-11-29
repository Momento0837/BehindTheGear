# Bed room concept mockups, same isometric technique/palette as gen.py (designer's base art).
import sys
from PIL import Image
from gen import *

FRAME = dict(t=H("9e9e9e"), l=H("828282"), r=H("6c6c6c"), hl=H("b5b5b5"), leg=H("5a5a5a"))
BLANKET = dict(t=H("bca598"), l=H("a58f84"), r=H("937e78"), hl=H("cbb5a8"), fold=H("9e7d6b"))
PILLOW = dict(t=H("cdb9ad"), l=H("b7a8a1"), r=H("a58f84"), hl=H("ddcdc3"))
DRESS = dict(t=H("8f7973"), l=H("856d66"), r=H("795f57"), hl=H("a58f84"), line=H("5c4a42"))
COPPER = (H("ad7860"), H("8d5940"), H("583626"))

def bed(s, x0, x1, y0, y1, along='x'):
    """Metal frame bed like the designer's Bed icon: grey rails, beige blanket, lighter pillow. Head at the low end."""
    s.shadow(x0, x1, y0, y1, 3)
    for lx, ly in ((x0, y0), (x1 - 1, y0), (x0, y1 - 1), (x1 - 1, y1 - 1)):
        s.box(lx, lx + 1, ly, ly + 1, 0, 6, FRAME['hl'], FRAME['l'], FRAME['leg'])
    s.box(x0, x1, y0, y1, 6, 8.5, FRAME['t'], FRAME['l'], FRAME['r'], FRAME['hl'])
    if along == 'x':
        px0, bx0 = x0 + .8, x0 + 7
        s.box(px0, bx0 - .5, y0 + 1.5, y1 - 1.5, 8.5, 11, PILLOW['t'], PILLOW['l'], PILLOW['r'], PILLOW['hl'])
        drape = lambda x, z: None if z < 7 + (int(x * 1.3) % 5 in (0, 1)) else (BLANKET['fold'] if int(x) % 9 == 4 else BLANKET['l'])
        s.lf(y1 + .01, bx0, x1 - .5, 5, 12, drape)
        s.rf(x1 - .5 + .01, y0 + .5, y1, 8.5, 12, BLANKET['r'])
        s.top(bx0, x1 - .5, y0 + .5, y1, 12, lambda x, y: BLANKET['hl'] if (x1 - .5 - x < .5 or y1 - y < .5 or x - bx0 < .6)
              else (BLANKET['fold'] if abs(x - bx0 - 3) < .3 else BLANKET['t']))
    else:
        py0, by0 = y0 + .8, y0 + 7
        s.box(x0 + 1.5, x1 - 1.5, py0, by0 - .5, 8.5, 11, PILLOW['t'], PILLOW['l'], PILLOW['r'], PILLOW['hl'])
        drape = lambda y, z: None if z < 7 + (int(y * 1.3) % 5 in (0, 1)) else (H("856d66") if int(y) % 9 == 4 else BLANKET['r'])
        s.lf(y1 - .5 + .01, x0 + .5, x1, 8.5, 12, BLANKET['l'])
        s.rf(x1 + .01, by0, y1 - .5, 5, 12, drape)
        s.top(x0 + .5, x1, by0, y1 - .5, 12, lambda x, y: BLANKET['hl'] if (y1 - .5 - y < .5 or x1 - x < .5 or y - by0 < .6)
              else (BLANKET['fold'] if abs(y - by0 - 3) < .3 else BLANKET['t']))

def floor_lamp(s, x, y, lit=True):
    """Designer's standing lamp: copper pole, glass cylinder with a flame."""
    s.box(x - 1, x + 2, y - 1, y + 2, 0, 1, COPPER[0], COPPER[1], COPPER[2])
    s.box(x, x + 1, y, y + 1, 1, 24, COPPER[0], COPPER[0], COPPER[1])
    g = (H("f3e6e0"), H("ffded3"), H("d2b8aa")) if lit else (H("8f8580"), H("7e7570"), H("6b625e"))
    s.box(x - .7, x + 1.7, y - .7, y + 1.7, 24, 32, g[0], g[1], g[2])
    s.box(x - .4, x + 1.4, y - .4, y + 1.4, 32, 33.5, COPPER[0], COPPER[1], COPPER[2])
    px, py = s.P(x + .5, y + 1.7, 27)
    if lit:
        for dy in (0, 1, 2): s.put(px, py - dy, H("e08a3a") if dy else H("c7895f"))
        for r, a_ in ((4, 120), (5, 70), (6, 35)):
            for dx in range(-r, r + 1):
                for dy in range(-r - 2, r + 3):
                    if max(abs(dx), abs(dy) * .7) >= r - .5 and max(abs(dx), abs(dy) * .7) < r + .5: s.put(px + dx, py - 1 + dy, H("ffded3", a_))
    return px, py

def dresser(s, x0, x1, y0, y1, h=14, face='l'):
    def fr(a, z):
        if abs(z - h / 2) < .5 or z < 1: return DRESS['line']
        if abs(a - (x0 + x1) / 2 if face == 'l' else a - (y0 + y1) / 2) < .7 and (abs(z - h * .75) < .7 or abs(z - h * .28) < .7): return H("c7895f")
        return DRESS['l'] if face == 'l' else DRESS['r']
    s.shadow(x0, x1, y0, y1, 3)
    s.lf(y1, x0, x1, 0, h, fr if face == 'l' else DRESS['l'])
    s.rf(x1, y0, y1, 0, h, fr if face == 'r' else DRESS['r'])
    s.top(x0, x1, y0, y1, h, lambda x, y: DRESS['hl'] if (x1 - x < .5 or y1 - y < .5) else DRESS['t'])

def book(s, x, y, z, open_=True):
    if open_:
        f = lambda a, b: INK if (int(b * 2) % 3 == 1 and int(a * 2) % 9 not in (0, 8)) else H("cbc1bc")
        s.top(x, x + 4, y, y + 3, z + .01, f); s.top(x + 4.4, x + 8.4, y, y + 3, z + .01, f)
    else:
        s.box(x + 2, x + 6.5, y, y + 3.2, z, z + 1.2, H("8c4d32"), H("6b3a23"), H("4f2410"), H("ad7860"))

def cloak(s, wall, a, z):       # Eden's tattered cloak on a wall peg
    def f(q, zz):
        d = q - a; h = z - zz
        if h < 0 or h > 16 or abs(d - 3) > (1.2 if h < 1.5 else 2.4 + h * .05): return None
        if h > 13 and int(d * 2 + h) % 3 == 0: return None      # torn hem
        return H("4a3a33") if d > 3.4 else (H("6f5d55") if abs(d - 2.2) < .4 else H("5a463d"))
    (s.rf(.02, a - 2, a + 8, z - 17, z + 1, f) if wall == 'L' else s.lf(.02, a - 2, a + 8, z - 17, z + 1, f))
    px, py = s.P(0, a + 3, z + 1) if wall == 'L' else s.P(a + 3, 0, z + 1)
    s.put(px, py, COPPER[2]); s.put(px, py - 1, COPPER[1])

def stove(s, x0, x1, y0, y1, lit=True):
    s.box(x0, x1, y0, y1, 0, 14, H("6f5d55"), H("65534b"), H("5a463d"), H("7d6a61"), sh=True)
    ember = (H("e08a3a"), H("8c4d32")) if lit else (H("4c382f"), H("29201d"))
    s.rf(x1 + .01, y0 + 2, y1 - 2, 3, 11, lambda y, z: H("29201d") if int(z + y) % 3 else ember[0] if z < 7 else ember[1])

def small_lamp(s, x, y, z, lit=True):
    s.box(x, x + 1.5, y, y + 1.5, z, z + 2, COPPER[0], COPPER[1], COPPER[2])
    s.box(x + .1, x + 1.4, y + .1, y + 1.4, z + 2, z + 6, *( (H("f3e6e0"), H("ffded3"), H("d2b8aa")) if lit else (H("8f8580"), H("7e7570"), H("6b625e")) ))
    return s.P(x, y, z + 4)

def scene_a(saved):   # A. the designer's own bedroom, enlarged: bed, standing lamp, dresser, diary on the floor
    s = Scn(); room(s)
    stain(s, 'R', 28, 42, 30, 52, H("978a85")); stain(s, 'L', 30, 42, 6, 22, H("a29590"))
    crack(s, 'R', 8, 56, [(.5,-1),(0,-1),(.5,-1),(.5,-1),(0,-1),(1,-1),(.5,-1),(0,-1),(.5,-1)], H("7e7977"))
    cloak(s, 'R', 14, 40)
    dresser(s, 28, 42, 1, 9, 14, 'l')
    jar(s, 31, 3, 14, 3, 5, (H("8f7973"), H("7d6a61"), H("5c4a42")))
    bed(s, 2, 15, 6, 34, 'y')
    lx, ly = floor_lamp(s, 5, 40, not saved)
    book(s, 22, 30, 0, not saved)
    debris(s, [(34, 24, 'p'), (40, 36, 'g'), (18, 42, 'g'), (26, 18, 'g')])
    light(s, lx + 30, ly + 20, .36 if saved else .56, 110 if saved else 140)
    return s.im

def scene_b(saved):   # B. bed along the right wall, writing desk with the diary on the left wall
    s = Scn(); room(s)
    stain(s, 'L', 6, 20, 30, 50, H("a29590")); stain(s, 'R', 30, 44, 26, 44, H("978a85"))
    crack(s, 'L', 40, 50, [(0,-1),(.5,-1),(0,-1),(.5,-1),(.5,-1),(0,-1),(-.5,-1),(0,-1),(.5,-1)], H("89807c"))
    pipe_h(s, 'R', 0, 46, 54); pipe_v(s, 'R', 43, 0, 54)
    note(s, 'L', 26, 34); note(s, 'L', 33, 36, 4, 5)
    cloak(s, 'R', 36, 44)
    bed(s, 4, 32, 2, 15, 'x')
    # writing desk (wood, same grain as the workshop bench) with diary and lamp
    dx0, dx1, dy0, dy1 = 1, 10, 22, 38
    s.shadow(dx0, dx1, dy0, dy1, 3)
    for lx_, ly_ in ((dx0, dy0), (dx1 - 1.5, dy0), (dx0, dy1 - 1.5), (dx1 - 1.5, dy1 - 1.5)):
        s.box(lx_, lx_ + 1.5, ly_, ly_ + 1.5, 0, 12, WOOD['leg'], WOOD['leg'], WOOD['legd'])
    s.lf(dy1, dx0, dx1, 12, 15, WOOD['l'])
    s.rf(dx1, dy0, dy1, 12, 15, lambda y, z: H("c7895f") if (abs(y - 30) < .8 and 13 < z < 13.8) else WOOD['r'])
    s.top(dx0, dx1, dy0, dy1, 15, lambda x, y: WOOD['hl'] if (dx1 - x < .5 or dy1 - y < .5) else grain(y, x))
    lx, ly = small_lamp(s, 2.5, 24, 15, not saved)
    book(s, 1.5, 30, 15, not saved) if saved else (s.top(3, 6.5, 28, 32, 15.01, lambda a, b: INK if (int(a * 2) % 3 == 1 and int(b * 2) % 9 not in (0, 8)) else H("cbc1bc")),
                                                    s.top(3, 6.5, 32.4, 36.4, 15.01, lambda a, b: INK if (int(a * 2) % 3 == 1 and int(b * 2) % 9 not in (0, 8)) else H("cbc1bc")))
    s.box(14, 19, 28, 33, 0, 7, H("a28577"), H("856b62"), H("78594f"), H("b7a8a1"), sh=True)   # stool
    crate(s, 36, 44, 4, 12, 0, 8)
    debris(s, [(26, 26, 'p'), (36, 34, 'g'), (22, 40, 'g'), (40, 22, 'g')])
    light(s, lx + 34, ly + 26, .36 if saved else .54, 110 if saved else 140)
    return s.im

def scene_c(saved):   # C. bed by the stove: copper pipes, trunk as a bedside table with the diary
    s = Scn(); room(s)
    stain(s, 'R', 6, 18, 28, 48, H("978a85")); stain(s, 'L', 28, 40, 34, 52, H("a29590"))
    crack(s, 'R', 38, 50, [(.5,-1),(0,-1),(.5,-1),(.5,0),(.5,-1),(0,-1),(1,-1),(.5,-1)], H("7e7977"))
    pipe_v(s, 'L', 8, 14, 60); pipe_v(s, 'L', 11, 14, 42); pipe_h(s, 'L', 11, 16, 42); pipe_v(s, 'L', 16, 42, 60)
    cloak(s, 'L', 30, 42)
    stove(s, 1, 10, 4, 17, not saved)
    jar(s, 3, 7, 14, 4, 6, (H("5a5a5a"), H("494949"), H("363636")))
    crate(s, 13, 20, 2, 9, 0, 9)                      # trunk used as a bedside table
    book(s, 12.6, 3.5, 9, not saved)
    lx, ly = small_lamp(s, 15, 6.5, 9, not saved) if False else (0, 0)
    bed(s, 22, 44, 2, 15, 'x') if False else bed(s, 21, 45, 2, 15, 'x')
    s.box(6, 14, 30, 38, 0, 7, H("a28577"), H("856b62"), H("78594f"), H("b7a8a1"), sh=True)     # low stool by the fire
    crate(s, 34, 43, 30, 39, 0, 8)
    debris(s, [(26, 28, 'p'), (20, 40, 'g'), (40, 24, 'g'), (14, 24, 'g')])
    gx, gy = s.P(10, 10, 6)
    light(s, gx + 26, gy + 14, .34 if saved else .52, 105 if saved else 140)
    return s.im

if __name__ == "__main__":
    out = sys.argv[1]; ims = {}
    for k, fn in (("a", scene_a), ("b", scene_b), ("c", scene_c)):
        for f in (0, 1):
            im = fn(bool(f)); ims[k + str(f)] = im; im.save(f"{out}/bed_{k}{f}.png")
    sheet = Image.new("RGB", (210 * 4 * 3, 170 * 4 * 2))
    for i, k in enumerate("abc"):
        for j in (0, 1):
            sheet.paste(ims[k + str(j)].crop((0, 0, 210, 170)).resize((840, 680), Image.NEAREST).convert("RGB"), (i * 840, j * 680))
    sheet.save(f"{out}/bed_preview.png")
