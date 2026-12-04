"""Gang lieutenant v6 — the current gang sprite itself, made broader, in better kit.
Skeleton, pose, head and hands are the designer's pixels. Width comes from duplicating whole pixel columns (never
resampling), garments from RECOLOURING the shirt's own shading (so folds stay the designer's), plus a few small details.
Kit: laced leather jerkin over the gang shirt, steel pauldron, bracer, black belt with brass buckle, dagger, cuffed boots,
gang-red armband kept, Mosin-style rifle slung across the back."""
from PIL import Image
import sys, os, math
GANG=os.path.join(os.path.dirname(os.path.abspath(__file__)),"../../../Assets/!Animation/Monster/SpriteSheet/GangB_96px_Upscale/96px_Idle.png")
K={'H':(67,41,3),'w':(242,229,213),'s':(230,213,194),'d':(206,188,168),'k':(216,190,159),'m':(206,178,145),'n':(189,163,132),
   'R':(130,52,52),'l':(84,71,57),'t':(114,97,78),'*':(223,213,213),'p':(59,59,59),'q':(43,44,43),'b':(79,55,19),'c':(57,38,9),'u':(104,80,52)}
INV={v:k for k,v in K.items()}
P={'bl':(28,28,28),'brass':(176,137,63),'brass_d':(138,106,46),'iron_h':(150,146,140),'iron':(112,108,104),'iron_d':(72,70,68),
   'tan':(114,97,78),'lea_h':(98,68,36),'lea':(74,50,24),'lea_d':(52,34,14),'boot':(79,55,19),'boot_d':(57,38,9),
   'wood_h':(132,94,54),'wood':(104,72,40),'wood_d':(76,50,24),'kn':(223,213,213),'red':(130,52,52),'red_d':(94,36,36)}
JERKIN={'leather':((98,68,36),(74,50,24),(52,34,14)),'oxblood':((116,46,44),(94,36,36),(66,24,26)),'black':((72,72,72),(50,50,50),(30,30,30))}
CW,CH,OX,OY=92,114,6,18

def dups(y):
    if y<18: return []
    if y<28: return [28,28,28,31,36,41]
    return [14,20,25,31,36,41]
def X(x,y): return OX+x+sum(1 for c in dups(y) if c<x)
def Y(y): return OY+y

def build(jerkin='leather', rifle=True):
    src=Image.open(GANG).convert("RGBA").crop((28,0,84,96)); g={}
    for y in range(96):
        for x in range(56):
            p=src.getpixel((x,y))
            if p[3]: g[(x,y)]=p[:3]
    jh,jm,jd=JERKIN[jerkin]
    for (x,y),col in list(g.items()):
        k=INV.get(col)
        # jerkin over the torso (shirt shading -> leather shading), lacing -> brass
        if 28<=y<=49 and 12<=x<=(33 if y>=42 else 34) and not (x>=35):
            if k=='l': g[(x,y)]=P['brass_d']
            elif x<=(33 if y>=42 else 32) and k in 'ws': g[(x,y)]=jh if k=='w' else jm
            elif k=='d' and x>=30: g[(x,y)]=jd
        # steel pauldron on the near shoulder
        if ((18<=y<=21 and x>=28) or (22<=y<=28 and x>=30)) and k in 'ws':
            g[(x,y)]=P['iron_h'] if k=='w' else P['iron']
            if y in (24,28) or (y==21 and x>=30): g[(x,y)]=P['iron_d']
        # bracer on the near forearm, leather cuff on the far sleeve
        if 40<=y<=42 and 34<=x<=48 and k in 'sd': g[(x,y)]=P['lea'] if k=='s' else P['lea_d']
        if 50<=y<=52 and 12<=x<=16 and k=='d': g[(x,y)]=P['lea_d']
        # belt + buckle
        if 50<=y<=52 and 17<=x<=31 and k in 'sdu':
            g[(x,y)]=P['brass'] if 22<=x<=24 else P['bl']
        # cuffed boots
        if 74<=y<=87 and k in 'pq':
            g[(x,y)]=P['lea_h'] if y<=75 else (P['boot'] if k=='q' else P['boot_d'])
    g[(23,51)]=P['bl']
    body=Image.new("RGBA",(CW,CH),(0,0,0,0)); px=body.load()
    for (x,y),col in g.items():
        n=1+dups(y).count(x); x0=X(x,y)
        for i in range(n): px[x0+i,Y(y)]=col+(255,)
    def dot(x,y,k,dx=0,dy=0):
        xx,yy=X(x,y)+dx,Y(y)+dy
        if 0<=xx<CW and 0<=yy<CH: px[xx,yy]=P[k]+(255,) if isinstance(k,str) else k+(255,)
    # jerkin hem + brass studs, pauldron rivets, bracer studs, boot straps
    for x in range(17,32):
        if INV.get(g.get((x,49)))!='k' and g.get((x,49)) in (jh,jm): 
            for i in range(1+dups(49).count(x)): px[X(x,49)+i,Y(49)]=jd+(255,)
    for x in (18,22,27,30): dot(x,47,'brass')
    for (x,y) in ((33,22),(39,23),(44,26)): dot(x,y,'brass')
    for x in (36,40,44): dot(x,41,'brass')
    for x in range(26,41): 
        if g.get((x,80))==P['boot_d']: dot(x,80,'lea_d'); 
    dot(36,80,'brass'); dot(37,80,'brass')
    for x in range(8,22):
        if g.get((x,80))==P['boot']: dot(x,80,'boot_d')
    dot(13,80,'brass')
    # sling strap across the chest (the rifle hangs from it)
    x0,y0=X(40,19),Y(19); x1,y1=X(14,49),Y(49); n=y1-y0
    for i in range(n+1):
        xx=round(x0+(x1-x0)*i/n); yy=y0+i
        if body.getpixel((xx,yy))[3] and body.getpixel((xx,yy))[:3] not in (K['k'],K['n'],K['m'],K['H']):
            px[xx,yy]=P['tan']+(255,); px[xx+1,yy]=P['lea_d']+(255,)
    # dagger at the front hip: brass pommel, steel grip, guard, leather sheath with brass chape
    dx=X(19,53)
    for yy,cols in [(46,['brass']),(47,['iron','iron_d']),(48,['iron','iron_d']),(49,['iron','iron_d']),(53,['brass','brass','brass','brass_d'])]:
        for i,k in enumerate(cols): px[dx+i-(1 if len(cols)==4 else 0),Y(yy)]=P[k]+(255,)
    for yy in range(54,64):
        k1,k2=('brass','brass_d') if yy>=62 else ('lea_h','lea_d'); px[dx,Y(yy)]=P[k1]+(255,); px[dx+1,Y(yy)]=P[k2]+(255,)
    px[dx,Y(64)]=P['brass_d']+(255,)
    out=Image.new("RGBA",(CW,CH),(0,0,0,0))
    if rifle:
        class Cv:
            im=out
            def px(s,x,y,k):
                if 0<=x<CW and 0<=y<CH: out.putpixel((x,y),P[k]+(255,))
            def r(s,x0,y0,x1,y1,k):
                for yy in range(y0,y1+1):
                    for xx in range(x0,x1+1): s.px(xx,yy,k)
        mosin(Cv(),(51,Y(72)),(63,Y(-4)),bayonet=0)
    out.alpha_composite(body)
    return out

def mosin(c, butt, muzzle, bayonet=0):
    (x0,y0),(x1,y1)=butt,muzzle; n=max(abs(y1-y0),abs(x1-x0)); dx=(x1-x0)/n; dy=(y1-y0)/n
    def at(t): i=round(t*n); return round(x0+dx*i), round(y0+dy*i)
    for i in range(n+1):
        t=i/n; x=round(x0+dx*i); y=round(y0+dy*i)
        if t<.20:   w=5 if t<.12 else 4; cols=['wood']*(w-1)+['wood_d']
        elif t<.28: cols=['wood','wood','wood_d']
        elif t<.37: cols=['iron','iron','iron_d','iron_d']
        elif t<.86: cols=['iron','wood','wood_d']
        else:       cols=['iron','iron_d']
        if i<2: cols=['iron_d']*len(cols)
        if abs(t-.60)<.012 or abs(t-.84)<.012: cols=['iron_d']*len(cols)
        for o,k in enumerate(cols): c.px(x+o-(1 if t<.2 else 0),y,k)
    bx,by=at(.31)
    c.px(bx+4,by,'iron_d'); c.px(bx+4,by+1,'iron_h')   # bolt handle, mostly hidden against the back
    sx,sy=at(.975); c.px(sx-1,sy,'iron_d')

if __name__=="__main__":
    out=sys.argv[1] if len(sys.argv)>1 else "."
    gang=Image.open(GANG).convert("RGBA").crop((28,0,84,96)); gang=gang.crop(gang.getbbox())
    vs=['leather','oxblood','black']; ims=[build(v) for v in vs]
    for v,im in zip(vs,ims): im.crop(im.getbbox()).save(f"{out}/lt6_{v}.png")
    S=6; H=CH+6; sh=Image.new("RGBA",(70+CW*3,H),(120,130,120,255))
    def put(im,x): bb=im.getbbox(); sh.alpha_composite(im.crop(bb),(x+bb[0],H-3-(bb[3]-bb[1])))
    put(gang,4)
    for i,im in enumerate(ims): put(im,66+i*CW)
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save(f"{out}/lt6_check.png")
