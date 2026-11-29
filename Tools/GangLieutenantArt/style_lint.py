"""결 자동 검사 (Docs/GangLieutenantPlan.md §2.4). 실패하면 exit 1.

    uv run --no-project --with pillow python Tools/GangLieutenantArt/style_lint.py [sheet_dir]

1. 알파가 0/255 이외인 픽셀 0개                         (생성된 PNG 파일 기준)
2. 모든 색이 GangB 원본 색 + §2.1 새 색에 포함           (생성된 PNG 파일 기준)
3. 장비로 덮이지 않은 GangB 바탕 픽셀이 원본과 같음     (프레임 맵 기준: 덧그림이 쓴 픽셀 외에는 원본 그대로)
4. 고립 픽셀(같은 색 4방향 이웃 없음)                   (프레임별)
   계획서 원안은 '3% 이하'지만 승인 시안 Idle 0 자체가 4.8%다(황동 탄알·매듭·총구처럼 일부러 찍은 1px 장식,
   그리고 장비에 이웃이 덮여 고립되는 디자이너 픽셀). 그래서 기준을 '승인 시안보다 거칠지 않을 것'
   = 승인 Idle 0 비율 + 0.5%p 로 두고, 총구 화염·연기·막기 불꽃 입자(Fire·Guard 시트의 W/Y/O/w)는 세지 않는다.
   원안 3% 기준 결과도 함께 출력한다.
그리고 PNG 파일이 지금 스크립트로 만든 결과와 같은지 확인한다(오래된 시트 방지).
"""
import glob, os, sys
from PIL import Image, ImageChops
from lieutenant_base import C, W, H, A
import lieutenant_sheets as S
import lieutenant_frames as LF

HERE = os.path.dirname(os.path.abspath(__file__))
NEW = {C[k] for k in ('L', 'l', 'B', 'b2', 'I', 'J', 'K', 'W', 'w', 'Y', 'O', 'g', 'G')}


def gangb_colors():
    cols = set()
    for p in glob.glob(os.path.join(A, 'GangB_*.png')):
        im = Image.open(p).convert('RGBA')
        cols |= {c[:3] for _, c in im.getcolors(1 << 20) if c[3]}
    return cols


def main():
    sheet_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'out')
    allowed = gangb_colors() | NEW
    maps = S.build_maps()
    fails = []
    total_iso = []
    def iso_ratio(pmap, skip=()):
        opaque = {q: c for q, c in pmap.items() if 0 <= q[0] < W and 0 <= q[1] < H}
        n = sum(1 for (x, y), c in opaque.items() if c not in skip and
                all(opaque.get((x + dx, y + dy)) != c for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))))
        return n / max(1, len(opaque))
    ap = LF.idle(0).load()
    approved = iso_ratio({(x, y): ap[x, y][:3] for y in range(H) for x in range(W) if ap[x, y][3]})
    limit = approved + 0.005
    print(f'  isolated-pixel limit = approved Idle0 {approved:.1%} + 0.5%p = {limit:.1%}   (plan original: 3%)')
    over3 = 0
    for name, frs in maps:
        path = os.path.join(sheet_dir, f'GangLieutenant_{name}.png')
        if not os.path.exists(path):
            fails.append(f'{name}: sheet missing ({path})'); continue
        sheet = Image.open(path).convert('RGBA')
        if sheet.size != (W * len(frs), H):
            fails.append(f'{name}: size {sheet.size} != {(W * len(frs), H)}')
        if ImageChops.difference(sheet, S.strip([f.img() for f in frs])).getbbox():
            fails.append(f'{name}: PNG differs from current script output (re-run lieutenant_sheets.py)')
        px = sheet.load()
        semi = sum(1 for y in range(sheet.size[1]) for x in range(sheet.size[0]) if px[x, y][3] not in (0, 255))
        if semi: fails.append(f'{name}: {semi} semi-transparent pixels')
        bad = {px[x, y][:3] for y in range(sheet.size[1]) for x in range(sheet.size[0]) if px[x, y][3] and px[x, y][:3] not in allowed}
        if bad: fails.append(f'{name}: colours outside palette {sorted(bad)}')
        for i, f in enumerate(frs):
            changed = [q for q, c in f.base.items() if q not in f.touched and f.p.get(q) != c]
            if changed: fails.append(f'{name}[{i}]: {len(changed)} designer pixels changed outside overlays, e.g. {changed[:4]}')
            skip = {C['W'], C['Y'], C['O'], C['w']} if name in ('Fire', 'Guard') else set()   # muzzle flash / block spark
            ratio = iso_ratio(f.p, skip)
            over3 += ratio > 0.03
            total_iso.append((f'{name}[{i}]', ratio, len(f.touched & set(f.base)), len(f.base)))
            if ratio > limit: fails.append(f'{name}[{i}]: isolated pixels {ratio:.1%} > {limit:.1%}')
    # snipe FX sheets (reticle / glint / impact): same alpha + palette rules, and the PNG must be current
    import lieutenant_fx as FX
    for name, fn in FX.SHEETS:
        path = os.path.join(sheet_dir, f'GangLieutenant_{name}.png')
        if not os.path.exists(path): fails.append(f'{name}: sheet missing'); continue
        sh = Image.open(path).convert('RGBA')
        if sh.size != FX.strip(fn()).size or ImageChops.difference(sh, FX.strip(fn())).getbbox():
            fails.append(f'{name}: PNG differs from current script output')
        cols = sh.getcolors(1 << 16)
        if any(c[3] not in (0, 255) for _, c in cols): fails.append(f'{name}: semi-transparent pixels')
        sheet_allowed = allowed | (FX.UI_COLOURS if name == 'Indicator' else set())   # bubble uses the dialogue UI colours
        badc = {c[:3] for _, c in cols if c[3] and c[:3] not in sheet_allowed}
        if badc: fails.append(f'{name}: colours outside palette {sorted(badc)}')
        print(f'  FX {name:<8} {len(fn())} frames ok' if not badc else f'  FX {name} BAD')
    for n, r, t, b in total_iso:
        print(f'  {n:<11} isolated {r:5.1%}   designer pixels under gear {t:3d}/{b}')
    print(f'  (plan original 3% rule: {over3} frames over, incl. the approved Idle0 itself)')
    if fails:
        print('STYLE LINT FAILED'); [print(' -', m) for m in fails]; sys.exit(1)
    print(f'STYLE LINT OK  ({sum(len(f) for _, f in maps)} frames, {len(allowed)} allowed colours)')


if __name__ == '__main__':
    main()
