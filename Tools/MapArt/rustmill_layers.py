"""녹슨 제재소 (#8_RustMill) 배경 레이어 5장 + 조명 마스크 2장 + 노멀맵 2장 + 깃발 천. 디자이너 맵(Assets/!Map/#1_Forest)의 결을 그대로 따른다.

    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_layers.py            # 검수용 (Docs/RustMill/review/)
    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_layers.py --install  # 승인 후: Assets/!Map/#8_RustMill/

디자이너 맵에서 잰 규칙 (계획서 §3.1 표의 L5 값은 실제와 달라 실측을 따른다):
- 576 x 108 px, 흑백만. 레이어마다 회색 한 가지의 평평한 실루엣, 외곽선 없음.
  L1 #171717 전경 / L2 #2D2D2D 근경 + 땅 띠(95~107행 전체) / L3 #6B6B6B 중경 / L4 #AEAEAE 먼 중경 /
  L5 #878787 바탕 전체 + 먼 실루엣만 밝은 회색 체크 점묘(위가 밝고 촘촘, 아래로 성김).
- 나무·풀은 들쭉날쭉한 픽셀 가장자리, 건물·기계는 곧은 직선 덩어리. 투명 구멍으로 모양을 읽히게 한다.
- 캐릭터가 서는 땅 선은 Forest와 같은 95행. 가운데(볼트 전투 구간)는 낮고 비워 둔다.
"""
import math, os, random, sys
from PIL import Image, ImageDraw

W, H = 576, 108
GROUND = 95
L1, L2, L3, L4, L5 = (23, 23, 23), (45, 45, 45), (107, 107, 107), (174, 174, 174), (135, 135, 135)
# Two extra tones per near / mid / far-mid layer for detail (the designer's reworked #2_Garbage layers shade their
# shapes inside the same grey family): a darker groove / seam / shadow tone and a lighter catch-light tone.
DARK = {L2: (34, 34, 34), L3: (88, 88, 88), L4: (156, 156, 156)}
LIGHT = {L2: (62, 62, 62), L3: (126, 126, 126), L4: (190, 190, 190)}
BOTTOM = H - 1   # structures run down to the layer's bottom row: the far layers sit higher on screen (parallax)
BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
REVIEW = os.path.join(ROOT, 'Docs', 'RustMill', 'review', 'layers')
INSTALL = os.path.join(ROOT, 'Assets', '!Map', '#8_RustMill')


# ---------------------------------------------------------------- drawing helpers

def layer():
    return Image.new('RGBA', (W, H), (0, 0, 0, 0))


def px(im, x, y, c):
    x, y = int(round(x)), int(round(y))
    if 0 <= x < W and 0 <= y < H: im.putpixel((x, y), c + (255,))


def clear(im, x, y):
    x, y = int(round(x)), int(round(y))
    if 0 <= x < W and 0 <= y < H: im.putpixel((x, y), (0, 0, 0, 0))


def rect(im, x0, y0, x1, y1, c):
    ImageDraw.Draw(im).rectangle([x0, y0, x1, y1], fill=c + (255,))


def hole(im, x0, y0, x1, y1):
    ImageDraw.Draw(im).rectangle([x0, y0, x1, y1], fill=(0, 0, 0, 0))


def poly(im, pts, c):
    ImageDraw.Draw(im).polygon(pts, fill=c + (255,))


def line(im, x0, y0, x1, y1, c, width=1):
    ImageDraw.Draw(im).line([(x0, y0), (x1, y1)], fill=c + (255,), width=width)


def disc(im, cx, cy, r, c):
    ImageDraw.Draw(im).ellipse([cx - r, cy - r, cx + r, cy + r], fill=c + (255,))


def ring(im, cx, cy, r, w, c):
    """A solid rim of width w (pixel-exact, so no anti-aliased grey)."""
    for y in range(int(cy - r - 1), int(cy + r + 2)):
        for x in range(int(cx - r - 1), int(cx + r + 2)):
            d = math.hypot(x - cx, y - cy)
            if r - w < d <= r: px(im, x, y, c)


def gear(im, cx, cy, r, teeth, c, tooth=3, hub=0, phase=0.0, spokes=0):
    for y in range(int(cy - r - tooth - 1), int(cy + r + tooth + 2)):
        for x in range(int(cx - r - tooth - 1), int(cx + r + tooth + 2)):
            d = math.hypot(x - cx, y - cy)
            a = (math.atan2(y - cy, x - cx) + phase) % (2 * math.pi)
            on_tooth = (a * teeth / (2 * math.pi)) % 1 < .45
            if d <= r or (on_tooth and d <= r + tooth): px(im, x, y, c)
    if spokes:                                                    # open the wheel between the spokes
        for y in range(int(cy - r), int(cy + r + 1)):
            for x in range(int(cx - r), int(cx + r + 1)):
                d = math.hypot(x - cx, y - cy)
                if not (hub < d < r - 2): continue
                a = (math.atan2(y - cy, x - cx) + phase) % (2 * math.pi / spokes)
                if min(a, 2 * math.pi / spokes - a) * d > 1.2: clear(im, x, y)


def blob(im, cx, cy, rx, ry, c, rng, rough=.25):
    """Leafy mass: an ellipse with a bitten, tufted edge (Forest L3/L4 canopies)."""
    for y in range(int(cy - ry - 3), int(cy + ry + 4)):
        for x in range(int(cx - rx - 3), int(cx + rx + 4)):
            d = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2
            edge = 1 + rough * (math.sin(x * .9 + y * .4) * .5 + math.sin(x * .37 - y * 1.3) * .5) + rng.uniform(-.1, .1)
            if d <= edge: px(im, x, y, c)


def chew(im, c, rng, p=.18):
    """Break up a foliage edge pixel by pixel so it reads hand-placed."""
    pix = im.load()
    edge = [(x, y) for y in range(1, H - 1) for x in range(1, W - 1)
            if pix[x, y][3] and pix[x, y][:3] == c and any(pix[x + dx, y + dy][3] == 0 for dx, dy in ((1, 0), (-1, 0), (0, -1)))]
    for x, y in edge:
        r = rng.random()
        if r < p: pix[x, y] = (0, 0, 0, 0)
        elif r < p * 1.7 and pix[x, y - 1][3] == 0: pix[x, y - 1] = c + (255,)


def blade(im, x, h, bend, c, root=2):
    """Forest L1 grass: a tapering curve, thick at the root."""
    for k in range(h):
        t = k / h
        bx = x + bend * t * t
        for w in range(max(1, round(root * (1 - t)))):
            px(im, bx + w, H - 1 - k, c)


def chain(im, x0, y0, x1, y1, sag, c):
    n = int(max(abs(x1 - x0), abs(y1 - y0)) * 1.3) + 1
    for i in range(n + 1):
        t = i / n
        x = x0 + (x1 - x0) * t
        y = y0 + (y1 - y0) * t + sag * math.sin(math.pi * t)
        px(im, x, y, c)
        if i % 3 == 0: px(im, x, y + 1, c)


def tint(im, x0, y0, x1, y1, c):
    """Paint a detail tone only where the layer is already drawn."""
    pix = im.load()
    for y in range(max(0, int(y0)), min(H, int(y1) + 1)):
        for x in range(max(0, int(x0)), min(W, int(x1) + 1)):
            if pix[x, y][3]: pix[x, y] = c + (255,)


def tint_px(im, x, y, c):
    x, y = int(round(x)), int(round(y))
    if 0 <= x < W and 0 <= y < H and im.getpixel((x, y))[3]: im.putpixel((x, y), c + (255,))


def speckle(im, base, rng, dark=.05):
    """Leafy masses: scattered darker clusters inside, lighter tips on the top edge (no outline)."""
    pix = im.load()
    for y in range(1, H - 1):
        for x in range(1, W - 1):
            if pix[x, y][:3] != base or not pix[x, y][3]: continue
            if pix[x, y - 1][3] == 0 and rng.random() < .45: pix[x, y] = LIGHT[base] + (255,)
            elif rng.random() < dark and pix[x, y - 1][3]:
                for dx, dy in ((0, 0), (1, 0), (0, 1)):
                    if pix[x + dx, y + dy][3] and pix[x + dx, y + dy][:3] == base: pix[x + dx, y + dy] = DARK[base] + (255,)


def plank_wall(im, x0, y0, x1, y1, c, rng, gaps=3):
    """A board wall: solid, with a few missing / short boards so it is read as planks without outlines."""
    rect(im, x0, y0, x1, y1, c)
    for _ in range(gaps):
        bx = rng.randint(x0 + 3, x1 - 5)
        top = rng.randint(y0 + 4, y1 - 12)
        hole(im, bx, top, bx + 1, top + rng.randint(4, 9))


# ---------------------------------------------------------------- L5: sky (flat #878787) + dithered far forest and smoke

def far(rng):
    im = Image.new('RGBA', (W, H), L5 + (255,))
    mask = layer()
    white = (255, 255, 255)
    x = -8
    while x < W + 10:                                             # far tree line, like the Forest's
        blob(mask, x, rng.randint(54, 64), rng.randint(12, 22), rng.randint(8, 13), white, rng, .32)
        rect(mask, x - 1, 60, x + rng.randint(0, 1), BOTTOM, white)
        x += rng.randint(16, 26)
    for sx, top in ((101, 20), (125, 28)):                        # smoke from the two chimneys in L4, drifting east
        for y in range(2, top):
            t = (top - y) / top
            cx = sx + t * 26 + math.sin(y * .25 + sx) * (1 + 4 * t)
            half = 1.5 + 5 * t
            for xx in range(int(cx - half), int(cx + half) + 1): px(mask, xx, y, white)
    m = mask.load()
    for y in range(H):
        for xx in range(W):
            if m[xx, y][3] == 0: continue
            level = max(.08, min(.62, .62 - (y - 44) / 72)) if y > 30 else .3
            shade = int(max(150, min(204, 204 - (y - 44) * 1.1)))
            if BAYER[y % 4][xx % 4] / 16 < level: im.putpixel((xx, y), (shade, shade, shade, 255))
    return im


# ---------------------------------------------------------------- L4: canopy corners, chimneys, clock tower, sheds

def far_mid(rng):
    im = layer()
    blob(im, 18, 6, 70, 18, L4, rng, .3)                          # tree canopy over the west edge (Forest L4)
    blob(im, 88, 0, 40, 10, L4, rng, .3)
    for dx, lean in ((-6, .4), (22, -.3)):
        for y in range(14, BOTTOM + 1):
            t = (y - 14) / (BOTTOM - 14)
            cx = 18 + dx + lean * (1 - t) * 8
            for xx in range(int(cx - 1 - t), int(cx + 2 + t)): px(im, xx, y, L4)
    blob(im, 556, 4, 46, 14, L4, rng, .3)                         # canopy over the east edge
    chew(im, L4, rng, .12)
    speckle(im, L4, rng)
    # ---- structures: straight edges, drawn over the foliage
    for x0, x1, top in ((96, 106, 22), (120, 129, 30)):          # two brick chimneys (smoke in L5)
        rect(im, x0, top, x1, BOTTOM, L4)
        rect(im, x0 - 1, top, x1 + 1, top + 2, L4)
        tint(im, x0 - 1, top, x1 + 1, top, LIGHT[L4])                       # lit cap
        tint(im, x1 - 2, top + 3, x1, BOTTOM, DARK[L4])                       # shaded side
        for by in range(top + 5, BOTTOM, 4):                                  # brick courses, staggered joints
            tint(im, x0, by, x1 - 3, by, DARK[L4])
            jx = x0 + (3 if (by // 4) % 2 else 6)
            tint(im, jx, by - 3, jx, by - 1, DARK[L4])
    # saw-tooth shed roofs of the old works behind the mill yard
    for i, x0 in enumerate(range(60, 214, 22)):
        poly(im, [(x0, 70), (x0 + 16, 58 - (i % 2) * 2), (x0 + 16, 70)], L4)
        line(im, x0 + 1, 69, x0 + 15, 59 - (i % 2) * 2, LIGHT[L4])            # the lit slope of each saw-tooth
        rect(im, x0 + 16, 58 - (i % 2) * 2, x0 + 17, 70, DARK[L4])              # its glazed vertical face, dark
    rect(im, 60, 70, 214, BOTTOM, L4)
    for wx in range(66, 210, 12): tint(im, wx, 76, wx + 5, 82, DARK[L4])      # a row of factory windows
    tint(im, 60, 71, 214, 71, DARK[L4])
    # clock tower: body, pointed roof, the clock face as a ring with hands (holes show the sky)
    rect(im, 258, 22, 274, BOTTOM, L4)
    poly(im, [(255, 22), (266, 6), (277, 22)], L4)
    poly(im, [(267, 8), (276, 21), (267, 21)], DARK[L4])                     # the roof's shaded half
    tint(im, 271, 23, 274, BOTTOM, DARK[L4])                                  # the tower's shaded side
    for by in range(44, BOTTOM, 7): tint(im, 258, by, 270, by, DARK[L4])     # stone courses
    tint(im, 256, 22, 276, 22, LIGHT[L4])
    rect(im, 265, 2, 266, 6, L4)
    ImageDraw.Draw(im).ellipse([261, 29, 271, 39], fill=(0, 0, 0, 0))
    ring(im, 266, 34, 5.2, 1.3, L4)
    line(im, 266, 34, 266, 30, L4)
    line(im, 266, 34, 269, 35, L4)
    for wy in (48, 60): hole(im, 264, wy, 267, wy + 5)
    tint(im, 263, 47, 263, 66, DARK[L4]); tint(im, 268, 47, 268, 66, DARK[L4])   # window reveals
    return im


# ---------------------------------------------------------------- L3: water wheel, mill house with roof gear, crane, bushes

def mid(rng):
    im = layer()
    # a ragged canopy band across the top (the Forest L3 frames its screen the same way), thinning out over the mill
    x = -10
    while x < 360:
        blob(im, x, rng.randint(0, 5), rng.randint(16, 26), rng.randint(7, 11), L3, rng, .35)
        x += rng.randint(14, 22)
    for vx, length in ((44, 26), (112, 18), (238, 30), (296, 14)):  # vines hanging from it
        for y in range(8, 8 + length): px(im, vx + int(math.sin(y * .3) * 1.5), y, L3)
    # undergrowth along the bottom, ragged like the Forest L3 (kept low over the arena)
    for cx, rx, ry in ((14, 34, 14), (86, 26, 10), (226, 30, 8), (300, 34, 9), (348, 22, 7)):
        blob(im, cx, 92, rx, ry, L3, rng, .35)
    chew(im, L3, rng, .10)
    speckle(im, L3, rng)
    # ---- structures: straight edges, drawn over the foliage
    # pulley crane on the west side: mast, jib, brace, pulley and a hanging hook
    rect(im, 150, 26, 153, BOTTOM, L3)
    rect(im, 136, 24, 206, 27, L3)
    line(im, 153, 46, 182, 27, L3, 2)
    rect(im, 132, 20, 140, 27, L3)                                # counterweight
    ring(im, 200, 31, 4, 1.6, L3); px(im, 200, 31, L3)
    for y in range(35, 62): px(im, 200 + (1 if y % 6 < 3 else 0), y, L3)
    poly(im, [(199, 62), (203, 62), (203, 67), (199, 69), (198, 66), (200, 66)], L3)
    # flume: a board channel on trestle legs carrying (once) water to the top of the wheel
    for x in range(318, 404):
        y = 18 + (x - 318) * .08
        rect(im, x, int(y), x, int(y) + 4, L3)
    for lx in (322, 340, 358, 376): rect(im, lx, 22, lx + 1, BOTTOM, L3)
    line(im, 322, 50, 340, 30, L3); line(im, 340, 50, 358, 30, L3); line(im, 358, 50, 376, 30, L3)
    # the stopped water wheel (one spoke broken off), in a stone race
    wx, wy, wr = 408, 56, 31
    ring(im, wx, wy, wr, 3, L3)
    ring(im, wx, wy, wr - 9, 2, L3)
    for k in range(16):                                           # paddles on the rim
        a = k * math.pi / 8 + .1
        for d in range(wr - 2, wr + 4):
            for w in (-1, 0, 1):
                px(im, wx + math.cos(a) * d - math.sin(a) * w, wy + math.sin(a) * d + math.cos(a) * w, L3)
    for k in range(8):
        a = k * math.pi / 4 + .3
        reach = wr - 2 if k != 3 else 11                          # the broken spoke stops short
        for d in range(4, reach):
            px(im, wx + math.cos(a) * d, wy + math.sin(a) * d, L3)
            px(im, wx + math.cos(a) * d + .7, wy + math.sin(a) * d + .7, L3)
    a = 3 * math.pi / 4 + .3                                      # its stub, bent
    line(im, wx + math.cos(a) * 10, wy + math.sin(a) * 10, wx + math.cos(a) * 14 + 3, wy + math.sin(a) * 14 + 2, L3, 2)
    disc(im, wx, wy, 5, L3)
    rect(im, 368, 84, 448, BOTTOM, L3)                            # the race wall the wheel sits in
    for sx in range(370, 446, 9): hole(im, sx, 87, sx, 90)
    # mill house: board walls, gable roof, a big gear on the ridge, hanging chains from the eave
    plank_wall(im, 446, 38, 576, BOTTOM, L3, rng, gaps=5)
    poly(im, [(438, 40), (500, 12), (576, 34), (576, 40)], L3)
    gear(im, 512, 16, 11, 12, L3, tooth=3, hub=3, phase=.2, spokes=5)
    rect(im, 506, 24, 518, 30, L3)                                # its bearing block on the roof
    for cx, top, length in ((454, 41, 22), (470, 41, 30)):
        for y in range(top, top + length): px(im, cx + (1 if y % 4 < 2 else 0), y, L3)
        rect(im, cx - 1, top + length, cx + 2, top + length + 2, L3)
    hole(im, 478, 52, 489, 62)                                    # a broken shutter: open window
    rect(im, 478, 56, 489, 57, L3)
    # ---- detail tones
    for sx in range(450, 576, 6): tint(im, sx, 42, sx, BOTTOM, DARK[L3])     # board seams of the mill walls
    for x in range(438, 576):                                     # shingle courses follow the two roof slopes
        top = 40 - (x - 438) * 28 / 62 if x < 500 else 12 + (x - 500) * 22 / 76
        for k in range(1, 6):
            y = top + k * 5
            if y < 39 and x % 7: tint_px(im, x, y, DARK[L3])
        tint_px(im, x, top, LIGHT[L3]); tint_px(im, x, top + 1, LIGHT[L3])   # the lit ridge / eave edge
    tint(im, 446, 40, 576, 41, DARK[L3])                          # shadow under the eave
    for a10 in range(0, 360, 3):                                  # wheel rim: lit upper arc, shaded lower arc
        a = math.radians(a10)
        tone = LIGHT[L3] if math.sin(a) < -.25 else DARK[L3] if math.sin(a) > .35 else None
        if tone: tint_px(im, wx + math.cos(a) * (wr - .5), wy + math.sin(a) * (wr - .5), tone)
    tint_px(im, wx, wy, DARK[L3]); tint_px(im, wx + 1, wy, DARK[L3]); tint_px(im, wx, wy + 1, DARK[L3]); tint_px(im, wx + 1, wy + 1, DARK[L3])
    for row, y in enumerate(range(84, BOTTOM, 5)):                # stone blocks of the race wall
        tint(im, 368, y, 448, y, DARK[L3])
        for bx in range(368 + (5 if row % 2 else 0), 448, 10): tint(im, bx, y, bx, y + 4, DARK[L3])
    tint(im, 368, 84, 448, 84, LIGHT[L3])
    tint(im, 136, 24, 206, 24, LIGHT[L3])                         # crane jib, lit top
    tint(im, 153, 28, 153, BOTTOM, DARK[L3])                      # crane mast, shaded side
    for x in range(318, 404): tint_px(im, x, int(18 + (x - 318) * .08), LIGHT[L3])   # flume rim
    tint(im, 476, 50, 491, 51, DARK[L3]); tint(im, 476, 63, 491, 64, DARK[L3])       # window frame, shutter shadow
    tint(im, 476, 50, 477, 64, DARK[L3]); tint(im, 490, 50, 491, 64, DARK[L3])
    # a few low bushes in front of the wall bases (so the buildings sit in the ground, not on a line)
    front = layer()
    for cx, rx, ry in ((372, 12, 5), (446, 14, 6), (560, 16, 6), (150, 10, 5)):
        blob(front, cx, 97, rx, ry, L3, rng, .4)
    chew(front, L3, rng, .12)
    speckle(front, L3, rng)
    im.alpha_composite(front)
    return im


# ---------------------------------------------------------------- L2: ground, log pile, crates, flag, can targets, cart, shed

def near(rng):
    im = layer()
    rect(im, 0, GROUND, W - 1, H - 1, L2)
    # a dead tree over the arrival side, dark like the Forest L2 trees: trunk, a few crooked limbs, a little canopy
    for y in range(10, GROUND + 1):
        t = (y - 10) / (GROUND - 10)
        cx = 140 + math.sin(t * 3.1) * 3
        half = 1.5 + 3.5 * t * t + (2 if y > GROUND - 4 else 0)
        for xx in range(int(cx - half), int(cx + half) + 1): px(im, xx, y, L2)
    for (x0, y0, x1, y1) in ((140, 30, 118, 14), (126, 22, 112, 20), (141, 22, 160, 6), (152, 14, 168, 12), (141, 44, 162, 36)):
        line(im, x0, y0, x1, y1, L2, 2)
    for cx, cy, rx, ry in ((116, 12, 10, 5), (164, 7, 9, 4), (163, 34, 6, 3)):
        blob(im, cx, cy, rx, ry, L2, rng, .45)
    line(im, 139, 40, 126, 36, L2, 2)                             # the branch the lantern hangs from
    for y in range(37, 44): px(im, 128, y, L2)                    # its cord
    rect(im, 126, 44, 130, 45, L2); rect(im, 127, 46, 129, 51, L2); rect(im, 126, 52, 130, 52, L2)   # lantern: cap, cage, base
    clear(im, 128, 47); clear(im, 128, 48); clear(im, 128, 49); clear(im, 128, 50)                   # the glass
    # dark undergrowth clumps on the ground, low over the arena
    for cx, rx, ry in ((8, 18, 12), (124, 16, 7), (160, 12, 5), (246, 14, 5), (424, 16, 6), (486, 12, 7)):
        blob(im, cx, GROUND, rx, ry, L2, rng, .4)
    for x in range(0, W, 1):                                      # a slightly uneven ground top
        if rng.random() < .22: px(im, x, GROUND - 1, L2)
    # log pile (west): ends as discs with 1px gaps so the round shapes read, plus a long log lying in front
    for row, n in enumerate((4, 3, 2)):
        for i in range(n):
            cx = 30 + i * 11 + row * 5.5
            cy = GROUND - 5 - row * 9.5
            disc(im, cx, cy, 5, L2)
    rect(im, 20, GROUND - 3, 92, GROUND, L2)
    # crates and a barrel by the pile
    rect(im, 96, GROUND - 12, 107, GROUND, L2); hole(im, 98, GROUND - 7, 105, GROUND - 7)
    rect(im, 98, GROUND - 20, 106, GROUND - 13, L2)
    rect(im, 110, GROUND - 13, 117, GROUND, L2); rect(im, 109, GROUND - 10, 118, GROUND - 9, L2); hole(im, 110, GROUND - 4, 117, GROUND - 4)
    # gang flag on a pole: grey cloth with a notched tail; the crimson cloth sprite (#8_Flag) lies exactly over it
    rect(im, 176, 30, 177, GROUND, L2)
    rect(im, 175, 28, 178, 30, L2)
    for x, y, _ in flag_cloth(): px(im, x, y, L2)
    # tin-can targets: a plank on two posts with cans, two of them knocked off onto the ground
    rect(im, 268, 70, 270, GROUND, L2); rect(im, 312, 70, 314, GROUND, L2)
    rect(im, 266, 68, 316, 70, L2)
    for i, cx in enumerate(range(273, 311, 7)):
        if i in (2, 4): continue
        rect(im, cx, 62, cx + 3, 67, L2)
    rect(im, 288, GROUND - 3, 292, GROUND - 1, L2); rect(im, 300, GROUND - 2, 303, GROUND - 1, L2)
    # broken cart in front of the wheel race: tipped bed, one wheel off
    poly(im, [(332, 84), (372, 78), (374, 82), (334, 89)], L2)
    line(im, 330, 88, 318, 92, L2, 2)                             # shaft
    ring(im, 352, 88, 7, 1.6, L2); px(im, 352, 88, L2)
    for k in range(4):
        a = k * math.pi / 4
        line(im, 352 - math.cos(a) * 6, 88 - math.sin(a) * 6, 352 + math.cos(a) * 6, 88 + math.sin(a) * 6, L2)
    rect(im, 361, 91, 375, GROUND, L2)                            # the loose wheel lying flat
    # the mill's lean-to on the east end: dark overhang and the shadowed doorway he walks out of
    poly(im, [(492, 44), (576, 52), (576, 57), (492, 48)], L2)
    rect(im, 498, 47, 500, GROUND, L2)
    rect(im, 524, 56, 576, GROUND, L2)
    rect(im, 518, 54, 524, GROUND, L2)
    for bx in (504, 512): rect(im, bx, GROUND - 10, bx + 6, GROUND, L2); hole(im, bx, GROUND - 6, bx + 6, GROUND - 6)
    # ---- detail tones
    for row, n in enumerate((4, 3, 2)):                           # log ends: a lit ring and a dark heart
        for i in range(n):
            cx = 30 + i * 11 + row * 5.5
            cy = GROUND - 5 - row * 9.5
            for a10 in range(0, 360, 12):
                a = math.radians(a10)
                tint_px(im, cx + math.cos(a) * 3, cy + math.sin(a) * 3, LIGHT[L2])
            tint_px(im, cx, cy, DARK[L2])
    for x in range(20, 93, 6): tint(im, x, GROUND - 3, x, GROUND, DARK[L2])   # the long log's bark cracks
    for (x0, y0, x1, y1) in ((96, GROUND - 12, 107, GROUND), (98, GROUND - 20, 106, GROUND - 13)):   # crates: lid + brace
        tint(im, x0, y0, x1, y0, LIGHT[L2])
        for k in range(9): tint_px(im, x0 + k * (x1 - x0) / 8, y0 + k * (y1 - y0) / 8, DARK[L2])
    tint(im, 110, GROUND - 13, 117, GROUND - 13, LIGHT[L2])
    for y in range(12, GROUND + 1, 3):                            # bark flecks on the dead tree's lit side
        tint_px(im, 138 + math.sin((y - 10) / (GROUND - 10) * 3.1) * 3, y, LIGHT[L2])
    tint(im, 266, 68, 316, 68, LIGHT[L2])                         # target plank
    tint(im, 524, 57, 525, GROUND, LIGHT[L2]); tint(im, 518, 54, 524, 54, LIGHT[L2])     # the doorway's lit frame
    for x in range(0, W):                                         # ground: a lit lip and a few stones
        if rng.random() < .5: tint_px(im, x, GROUND, LIGHT[L2])
        if rng.random() < .08:
            y = GROUND + 3 + rng.randint(0, 6)
            tint(im, x, y, x + rng.randint(1, 3), y, DARK[L2])
    return im


# ---------------------------------------------------------------- the gang flag's cloth, the one coloured piece

# Classic deep crimson in three tones (body, the shadow of a fold, the lit ripples). Kept a little brighter than the
# gang armband's #9e0000: under the scene's sepia light a darker red read as black in the gang outpost test.
FLAG = ((150, 26, 28), (104, 16, 20), (178, 46, 42))


def flag_cloth():
    """(x, y, tone) of the flag cloth hanging off the pole at x 176-177: a waving banner with a notched tail."""
    out = {}
    top, bottom, x0, x1 = 31, 44, 178, 203
    mid = (top + bottom) / 2
    for y in range(top, bottom + 1):
        notch = max(0.0, 6 - abs(y - mid) * 1.5)                   # swallowtail cut into the fly end
        for x in range(x0, int(x1 - notch)):
            f = (x - x0) / (x1 - x0)                                # 0 at the pole, 1 at the fly end
            phase = x * .42
            yy = y + int(round(math.sin(phase) * 1.6 * f))          # the ripple grows away from the pole
            slope = math.cos(phase)
            # shade the falling side of each ripple, catch light on the rising side near the top edge
            tone = 1 if slope < -.55 and f > .15 else 2 if slope > .7 and y < mid else 0
            out[(x, yy)] = tone
    return [(x, y, tone) for (x, y), tone in out.items()]


def flag(rng):
    im = layer()
    for x, y, tone in flag_cloth(): px(im, x, y, FLAG[tone])
    return im


# ---------------------------------------------------------------- L1: fence posts, weeds, a rusted saw blade (bottom only)

def front(rng):
    im = layer()
    for x, lean in ((6, -3), (30, 4)):                            # leaning fence posts with a broken rail, west corner
        for y in range(72, H):
            t = (H - y) / (H - 72)
            cx = x + lean * t
            rect(im, int(cx), y, int(cx) + 3, y, L1)
    line(im, 0, 84, 44, 80, L1, 2)
    line(im, 44, 80, 52, 86, L1, 2)
    x = 2
    while x < W:                                                   # curved grass blades, sparse over the arena
        mid_zone = 150 < x < 460
        if not mid_zone or rng.random() < .3:
            blade(im, x, rng.randint(4, 8) if mid_zone else rng.randint(8, 17), rng.choice((-1, 1)) * rng.uniform(2, 6), L1)
        x += rng.randint(5, 13)
    for cx, rx, ry in ((14, 26, 10), (566, 18, 9)):
        blob(im, cx, 106, rx, ry, L1, rng, .35)
    # half-buried saw blade, rusted through: teeth around a disc with a bite missing
    gear(im, 532, 110, 13, 22, L1, tooth=2, phase=.15)
    for y in range(90, H):
        for x in range(526, 534):
            if math.hypot(x - 530, y - 98) < 4: clear(im, x, y)
    ImageDraw.Draw(im).ellipse([529, 107, 535, 113], fill=(0, 0, 0, 0))
    return im


# ---------------------------------------------------------------- light masks (as #1_Layer2_Mask / #1_Layer3_Mask)

def light_mask(im, rng, density=.55):
    """Black where the layer is drawn (masked lights do not wash it out); red where those lights may catch it: a rim on
    some edge pixels facing right or up, and faintly on the lighter detail tone (lit lips, rims, lids), the way the
    designer's #2_L3_Mask shades the lit faces of its shapes."""
    src = im.load()
    lights = set(LIGHT.values())
    out = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    dst = out.load()
    for y in range(H):
        for x in range(W):
            if src[x, y][3] == 0: continue
            rim = (x + 1 < W and src[x + 1, y][3] == 0) or (y > 0 and src[x, y - 1][3] == 0)
            if rim and rng.random() < density: red = rng.choice((114, 160, 208, 244))
            elif src[x, y][:3] in lights: red = rng.choice((35, 51, 69))
            else: red = 0
            dst[x, y] = (red, 0, 0, 255)
    return out


def normal_map(im):
    """Tangent-space normal map like #1_04_Normal / #2_L3_NormalMap: flat (128,128,255) inside, tilted on a 2 px bevel
    along the silhouette and across the detail tones (light = raised, dark = recessed). Quantised to a few steps so it
    stays pixel art. Transparent where the layer is."""
    src = im.load()
    darks, lights = set(DARK.values()), set(LIGHT.values())
    depth = [[0] * W for _ in range(H)]                          # distance from the silhouette edge, up to 2
    for _ in range(2):
        nxt = [row[:] for row in depth]
        for y in range(H):
            for x in range(W):
                if src[x, y][3] == 0: continue
                near = min(depth[yy][xx] if 0 <= xx < W and 0 <= yy < H and src[xx, yy][3] else -1
                           for xx, yy in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
                nxt[y][x] = min(2, near + 1)
        depth = nxt

    def height(x, y):
        x = min(W - 1, max(0, x)); y = min(H - 1, max(0, y))
        if src[x, y][3] == 0: return -1.0
        tone = src[x, y][:3]
        return depth[y][x] * .5 + (.6 if tone in lights else -.6 if tone in darks else 0)

    out = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    dst = out.load()
    for y in range(H):
        for x in range(W):
            if src[x, y][3] == 0: continue
            dx = (height(x + 1, y) - height(x - 1, y)) * .5
            dy = (height(x, y + 1) - height(x, y - 1)) * .5
            nx, ny = -dx, dy                                      # image y runs down; the normal's green points up
            nx = round(max(-1, min(1, nx)) * 4) / 4 * .7
            ny = round(max(-1, min(1, ny)) * 4) / 4 * .7
            nz = math.sqrt(max(.05, 1 - nx * nx - ny * ny))
            dst[x, y] = (int(round((nx * .5 + .5) * 255)), int(round((ny * .5 + .5) * 255)), int(round((nz * .5 + .5) * 255)), 255)
    return out


LAYERS = [('#8_L1', front, L1), ('#8_L2', near, L2), ('#8_L3', mid, L3), ('#8_L4', far_mid, L4), ('#8_L5', far, L5)]


def build():
    return [(name, fn(random.Random('rustmill-' + name)), base) for name, fn, base in LAYERS]


def check(layers):
    """Plan §3.3 auto check: size, grey only, colour count (L1-L3 <= 3), translucency only in L4/L5."""
    ok = True
    for name, im, base in layers:
        pix = im.getdata()
        colours = {p[:3] for p in pix if p[3]}
        alphas = {p[3] for p in pix if p[3]}
        grey = all(r == g == b for r, g, b in colours)
        far_layer = name.endswith(('L4', 'L5'))
        problems = []
        if im.size != (W, H): problems.append(f'size {im.size}')
        if not grey: problems.append('not grey')
        if not far_layer and len(colours) > 3: problems.append(f'{len(colours)} colours')
        if not far_layer and alphas - {255}: problems.append('translucent')
        allowed = {base, DARK.get(base, base), LIGHT.get(base, base)}
        if not name.endswith('L5') and not colours <= allowed: problems.append(f'colours {sorted(colours - allowed)}')
        fill = sum(1 for p in pix if p[3]) / (W * H)
        print(f'{name}: {len(colours)} colour(s), fill {fill:.0%}, ' + ('OK' if not problems else 'FAIL ' + ', '.join(problems)))
        ok &= not problems
    return ok


if __name__ == '__main__':
    layers = build()
    ok = check(layers)
    out = INSTALL if '--install' in sys.argv[1:] else REVIEW
    os.makedirs(out, exist_ok=True)
    flag(None).save(os.path.join(out, '#8_Flag.png'))       # the coloured cloth, drawn just above #8_L2
    for name, im, _ in layers:
        im.save(os.path.join(out, name + '.png'))
        if name in ('#8_L2', '#8_L3'):                         # the two layers the designer gives a mask and a normal map
            light_mask(im, random.Random('rustmill-mask-' + name)).save(os.path.join(out, name + '_Mask.png'))
            normal_map(im).save(os.path.join(out, name + '_Normal.png'))
    print('->', out, '' if ok else '(check failed)')
    sys.exit(0 if ok else 1)
