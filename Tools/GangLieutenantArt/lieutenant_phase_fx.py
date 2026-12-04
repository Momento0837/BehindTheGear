"""볼트 2페이즈 개편용 임시 도트: 방패, 통나무 엄폐물·더미, 탄 아이콘. (부두목 B안 외형 교체 때 같은 이름으로 바꿔 넣으면 된다)

    uv run --offline --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_phase_fx.py            # out/ 에 미리보기
    uv run --offline --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_phase_fx.py --install  # Assets 에 설치(+ .meta)

Assets/Resources/Monsters/GangLieutenantFx/ (MonsterRifleTactics.FxPath)
  GangLieutenant_Shield.png  9x13 x 1   막기·돌진 때 몸 앞에 드는 철 방패 (붉은 번개 문양)
  GangLieutenant_Cover.png   12x29 x 3   엄폐물 = 땅에 세워 박은 통나무(붉은 번개): 0 멀쩡 / 1 금 감 / 2 쪼개짐. 축은 바닥 가운데
  GangLieutenant_LogPile.png 26x15 x 2   통나무 더미(4+3+2, 마구리면): 0 그대로 / 1 맨 위 하나 꺼냄. 축은 바닥 가운데
  GangLieutenant_Log.png     16x16 x 2   0 어깨에 멘 통나무(옆모습) / 1 세우려고 45도로 기울인 통나무
  GangLieutenant_ReticleSkill.png 21x21 x 5   3연발·5연발 조준경: 일반 조준경의 빨강을 황동 금색 + 불씨 주황 그늘로
  GangLieutenant_Round.png    3x7 x 5   탄 아이콘(3 = 0의 반짝임, 4 = 2의 반짝임)(세로로 세운 한 발): 0 남은 탄 / 1 쏜 탄(같은 실루엣, 어두운 회갈색 한 톤)
                                        / 2 남은 탄(2페이즈: 하이라이트가 불씨색)
                                        구리 탄두 2톤 + 황동 탄피(하이라이트 한 줄 + 오른쪽 그늘) + 아래 림. 노을 배경에 맞춰 톤을 낮췄다.

결 규칙은 볼트와 같다: 외곽선·반투명 없음, 한 재질에 2~3톤, 색은 lieutenant_base.C (철 I/J/K, 가죽 갈색 L/l, 완장 빨강 g/G, 불꽃 Y/O).
"""
import os, sys
from PIL import Image
from lieutenant_base import C

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
FX_DST = os.path.join(ROOT, 'Assets', 'Resources', 'Monsters', 'GangLieutenantFx')


def art(rows):
    im = Image.new('RGBA', (len(rows[0]), len(rows)), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        assert len(row) == len(rows[0]), (y, row)
        for x, k in enumerate(row):
            if C[k] is not None: im.putpixel((x, y), C[k] + (255,))
    return im


def shield_frames():
    return [art([
        '.IIIIIII.',
        'IIIIIIIJJ',
        'IIIIgIIJJ',
        'IIIggIIJJ',
        'IIgggIIJJ',
        'IIIgGgIJJ',
        'IIIIgGIJJ',
        'IIIgGIIJJ',
        'IIIgIIIJJ',
        'IIIIIIIJJ',
        '.IIIIIJJ.',
        '..IIIJJ..',
        '...IJJ...',
    ])]


LOG_W, LOG_H = 12, 29        # 29 px = 2.6 units: his barrel (2.65 above the ground) lies on the cut top
# Bark and cut wood from the palette: bark L / l with K grooves, the cut face in the skin tans a/b/c, heart i.
BOLT = [(x, y + 4) for x, y in (  # the gang's red bolt, painted on the bark (x, y)
    (7, 7), (6, 8), (7, 8), (5, 9), (6, 9), (4, 10), (5, 10), (4, 11), (5, 11), (6, 11), (7, 11),
    (6, 12), (7, 12), (5, 13), (6, 13), (4, 14), (5, 14), (4, 15), (3, 16),
)]


def put(im, x, y, k):
    if 0 <= x < im.size[0] and 0 <= y < im.size[1]:
        im.putpixel((x, y), (C[k] + (255,)) if C[k] is not None else (0, 0, 0, 0))


def upright_log(damage):
    """The cover: one log from the pile, driven upright into the ground. Cut top (rings), bark with grooves and a
    shaded right side, the red bolt painted on it. damage 0 = whole, 1 = cracked, 2 = splitting."""
    im = Image.new('RGBA', (LOG_W, LOG_H), (0, 0, 0, 0))
    for y in range(2, LOG_H):
        for x in range(LOG_W):
            k = 'L'
            if x == 1 and y % 7 in (2, 3): k = 'c'                # a few lit bark ridges on the round side
            if x in (3, 8) and (y + x) % 8 not in (0, 1): k = 'l'      # long bark grooves, broken now and then
            if x == 5 and (y + 3) % 11 in (0, 1, 2): k = 'l'
            if x >= LOG_W - 2: k = 'l' if x == LOG_W - 2 else 'K'      # shaded side
            put(im, x, y, k)
    for x, k in enumerate('.cbbbbbbbbc.'): put(im, x, 0, k)     # the cut top, seen from a little above
    for x, k in enumerate('cbaaaiiaaabc'): put(im, x, 1, k)
    for x, y in BOLT: put(im, x, y, 'G' if (x + y) % 3 == 0 else 'g')
    for x in range(LOG_W): put(im, x, LOG_H - 1, 'K')            # the foot sits in the dirt
    put(im, 0, LOG_H - 1, 'f'); put(im, LOG_W - 1, LOG_H - 1, 'f')
    if damage >= 1:
        for x, y in ((5, 1), (5, 2), (6, 3), (6, 4), (5, 5), (9, 16), (9, 17), (10, 18), (9, 19), (2, 23), (2, 24), (3, 25)):
            put(im, x, y, 'K')                                      # cracks
        put(im, 10, 0, '.'); put(im, 11, 1, '.')                    # a chip off the top
    if damage >= 2:
        for y in range(0, LOG_H - 3):                               # split down the middle
            put(im, 6 + (y // 5) % 2, y, '.' if y < 9 else 'K')
        for x, y in ((0, 2), (0, 3), (1, 2), (0, 15), (0, 16), (11, 6), (11, 7), (10, 6), (11, 22), (11, 23), (1, 0), (2, 0)):
            put(im, x, y, '.')                                      # chunks knocked out
    return im


def cover_frames():
    return [upright_log(0), upright_log(1), upright_log(2)]


def log_end(im, cx, cy):
    """One log lying in the pile, its cut end toward us: bark rim, light wood, a ring, the dark heart (7 px across)."""
    for y in range(-3, 4):
        for x in range(-3, 4):
            d = (x * x + y * y) ** .5
            if d > 3.3: continue
            k = 'l' if d > 2.5 else ('c' if d > 1.6 else ('b' if d > .8 else 'i'))
            if d > 2.5 and (x > 0 and y > 0): k = 'K'               # rim in shadow, lower right
            put(im, cx + x, cy + y, k)


PILE_W, PILE_H = 26, 15
PILE_SPOTS = [(4, 11), (10, 11), (16, 11), (22, 11), (7, 6), (13, 6), (19, 6), (10, 2), (16, 2)]   # bottom row first


def log_pile(missing):
    """The stack he takes the cover from: 4 + 3 + 2 logs, end-on; `missing` top logs are gone."""
    im = Image.new('RGBA', (PILE_W, PILE_H), (0, 0, 0, 0))
    spots = PILE_SPOTS[:len(PILE_SPOTS) - missing]
    for cx, cy in spots: log_end(im, cx, cy)
    for x in range(1, PILE_W - 1): put(im, x, PILE_H - 1, 'K')     # shadow on the ground
    return im


def log_pile_frames():
    return [log_pile(0), log_pile(1)]


def tilted_log():
    """Halfway from his shoulder to upright, 16x16: the same log at about 45 degrees (bark band, cut end at the top)."""
    im = Image.new('RGBA', (16, 16), (0, 0, 0, 0))
    r2 = 2 ** .5
    for y in range(16):
        for x in range(16):
            along = (x + (15 - y)) / r2                          # bottom-left -> top-right
            across = ((15 - y) - x) / r2                         # + above the axis (lit), - below (shade)
            if abs(across) > 2.4 or along < 1 or along > 20: continue
            if along > 18.6: k = 'i' if abs(across) < .8 else ('b' if abs(across) < 1.7 else 'c')   # cut end
            elif across > 1.6: k = 'e' if int(along) % 4 == 1 else 'L'
            elif across < -1.6: k = 'K'
            elif across < -.7: k = 'l'
            else: k = 'l' if int(along * 1.3) % 6 == 2 else 'L'
            put(im, x, y, k)
    return im


def carried_log_frames():
    """0: the log on his shoulder while he carries it (side-on: bark along it, the cut end in front).
    1: tilted halfway up as he swings it upright to plant it (16x16, the strip uses 16x16 cells)."""
    flat = art([
        '.LLLLLLLLLLLLLc.',
        'eLLlLLLLLlLLLcbc',
        'eLLLLlLLLLLLLbia',
        'LlLLLLLLlLLLLcbc',
        '.llllllllllllKc.',
    ])
    cell = Image.new('RGBA', (16, 16), (0, 0, 0, 0))
    cell.alpha_composite(flat, (0, 6))
    return [cell, tilted_log()]


def _unused_flat():
    return [art([
        '.LLLLLLLLLLLLLc.',
        'eLLlLLLLLlLLLcbc',
        'eLLLLlLLLLLLLbia',
        'LlLLLLLLlLLLLcbc',
        '.llllllllllllKc.',
    ])]


# Round icon tones: the gang's brass (B #b0893f, b2 #8a6a2e) and a copper toned down to sit in the dusk, not glow.
ROUND = {'.': None,
         'C': (172, 100, 60), 'D': (124, 66, 40),          # copper tip: lit side, dark middle / right
         'H': (212, 180, 108), 'B': C['B'], 'b': C['b2'],  # brass case: polished highlight line, body, right shade
         'E': (210, 140, 84),                              # phase 2: the highlight catches the ember
         'G': (236, 214, 156), 'g': (226, 170, 110),       # glint: the shine passing over the brass / the copper
         'S': (72, 62, 56)}                                # a fired round: one dark grey-brown
ROUND_ROWS = [
    '.C.',    # the copper bullet: a rounded point
    'CCD',
    'HBb',    # case: highlight line, body, right shade
    'HBb',
    'HBb',
    '.b.',    # extractor groove
    'BBb',    # rim, wider than the groove
]


def round_art(remap):
    rows = [''.join(remap.get(k, k) for k in row) for row in ROUND_ROWS]
    im = Image.new('RGBA', (len(rows[0]), len(rows)), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        for x, k in enumerate(row):
            if ROUND[k] is not None: im.putpixel((x, y), ROUND[k] + (255,))
    return im


def round_glint(base):
    """The same round with a soft shine on it: the highlight line brightens and spreads one pixel into the body, the
    copper tip catches it too. Shown for a moment now and then, one round after another (MonsterVoltGauge)."""
    im = round_art(base)
    for y, row in enumerate(ROUND_ROWS):
        for x, k in enumerate(row):
            k = base.get(k, k)
            if k in ('H', 'E'): im.putpixel((x, y), ROUND['G'] + (255,))
            elif k == 'B' and x == 1 and 2 <= y <= 3: im.putpixel((x, y), ROUND['H'] + (255,))
            elif k == 'C' and y == 1 and x == 0: im.putpixel((x, y), ROUND['g'] + (255,))
    return im


def round_frames():
    """0 loaded, 1 fired, 2 loaded (phase 2, ember highlight), 3 glint of 0, 4 glint of 2."""
    spent = {k: 'S' for k in 'CDHBb'}
    return [round_art({}), round_art(spent), round_art({'H': 'E'}), round_glint({}), round_glint({'H': 'E'})]


def round_preview(path):
    """Enlarged check sheet on the mill's dusk sky colour: 3 and 5 in a row (1 px apart, as in the game), all lit and
    with some fired, for phase 1 and phase 2."""
    loaded, spent, ember, glint, ember_glint = round_frames()
    w, h = loaded.size
    k, gap, pad = 10, 1, 4
    rows = [[loaded] * 3, [glint, loaded, loaded], [loaded, loaded, spent], [ember] * 5, [ember, ember_glint, ember, ember, ember],
            [ember, ember, spent, spent, spent]]
    width = (5 * (w + gap) - gap + 2 * pad) * k
    height = (len(rows) * (h + pad) + pad) * k
    sheet = Image.new('RGBA', (width // k, height // k), (138, 112, 128, 255))   # sampled from the RustMill sky
    for r, icons in enumerate(rows):
        total = len(icons) * (w + gap) - gap
        x0 = pad + (5 * (w + gap) - gap - total) // 2
        for i, icon in enumerate(icons):
            sheet.alpha_composite(icon, (x0 + i * (w + gap), pad + r * (h + pad)))
    sheet.resize((sheet.size[0] * k, sheet.size[1] * k), Image.NEAREST).save(path)


def strip(frames):
    w, h = frames[0].size
    im = Image.new('RGBA', (w * len(frames), h), (0, 0, 0, 0))
    for i, f in enumerate(frames): im.paste(f, (i * w, 0))
    return im


SKILL_GOLD, SKILL_SHADE = (232, 184, 98), (196, 110, 46)   # brass gold lit / ember shade, the burst gauge's colours


def skill_reticle_frames():
    """The scope reticle of the 3- and 5-shot bursts: the normal reticle (lieutenant_fx) with its armband reds swapped
    for brass gold and an ember shade, so a skill shot reads at once. The whites stay."""
    import lieutenant_fx as FX
    out = []
    for frame in FX.reticle_frames():
        px = frame.load()
        for y in range(frame.size[1]):
            for x in range(frame.size[0]):
                r, g, b, a = px[x, y]
                if not a: continue
                if (r, g, b) == C['g']: px[x, y] = SKILL_GOLD + (255,)
                elif (r, g, b) == C['G']: px[x, y] = SKILL_SHADE + (255,)
        out.append(frame)
    return out


# name, frames, pivot (x, y from the bottom-left, 0..1)
SHEETS = [('Shield', shield_frames, (.5, .5)), ('Cover', cover_frames, (.5, 0)), ('Round', round_frames, (.5, .5)),
          ('LogPile', log_pile_frames, (.5, 0)), ('Log', carried_log_frames, (.5, .5)), ('ReticleSkill', skill_reticle_frames, (.5, .5))]


def main():
    install = '--install' in sys.argv
    out = FX_DST if install else os.path.join(HERE, 'out')
    os.makedirs(out, exist_ok=True)
    if install:
        import re
        import lieutenant_import as IMP
        taken = IMP.existing_guids()
    for name, fn, pivot in SHEETS:
        frames = fn()
        full = 'GangLieutenant_' + name
        png = os.path.join(out, full + '.png')
        strip(frames).save(png)
        w, h = frames[0].size
        if install:
            g = IMP.guid(full)
            if g in taken and os.path.normcase(taken[g]) != os.path.normcase(png + '.meta'):
                sys.exit(f'GUID collision for {full}: {g} is used by {taken[g]}')
            meta = IMP.meta_text(full, len(frames), w, h, pivot)
            # The template (a gang body sheet) may carry that sheet's light mask. Keep the link this sheet already has
            # (Tools/Monster/Apply Gang Lieutenant Light Masks gives the shield and the cover one), otherwise none.
            block = r'    secondaryTextures:(?: \[\]\n|\n(?:    - .*\n(?:      .*\n)*)+)'
            keep = '    secondaryTextures: []\n'
            if os.path.exists(png + '.meta'):
                found = re.search(block, open(png + '.meta', encoding='utf-8').read())
                if found: keep = found.group(0)
            meta = re.sub(block, lambda _: keep, meta, count=1)
            with open(png + '.meta', 'w', encoding='utf-8', newline='\n') as fh: fh.write(meta)
        print(f'{full}: {len(frames)} x {w}x{h}' + (' installed' if install else ''))
    if not install:   # one enlarged sheet to look at
        sheets = [strip(fn()) for _, fn, _ in SHEETS]
        k = 12
        W = max(s.size[0] for s in sheets) * k + 2 * k
        Hh = sum(s.size[1] for s in sheets) * k + (len(sheets) + 1) * k
        bg = Image.new('RGBA', (W, Hh), (30, 30, 30, 255))
        y = k
        for s in sheets:
            big = s.resize((s.size[0] * k, s.size[1] * k), Image.NEAREST)
            bg.alpha_composite(big, (k, y)); y += big.size[1] + k
        bg.save(os.path.join(out, 'phase_fx_preview.png'))
    review = os.path.join(ROOT, 'Docs', 'RustMill', 'review')
    os.makedirs(review, exist_ok=True)
    round_preview(os.path.join(review, 'volt_round_icons.png'))


if __name__ == '__main__':
    main()
