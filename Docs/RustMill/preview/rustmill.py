"""#6 RustMill background draft — Forest layer rules: one flat gray per layer (L5 sky + white checker haze),
no outlines, ragged organic edges / straight-edged structures, ground top at y=95, 576x108 each."""
from PIL import Image, ImageDraw
import math, random, sys
W,H=576,108
C={5:(200,200,200),4:(174,174,174),3:(107,107,107),2:(45,45,45),1:(23,23,23)}
G=95

def layer(): im=Image.new("RGBA",(W,H),(0,0,0,0)); return im, ImageDraw.Draw(im)
def blob(d,cx,cy,r,col,rng,n=9):
    for _ in range(n):
        a=rng.uniform(0,2*math.pi); rr=rng.uniform(.35,.8)*r
        x=cx+math.cos(a)*r*.55; y=cy+math.sin(a)*r*.45
        d.ellipse([x-rr,y-rr*.8,x+rr,y+rr*.8],fill=col)
def ragged(im,col,rng,p=.35):
    """chew the silhouette edge pixel-by-pixel so foliage reads hand-placed, like Forest L3."""
    px=im.load(); edge=[]
    for y in range(1,H-1):
        for x in range(1,W-1):
            if px[x,y][3] and any(px[x+dx,y+dy][3]==0 for dx,dy in((1,0),(-1,0),(0,1),(0,-1))): edge.append((x,y))
    for x,y in edge:
        r=rng.random()
        if r<p: px[x,y]=(0,0,0,0)
        elif r<p*1.6:
            for dx,dy in((1,0),(-1,0),(0,-1)):
                if px[x+dx,y+dy][3]==0: px[x+dx,y+dy]=col+(255,); break
def merge(base,top):
    base.alpha_composite(top); return base
def curved_blade(d,x,h,lean,col,w=3):
    """Forest-style grass blade: a tapering curve, thick at the root."""
    pts_l=[];pts_r=[]
    for i in range(h+1):
        t=i/h; bx=x+lean*t*t; th=max(0.5,w*(1-t))
        pts_l.append((bx-th/2,H-i)); pts_r.append((bx+th/2,H-i))
    d.polygon(pts_l+pts_r[::-1],fill=col)
def ring(d,cx,cy,r,w,col):
    d.ellipse([cx-r,cy-r,cx+r,cy+r],outline=col,width=w)
def gear(d,cx,cy,r,teeth,col,phase=0,hole=0,bg=None):
    d.ellipse([cx-r,cy-r,cx+r,cy+r],fill=col)
    for k in range(teeth):
        a=phase+k*2*math.pi/teeth; ca,sa=math.cos(a),math.sin(a)
        pts=[(cx+ca*r-sa*2.2,cy+sa*r+ca*2.2),(cx+ca*(r+4)-sa*1.6,cy+sa*(r+4)+ca*1.6),
             (cx+ca*(r+4)+sa*1.6,cy+sa*(r+4)-ca*1.6),(cx+ca*r+sa*2.2,cy+sa*r-ca*2.2)]
        d.polygon(pts,fill=col)
    if hole: d.ellipse([cx-hole,cy-hole,cx+hole,cy+hole],fill=(0,0,0,0))

def L5():
    im,d=layer(); d.rectangle([0,0,W,H],fill=C[5]+(255,))
    hz,hd=layer(); w=(255,255,255,255)
    # far town on the ridge: roofs, chimneys, a clock tower — checker haze like Forest's far trees
    rng=random.Random(5); x=0
    while x<W:
        bw=rng.randint(14,30); top=rng.randint(62,74)
        hd.rectangle([x,top+6,x+bw,H],fill=w)
        hd.polygon([(x-2,top+7),(x+bw//2,top),(x+bw+2,top+7)],fill=w)
        if rng.random()<.4: cx=x+rng.randint(3,bw-5); hd.rectangle([cx,top-6,cx+3,top+3],fill=w)
        x+=bw+rng.randint(-2,4)
    hd.rectangle([418,30,432,H],fill=w); hd.polygon([(414,31),(425,14),(436,31)],fill=w)   # clock tower
    hd.rectangle([424,8,425,14],fill=w)
    pc=im.load(); ph=hz.load()
    for y in range(H):
        for x in range(W):
            if ph[x,y][3] and (x+y)%2==0: pc[x,y]=w
    # clock face: solid gray dot inside the haze
    d.ellipse([421,37,429,45],fill=C[5]+(255,))
    return im

def L4():
    org,d=layer(); c=C[4]+(255,); rng=random.Random(4)
    # left: canopy continuing the forest, trunks reaching down
    for cx,cy,r in [(20,10,40),(70,4,38),(120,14,34),(160,0,26)]: blob(d,cx,cy,r,c,rng,14)
    for tx,w in [(30,9),(78,7),(128,8)]:
        d.polygon([(tx,20),(tx+w,20),(tx+w+3,H),(tx-4,H)],fill=c)
        d.polygon([(tx,40),(tx-12,52),(tx-9,54),(tx+2,46)],fill=c)
    d.polygon([(0,H),(0,86),(80,80),(200,84),(330,78),(460,83),(576,79),(576,H)],fill=c)
    ragged(org,C[4],rng,.25)
    im,d=layer()
    # right: tall mill chimney with bands + a timber crane with a hanging hook
    d.rectangle([486,2,500,H],fill=c); d.rectangle([483,0,503,5],fill=c); d.rectangle([484,22,502,24],fill=c)
    d.rectangle([330,20,334,H],fill=c); d.rectangle([330,18,392,22],fill=c)
    d.polygon([(334,34),(334,30),(352,22),(356,22)],fill=c)
    for y in range(23,58,3): d.rectangle([386,y,387,y+1],fill=c)
    d.polygon([(382,58),(391,58),(391,62),(388,66),(386,63),(388,61),(384,61)],fill=c)
    return merge(org,im)

def L3():
    org,od=layer(); c=C[3]+(255,); rng=random.Random(3)
    for lx,ly in [(30,84),(44,84),(37,77),(58,86),(72,86)]: od.ellipse([lx,ly,lx+14,ly+10],fill=c)
    for cx2,cy2,r2 in [(120,92,14),(150,94,10),(560,92,12)]: blob(od,cx2,cy2,r2,c,rng,10)
    for cx2 in range(0,220,26): blob(od,cx2,2,22,c,rng,8)
    ragged(org,C[3],rng,.22)
    im,d=layer()
    # the mill: gabled barn, slightly sagging roof line
    d.polygon([(378,H),(378,44),(372,44),(430,20),(492,42),(486,43),(486,H)],fill=c)
    d.polygon([(470,30),(470,18),(478,18),(478,35)],fill=c)                  # roof stack
    gear(d,432,22,10,10,c,.2)                                                # rooftop gear
    d.rectangle([486,58,540,H],fill=c); d.polygon([(486,58),(540,50),(540,58)],fill=c)  # lean-to shed
    # waterwheel beside the mill: ring, spokes (one snapped), paddles
    cx,cy,r=344,62,28
    ring(d,cx,cy,r,3,c); ring(d,cx,cy,r-9,2,c)
    for k in range(8):
        if k==3: continue
        a=k*math.pi/4+.18; d.line([(cx,cy),(cx+math.cos(a)*r,cy+math.sin(a)*r)],fill=c,width=2)
        b=a+math.pi/8; px,py=cx+math.cos(b)*(r+2),cy+math.sin(b)*(r+2)
        d.rectangle([px-2,py-2,px+2,py+2],fill=c)
    a=3*math.pi/4+.18; d.line([(cx,cy),(cx+math.cos(a)*r*.45,cy+math.sin(a)*r*.45)],fill=c,width=2)   # snapped stub
    d.ellipse([cx-4,cy-4,cx+4,cy+4],fill=c)
    # wooden flume feeding the wheel, on stilts
    d.polygon([(250,30),(330,34),(330,38),(250,34)],fill=c)
    for sx in (262,290,316): d.rectangle([sx,34,sx+2,H],fill=c)
    return merge(org,im)

def L2():
    im,d=layer(); c=C[2]+(255,); rng=random.Random(2); wht=(255,255,255,255)
    d.rectangle([0,G,W,H],fill=c)
    # crates and barrels (left)
    d.rectangle([60,79,78,G],fill=c); d.rectangle([66,66,80,79],fill=c); d.rectangle([80,85,92,G],fill=c)
    for bx in (96,108):
        d.rectangle([bx,82,bx+9,G],fill=c); d.rectangle([bx-1,85,bx+10,86],fill=(0,0,0,0)); d.rectangle([bx-1,85,bx+10,85],fill=c)
    # broken cart wheel leaning on the crates
    ring(d,48,83,11,2,c)
    for k in range(5): a=k*2*math.pi/5; d.line([(48,83),(48+math.cos(a)*10,83+math.sin(a)*10)],fill=c,width=1)
    # gang banner pole, tattered cloth (gray silhouette; red only if the user asks)
    d.rectangle([196,40,198,G],fill=c); d.rectangle([193,39,201,40],fill=c)
    d.polygon([(199,42),(222,44),(219,50),(224,56),(214,57),(216,62),(205,60),(199,64)],fill=c)
    # shooting range: two posts, sagging rope, tin cans
    d.rectangle([262,62,264,G],fill=c); d.rectangle([318,60,320,G],fill=c)
    pts=[(264+t,62+int(6*math.sin(math.pi*t/54))) for t in range(0,55)]
    d.line(pts,fill=c,width=1)
    for t in (12,26,40):
        y=62+int(6*math.sin(math.pi*t/54)); d.line([(264+t,y),(264+t,y+4)],fill=c); d.rectangle([262+t,y+5,266+t,y+9],fill=c)
    # sawblade on a stump (right), lantern with a lit pixel like Forest's lamp
    d.rectangle([520,86,534,G],fill=c); gear(d,527,80,7,14,c,0,hole=2)
    d.rectangle([548,58,549,G],fill=c); d.rectangle([549,58,556,59],fill=c); d.line([(555,59),(555,63)],fill=c)
    d.rectangle([553,64,557,69],fill=c); im.putpixel((555,66),wht); im.putpixel((555,67),wht)
    # grass tufts on the ground edge
    for x in range(0,W,3):
        h=rng.choice([0,0,1,1,2,3]); 
        if h: d.line([(x,G-h),(x,G)],fill=c)
    return im

def L1():
    org,od=layer(); c=C[1]+(255,); rng=random.Random(1)
    for cx,cy,r in [(36,110,18),(80,112,12),(470,112,14),(522,110,20)]: blob(od,cx,cy,r,c,rng,10)
    ragged(org,C[1],rng,.2)
    im,d=layer()
    # two leaning fence planks + rail (left), hanging chain and hook (top right)
    d.polygon([(6,H),(9,64),(14,63),(13,H)],fill=c); d.polygon([(24,H),(28,72),(32,73),(30,H)],fill=c)
    d.polygon([(0,80),(40,75),(40,78),(0,83)],fill=c)
    for y in range(0,30,4): d.rectangle([560,y,562,y+2],fill=c)
    d.polygon([(556,30),(566,30),(566,34),(561,38),(558,35),(561,34),(558,33)],fill=c)
    # curved grass blades (Forest L1 style)
    for x,h,lean in [(140,26,10),(152,18,-6),(298,22,12),(408,24,9),(418,15,-5),(562,26,-10)]: curved_blade(d,x,h,lean,c)
    return merge(org,im)

if __name__=="__main__":
    out=sys.argv[1] if len(sys.argv)>1 else "."
    for n,f in zip([5,4,3,2,1],[L5,L4,L3,L2,L1]): f().save(f"{out}/#6_L{n}.png")
