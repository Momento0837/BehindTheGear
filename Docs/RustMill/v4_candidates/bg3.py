"""Gang outpost background candidates in the Garbage-scene structure:
BG wall (gray, soft tone steps) / Back props (dark) / Mid props (shaded gray + NORMAL map + rim MASK) / Ground / FG silhouettes.
576x108 each. Colour comes from 2D lights; lit previews below simulate that with the normal map."""
from PIL import Image, ImageDraw
import math, random, sys
W,H=576,108; GY=96
NV={'F':(0,0,1),'U':(0,.6,.8),'D':(0,-.6,.8),'L':(-.6,0,.8),'R':(.6,0,.8),'UL':(-.45,.45,.77),'UR':(.45,.45,.77),'DL':(-.45,-.45,.77),'DR':(.45,-.45,.77)}
def ncol(k): n=NV[k]; return tuple(int(round((c+1)/2*255)) for c in n)
def g3(g): g=max(0,min(255,int(g))); return (g,g,g,255)

class Lay:
    def __init__(s,normal=False):
        s.a=Image.new("RGBA",(W,H),(0,0,0,0)); s.d=ImageDraw.Draw(s.a)
        s.n=Image.new("RGBA",(W,H),(0,0,0,0)) if normal else None; s.nd=ImageDraw.Draw(s.n) if normal else None
        s.m=Image.new("RGBA",(W,H),(0,0,0,0)) if normal else None; s.md=ImageDraw.Draw(s.m) if normal else None
    def f(s,pts,g,n='F',rim=0,col=None):
        c=col+(255,) if col else g3(g)
        if len(pts)==2: s.d.rectangle([pts[0],pts[1]],fill=c)
        else: s.d.polygon(pts,fill=c)
        if s.n is not None:
            for dr,cc in ((s.nd,ncol(n)+(255,)),(s.md,(rim,0,0,255))):
                if len(pts)==2: dr.rectangle([pts[0],pts[1]],fill=cc)
                else: dr.polygon(pts,fill=cc)
    def ell(s,box,g,n='F',rim=0,col=None):
        c=col+(255,) if col else g3(g); s.d.ellipse(box,fill=c)
        if s.n is not None: s.nd.ellipse(box,fill=ncol(n)+(255,)); s.md.ellipse(box,fill=(rim,0,0,255))
    def line(s,pts,g,w=1,n='F'):
        s.d.line(pts,fill=g3(g),width=w)
        if s.n is not None: s.nd.line(pts,fill=ncol(n)+(255,),width=w); s.md.line(pts,fill=(0,0,0,255),width=w)

# ---------- props (facets: lit top/left, dark right/bottom) ----------
def crate(L,x,y,w,h,g=120):
    L.f([(x,y),(x+w,y+h)],g); L.f([(x,y),(x+w,y+2)],g+22,'U',220); L.f([(x+w-2,y+2),(x+w,y+h)],g-26,'R')
    L.f([(x,y+h-2),(x+w-2,y+h)],g-18,'D')
    for xx in range(x+w//3,x+w-3,max(4,w//3)): L.f([(xx,y+3),(xx,y+h-3)],g-14)
    L.f([(x+2,y+3),(x+w-4,y+4)],g-10); L.f([(x+2,y+h-5),(x+w-4,y+h-4)],g-10)
def barrel(L,x,y,w,h,g=112):
    a=w//4; L.f([(x,y+2),(x+a,y+h)],g+12,'L',120); L.f([(x+a,y+2),(x+w-a-1,y+h)],g); L.f([(x+w-a-1,y+2),(x+w,y+h)],g-24,'R')
    L.f([(x+1,y),(x+w-1,y+2)],g+24,'U',230)
    for yy in (y+h//4,y+h-h//4): L.f([(x,yy),(x+w,yy+1)],g-30,'D')
    L.f([(x-1,y+h//3),(x-1,y+h-h//3)],g+2,'L'); L.f([(x+w+1,y+h//3),(x+w+1,y+h-h//3)],g-30,'R')
def sack(L,x,y,w,h,g=118):
    L.f([(x+2,y+h),(x,y+h//2),(x+3,y+2),(x+w-4,y),(x+w,y+h//2),(x+w-1,y+h)],g)
    L.f([(x,y+h//2),(x+3,y+2),(x+w//2,y),(x+w//3,y+h//2)],g+16,'UL',200)
    L.f([(x+w-5,y+h//3),(x+w,y+h//2),(x+w-1,y+h),(x+w-6,y+h)],g-22,'R')
    L.f([(x+w//2-1,y-2),(x+w//2+2,y)],g-10,'U')
def log_end(L,cx,cy,r,g=116):
    L.ell([cx-r,cy-r,cx+r,cy+r],g-20,'D'); L.ell([cx-r,cy-r,cx+r-1,cy+r-1],g,'F'); 
    if r>=4: L.ell([cx-r+2,cy-r+2,cx+r-3,cy+r-3],g+12,'UL',160)
    if r>=5: L.ell([cx-r+4,cy-r+4,cx+r-4,cy+r-4],g)
    L.ell([cx-1,cy-1,cx+1,cy+1],g-26)
def log_side(L,x,y,w,h,g=108):
    L.f([(x,y),(x+w,y+h)],g); L.f([(x,y),(x+w,y+max(1,h//4))],g+20,'U',210); L.f([(x,y+h-max(1,h//3)),(x+w,y+h)],g-24,'D')
    for xx in range(x+9,x+w-4,17): L.f([(xx,y+h//3),(xx+4,y+h//3)],g-14)
    log_end(L,x+w,y+h//2,h//2+1,g+6)
def gear(L,cx,cy,r,teeth,g=110,spokes=0):
    for k in range(teeth):
        a=k*2*math.pi/teeth; ca,sa=math.cos(a),math.sin(a); t=max(2,r//5)
        L.f([(cx+ca*(r-1)-sa*t*.6,cy+sa*(r-1)+ca*t*.6),(cx+ca*(r+t)-sa*t*.45,cy+sa*(r+t)+ca*t*.45),(cx+ca*(r+t)+sa*t*.45,cy+sa*(r+t)-ca*t*.45),(cx+ca*(r-1)+sa*t*.6,cy+sa*(r-1)-ca*t*.6)],g-6,'U' if sa<-.3 else 'D' if sa>.3 else 'F',200 if sa<-.3 else 0)
    L.ell([cx-r,cy-r,cx+r,cy+r],g-22,'DR'); L.ell([cx-r,cy-r,cx+r-2,cy+r-2],g,'F'); L.ell([cx-r+1,cy-r+1,cx+r-4,cy+r-5],g+14,'UL',170); L.ell([cx-r+3,cy-r+3,cx+r-3,cy+r-3],g)
    ir=int(r*.62)
    if spokes:
        L.ell([cx-ir,cy-ir,cx+ir,cy+ir],g-44,'F')
        for k in range(spokes):
            a=k*math.pi*2/spokes; L.line([(cx,cy),(cx+math.cos(a)*r*.9,cy+math.sin(a)*r*.9)],g-4,max(2,r//7))
    h=max(2,r//4); L.ell([cx-h,cy-h,cx+h,cy+h],g+10,'UL',160); L.ell([cx-h+2,cy-h+2,cx+h-1,cy+h-1],g-36)
def lantern(L,x,y,chain=0):
    if chain: 
        for yy in range(y-chain,y,3): L.f([(x+2,yy),(x+3,yy+1)],70)
    L.f([(x,y),(x+5,y+1)],70,'U',200); L.f([(x+1,y+2),(x+4,y+7)],250,'F',255,col=(255,236,190)); L.f([(x,y+8),(x+5,y+9)],60,'D')
    L.f([(x,y+2),(x,y+7)],60); L.f([(x+5,y+2),(x+5,y+7)],50)
    return (x+2.5,y+5)
def rifles(L,x,y,n=3):
    L.f([(x-2,y+10),(x+n*6+2,y+12)],92,'U',180); L.f([(x-2,y+12),(x-1,GY)],80); L.f([(x+n*6+1,y+12),(x+n*6+2,GY)],64,'R')
    for i in range(n):
        xx=x+i*6; L.line([(xx+3,GY-1),(xx,y+16)],96,2); L.line([(xx,y+16),(xx-2,y-6)],128,1,'L')
        L.f([(xx+1,GY-8),(xx+4,GY-1)],84,'R')
def banner(L,x,y,w,h):
    L.f([(x-1,y-2),(x+w+1,y-1)],70,'U',160)
    L.f([(x,y),(x+w,y),(x+w,y+h-5),(x+w*3//4,y+h),(x+w//2,y+h-6),(x+w//4,y+h),(x,y+h-4)],0,'F',0,col=(130,52,52))
    L.f([(x+w-3,y),(x+w,y),(x+w,y+h-5),(x+w-3,y+h-3)],0,'R',0,col=(94,36,36))
    L.ell([x+w//2-4,y+5,x+w//2+4,y+13],0,'F',0,col=(206,188,168)); L.ell([x+w//2-2,y+7,x+w//2+2,y+11],0,'F',0,col=(130,52,52))
def chain(L,x,y0,y1,g=24,hook=True):
    for y in range(y0,y1,4): L.f([(x,y),(x+2,y+2)],g)
    if hook: L.f([(x-4,y1),(x+6,y1),(x+6,y1+4),(x+1,y1+9),(x-3,y1+6),(x,y1+5),(x+2,y1+3),(x-4,y1+3)],g)
def ground(g=52):
    L=Lay(); L.f([(0,GY),(W,H)],g); L.f([(0,GY),(W,GY)],g+16); return L
def steps(im,top,bot,band=9):
    px=im.load()
    for y in range(H):
        k=top+(bot-top)*((y//band)*band)/H
        for x in range(W):
            r,g,b,a=px[x,y]
            if a: px[x,y]=(int(r*k),int(g*k),int(b*k),a)

# ================= 1. 제재소 야적장 (sawmill yard) =================
def sawmill():
    rng=random.Random(11)
    bg=Lay(); 
    for x in range(0,W,8): bg.f([(x,0),(x+7,H)],rng.choice([100,106,112,96,104])); bg.f([(x+7,0),(x+7,H)],78)
    bg.f([(0,28),(W,32)],80); bg.f([(0,28),(W,28)],96); bg.f([(0,70),(W,73)],84)
    for x in range(20,W,64): bg.f([(x,0),(x+5,H)],74); bg.f([(x,0),(x,H)],90)
    bg.f([(250,36),(330,GY)],34); bg.f([(246,32),(334,36)],70); bg.f([(246,36),(250,GY)],66); bg.f([(330,36),(334,GY)],56)   # big doorway
    for i in range(4): bg.line([(254+i*18,40),(262+i*18,GY)],44,2)
    bg.f([(92,40),(124,62)],150); bg.f([(107,40),(108,62)],70); bg.f([(92,50),(124,51)],70); bg.f([(90,38),(126,40)],72)       # window
    gear(bg,446,48,20,22,128); bg.f([(442,44),(450,52)],60)                                                                       # saw blade on the wall
    for (x,y) in [(170,44),(182,50),(520,42)]: bg.f([(x,y),(x+7,y+10)],132); bg.f([(x+1,y+3),(x+5,y+3)],96)                      # notices
    steps(bg.a,.62,1.0)
    back=Lay()
    for (cx,cy,r) in [(24,88,9),(42,88,9),(60,88,9),(33,73,9),(51,73,9),(42,58,9)]: back.ell([cx-r,cy-r,cx+r,cy+r],52); back.ell([cx-r+2,cy-r+2,cx+r-2,cy+r-2],62); back.ell([cx-1,cy-1,cx+1,cy+1],44)
    for i in range(5): back.f([(486,GY-8-i*7),(574,GY-2-i*7)],50 if i%2 else 58); back.f([(486,GY-8-i*7),(574,GY-8-i*7)],68)
    back.f([(350,70),(396,74)],56); back.f([(354,74),(357,GY)],50); back.f([(389,74),(392,GY)],50); back.line([(352,58),(394,70)],60,2)
    mid=Lay(True)
    log_side(mid,62,86,70,10); log_side(mid,70,76,58,10,112); log_side(mid,82,67,40,9,104)
    mid.f([(160,54),(162,GY)],84,'L',120); mid.f([(163,54),(164,GY)],60,'R'); mid.f([(160,54),(176,56)],90,'U',200); l1=lantern(mid,172,58)
    crate(mid,404,76,24,20); crate(mid,430,82,18,14,110); crate(mid,409,60,18,16,128); barrel(mid,452,76,14,20); sack(mid,470,84,18,12)
    rifles(mid,500,58)
    banner(mid,208,8,22,34)
    mid.f([(372,0),(373,34)],60); l2=lantern(mid,370,34)
    fg=Lay(); fg.f([(6,0),(18,H)],24); fg.f([(18,22),(60,0),(66,0),(18,30)],24); fg.f([(0,100),(60,H)],24)
    chain(fg,548,0,34); fg.f([(500,102),(W,H)],24)
    for x in (70,88,470,486): fg.f([(x,H),(x+3,H),(x+9,H-13),(x+7,H-14)],24)
    return dict(name="1_Sawmill",ko="1. 제재소 야적장",bg=bg,back=back,mid=mid,gr=ground(50),fg=fg,
        amb=(.26,.30,.42),lights=[(l1[0],l1[1],26,(1,.72,.40),150,1.5),(l2[0],l2[1],26,(1,.72,.40),160,1.5),(108,50,30,(.55,.7,1),90,.6)])

# ================= 2. 밀수 부두 창고 (smugglers' wharf) =================
def wharf():
    rng=random.Random(22)
    bg=Lay(); bg.f([(0,0),(W,H)],98)
    for y in range(0,H,6):
        bg.f([(0,y),(W,y)],80)
        for x in range((y//6%2)*7,W,14): bg.f([(x,y),(x,y+5)],80)
    for _ in range(90): x=rng.randrange(0,W-14,14); y=rng.randrange(0,H-6,6); bg.f([(x+1,y+1),(x+13,y+5)],rng.choice([90,106,112]))
    for (x0,x1) in [(52,128),(248,332),(452,528)]:
        cx=(x0+x1)//2; r=(x1-x0)//2
        bg.ell([x0-4,18-4,x1+4,18+2*r+4],70); bg.f([(x0-4,18+r),(x1+4,84)],70)
        bg.ell([x0,18,x1,18+2*r],150); bg.f([(x0,18+r),(x1,80)],150); bg.f([(x0,62),(x1,80)],118); bg.f([(x0,62),(x1,62)],170)
        for xx in range(x0+6,x1,9): bg.f([(xx,70+(xx%3)),(xx+4,70+(xx%3))],140)
        bg.f([(x0-4,80),(x1+4,84)],64)
    bg.ell([278,26,298,46],215)                                                                                                   # moon
    bg.f([(86,30),(87,62)],58); bg.f([(74,56),(104,62)],58); bg.f([(78,36),(86,54),(78,54)],66); bg.f([(88,34),(98,54),(88,54)],66)   # ship
    bg.f([(476,40),(477,62)],58); bg.f([(468,58),(490,62)],58)
    steps(bg.a,.60,1.0)
    back=Lay()
    for (x,y,w,h) in [(0,62,30,34),(26,74,22,22),(150,70,26,26),(172,80,18,16),(356,66,28,30),(380,78,20,18),(540,58,36,38)]:
        back.f([(x,y),(x+w,y+h)],54); back.f([(x,y),(x+w,y+1)],68); back.f([(x+w-2,y),(x+w,y+h)],44); back.f([(x+3,y+h//2),(x+w-4,y+h//2)],46)
    for i in range(9): back.line([(196+i*5,0),(190+i*7,44)],50,1)
    for j in range(5): back.line([(194-j,8+j*8),(246+j*3,8+j*8)],50,1)
    back.line([(410,0),(410,30)],50,2); chain(back,409,30,44,50)
    mid=Lay(True)
    barrel(mid,60,74,15,22); barrel(mid,78,78,14,18,104); barrel(mid,68,56,14,18,120); sack(mid,96,84,20,12); sack(mid,112,86,16,10,110)
    crate(mid,410,72,26,24); crate(mid,438,80,20,16,110); crate(mid,414,56,20,16,128); crate(mid,462,84,16,12,104)
    l1=lantern(mid,442,70)
    mid.f([(486,58),(489,GY)],100,'L',140); mid.f([(478,62),(497,65)],96,'U',200); mid.ell([482,50,493,60],104,'UL',180); mid.ell([485,53,490,58],0,col=(0,0,0)) ; mid.m.paste((0,0,0,0),(485,53,491,59)); mid.a.paste((0,0,0,0),(485,53,491,59)); mid.n.paste((0,0,0,0),(485,53,491,59))
    mid.f([(476,88),(488,96),(480,GY),(472,92)],92,'DL'); mid.f([(499,88),(487,96),(495,GY),(503,92)],78,'DR')                   # anchor flukes
    banner(mid,170,6,22,34)
    mid.f([(140,0),(141,40)],60); l2=lantern(mid,138,40)
    fg=Lay()
    for x in (14,40,530,556): fg.f([(x,84),(x+12,H)],24); fg.f([(x-2,80),(x+14,84)],24)
    for i in range(27): fg.f([(26+i,90+int(6*math.sin(math.pi*i/26))),(27+i,92+int(6*math.sin(math.pi*i/26)))],24)
    for i in range(27): fg.f([(542+i,90+int(6*math.sin(math.pi*i/26))),(543+i,92+int(6*math.sin(math.pi*i/26)))],24)
    chain(fg,300,0,16); chain(fg,112,0,26)
    fg.f([(0,104),(W,H)],24)
    return dict(name="2_Wharf",ko="2. 밀수 부두 창고",bg=bg,back=back,mid=mid,gr=ground(48),fg=fg,
        amb=(.20,.28,.38),lights=[(l1[0],l1[1],24,(1,.74,.42),150,1.5),(l2[0],l2[1],26,(1,.74,.42),140,1.4),(288,40,40,(.5,.75,1),170,.8)])

# ================= 3. 톱니 주물 공방 (gearworks foundry) =================
def foundry():
    rng=random.Random(33)
    bg=Lay()
    for x in range(0,W,48):
        for y in range(0,H,36):
            bg.f([(x,y),(x+47,y+35)],rng.choice([80,86,92,84])); bg.f([(x+47,y),(x+47,y+35)],62); bg.f([(x,y+35),(x+47,y+35)],62)
            for (rx,ry) in ((x+3,y+3),(x+43,y+3),(x+3,y+31),(x+43,y+31)): bg.f([(rx,ry),(rx+1,ry+1)],112)
    gear(bg,118,44,34,16,70,spokes=6); gear(bg,186,70,16,10,76,spokes=4); gear(bg,300,30,24,12,68,spokes=5); gear(bg,342,58,12,8,78)
    bg.f([(0,8),(W,14)],58); bg.f([(0,8),(W,9)],84)
    for x in range(40,W,90): bg.f([(x,6),(x+4,16)],70)
    bg.f([(230,14),(236,GY)],56); bg.f([(230,14),(231,GY)],80); bg.f([(520,14),(526,60)],56); bg.f([(506,60),(540,64)],60)
    steps(bg.a,.58,1.0)
    back=Lay()
    back.f([(0,70),(44,GY)],50); back.f([(0,70),(44,71)],66); back.f([(8,52),(30,70)],46); back.f([(14,40),(22,52)],50)
    for i in range(4): back.f([(250+i*10,GY-10-i*3),(258+i*10,GY)],52); back.f([(250+i*10,GY-10-i*3),(258+i*10,GY-10-i*3)],66)
    back.f([(536,56),(W,GY)],48); back.f([(536,56),(W,57)],64)
    mid=Lay(True)
    # furnace (right): brick body, arched glowing mouth, chimney hood
    mid.f([(420,50),(486,GY)],96); mid.f([(420,50),(486,52)],118,'U',220); mid.f([(482,52),(486,GY)],70,'R')
    for y in range(56,GY,6): mid.f([(421,y),(481,y)],80)
    mid.f([(428,30),(478,50)],84); mid.f([(428,30),(478,31)],104,'U',200); mid.f([(438,0),(468,30)],74); mid.f([(464,0),(468,30)],58,'R')
    mid.ell([436,62,470,96],60,'F'); mid.f([(436,79),(470,GY)],60)
    mid.ell([440,66,466,92],0,'F',255,col=(255,170,80)); mid.f([(440,79),(466,GY)],0,'F',255,col=(255,170,80))
    mid.ell([446,74,460,88],0,'F',255,col=(255,226,160)); mid.f([(446,84),(460,GY)],0,'F',255,col=(255,226,160))
    for x in (444,450,456,462): mid.f([(x,70),(x,GY)],50)
    fl=(453,82)
    # anvil on a stump, quench barrel, gear pile, ammo crates + rifle rack (left)
    mid.f([(120,84),(138,GY)],100); mid.f([(120,84),(138,85)],120,'U',200); mid.f([(135,85),(138,GY)],78,'R')
    mid.f([(110,72),(150,76)],124,'U',240); mid.f([(110,72),(118,78),(124,78),(124,84),(136,84),(136,78),(150,76),(150,72)],104); mid.f([(140,76),(150,76),(150,72),(146,72)],86,'R')
    barrel(mid,158,78,14,18,100); gear(mid,84,88,8,8,116); gear(mid,70,91,5,6,106); gear(mid,96,92,4,6,100)
    crate(mid,500,80,22,16,108); crate(mid,504,66,16,14,122); rifles(mid,530,60)
    banner(mid,196,16,22,34)
    mid.f([(60,14),(61,36)],60); l2=lantern(mid,58,36)
    fg=Lay(); chain(fg,24,0,30); chain(fg,360,0,20); chain(fg,552,0,40,hook=False)
    fg.f([(0,0),(10,60)],24); fg.f([(0,52),(34,62)],24); fg.f([(28,56),(40,H)],24); fg.ell([18,70,50,102],24); fg.ell([24,76,44,96],0,col=(0,0,0)); fg.a.paste((0,0,0,0),(25,77,44,96)); fg.f([(18,84),(50,88)],24); fg.f([(32,70),(36,102)],24)
    fg.f([(540,100),(W,H)],24); fg.f([(0,104),(W,H)],24)
    return dict(name="3_Foundry",ko="3. 톱니 주물 공방",bg=bg,back=back,mid=mid,gr=ground(46),fg=fg,
        amb=(.26,.22,.24),lights=[(fl[0],fl[1],22,(1,.48,.16),230,2.2),(l2[0],l2[1],24,(1,.72,.40),120,1.3)])

# ---------- lighting simulation (what Unity's 2D lights + normal map do) ----------
def lit(sc):
    out=Image.new("RGB",(W,H)); po=out.load()
    comp=Image.new("RGBA",(W,H),(0,0,0,255)); nrm=Image.new("RGBA",(W,H),ncol('F')+(255,)); glow=Image.new("L",(W,H),0)
    for key in ("bg","back","mid","gr"):
        L=sc[key]; comp.alpha_composite(L.a)
        if L.n is not None: nrm.alpha_composite(L.n)
        else: nrm.paste(ncol('F')+(255,),(0,0),L.a.split()[3])
    pc=comp.load(); pn=nrm.load(); amb=sc['amb']
    for y in range(H):
        for x in range(W):
            r,g,b,_=pc[x,y]; n=[pn[x,y][i]/127.5-1 for i in range(3)]
            if max(r,g,b)>=250 or (r>200 and b<180 and r-b>60): po[x,y]=(r,g,b); continue   # emissive (flame, furnace)
            lr,lg,lb=amb
            for (lx,ly,lz,c,rad,it) in sc['lights']:
                dx,dy=lx-x,-(ly-y); d=math.hypot(dx,dy)
                if d>=rad: continue
                ln=math.sqrt(dx*dx+dy*dy+lz*lz); nd=max(0,(n[0]*dx+n[1]*dy+n[2]*lz)/ln)
                k=it*nd*(1-d/rad)**2
                lr+=c[0]*k; lg+=c[1]*k; lb+=c[2]*k
            po[x,y]=(min(255,int(r*lr*1.5)),min(255,int(g*lg*1.5)),min(255,int(b*lb*1.5)))
    return out
def light_at(sc,x,y):
    v=list(sc['amb'])
    for (lx,ly,lz,c,rad,it) in sc['lights']:
        d=math.hypot(lx-x,ly-y)
        if d<rad:
            k=it*.8*(1-d/rad)**2
            for i in range(3): v[i]+=c[i]*k
    return [max(.5,min(1.08,a*1.5)) for a in v]

if __name__=="__main__":
    out=sys.argv[1]
    for mk in (sawmill,wharf,foundry):
        sc=mk(); n=sc['name']
        for key,suf in (("bg","BG"),("back","Back"),("mid","Mid"),("gr","Ground"),("fg","FG")): sc[key].a.save(f"{out}/{n}_{suf}.png")
        sc['mid'].n.save(f"{out}/{n}_Mid_Normal.png")
        m=Image.new("RGBA",(W,H),(0,0,0,0)); m.paste(sc['mid'].m,(0,0),sc['mid'].a.split()[3]); m.save(f"{out}/{n}_Mid_Mask.png")
        flat=Image.new("RGBA",(W,H),(0,0,0,255))
        for key in ("bg","back","mid","gr","fg"): flat.alpha_composite(sc[key].a)
        flat.save(f"{out}/{n}_flat.png"); lit(sc).save(f"{out}/{n}_lit_nofg.png")
