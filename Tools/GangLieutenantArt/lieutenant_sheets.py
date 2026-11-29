"""갱단 부두목 '볼트' 전체 시트 생성기 (M1).

    uv run --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_sheets.py [out_dir]

원칙 (Docs/GangLieutenantPlan.md §2): 디자이너 GangB 프레임을 바탕으로 깔고 장비만 덧그린다. 몸은 새로 그리지 않는다.
승인 시안(lieutenant_frames.py)의 덧그림을 Idle 0 좌표 기준으로 그대로 쓰고, 다른 프레임은
머리/어깨/허리띠 위치를 자동으로 재서 그만큼 옮겨 붙인다(프레임별 오프셋). 누운 Dead 4·5만 손으로 배치한다.

출력: <out_dir>/GangLieutenant_<State>.png (72x56 프레임 가로 스트립). 기본 out_dir = Tools/GangLieutenantArt/out
"""
import os, sys
from PIL import Image
from lieutenant_base import F, C, OX, OY, W, H, A

HERE = os.path.dirname(os.path.abspath(__file__))
KEY = {v: k for k, v in C.items() if v}


# ---------------------------------------------------------------- anchors

def k_at(f, x, y):  # palette key of the BASE (designer) pixel in GangB coords
    return KEY.get(f.base.get((x + OX, y + OY)))

def anchors(f):
    """head = (min x of top row, top y); torso = first shirt pixel row (min x, y); belt = top row of the belt."""
    pts = {(x - OX, y - OY): KEY.get(c) for (x, y), c in f.base.items()}
    ys = sorted({y for _, y in pts})
    top = ys[0]
    head = (min(x for x, y in pts if y == top), top)
    d = [(y, x) for (x, y), k in pts.items() if k == 'd']
    ty = min(d)[0]
    torso = (min(x for y, x in d if y == ty), ty)
    shorts = next(y for y in ys if y > 10 and sum(1 for (x, yy), k in pts.items() if yy == y and k in 'hi') >= 2)
    by = max(y for y in ys if y <= shorts - 3 and sum(1 for (x, yy), k in pts.items() if yy == y and k == 'f') >= 7)
    belt = (min(x for (x, yy), k in pts.items() if yy == by and k == 'f'), by)
    return head, torso, belt

_A0 = anchors(F(0))

def offsets(f, override=None):
    a = anchors(f)
    o = {n: (a[i][0] - _A0[i][0], a[i][1] - _A0[i][1]) for i, n in enumerate(('head', 'torso', 'belt'))}
    o.update(override or {})
    return o


# ---------------------------------------------------------------- approved overlays (Idle-0 coords, shifted by f.off)

def behind(f, x0, y0, rows):  # stamp only on empty pixels (behind the body)
    for dy, row in enumerate(rows):
        for dx, ch in enumerate(row):
            if ch != ' ' and not f.has(x0 + dx, y0 + dy): f.put(x0 + dx, y0 + dy, ch)

def slung_rifle(f):
    pts = []
    for j in range(22):                       # scoped bolt-action: long barrel, front sight, short scope
        x, y = 43 - j // 2, -7 + j
        pts.append((x, y, 'K' if j < 2 else ('I' if j < 9 else ('h' if j < 13 else 'J'))))    # wood fore-end j 9..12
        if j == 1: pts.append((x + 1, y, 'K'))                                                # front sight
        if 10 <= j <= 13: pts.append((x + 1, y, 'J'))                                         # short scope
    for i in range(8):
        x, y = 32 - i // 3, 15 + i
        pts.append((x, y, 'i')); pts.append((x + 1, y, 'h'))
    for x, y, k in pts:
        if not f.has(x, y): f.put(x, y, k)
    f.put(37, 6, 'B')

def coat_upper(f):
    f.art(27, 5, [" LL", "LLLl", "LLlll", " lll"])
    f.art(30, 8, ["LLLLLl", "LLLLll", " lBlll"])

SKIRT = ["Ll", "LLl", "LLll", "LLll", "LLlll", "LLlll", "LLLlll", "LLLlll", "LLLllll", "LLLllll",
         "LLLLllll", "LLLLllll", "LLLLlllll", "LLLL llll", "LLL   lll", "LL     ll"]
FLAP = ["Ll", "Ll", "LLl", "LLl", "LLl", "LLl", "LLl", "LLll", "LLll", "LLll", "LLll", "LLLl", "LL l"]

def coat_lower(f, sway=0, flap=True):
    rows = SKIRT[:12] + [r[:9 - sway] for r in SKIRT[12:]]
    behind(f, 31, 19, rows)
    f.art(31, 19, ["Ll", "LLl", "LLll"])
    if flap: f.art(18, 21, FLAP)

def headband(f, tail=0):
    f.only(17, 1, 26, 1, 'g', ['a', 'b', 'c'])
    f.only(16, 2, 27, 2, 'G', ['a', 'b', 'c'])
    f.only(16, 2, 21, 2, 'g', ['G'])
    band = [x for x in range(10, 40) if f.get(x, 2) in (C['g'], C['G'])]
    tx = (max(band) + 1) if band else 27
    f.art(tx, 1, ["gg", "Gg G" if tail else "G g", " G  G"[:3 + tail]])

def bandolier(f):
    for i in range(11):
        x, y = 21 + i, 8 + i
        for k in (0, 1):
            if f.get(x, y + k) in (C['d'], C['f']): f.put(x, y + k, 'l')
        if i % 2 == 0 and f.get(x, y) == C['l']: f.put(x, y, 'B')

def sash(f):
    f.only(19, 19, 31, 20, 'g', ['f', 'd'])
    f.only(19, 21, 31, 21, 'G', ['f', 'd'])
    f.art(30, 22, ["gG", "gG", " G", " G", "G "])

def sheath(f, empty=False):
    if empty:   # knife drawn: only the long scabbard remains
        f.art(21, 24, ["l", "l", "l", "l", "l", "l", "l", "l"])
    else:       # wooden handle, black collar, long leather scabbard (yanagiba-style)
        f.art(21, 21, ["h", "h", "K", "l", "l", "l", "l", "l", "l", "l", "l"])

def dress(f, o, tail=0, sway=0, rifle=True, empty_sheath=False, flap=True):
    """Full standing outfit, same order as the approved idle(): rifle, coat, gear."""
    if rifle: f.at(o['torso']); slung_rifle(f)
    f.at(o['torso']); coat_upper(f)
    f.at(o['belt']); coat_lower(f, sway, flap)
    f.at(o['head']); headband(f, tail)
    f.at(o['torso']); bandolier(f)
    f.at(o['belt']); sash(f); sheath(f, empty_sheath)
    f.at((0, 0))
    return f


# ---------------------------------------------------------------- states

def standing(sheet, frame, tail=0, sway=0, override=None, **kw):
    f = F(frame, sheet)
    return dress(f, offsets(f, override), tail, sway, **kw)

def idle():
    return [standing('GangB_Idle', i, tail=t, sway=t) for i, t in enumerate((0, 1, 0))]

def walk():
    # coat tail flutters against the step: frame 0 trailing (sway 0), frame 1 swung in (sway 1)
    return [standing('GangB_Walk', i, tail=i, sway=i) for i in range(2)]

def clear_front_arm(f):
    for y in range(13, 23):
        for x in range(17, 23):
            if f.get(x, y) in (C['a'], C['e'], C['b']): f.p.pop((x + OX, y + OY)); f.touched.add((x + OX, y + OY))

def aim_pose(fire=False):
    f = F(0)
    o = offsets(f)
    f.at(o['torso']); coat_upper(f)
    f.at(o['belt']); coat_lower(f)
    f.at(o['head']); headband(f)
    f.at(o['torso']); bandolier(f)
    f.at(o['belt']); sash(f); sheath(f)
    f.at((0, 0))
    clear_front_arm(f)
    f.art(13, 10, ["aaaaaaaa", "eeeeeaae", "    eee"])
    # classic scoped bolt-action (hunting-rifle feel, not a modern sniper): thin barrel with a front sight,
    # full-length wooden fore-end with a barrel band, short low scope with a turret, leather sling
    f.art(-6, 9, ["K" + "I" * 16 + "JJhhiiiiiihh"])           # barrel, receiver, stock
    f.put(-5, 8, 'K')                                          # front sight post
    f.art(-2, 10, ["ihhhJhhhhhhJJJhhhhhhiihhh"])               # nose cap, fore-end + band, trigger group, stock
    f.art(10, 11, ["JJ hh    hhh"])                            # trigger guard, grip, butt
    f.art(7, 7, ["IIIIII", "WJJJJK"]); f.put(10, 6, 'K')       # short scope, lens glint, turret knob
    f.art(1, 11, ["l         l", "ll       ll", " lllllllll"]) # leather sling hanging under the rifle
    f.put(15, 8, 'J'); f.put(19, 8, 'B')
    if fire:
        f.art(-11, 7, ["  W  ", " WYW ", "WYOYW", " WYW ", "  W  "])
    return f

def shift_upper(f, dx, ymax):
    """Recoil: move every pixel above ymax (GangB coords) dx px; legs stay planted."""
    mv = lambda q: (q[0] + dx, q[1]) if q[1] - OY <= ymax else q
    f.p = {mv(q): c for q, c in f.p.items()}
    f.base = {mv(q): c for q, c in f.base.items()}     # the designer pixels move with it (lint compares against this)
    f.touched = {mv(q) for q in f.touched}
    return f

def fire():
    f1 = aim_pose(fire=True)
    f2 = shift_upper(aim_pose(), 1, 21)
    for x, y, k in [(-6, 8, 'w'), (-7, 7, 'w'), (-7, 6, 'w')]:     # two puffs of smoke drifting up from the muzzle
        f2.put(x, y, k)
    return [f1, f2]

def reload():
    frames = []
    for pull in (True, False):
        f = aim_pose()
        if pull:   # bolt handle drawn back 2px, spent brass flips out
            f.put(19, 8, '.')
            f.put(21, 8, 'b2'); f.put(21, 7, 'B'); f.put(21, 6, 'B')   # handle raised = bolt open
            f.put(25, -3, 'B'); f.put(26, -4, 'b2')                     # casing flips out above the head
        else:      # bolt rammed home, handle locked down
            f.put(19, 8, 'b2'); f.put(18, 8, 'B')
        frames.append(f)
    return frames

BLADE_H = ["   wwwwwwwwwwwKiiiii",   # yanagiba: grey spine slanting down to the tip, dark collar, long handle
           "WWWWWWWWWWWWWWKhhhhh"]   # bright cutting edge runs the full length

def attack():
    out = []
    # 0: anticipation - knife leaves the sheath, held point-down by the far hand
    f = standing('GangB_Attack', 0, empty_sheath=True)
    f.art(16, 11, ["ih", "ih", "KK", "Ww", "Ww", "Ww", "Ww", "Ww", "Ww", "Ww", "Ww", "Ww", "W "])
    out.append(f)
    # 1: wind-up - far arm cocked behind the head, blade pointing up out of the fist
    f = standing('GangB_Attack', 1, empty_sheath=True)
    f.put(16, -1, 'K'); f.put(16, -2, 'K')
    for i in range(1, 14):                     # long blade angled up and back from the fist: spine above, edge below
        x, y = 16 - i, -1 - (i + 1) // 2
        if i < 13: f.put(x, y, 'w')
        f.put(x, y + 1, 'W')
    out.append(f)
    # 2: strike - fist driven forward and down, approved blade thrust out in front (hit frame)
    f = standing('GangB_Attack', 2, empty_sheath=True)
    f.art(-2, 28, BLADE_H)
    out.append(f)
    return out

def guard():
    """Block: the rifle held upright in front of the body like a bar (stock low, muzzle high), both hands on it.
    0 = braced, 1 = the blow lands: rifle knocked 1 px back toward the body and a spark where it was struck."""
    out = []
    for hit in (False, True):
        f = F(0)
        o = offsets(f)
        f.at(o['torso']); coat_upper(f)
        f.at(o['belt']); coat_lower(f)
        f.at(o['head']); headband(f)
        f.at(o['torso']); bandolier(f)
        f.at(o['belt']); sash(f); sheath(f)
        f.at((0, 0))
        clear_front_arm(f)
        b = 1 if hit else 0                       # knocked back toward the body
        # upright rifle in front of the chest: barrel above, wooden fore-end and stock below, short scope on its side
        x = 13 + b
        for y in range(-4, 27):
            k = 'K' if y <= -3 else ('I' if y < 8 else ('J' if y < 10 else ('h' if y < 20 else 'i')))
            f.put(x, y, k)
            if y >= 10: f.put(x + 1, y, 'h' if y < 20 else 'i')   # the wood is two pixels wide
        f.put(x - 1, -3, 'K')                                      # front sight
        f.art(x + 1, 3, ["J", "J", "J", "W"]); f.put(x + 1, 7, 'K')   # scope along the barrel
        f.put(x - 1, 21, 'J'); f.put(x - 1, 22, 'J')               # trigger guard / magazine
        # front arm reaches forward to the fore-end; the back hand grips lower on the stock
        f.art(x + 2, 13, ["aaaaaa", "eeeeee"])
        f.art(x + 2, 22, ["aaa", "eee"])
        if hit:   # spark on the struck face of the rifle
            f.art(x - 5, 11, ["  W  ", " WYW ", "WYOYW", " WYW ", "  W  "])
        out.append(f)
    return out

def damaged():
    return [standing('GangB_Damaged', i, tail=1 if i else 0) for i in range(3)]

def rifle_on_ground(f, x0, y0):
    """Dropped rifle lying flat, muzzle to the right (behind the body where they overlap)."""
    behind(f, x0, y0, ["  hhiiiiiihhJJIIIIIIIIIIIIIIK", "hhhhiiihhhhhhJJJhhhhhhJhhhi"])
    behind(f, x0 + 13, y0 - 2, ["IIIIII", "KJJJJW"])
    if not f.has(x0 + 10, y0 - 1): f.put(x0 + 10, y0 - 1, 'B')

def lying(frame):
    f = F(frame, 'GangB_Dead')
    # headband: two columns across the crown (head lies on the left, crown at x5), knot tail on the ground side
    f.only(7, 35, 7, 45, 'g', ['a', 'b', 'c'])
    f.only(8, 35, 8, 45, 'G', ['a', 'b', 'c'])
    for x, y, k in [(9, 35, 'g'), (10, 35, 'G'), (10, 34, 'g')]:
        if not f.has(x, y): f.put(x, y, k)
    # coat: leather over the top of the torso (its back), skirt spilling out past the hip behind the legs
    for x in range(16, 30):
        for y in range(34, 38):
            k = KEY.get(f.get(x, y))
            if k in ('d', 'f'):
                f.put(x, y, 'L' if y < 37 else 'l')
                break
    behind(f, 24, 34, ["  LLLLLll", " LLLLLLlll", "LLl      "])
    # bandolier diagonal across the chest
    for i in range(7):
        x, y = 17 + i, 37 + i
        if f.get(x, y) in (C['d'], C['f']): f.put(x, y, 'B' if i % 2 == 0 else 'l')
    # sash over the belt band
    f.only(23, 36, 28, 41, 'g', ['f'])
    f.only(29, 36, 30, 41, 'G', ['f'])
    rifle_on_ground(f, 31, 44)
    return f

def dead():
    # frame 3 kneels: the front coat flap would hang below the knees, so it is left off
    out = [standing('GangB_Dead', i, tail=1 if i else 0, flap=(i != 3)) for i in range(4)]
    out += [lying(4), lying(5)]
    return out

STATES = [('Idle', idle), ('Walk', walk), ('Attack', attack), ('Aim', lambda: [aim_pose()]),
          ('Fire', fire), ('Reload', reload), ('Guard', guard), ('Damaged', damaged), ('Dead', dead)]

def build_maps():
    return [(name, fn()) for name, fn in STATES]

def build():
    return [(name, [f.img() for f in frs]) for name, frs in build_maps()]

def strip(frames):
    im = Image.new('RGBA', (W * len(frames), H), (0, 0, 0, 0))
    for i, fr in enumerate(frames): im.paste(fr, (i * W, 0))
    return im

if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'out')
    os.makedirs(out, exist_ok=True)
    for name, frames in build():
        strip(frames).save(os.path.join(out, f'GangLieutenant_{name}.png'))
        print(name, len(frames))
