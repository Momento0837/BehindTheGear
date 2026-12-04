"""볼트(갱단 부두목) 스프라이트 시트의 조명 마스크 (_MaskTex). 이든의 마스크(Player/.../Mask/64px_Mask_*.png)와 같은 결:
몸 전체는 검정(마스크 조명이 몸을 하얗게 덮지 않음), 가장자리 일부만 빨강 농담(조명이 테두리에만 닿음).
마스크가 없으면 씬의 Freeform·포털 조명이 몸 전체를 밝혀 볼트만 하얗게 바래 보였다 (녹슨 제재소 2026-12-03).

    uv run --offline --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_masks.py

출력: 각 시트 옆 Mask/ 폴더에 <이름>_Mask.png. Unity 연결은 Tools/Monster/Apply Gang Lieutenant Light Masks.
"""
import os, random
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SHEETS = [os.path.join(ROOT, 'Assets', '!Animation', 'GangLieutenant', 'SpriteSheet', f'GangLieutenant_{n}.png')
          for n in ('Aim', 'Attack', 'Damaged', 'Dead', 'Fire', 'Guard', 'Idle', 'Reload', 'Walk')]
# Props drawn with his lit material: the holster (cutscene), the shield and the cover (phase 2, lieutenant_phase_fx.py).
SHEETS += [os.path.join(ROOT, 'Assets', 'Resources', 'Monsters', 'GangLieutenantFx', f'GangLieutenant_{n}.png')
           for n in ('Holster', 'Shield', 'Cover', 'LogPile', 'Log')]
# Rim tones measured from the player's mask: strong on the top / outer edges, faint on the bottom.
STRONG, MID, FAINT = (255, 242, 200), (160, 117), (69, 35)


def mask(sheet):
    src = sheet.load()
    w, h = sheet.size
    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    dst = out.load()
    rng = random.Random(os.path.basename(sheet.filename))
    empty = lambda x, y: not (0 <= x < w and 0 <= y < h) or src[x, y][3] == 0
    for y in range(h):
        for x in range(w):
            if src[x, y][3] == 0: continue
            red = 0
            if empty(x, y - 1): red = rng.choice(STRONG)                       # lit from above
            elif empty(x + 1, y) or empty(x - 1, y): red = rng.choice(MID if rng.random() < .6 else STRONG)
            elif empty(x, y + 1): red = rng.choice(FAINT)
            dst[x, y] = (red, 0, 0, 255)
    return out


if __name__ == '__main__':
    for path in SHEETS:
        sheet = Image.open(path).convert('RGBA')
        sheet.filename = path
        folder = os.path.join(os.path.dirname(path), 'Mask')
        os.makedirs(folder, exist_ok=True)
        name = os.path.splitext(os.path.basename(path))[0] + '_Mask.png'
        mask(sheet).save(os.path.join(folder, name))
        print(os.path.relpath(os.path.join(folder, name), ROOT))
