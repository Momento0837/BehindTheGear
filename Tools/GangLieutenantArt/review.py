"""검수 이미지 (Docs/GangLieutenantPlan.md §2.5, §8.1).

    uv run --no-project --with pillow python Tools/GangLieutenantArt/review.py

Docs/GangLieutenantArt/review/
  frames.png      - 모든 상태의 모든 프레임 + 저격 연출 스프라이트, 회색 배경, 6배
  lineup.png      - Forest 배경(Layer5→1) 위에 이든 · 부두목 · 갱단 + 체력바, 5배
  anim.gif        - 걷기 → 조준 → 발사 → 장전 → 단검 흐름
  snipe.gif       - 저격(타겟팅) 연출: 추적 → 0.3초 고정 → 발사 → 장전 (Forest 배경, 5배)
  snipe_steps.png - 저격 3단계 정지 화면 (추적 / 고정 / 발사)
이미지 뷰어가 파일을 잡고 있어 덮어쓸 수 없으면 이름 뒤에 _new 를 붙여 저장하고 알려 준다.
"""
import os
from PIL import Image, ImageDraw, ImageFont
from lieutenant_base import F, C, W, H, OX, OY
import lieutenant_sheets as S
import lieutenant_fx as FX

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, 'Docs', 'GangLieutenantArt', 'review')
BG = (118, 118, 118)
VW, VH, GROUND = 240, 108, 96
BOLT_X, EDEN_X, GANG_X = 92, 22, 168


def font(size):
    for p in (r'C:\Windows\Fonts\malgunbd.ttf', r'C:\Windows\Fonts\malgun.ttf'):
        if os.path.exists(p): return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def save(im, name, **kw):
    path = os.path.join(OUT, name)
    try:
        im.save(path, **kw)
    except OSError:
        base, ext = os.path.splitext(name)
        path = os.path.join(OUT, base + '_new' + ext)
        im.save(path, **kw)
        print('  (locked by a viewer, wrote', os.path.basename(path), 'instead)')
    return path


def frames_png(states):
    Z = 6
    fx = [('Reticle', FX.reticle_frames()), ('Glint', FX.glint_frames()), ('Impact', FX.impact_frames())]
    cols = max(len(fr) for _, fr in states)
    lab = 130
    im = Image.new('RGB', (lab + cols * W * Z, (len(states) + 1) * H * Z), BG)
    d = ImageDraw.Draw(im); f1, f2 = font(18), font(13)
    for r, (name, frs) in enumerate(states):
        d.text((8, r * H * Z + 8), name, fill=(255, 255, 255), font=f1)
        d.text((8, r * H * Z + 32), f'{len(frs)} 프레임', fill=(215, 215, 215), font=f2)
        for i, fr in enumerate(frs):
            big = fr.resize((W * Z, H * Z), Image.NEAREST)
            x, y = lab + i * W * Z, r * H * Z
            im.paste(big, (x, y), big)
            d.rectangle([x, y, x + W * Z - 1, y + H * Z - 1], outline=(100, 100, 100))
    y0 = len(states) * H * Z
    d.text((8, y0 + 8), '저격 연출', fill=(255, 255, 255), font=f1)
    d.text((8, y0 + 32), '조준경 5 · 반짝임 2\n착탄 3', fill=(215, 215, 215), font=f2)
    x = lab + 20
    Zf = 10
    for name, frs in fx:
        for fr in frs:
            big = fr.resize((fr.size[0] * Zf, fr.size[1] * Zf), Image.NEAREST)
            im.paste(big, (x, y0 + (H * Z - big.size[1]) // 2), big)
            x += big.size[0] + 14
        x += 40
    save(im, 'frames.png')


def first_frame(path, fw):
    s = Image.open(path).convert('RGBA')
    return s.crop((0, 0, fw, s.size[1]))

def healthbar(w, h, rank):
    """Mirrors the plan: dark frame 1px, red fill (#9e0000 / shadow row #760000), brass diamond for rank."""
    pad = 7 if rank else 0
    im = Image.new('RGBA', (w + 2 + pad, max(h + 2, 5 if rank else 0)), (0, 0, 0, 0))
    oy = (im.size[1] - (h + 2)) // 2
    for x in range(w + 2):
        for y in range(h + 2):
            edge = x in (0, w + 1) or y in (0, h + 1)
            im.putpixel((pad + x, oy + y), (39, 39, 39, 255) if edge else ((158, 0, 0, 255) if y < h or h == 1 else (118, 0, 0, 255)))
    if rank:
        cy = im.size[1] // 2
        for dx, dy in [(2, -2), (1, -1), (2, -1), (3, -1), (0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (1, 1), (2, 1), (3, 1), (2, 2)]:
            im.putpixel((dx, cy + dy), (176, 137, 63, 255) if dy <= 0 else (138, 106, 46, 255))
    return im


# ---------------------------------------------------------------- scene helpers

_cache = {}
def forest():
    if 'bg' not in _cache:
        layers = os.path.join(ROOT, 'Assets', '!Map', '#1_Forest')
        bg = None
        for n in (5, 4, 3, 2, 1):
            p = os.path.join(layers, f'#1_Layer{n}.png')
            if not os.path.exists(p): continue
            L = Image.open(p).convert('RGBA')
            if bg is None: bg = L.copy()
            else: bg.alpha_composite(L.resize(bg.size, Image.NEAREST))
        scene = Image.new('RGBA', (VW, VH), (90, 90, 90, 255))
        if bg is not None:
            s = VH / bg.size[1]
            scene.alpha_composite(bg.resize((max(VW, int(bg.size[0] * s)), VH), Image.NEAREST).crop((0, 0, VW, VH)))
        _cache['bg'] = scene
    return _cache['bg'].copy()

def eden_sprite():
    if 'eden' not in _cache:
        p = os.path.join(ROOT, 'Assets', '!Animation', 'Player', 'SpriteSheet', 'Non_Cloak', 'Player_Idle.png')
        s = Image.open(p).convert('RGBA'); e = s.crop((0, 0, s.size[1], s.size[1]))
        _cache['eden'] = (e, e.getbbox())
    return _cache['eden']

def gang_sprite():
    return first_frame(os.path.join(ROOT, 'Assets', '!Animation', 'Monster', 'SpriteSheet', 'GangB_Idle.png'), 48)

def put_eden(scene, x):
    e, bb = eden_sprite(); scene.alpha_composite(e, (int(x), GROUND - (bb[3] - 1)))
    return int(x) + (bb[0] + bb[2]) // 2, GROUND - (bb[3] - 1) + (bb[1] + bb[3]) // 2   # body centre

def put_bolt(scene, frame, bar=True):
    scene.alpha_composite(frame, (BOLT_X, GROUND - 45 - OY))
    if bar:
        hb = healthbar(24, 2, True); scene.alpha_composite(hb, (BOLT_X + OX + 22 - hb.size[0] // 2, GROUND - 45 - 8))

def gb(x, y):   # GangB-frame coords of the lieutenant -> scene coords
    return BOLT_X + OX + x, GROUND - 45 + y

def stamp(scene, spr, cx, cy):
    x, y = cx - spr.size[0] // 2, cy - spr.size[1] // 2
    crop = spr.crop((max(0, -x), max(0, -y), min(spr.size[0], VW - x), min(spr.size[1], VH - y)))
    scene.alpha_composite(crop, (max(0, x), max(0, y)))

def laser(scene, target, state, phase, stop_r):
    mx, my = gb(-7, 9)
    for i, (x, y) in enumerate(FX.line_pixels(mx, my, target[0], target[1])):
        if (x - target[0]) ** 2 + (y - target[1]) ** 2 <= stop_r * stop_r: break
        col = FX.laser_colour(i, phase, state)
        if col and 0 <= x < VW and 0 <= y < VH: scene.putpixel((x, y), col + (255,))


def lineup_png(states):
    Z = 5
    st = dict(states)
    scene = forest()
    put_eden(scene, EDEN_X)
    put_bolt(scene, st['Idle'][0])
    scene.alpha_composite(gang_sprite(), (GANG_X, GROUND - 45))
    hg = healthbar(12, 1, False); scene.alpha_composite(hg, (GANG_X + 22 - hg.size[0] // 2, GROUND - 45 - 3))
    big = scene.resize((VW * Z, VH * Z), Image.NEAREST).convert('RGB')
    d = ImageDraw.Draw(big); f = font(16)
    for x, t in [(EDEN_X + 4, '이든'), (BOLT_X + 14, '부두목 볼트'), (GANG_X + 8, '갱단')]:
        d.text((x * Z, 8), t, fill=(255, 255, 255), font=f, stroke_width=2, stroke_fill=(30, 30, 30))
    save(big, 'lineup.png')


def anim_gif(states):
    st = dict(states)
    seq = [(st['Walk'][i % 2], 140) for i in range(6)] + [(st['Idle'][0], 200), (st['Aim'][0], 700),
           (st['Fire'][0], 70), (st['Fire'][1], 160), (st['Reload'][0], 300), (st['Reload'][1], 300),
           (st['Aim'][0], 300)] + [(f, d) for f, d in zip(st['Attack'], (160, 200, 260))] + [(st['Idle'][0], 300)]
    Z = 5
    frames, durs = [], []
    for fr, ms in seq:
        bgim = Image.new('RGBA', (W, H), BG + (255,)); bgim.alpha_composite(fr)
        frames.append(bgim.convert('RGB').resize((W * Z, H * Z), Image.NEAREST)); durs.append(ms)
    save(frames[0], 'anim.gif', save_all=True, append_images=frames[1:], duration=durs, loop=0)


# ---------------------------------------------------------------- snipe preview

def snipe_frames(states):
    """20 fps timeline. track 1.5 s (reticle follows Eden) -> lock 0.3 s (reticle frozen, Eden keeps moving)
    -> shot at the frozen point (miss: Eden has left it) -> reload. Returns [(scene, label)]."""
    st = dict(states)
    ret = FX.reticle_frames(); glint = FX.glint_frames(); imp = FX.impact_frames()
    out = []
    ex = 30.0; rx = ry = None; lock = None
    TRACK, LOCK = 30, 6
    for t in range(TRACK + LOCK + 22):
        scene = forest()
        if t < TRACK: ex += 0.55                       # Eden walks
        elif t < TRACK + LOCK + 2: ex += 3.2           # ...then bursts away during the lock window
        body = put_eden(scene, ex)
        if t < TRACK:
            if rx is None: rx, ry = body
            rx += (body[0] - rx) * 0.45; ry += (body[1] - ry) * 0.45      # slight lag, like a hand-held scope
            tgt = (round(rx), round(ry))
            put_bolt(scene, st['Aim'][0])
            laser(scene, tgt, 'track', t * 2, 9)
            stamp(scene, ret[(t // 3) % 2], *tgt)
            label = '추적: 조준경이 따라온다'
        elif t < TRACK + LOCK:
            if lock is None: lock = (round(rx), round(ry))
            k = t - TRACK
            put_bolt(scene, st['Aim'][0])
            laser(scene, lock, 'lock' if k < 4 else 'final', t * 2, 7)
            stamp(scene, ret[2 + k // 2], *lock)
            stamp(scene, glint[0 if k % 2 == 0 else 1], *gb(7, 8))        # scope glint
            label = '고정 0.3초: 조준경이 멈춘다 (지금 피한다)'
        else:
            k = t - TRACK - LOCK
            put_bolt(scene, st['Fire'][0] if k == 0 else st['Fire'][1] if k < 3 else st['Reload'][0] if k < 12 else st['Reload'][1])
            if k < 2:                                                      # tracer + impact at the frozen point
                pts = FX.line_pixels(*gb(-7, 9), *lock)
                seg = pts if k == 0 else pts[len(pts) * 2 // 3:]
                for i, (x, y) in enumerate(seg):
                    if 0 <= x < VW and 0 <= y < VH:
                        # tracer in the muzzle-flash colours so it reads on light and dark backgrounds
                        scene.putpixel((x, y), ((C['W'] if i % 6 < 2 else C['Y']) if k == 0 else C['O']) + (255,))
            if k < 6: stamp(scene, imp[min(2, k // 2)], *lock)
            label = '발사: 멈춘 지점으로 꽂힌다' if k < 8 else '장전: 파고들 빈틈'
        out.append((scene, label))
    return out

def render(scene, label, Z=5):
    big = scene.resize((VW * Z, VH * Z), Image.NEAREST).convert('RGB')
    d = ImageDraw.Draw(big)
    d.text((12, VH * Z - 36), label, fill=(255, 240, 220), font=font(22), stroke_width=3, stroke_fill=(25, 25, 25))
    return big

def snipe_gif(states):
    fr = snipe_frames(states)
    imgs = [render(s, l) for s, l in fr]
    durs = [50] * len(imgs); durs[-1] = 500
    save(imgs[0], 'snipe.gif', save_all=True, append_images=imgs[1:], duration=durs, loop=0)
    picks = [fr[20], fr[33], fr[36]]
    Z = 4
    sheet = Image.new('RGB', (VW * Z * 3 + 16, VH * Z), (30, 30, 30))
    for i, (s, l) in enumerate(picks):
        sheet.paste(render(s, l, Z), (i * (VW * Z + 8), 0))
    save(sheet, 'snipe_steps.png')


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    states = S.build()
    frames_png(states); lineup_png(states); anim_gif(states); snipe_gif(states)
    print('written', OUT)
