"""볼트 '총 돌려 메기' (Holster) 프레임: 조준 자세에서 소총을 손 안에서 휘리릭 돌려 어깨 너머 등으로 넘긴다.
Forest 등장 컷씬의 마지막 대사 뒤 Aim -> Idle 사이에 쓴다 (ForestVoltEncounter).

    uv run --offline --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_holster.py [--install] [--preview out.png]

같은 원칙: 디자이너 GangB 프레임 + 기존 볼트 장비 덧그림(lieutenant_sheets.dress)을 그대로 쓰고, 소총과 앞팔만 새로 그린다.
--install: Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Holster.png (+ .meta, 72x56, 볼트와 같은 발 위치 pivot).
GUID 는 lieutenant_import 와 같은 이름 기반 고정값이라 다시 실행해도 바뀌지 않는다.
"""
import math, os, sys
from PIL import Image
from lieutenant_base import F, C, OX, OY, W, H
import lieutenant_sheets as S
import lieutenant_import as I

# Rifle laid out along its axis from the muzzle (t = 0) to the butt: (from, to, key, two pixels wide)
RIFLE = [(0, 1, 'K', False), (2, 12, 'I', False), (13, 17, 'h', True), (18, 20, 'J', True), (21, 29, 'i', True)]
GRIP_T = 15            # the front hand holds the fore-end here
SHOULDER = (21, 12)    # front shoulder in GangB coords (where the guard / aim arm starts)


def put_if(f, x, y, k, behind):
    if behind and f.has(x, y): return
    f.put(x, y, k)


def rifle(f, grip, angle_deg, behind=False):
    """Draw the rifle with the muzzle pointing angle_deg (0 = right, 90 = up), held at grip (GangB coords)."""
    a = math.radians(angle_deg)
    d = (math.cos(a), -math.sin(a))              # toward the muzzle (pixel y grows downward)
    n = (-d[1], d[0])                            # perpendicular, for the two-pixel-wide wood
    if n[1] < 0: n = (-n[0], -n[1])              # thicken toward the ground side
    for t0, t1, k, wide in RIFLE:
        t = t0
        while t <= t1 + .01:
            s = GRIP_T - t                       # distance from the hand toward the muzzle
            x, y = grip[0] + d[0] * s, grip[1] + d[1] * s
            put_if(f, round(x), round(y), k, behind)
            if wide: put_if(f, round(x + n[0]), round(y + n[1]), 'h' if k != 'J' else 'J', behind)
            t += .5
    # short scope on top of the receiver
    for t in (11, 12, 13, 14):
        s = GRIP_T - t
        x, y = grip[0] + d[0] * s - n[0], grip[1] + d[1] * s - n[1]
        put_if(f, round(x), round(y), 'J', behind)


def arm(f, hand):
    """Front arm from the shoulder to the hand: skin on top, shade below, a fist at the end."""
    S.clear_front_arm(f)
    (x0, y0), (x1, y1) = SHOULDER, hand
    steps = max(abs(x1 - x0), abs(y1 - y0), 1)
    for i in range(steps + 1):
        x = round(x0 + (x1 - x0) * i / steps); y = round(y0 + (y1 - y0) * i / steps)
        f.put(x, y, 'a'); f.put(x, y + 1, 'e')
    f.art(hand[0] - 1, hand[1] - 1, ["aa", "ae"])


def swish(f, grip, a_from, a_to, radius):
    """A few pale dots along the arc the muzzle just swept: the '휘리릭'."""
    for i in range(1, 6):
        a = math.radians(a_from + (a_to - a_from) * i / 6)
        x, y = grip[0] + math.cos(a) * radius, grip[1] - math.sin(a) * radius
        f.put(round(x), round(y), 'w' if i % 2 else 'W')


def body():
    f = F(0)
    o = S.offsets(f)
    return S.dress(f, o, rifle=False)


def holster():
    frames = []
    # 0: the aim breaks - muzzle tips up, still in front of him
    f = body(); arm(f, (12, 11)); rifle(f, (12, 11), 140); frames.append(f)
    # 1: rifle stood upright in the front hand (like the guard)
    f = body(); arm(f, (13, 12)); rifle(f, (13, 12), 92); frames.append(f)
    # 2: the spin - flipped over toward his back, a swish where the muzzle passed
    f = body(); arm(f, (15, 11)); rifle(f, (15, 11), 25); swish(f, (15, 11), 92, 25, 13); frames.append(f)
    # 3: already on his back exactly where the idle pose carries it; the front hand still pulls the sling strap tight
    f = F(0)
    S.dress(f, S.offsets(f), rifle=True)
    arm(f, (22, 9))
    frames.append(f)
    return frames


def strip(frames):
    im = Image.new('RGBA', (W * len(frames), H), (0, 0, 0, 0))
    for i, fr in enumerate(frames): im.paste(fr.img(), (i * W, 0))
    return im


def preview(path, scale=6):
    aim = S.aim_pose().img(); idle = S.idle()[0].img()
    row = [aim] + [fr.img() for fr in holster()] + [idle]
    im = Image.new('RGBA', (W * len(row), H), (92, 98, 92, 255))
    for i, fr in enumerate(row): im.alpha_composite(fr, (i * W, 0))
    im.resize((im.width * scale, im.height * scale), Image.NEAREST).save(path)


def install():
    name = 'GangLieutenant_Holster'
    png = os.path.join(I.FX_DST, name + '.png')
    g = I.guid(name)
    taken = I.existing_guids()
    if g in taken and os.path.normcase(taken[g]) != os.path.normcase(png + '.meta'):
        sys.exit(f'GUID collision for {name}: {g} is used by {taken[g]}')
    frames = holster()
    strip(frames).save(png)
    with open(png + '.meta', 'w', encoding='utf-8', newline='\n') as fh: fh.write(I.meta_text(name, len(frames)))
    print(f'{name}: {len(frames)} sprites, guid {g}')


if __name__ == '__main__':
    args = sys.argv[1:]
    if '--preview' in args: preview(args[args.index('--preview') + 1])
    if '--install' in args: install()
    if not args: strip(holster()).save(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'out', 'GangLieutenant_Holster.png'))
