"""이든 시점 미리보기: 게임 카메라가 이든 주변을 담는 그대로 #8 레이어를 1920x1080 으로 그린다 (조명은 근사).

    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_edenview.py            # Docs/RustMill/riverside_review 의 검수본
    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_edenview.py --installed # Assets/!Map/#8_RustMill 설치본

카메라: RustMill.unity Main Camera (2) — 원근, 세로 화각 20, z -27.24. 맵 루트 (0, 0.6, -9.2), 레이어 깊이는 #8_RustMill.prefab.
이 배율에서 근경 한 픽셀은 화면 약 13px, 이든 한 픽셀은 약 5px 이다. 결과: Docs/RustMill/riverside_review/eden_<위치>.png
조명은 RustMillSceneBuilder 의 노을 값을 흉내 낸 근사다. 실제 색은 Unity 에서 확인한다.
"""
import math, os, sys
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
REVIEW = os.path.join(ROOT, 'Docs', 'RustMill', 'riverside_review')
INSTALL = os.path.join(ROOT, 'Assets', '!Map', '#8_RustMill')
EDEN = os.path.join(ROOT, 'Assets', '!Animation', 'Player', 'SpriteSheet', 'Non_Cloak', '64px_Upscale', '64px_Idle.png')
VIEWS = (('left', -14.4), ('mid', 0.5), ('mill', 16.0), ('east', 20.0))

TAN = math.tan(math.radians(10))
CAMZ = -27.24
SW, SH = 1920, 1080
# name: (local y, local z, scale)
LAYOUT = {'L5': (0, 14.97, 1.17), 'L4': (0, 9.6, 1), 'L3': (-0.6, 5.7, 1), 'L2': (0, 3.7, 1), 'L1': (0, 0, 1)}
ORDER = ['L5', 'L4', 'L3', 'L2', 'L1']


def project(layers, root_y, cam_x, cam_y, eden=None, eden_x=None, eden_feet=None, extra_after_L2=None):
    out = Image.new('RGB', (SW, SH), (0, 0, 0))
    for k in ORDER:
        im = layers.get(k)
        if im is None: continue
        ly, lz, sc = LAYOUT[k]
        wz = -9.2 + lz; wy = root_y + ly
        d = wz - CAMZ
        ppw = (SH / 2) / (d * TAN)
        pix = ppw * sc / 11
        # top-left of the layer in world
        x0 = -sc * 288 / 11; y0 = wy + sc * 54 / 11
        sx = SW / 2 + (x0 - cam_x) * ppw; sy = SH / 2 - (y0 - cam_y) * ppw
        w = round(576 * pix); h = round(108 * pix)
        big = im.resize((w, h), Image.NEAREST)
        out.paste(big, (round(sx), round(sy)), big)
        if k == 'L2' and eden is not None:
            ppw0 = (SH / 2) / ((0 - CAMZ) * TAN)
            e = eden.resize((round(eden.width * ppw0 / 22), round(eden.height * ppw0 / 22)), Image.NEAREST)
            ex = SW / 2 + (eden_x - cam_x) * ppw0 - e.width / 2
            ey = SH / 2 - (eden_feet - cam_y) * ppw0 - e.height
            out.paste(e, (round(ex), round(ey)), e)
    return out
W,H=576,108
G={'L5':(0.55,0.42,0.68),'L4':(0.20,0.12,0.11),'L3':(0.20,0.12,0.11),'L2':(0.14,0.09,0.08),'L1':(0.26,0.17,0.12)}
LIGHTS=[(296,64,200,(1,.6,.32),1.15,{'L5','L4','L3'}),(296,64,200,(1,.6,.32),.55,{'L2'}),
 (470,40,168,(0.596,0.35,0.21),1.2,{'L5','L4','L3'}),(-12,30,168,(0.596,0.35,0.21),1.2,{'L5','L4','L3'}),
 (544,60,88,(0.59,0.44,0.28),1.0,{'L5','L4','L3','L2','L1'}),(544,60,51,(0.96,0.68,0.18),1.0,{'L5','L4','L3','L2','L1'}),
 (448,64,30,(1,.79,.79),0.6,{'L3'}),(488,80,40,(.6,.35,.21),1.0,{'L2','L3'})]
def lit(D, prefix='#8_'):
    out={}
    for k in ['L5','L4','L3','L2','L1','Flag']:
        im=Image.open(D+f'{prefix}{k}.png').convert('RGBA'); lk='L2' if k=='Flag' else k
        try: nm=Image.open(D+f'{prefix}{lk}_Normal.png').convert('RGBA').load()
        except Exception: nm=None
        p=im.load(); o=Image.new('RGBA',im.size,(0,0,0,0)); po=o.load()
        for y in range(H):
            for x in range(W):
                r,g,b,a=p[x,y]
                if not a: continue
                c=list(G[lk])
                for (lx,ly,R,col,it,lay) in LIGHTS:
                    if lk not in lay: continue
                    d=math.hypot(x-lx,y-ly)
                    if d>=R: continue
                    k2=it*(1-d/R)**1.6
                    if nm:
                        n=[nm[x,y][i]/127.5-1 for i in range(3)]; dx,dy,dz=lx-x,-(ly-y),30; ln=math.sqrt(dx*dx+dy*dy+dz*dz)
                        k2*=max(.25,(n[0]*dx+n[1]*dy+n[2]*dz)/ln)
                    for i in range(3): c[i]+=col[i]*k2
                po[x,y]=tuple(min(255,int(v*c[i])) for i,v in enumerate((r,g,b)))+(a,)
        out[k]=o
    fl=out.pop('Flag'); l2=out['L2'].copy(); l2.alpha_composite(fl); out['L2']=l2
    return out


if __name__ == '__main__':
    src = INSTALL if '--installed' in sys.argv[1:] else REVIEW
    layers = lit(src + os.sep)
    eden = Image.open(EDEN).convert('RGBA').crop((0, 0, 64, 62))
    p = eden.load()
    for y in range(eden.height):
        for x in range(eden.width):
            r, g, b, a = p[x, y]
            if a: p[x, y] = (int(r * .62), int(g * .45), int(b * .38), a)
    cam_y = 0.1
    feet = cam_y + (-3.17 - cam_y) * 27.24 / 21.74                 # on screen, Eden's feet meet the L2 ground row 95
    os.makedirs(REVIEW, exist_ok=True)
    for name, cam_x in VIEWS:
        project(layers, 0.6, cam_x, cam_y, eden, cam_x - 1.0, feet).save(os.path.join(REVIEW, f'eden_{name}.png'))
    print('->', REVIEW)
