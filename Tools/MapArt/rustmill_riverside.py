"""녹슨 제재소 (#8_RustMill) 배경을 '강변 제재소 (노을)' 안으로 바꾼다. 승인된 시안: Docs/RustMill/v4_candidates (O3_Riverside).

    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_riverside.py            # 검수용 -> Docs/RustMill/riverside_review/
    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_riverside.py --install  # Assets/!Map/#8_RustMill/ 에 덮어쓰기

그다음 Unity 메뉴 Tools/Scenes/Refresh RustMill Art And Lights (임포트 설정 + 노을 조명 배치).

시안의 실루엣은 그대로 두고, 톤만 디자이너 맵 규칙(rustmill_layers.py 머리말)에 맞춘다:
- L5 하늘 #878787 바탕 + 지평선으로 갈수록 밝아지는 체크 점묘, 해, 건너편 능선과 침엽수 실루엣
- L4 강 (#AEAEAE 수면, #9C9C9C 물결, #BEBEBE 해 반사)
- L3 물레방아, 제재소, 기중기, 왼쪽 통나무 헛간 (#6B6B6B, 판자 이음/문 #585858, 창·빛 받는 면 #7E7E7E), 맨 아래 줄까지
- L2 통나무 더미, 톱 받침, 깃대, 상자·통·자루, 소총 거치대, 랜턴 기둥 + 땅 띠 95~107행 (#2D2D2D 3톤)
- L1 전경 잎·울타리·풀 (#171717)
색은 조명이 입힌다. 깃발 천(#8_Flag)만 색이 있고 L2 위에 한 장 더 그린다.
"""
import os, random, sys
from PIL import Image
import rustmill_layers as RL

W, H, GROUND = RL.W, RL.H, RL.GROUND
ROOT = RL.ROOT
SRC = os.path.join(ROOT, 'Docs', 'RustMill', 'v4_candidates', 'layers', 'O3_Riverside_')
REVIEW = os.path.join(ROOT, 'Docs', 'RustMill', 'riverside_review')
INSTALL = RL.INSTALL
BAYER = RL.BAYER

SUN = (296, 64, 14)          # centre x, centre y, radius (layer pixels, after the 1 px lift below)
L2D, L2B, L2L = RL.DARK[RL.L2], RL.L2, RL.LIGHT[RL.L2]
L3D, L3B, L3L = RL.DARK[RL.L3], RL.L3, RL.LIGHT[RL.L3]
L4D, L4B, L4L = RL.DARK[RL.L4], RL.L4, RL.LIGHT[RL.L4]


def source(key):
    """A candidate layer lifted 1 px: the candidates stand on row 96, the scenes' ground line is row 95."""
    im = Image.open(SRC + key + '.png').convert('RGBA')
    out = RL.layer()
    out.paste(im.crop((0, 1, W, H)), (0, 0))
    return out


def bayer(x, y):
    return (BAYER[y % 4][x % 4] + .5) / 16


# ---------------------------------------------------------------- L5 sky, sun, far bank

def sky_far():
    im = Image.new('RGBA', (W, H), RL.L5 + (255,))
    p = im.load()
    tones = (135, 151, 168, 185)                                  # top -> horizon
    for y in range(H):
        v = min(1.0, y / 84) * (len(tones) - 1)
        lo = int(v); f = v - lo
        for x in range(W):
            t = tones[min(len(tones) - 1, lo + (1 if bayer(x, y) < f else 0))]
            p[x, y] = (t, t, t, 255)
    cx, cy, r = SUN
    for y in range(cy - r - 8, cy + r + 9):
        for x in range(cx - r - 8, cx + r + 9):
            d = ((x - cx) ** 2 + (y - cy) ** 2) ** .5
            if d <= r: p[x, y] = (230, 230, 230, 255)
            elif d <= r + 7 and bayer(x, y) < .62 * (1 - (d - r) / 7.5): p[x, y] = (205, 205, 205, 255)
    src = source('BG').load()
    bottom = [None] * W
    for y in range(40, 86):
        for x in range(W):
            g = src[x, y]
            if g[3] and g[:3] in ((104, 104, 104), (120, 120, 120)):
                t = 98 if g[0] == 104 else 112                    # trees darker than the ridge behind them
                p[x, y] = (t, t, t, 255)
                bottom[x] = y
    for x in range(W):                                            # the far bank runs down under the river layer
        for y in range((bottom[x] or 84) + 1, H): p[x, y] = (98, 98, 98, 255)
    return im


# ---------------------------------------------------------------- L4 river

def river():
    im = RL.layer()
    p = im.load()
    rng = random.Random('rustmill-river')
    src = source('BG').load()
    top = 85
    for y in range(top, H):
        for x in range(W):
            p[x, y] = L4B + (255,)
    for x in range(W): p[x, top] = L4D + (255,)                   # the far bank's waterline
    for y in range(top + 1, 95):                                  # the candidate's ripples
        for x in range(W):
            g = src[x, y]
            if g[3] and g[0] == 140: p[x, y] = L4D + (255,)
            elif g[3] and g[0] == 200: p[x, y] = L4L + (255,)
    for _ in range(60):                                           # more ripples nearer the bank we stand on
        x = rng.randrange(W - 10); y = rng.randrange(95, H)
        for i in range(rng.randint(3, 10)): p[x + i, y] = (L4D if rng.random() < .55 else L4L) + (255,)
    cx = SUN[0]
    for y in range(top + 1, H):                                   # the sun's path on the water
        half = 4 + (y - top) // 3
        for x in range(cx - half, cx + half + 1):
            if bayer(x, y) < .55 * (1 - abs(x - cx) / (half + 1)) and (y + x // 3) % 2 == 0:
                p[x, y] = L4L + (255,)
    return im


# ---------------------------------------------------------------- L3 mill, wheel, crane, log shed

def mill():
    src = source('Back').load()
    im = RL.layer()
    p = im.load()
    for y in range(H):
        for x in range(W):
            g = src[x, y]
            if not g[3]: continue
            v = g[0]
            p[x, y] = (L3D if v <= 40 else L3L if v >= 66 else L3B) + (255,)
    # structures run to the bottom row (the far layers sit higher on screen)
    for x in range(W):
        g = p[x, GROUND]
        if g[3]:
            for y in range(GROUND + 1, H): p[x, y] = g
    # stone race under the water wheel, so the wheel stands in something instead of floating
    for y in range(86, H):
        for x in range(358, 419):
            edge = y == 86
            mortar = (y - 86) % 4 == 3 or (x + (0 if ((y - 86) // 4) % 2 else 3)) % 7 == 0
            p[x, y] = (L3L if edge else L3D if mortar else L3B) + (255,)
    # plank seams on the mill and the shed, shingle rows on the roof
    for y in range(17, GROUND + 1):
        for x in range(414, W):
            if p[x, y][:3] != L3B: continue
            if y >= 41 and x % 4 == 0: p[x, y] = L3D + (255,)
            elif y < 41 and (y - 17) % 3 == 0 and x < 531: p[x, y] = L3D + (255,)
    for x in range(414, 531):                                     # light catches the roof edge
        for y in range(14, 42):
            if p[x, y][3] and not p[x, y - 1][3]:
                p[x, y] = L3L + (255,)
                break
    return im


# ---------------------------------------------------------------- L2 props + ground, its own facet normals and rims

RED = {(130, 52, 52): 0, (94, 36, 36): 1}
CREAM = (206, 188, 168)


def props_and_ground():
    src = source('Mid')
    s = src.load()
    im = RL.layer()
    p = im.load()
    flag = RL.layer()
    f = flag.load()
    props = set()
    for y in range(H):
        for x in range(W):
            g = s[x, y]
            if not g[3]: continue
            props.add((x, y))
            rgb = g[:3]
            if rgb in RED or rgb == CREAM:
                p[x, y] = L2B + (255,)
                f[x, y] = (RL.FLAG[RED[rgb]] if rgb in RED else CREAM) + (255,)
                continue
            v = sum(rgb) / 3
            p[x, y] = (L2D if v <= 92 else L2L if v >= 119 else L2B) + (255,)
    for x in range(W):                                            # the banner's top edge catches the light
        for y in range(H):
            if f[x, y][3]:
                if f[x, y][:3] == RL.FLAG[0]: f[x, y] = RL.FLAG[2] + (255,)
                break
    rng = random.Random('rustmill-riverside-ground')
    for y in range(GROUND, H):
        for x in range(W):
            p[x, y] = L2B + (255,)
    for x in range(W):
        if rng.random() < .8: p[x, GROUND] = L2L + (255,)
    for _ in range(70):
        x = rng.randrange(W - 4); y = rng.randrange(GROUND + 2, H)
        for i in range(rng.randint(1, 3)): p[x + i, y] = L2D + (255,)
    for cx in (20, 150, 236, 410, 560):                           # low weeds at the foot of the props
        for i in range(-6, 7):
            h = max(0, 3 - abs(i) // 2 - rng.randint(0, 1))
            for y in range(GROUND - h, GROUND): p[cx + i, y] = L2B + (255,)
    normal = RL.normal_map(im)
    mask = RL.light_mask(im, random.Random('rustmill-riverside-mask'))
    n_src = source('Mid_Normal').load(); m_src = source('Mid_Mask').load()
    n, m = normal.load(), mask.load()
    for (x, y) in props:                                          # the candidate's hand-set facets on the props
        if n_src[x, y][3]: n[x, y] = n_src[x, y]
        if m_src[x, y][3]: m[x, y] = m_src[x, y]
    return im, normal, mask, flag


def foreground():
    src = source('FG').load()
    im = RL.layer()
    p = im.load()
    for y in range(H):
        for x in range(W):
            if src[x, y][3]: p[x, y] = RL.L1 + (255,)
    for x in range(W):                                            # the lift left the bottom row empty
        if p[x, H - 2][3]: p[x, H - 1] = RL.L1 + (255,)
    return im


def build():
    near, near_n, near_m, flag = props_and_ground()
    mid = mill()
    files = {
        '#8_L1': foreground(), '#8_L2': near, '#8_L3': mid, '#8_L4': river(), '#8_L5': sky_far(), '#8_Flag': flag,
        '#8_L2_Normal': near_n, '#8_L2_Mask': near_m,
        '#8_L3_Normal': RL.normal_map(mid), '#8_L3_Mask': RL.light_mask(mid, random.Random('rustmill-riverside-mask-l3')),
    }
    return files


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
    return ok


if __name__ == '__main__':
    files = build()
    ok = check(files)
    out = INSTALL if '--install' in sys.argv[1:] else REVIEW
    os.makedirs(out, exist_ok=True)
    for name, im in files.items(): im.save(os.path.join(out, name + '.png'))
    print('->', out, '' if ok else '(check failed)')
    sys.exit(0 if ok else 1)
