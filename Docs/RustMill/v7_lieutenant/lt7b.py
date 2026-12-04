"""v7 pose: rifle held at low-ready — stock tucked under the near arm, near hand on the wrist of the stock,
far hand under the forestock, muzzle forward and down. Replaces the hand-in-pocket of the gang idle."""
from PIL import Image
import sys
import lt6, lt7
from lt6 import K, P, OX, OY, X, Y, dups
from lt7 import ROWDUP, stretch, kettle_hat, beard, tied_hair
SKIN={K['k'],K['n'],K['m'],K['*']}
def Ys(y,rows): return Y(y)+sum(1 for r in rows if r<y)

def src_grid():
    s=Image.open(lt6.GANG).convert("RGBA").crop((28,0,84,96)); g={}
    for y in range(96):
        for x in range(56):
            p=s.getpixel((x,y))
            if p[3]: g[(x,y)]=p[:3]
    return g

def outs(x,y,rows):   # all output pixels of a source pixel after widening + stretching
    xs=[X(x,y)+i for i in range(1+dups(y).count(x))]
    y0=Ys(y,rows); ys=[y0,y0+1] if y in rows else [y0]
    return [(a,b) for a in xs for b in ys]

def rifle(c, butt, muzzle):
    (x0,y0),(x1,y1)=butt,muzzle; n=abs(x1-x0); sl=(y1-y0)/n
    for i in range(n+1):
        t=i/n; x=x0-i; y=round(y0+sl*i)
        if t<.035:  col=['iron_h']+['iron_d']*5
        elif t<.19: h=6 if t<.09 else (5 if t<.14 else 4); col=['wood_h']+['wood']*(h-2)+['wood_d']
        elif t<.26: col=['wood_h','wood','wood_d']
        elif t<.37: col=['iron_h','iron','iron_d']+(['iron_d','iron_d'] if .29<t<.35 else [])
        elif t<.85: col=['iron_h','wood','wood_d']
        else:       col=['iron_h','iron_d']
        if abs(t-.58)<.01 or abs(t-.83)<.01: col=['iron_h']+['iron_d']*(len(col)-1)
        for o,k in enumerate(col): c(x,y-1+o,k)
    bx=x0-round(.28*n); by=round(y0+sl*.28*n); c(bx,by+2,'iron_d'); c(bx,by+3,'iron_d'); c(bx-1,by+3,'iron_h')
    sx=x0-round(.985*n); sy=round(y0+sl*.985*n); c(sx,sy-2,'iron_d')

def make(head=(), taller=True, jerkin='leather'):
    rows=ROWDUP if taller else []
    g=src_grid()
    body=lt6.build(jerkin, rifle=False)
    for f in head: f(body)
    # take the near hand out of the pocket (rows below the grip become trousers)
    px=body.load()
    for (x,y),col in g.items():
        if 54<=y<=57 and x>=30 and col in SKIN:
            for i in range(1+dups(y).count(x)): px[X(x,y)+i,Y(y)]=K['p']+(255,)
    body=stretch(body, rows)
    W=body.width+14; out=Image.new("RGBA",(W,body.height),(0,0,0,0)); SH=14   # extra room in front for the muzzle
    out.alpha_composite(body,(SH,0)); snap=out.copy()
    def c(x,y,k):
        if 0<=x<W and 0<=y<out.height: out.putpixel((x,y),P[k]+(255,))
    bx,by=X(47,48)+SH, Ys(48,rows); mx,my=X(-6,66)+SH-6, Ys(66,rows)
    rifle(c,(bx,by),(mx,my))
    # near arm (sleeve end, forearm, hand) back on top of the stock
    for (x,y),col in g.items():
        if 40<=y<=53 and (x>=35 or (y>=48 and x>=33)) and (col in SKIN or (x>=41 and y<=45)):
            for (a,b) in outs(x,y,rows): out.putpixel((a+SH,b),snap.getpixel((a+SH,b)))
    # far hand under the forestock, sleeve cuff above it
    def at_x(xx): return round(by+(my-by)*(bx-xx)/(bx-mx))
    # fingers of the near hand wrapping under the wrist of the stock
    gx=X(35,53)+SH
    for i,k in enumerate(['n','k','k','m']): out.putpixel((gx+i,at_x(gx+i)+2),K[k]+(255,))
    hx=X(12,60)+SH; hy=at_x(hx)
    hand=[(0,-2,'n'),(1,-2,'k'),(2,-2,'k'),(3,-2,'k'),(-1,-1,'n'),(0,-1,'k'),(1,-1,'k'),(2,-1,'k'),(3,-1,'m'),
          (-1,2,'n'),(0,2,'k'),(1,2,'k'),(2,2,'m'),(0,3,'n'),(1,3,'n')]
    for dx,dy,k in hand: out.putpixel((hx+dx,hy+dy),K[k]+(255,))
    for dx in range(0,5): out.putpixel((hx+dx,hy-3),K['d']+(255,))
    for dx in range(1,5): out.putpixel((hx+dx,hy-4),K['d']+(255,))
    return out

VARS=[('A_taller',[]),('B_beard',[beard]),('C_kettlehat',[kettle_hat]),('D_kettlehat_beard',[kettle_hat,beard])]
if __name__=="__main__":
    o=sys.argv[1] if len(sys.argv)>1 else "."
    ims=[make(h) for _,h in VARS]
    for (n,_),im in zip(VARS,ims): im.crop(im.getbbox()).save(f"{o}/lt7_ready_{n}.png")
    S=6; cw=ims[0].width; H_=ims[0].height+6
    sh=Image.new("RGBA",(cw*4+20,H_),(120,130,120,255))
    for i,im in enumerate(ims): sh.alpha_composite(im,(4+i*(cw+4),3))
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save(f"{o}/lt7_ready_check.png")
