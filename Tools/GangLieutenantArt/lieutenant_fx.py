"""저격(타겟팅) 연출 스프라이트 — 조준경, 스코프 반짝임, 착탄 불꽃. (Docs/GangLieutenantPlan.md §8.1)

    uv run --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_fx.py [out_dir]

GangLieutenant_Reticle.png : 21x21 x 5프레임
    0,1  추적 (넓은 고리가 네 조각으로 끊겨 번갈아 돈다, 안쪽 눈금 4개)
    2    고정 시작 (고리가 조여들고 십자선이 길어진다)
    3    고정 번쩍 (두꺼운 흰 고리 + 붉은 십자)       <- 발사 0.3초 전부터 2→3→4, 위치는 멈춘다
    4    발사 직전 (두꺼운 붉은 고리 + 흰 중심)
GangLieutenant_Glint.png   : 7x7 x 2프레임  스코프 렌즈 반짝임 (고정 순간)
GangLieutenant_Impact.png  : 9x9 x 3프레임  착탄 불꽃 → 먼지
GangLieutenant_Indicator.png : 28x28 x 1  화면 밖 위치 말풍선(볼트 얼굴, 꼬리가 오른쪽). 대화 UI 색(슬레이트·아이보리) 사용

결 규칙은 캐릭터와 같다: 외곽선·반투명 없음, 완장 빨강 2톤(#9e0000 / #760000) + 총구 화염 색만 쓴다.
레이저(총구→조준경 선)와 예광탄은 게임 코드가 픽셀 단위로 그린다. 여기 line_pixels()가 그 규칙의 기준이다.
"""
import math, os, sys
from PIL import Image
from lieutenant_base import C

HERE = os.path.dirname(os.path.abspath(__file__))
R, RS, WH, GR, YE, OR = C['g'], C['G'], C['W'], C['w'], C['Y'], C['O']
N = 21; CN = N // 2


def _new(n=N): return Image.new('RGBA', (n, n), (0, 0, 0, 0))

def _ring(im, r, thick=1, gaps=(), col=R, shade=RS):
    """Pixel ring of radius r. gaps = list of (centre_deg, half_width_deg) left open. Lower-right half takes the shadow tone."""
    n = im.size[0]; c = n // 2
    for y in range(n):
        for x in range(n):
            d = math.hypot(x - c, y - c)
            if not (r - 0.5 <= d < r + thick - 0.5): continue
            a = math.degrees(math.atan2(y - c, x - c)) % 360
            if any(min(abs(a - g), 360 - abs(a - g)) <= hw for g, hw in gaps): continue
            im.putpixel((x, y), (shade if (x - c) + (y - c) > r * 0.6 and shade else col) + (255,))

def _ticks(im, r0, r1, diagonal=False, col=R):
    c = im.size[0] // 2
    for k in range(r0, r1 + 1):
        for dx, dy in (((1, 1), (-1, 1), (1, -1), (-1, -1)) if diagonal else ((1, 0), (-1, 0), (0, 1), (0, -1))):
            im.putpixel((c + dx * k, c + dy * k), col + (255,))

def reticle_frames():
    fr = []
    a = _new(); _ring(a, 9, gaps=[(45, 14), (135, 14), (225, 14), (315, 14)]); _ticks(a, 5, 7); a.putpixel((CN, CN), R + (255,)); fr.append(a)
    b = _new(); _ring(b, 8, gaps=[(0, 14), (90, 14), (180, 14), (270, 14)]); _ticks(b, 4, 5, diagonal=True); b.putpixel((CN, CN), R + (255,)); fr.append(b)
    c = _new(); _ring(c, 7); _ticks(c, 2, 9); c.putpixel((CN, CN), R + (255,)); fr.append(c)
    d = _new(); _ring(d, 5, thick=2, col=WH, shade=GR); _ticks(d, 1, 3); _ticks(d, 8, 9, col=WH); d.putpixel((CN, CN), R + (255,)); fr.append(d)
    e = _new(); _ring(e, 5, thick=2); _ticks(e, 1, 3, col=WH); _ticks(e, 8, 9); e.putpixel((CN, CN), WH + (255,)); fr.append(e)
    return fr

def glint_frames():
    out = []
    for arm in (3, 2):
        im = _new(7)
        for k in range(-arm, arm + 1):
            im.putpixel((3 + k, 3), WH + (255,)); im.putpixel((3, 3 + k), WH + (255,))
        if arm == 3:
            for dx, dy in ((1, 1), (-1, 1), (1, -1), (-1, -1)): im.putpixel((3 + dx, 3 + dy), GR + (255,))
        out.append(im)
    return out

def impact_frames():
    arts = [["    W    ", "  W W W  ", "   WYW   ", " WWYOYWW ", "   WYW   ", "  W W W  ", "    W    ", "         ", "         "],
            ["         ", "  w   w  ", "   YWY   ", " w WYW w ", "   YWY   ", "  w   w  ", "         ", "         ", "         "],
            ["         ", " w     w ", "         ", "   w w   ", "         ", " w     w ", "         ", "         ", "         "]]
    key = {'W': WH, 'w': GR, 'Y': YE, 'O': OR}
    out = []
    for art in arts:
        im = _new(9)
        for y, row in enumerate(art):
            for x, ch in enumerate(row):
                if ch != ' ': im.putpixel((x, y), key[ch] + (255,))
        out.append(im)
    return out

# ---------------------------------------------------------------- off-screen indicator (speech bubble + face)

SLATE, SLATE_SHADE = (30, 38, 36), (20, 26, 25)        # dialogue glass / ink of the treatment UI (#1E2624)
IVORY, IVORY_SHADE = (230, 222, 201), (176, 168, 150)   # toned-down rim, same family as the tutorial highlight
UI_COLOURS = {SLATE, SLATE_SHADE, IVORY, IVORY_SHADE}

def face_pixels():
    """The lieutenant's head from the approved Idle 0 frame: skin + red headband + knot tail, nothing else."""
    import lieutenant_sheets as S
    keep = {C[k] for k in ('a', 'b', 'c', 'e', 'g', 'G')}
    frame = S.idle()[0].img()
    out = {}
    for y in range(6, 20):
        for x in range(28, 44):
            p = frame.getpixel((x, y))
            if p[3] and p[:3] in keep: out[(x - 28, y - 6)] = p[:3]
    return out                                         # 16 x 14 box

def indicator_frames():
    """28x28: rounded bubble (slate, ivory rim, darker lower-right rim) with a tail on the right pointing right.
    The game flips it for the left screen edge."""
    im = _new(28)
    body = (1, 3, 23, 24)                              # x0, y0, x1, y1 inclusive
    def inside(x, y):
        x0, y0, x1, y1 = body
        if not (x0 <= x <= x1 and y0 <= y <= y1): return False
        cx = min(max(x, x0 + 2), x1 - 2); cy = min(max(y, y0 + 2), y1 - 2)
        return (x - cx) ** 2 + (y - cy) ** 2 <= 5       # 2 px rounded corners
    tail = {(24 + i, 13 - (3 - i) + j) for i in range(4) for j in range(2 * (3 - i) + 1)}   # triangle, tip at x=27
    shape = {(x, y) for y in range(28) for x in range(28) if inside(x, y) or (x, y) in tail}
    for (x, y) in shape:
        edge = any((x + dx, y + dy) not in shape for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        if edge:
            lower_right = (x + y) > 27
            col = IVORY_SHADE if lower_right else IVORY
        else:
            col = SLATE_SHADE if y > 19 else SLATE
        im.putpixel((x, y), col + (255,))
    for (x, y), col in face_pixels().items():          # face centred in the body
        im.putpixel((x + 4, y + 7), col + (255,))
    return [im]

def line_pixels(x0, y0, x1, y1):
    """Whole-pixel line (Bresenham) from muzzle to reticle; the game draws the laser/tracer on the same grid."""
    pts = []; dx, dy = abs(x1 - x0), -abs(y1 - y0); sx = 1 if x0 < x1 else -1; sy = 1 if y0 < y1 else -1; err = dx + dy
    while True:
        pts.append((x0, y0))
        if (x0, y0) == (x1, y1): return pts
        e2 = 2 * err
        if e2 >= dy: err += dy; x0 += sx
        if e2 <= dx: err += dx; y0 += sy

def laser_colour(i, phase, state):
    """Laser look per pixel index i along the line (None = gap).
    track : dark-red beam with bright dashes flowing toward the target (5 on / 3 dim)
    lock  : solid bright red with white beads -> reads as 'locked'
    final : solid white (last 0.1 s)"""
    if state == 'track': return R if (i - phase) % 8 < 5 else RS
    if state == 'lock': return WH if (i - phase) % 6 == 0 else R
    return WH

def strip(frames):
    n = frames[0].size[0]
    im = Image.new('RGBA', (n * len(frames), n), (0, 0, 0, 0))
    for i, f in enumerate(frames): im.paste(f, (i * n, 0))
    return im

SHEETS = [('Reticle', reticle_frames), ('Glint', glint_frames), ('Impact', impact_frames), ('Indicator', indicator_frames)]

if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'out')
    os.makedirs(out, exist_ok=True)
    for name, fn in SHEETS:
        strip(fn()).save(os.path.join(out, f'GangLieutenant_{name}.png')); print(name, len(fn()))
