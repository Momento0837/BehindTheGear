"""M2: 승인된 시트를 Unity 프로젝트로 복사하고 .meta 를 만든다 (Docs/GangLieutenantPlan.md §2.3).

    uv run --no-project --with pillow python Tools/GangLieutenantArt/lieutenant_import.py

- 먼저 style_lint 와 같은 조건으로 out/ 시트를 다시 만든다.
- Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_<State>.png (+ .meta)
- meta 는 GangB_Idle.png.meta 를 본뜬다: PPU 11, Point, 압축 없음, 72x56 그리드, pivot (0.5, 0.48554) = GangB 와 같은 발 위치.
- GUID / 스프라이트 ID 는 이름에서 뽑은 고정값이라 다시 실행해도 바뀌지 않는다(참조가 깨지지 않는다).
  프로젝트의 다른 .meta 와 GUID 가 겹치면 멈춘다.
"""
import hashlib, os, re, sys
from lieutenant_base import W, H, A
import lieutenant_sheets as S
import lieutenant_fx as FX

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
DST = os.path.join(ROOT, 'Assets', '!Animation', 'GangLieutenant', 'SpriteSheet')
FX_DST = os.path.join(ROOT, 'Assets', 'Resources', 'Monsters', 'GangLieutenantFx')   # loaded by MonsterRifleTactics
PIVOT_Y = 0.48554          # GangB pivot (0.56645833 * 48 px from the bottom) inside a 56 px frame
TEMPLATE = os.path.join(A, 'GangB_Idle.png.meta')

def md5(s): return hashlib.md5(('BehindTheGear/GangLieutenant/' + s).encode()).hexdigest()
def guid(name): return md5('sheet/' + name)
def internal_id(sprite):
    v = int(md5('sprite/' + sprite)[:16], 16)
    return v - (1 << 64) if v >= (1 << 63) else v
def sprite_id(iid): return ('%016x' % (iid & ((1 << 64) - 1)))[::-1] + '0800000000000000'

def existing_guids():
    found = {}
    for base, _, files in os.walk(os.path.join(ROOT, 'Assets')):
        for f in files:
            if not f.endswith('.meta'): continue
            p = os.path.join(base, f)
            with open(p, encoding='utf-8', errors='ignore') as fh:
                m = re.search(r'^guid: ([0-9a-f]{32})', fh.read(400), re.M)
            if m: found[m.group(1)] = p
    return found

def meta_text(name, count, fw=W, fh=H, pivot=(0.5, PIVOT_Y)):
    t = open(TEMPLATE, encoding='utf-8').read()
    sprites = [f'{name}_{i}' for i in range(count)]
    ids = [internal_id(s) for s in sprites]
    t = re.sub(r'^guid: .*$', 'guid: ' + guid(name), t, count=1, flags=re.M)
    table = ''.join(f'  - first:\n      213: {i}\n    second: {s}\n' for s, i in zip(sprites, ids))
    t = re.sub(r'  internalIDToNameTable:\n(?:  - first:\n      213: -?\d+\n    second: .*\n)+', '  internalIDToNameTable:\n' + table, t, count=1)
    block = ''.join(f"""    - serializedVersion: 2
      name: {s}
      rect:
        serializedVersion: 2
        x: {n * fw}
        y: 0
        width: {fw}
        height: {fh}
      alignment: 9
      pivot: {{x: {pivot[0]}, y: {pivot[1]}}}
      border: {{x: 0, y: 0, z: 0, w: 0}}
      customData: 
      outline: []
      physicsShape: []
      tessellationDetail: -1
      bones: []
      spriteID: {sprite_id(i)}
      internalID: {i}
      vertices: []
      indices: 
      edges: []
      weights: []
""" for n, (s, i) in enumerate(zip(sprites, ids)))
    t, n1 = re.subn(r'(  spriteSheet:\n    serializedVersion: 2\n    sprites:\n)(?:    - serializedVersion: 2\n(?:      .*\n|        .*\n)+)+', lambda m: m.group(1) + block, t, count=1)
    t, n2 = re.subn(r'    nameFileIdTable:\n(?:      .*\n)+', '    nameFileIdTable:\n' + ''.join(f'      {s}: {i}\n' for s, i in zip(sprites, ids)), t, count=1)
    t, n3 = re.subn(r'(    physicsShape: \[\]\n    bones: \[\]\n    spriteID: )[0-9a-f]{32}', lambda m: m.group(1) + md5('sheetsprite/' + name), t, count=1)
    t, n4 = re.subn(r'"gridSpriteSize":\{"x":48\.0,"y":48\.0\}', '"gridSpriteSize":{"x":%d.0,"y":%d.0}' % (fw, fh), t, count=1)
    assert (n1, n2, n3, n4) == (1, 1, 1, 1), ('template changed', n1, n2, n3, n4)
    return t

def main():
    os.makedirs(DST, exist_ok=True)
    taken = existing_guids()
    for state, frames in S.build():
        name = f'GangLieutenant_{state}'
        png = os.path.join(DST, name + '.png')
        g = guid(name)
        if g in taken and os.path.normcase(taken[g]) != os.path.normcase(png + '.meta'):
            sys.exit(f'GUID collision for {name}: {g} is used by {taken[g]}')
        S.strip(frames).save(png)
        with open(png + '.meta', 'w', encoding='utf-8', newline='\n') as fh: fh.write(meta_text(name, len(frames)))
        print(f'{name}: {len(frames)} sprites, guid {g}')
    os.makedirs(FX_DST, exist_ok=True)
    for state, fn in FX.SHEETS:            # reticle / glint / impact: square frames, pivot in the middle
        frames = fn()
        name = f'GangLieutenant_{state}'
        png = os.path.join(FX_DST, name + '.png')
        g = guid(name)
        if g in taken and os.path.normcase(taken[g]) != os.path.normcase(png + '.meta'):
            sys.exit(f'GUID collision for {name}: {g} is used by {taken[g]}')
        FX.strip(frames).save(png)
        n = frames[0].size[0]
        with open(png + '.meta', 'w', encoding='utf-8', newline='\n') as fh:
            fh.write(meta_text(name, len(frames), n, n, (0.5, 0.5)))
        print(f'{name}: {len(frames)} sprites ({n}x{n}), guid {g}')

if __name__ == '__main__':
    main()
