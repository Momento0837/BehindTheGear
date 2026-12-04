"""Gang outpost OUTDOOR candidates (same layer structure as bg3: BG sky+far / Back / Mid+Normal+Mask / Ground / FG)."""
from PIL import Image
import math, random, sys
import bg3
from bg3 import Lay, W, H, GY, ncol, crate, barrel, sack, log_side, log_end, lantern, rifles, banner, chain, ground, gear

def chew(im, rng, p=.3):
    px=im.load(); edge=[]
    for y in range(1,H-1):
        for x in range(1,W-1):
            if px[x,y][3] and any(px[x+dx,y+dy][3]==0 for dx,dy in((1,0),(-1,0),(0,-1))): edge.append((x,y))
    for x,y in edge:
        if rng.random()<p: px[x,y]=(0,0,0,0)
def sky(L, top, bot, band=12):
    for y in range(0,H,band):
        g=top+(bot-top)*y/H; L.f([(0,y),(W,y+band)],g)
def ridge(L, rng, base, amp, g, step=6, rough=True):
    pts=[(0,H)]; y=base
    for x in range(0,W+step,step): y=max(base-amp,min(base+amp,y+rng.randint(-3,3))); pts.append((x,y))
    pts.append((W,H)); L.f(pts,g)
def treeline(L, rng, base, g):
    for x in range(-6,W,11):
        h=rng.randint(12,26); w=rng.randint(7,11)
        L.f([(x,base),(x+w//2,base-h),(x+w,base)],g); L.f([(x+1,base-h//3),(x+w//2,base-h-4),(x+w-1,base-h//3)],g)
    L.f([(0,base),(W,H)],g)
def flame(L,x,y,w,h):
    L.f([(x,y+h),(x+1,y+h//2),(x+w//3,y+h//3),(x+w//2,y),(x+w*2//3,y+h//3),(x+w-1,y+h//2),(x+w,y+h)],0,'F',255,col=(255,170,80))
    L.f([(x+w//3,y+h),(x+w//2,y+h//2),(x+w*2//3,y+h)],0,'F',255,col=(255,226,160))
def campfire(L,x):
    log_side(L,x-9,GY-4,16,4,96); L.line([(x-8,GY-1),(x+6,GY-9)],90,2); L.line([(x+8,GY-1),(x-6,GY-9)],80,2)
    flame(L,x-5,GY-17,10,13); return (x,GY-10)
def brazier(L,x):
    L.line([(x-5,GY),(x,GY-14)],84,1); L.line([(x+5,GY),(x,GY-14)],70,1); L.f([(x-6,GY-18),(x+6,GY-14)],92); L.f([(x-6,GY-18),(x+6,GY-17)],116,'U',220); L.f([(x+4,GY-17),(x+6,GY-14)],66,'R')
    flame(L,x-5,GY-29,10,11); return (x,GY-22)
def tent(L,x,w,h,g=118):
    a=x+w//2
    L.f([(x,GY),(a,GY-h),(x+w,GY)],g); L.f([(x,GY),(a,GY-h),(a-2,GY)],g+16,'UL',190); L.f([(a+w//5,GY),(a,GY-h),(x+w,GY)],g-26,'R')
    L.f([(a-4,GY),(a,GY-h*2//3),(a+4,GY)],40); L.f([(a-1,GY-h-4),(a,GY-h)],80)
def palisade(L,x0,x1,top,rng,g=54):
    x=x0
    while x<x1:
        w=rng.choice([6,7,8]); t=top+rng.randint(-3,3); gg=g+rng.choice([-6,0,6])
        L.f([(x,t+5),(x+w//2,t),(x+w-1,t+5),(x+w-1,GY),(x,GY)],gg); L.f([(x+w-1,t+5),(x+w-1,GY)],g-14); x+=w
    L.f([(x0,top+16),(x1,top+18)],g-12); L.f([(x0,GY-14),(x1,GY-12)],g-12)
def stonewall(L,x0,x1,top,rng,g=62,gaps=()):
    L.f([(x0,top),(x1,GY)],g)
    for x in range(x0,x1,12): L.f([(x,top-5),(x+6,top)],g)
    for y in range(top+6,GY,7):
        L.f([(x0,y),(x1,y)],g-12)
        for x in range(x0+((y//7)%2)*8,x1,16): L.f([(x,y),(x,y+6)],g-12)
    for _ in range(40): x=rng.randrange(x0,x1-14,4); y=top+1+7*rng.randrange(0,max(1,(GY-top)//7)); L.f([(x,y),(x+10,y+5)],g+rng.choice([-6,6,10]))
    for (a,b,depth) in gaps:
        pts=[(a,top-8)]; 
        for i,x in enumerate(range(a,b+1,6)): pts.append((x,top+depth*math.sin(math.pi*(x-a)/(b-a))+rng.randint(-2,2)))
        pts.append((b,top-8)); L.d.polygon(pts,fill=(0,0,0,0))
def foliage(L,rng,cx,cy,r,g,n=10):
    for _ in range(n):
        a=rng.uniform(0,6.28); rr=rng.uniform(.4,.8)*r
        L.ell([cx+math.cos(a)*r*.6-rr,cy+math.sin(a)*r*.4-rr*.7,cx+math.cos(a)*r*.6+rr,cy+math.sin(a)*r*.4+rr*.7],g)
def blade(L,x,h,lean,g=24,w=3):
    l=[];r=[]
    for i in range(h+1):
        t=i/h; bx=x+lean*t*t; th=max(.5,w*(1-t)); l.append((bx-th/2,H-i)); r.append((bx+th/2,H-i))
    L.f(l+r[::-1],g)

# ============ O1. 숲 속 목책 야영지 (stockade camp, night) ============
def camp():
    rng=random.Random(41)
    bg=Lay(); sky(bg,96,170); bg.ell([430,14,448,32],228)
    for _ in range(26): x,y=rng.randrange(W),rng.randrange(50); bg.f([(x,y),(x,y)],220)
    far=Lay(); treeline(far,rng,74,118); chew(far.a,rng,.25); bg.a.alpha_composite(far.a)
    back=Lay(); palisade(back,0,196,46,rng); palisade(back,372,W,44,rng)
    back.f([(196,40),(202,GY)],46); back.f([(366,38),(372,GY)],46); back.f([(190,34),(378,40)],50); back.f([(190,34),(378,35)],66)      # gate frame
    for x in (60,96): back.f([(x,14),(x+3,GY)],48)
    back.f([(52,26),(108,30)],56); back.f([(52,26),(108,27)],70); back.f([(56,10),(80,-2),(104,10)],50); back.f([(58,16),(60,26)],48); back.f([(100,16),(102,26)],48); back.f([(56,18),(104,19)],48)
    back.f([(430,GY),(462,GY-30),(494,GY)],50); back.f([(470,GY),(462,GY-30),(494,GY)],42)
    mid=Lay(True)
    crate(mid,56,80,20,16,112); barrel(mid,80,76,14,20); sack(mid,98,84,18,12)
    f1=campfire(mid,168); log_side(mid,186,GY-6,22,6,104)
    banner(mid,222,34,20,30); mid.f([(220,30),(221,GY)],80,'L',120); mid.f([(222,30),(222,GY)],56,'R')
    tent(mid,398,64,38); rifles(mid,476,60); crate(mid,506,82,18,14,108)
    mid.f([(388,58),(389,GY)],76,'L',100); mid.f([(388,58),(396,59)],84,'U',180); l2=lantern(mid,392,60)
    fg=Lay(); fg.f([(0,0),(14,H)],24); fg.f([(14,40),(34,28),(36,31),(14,48)],24)
    t=Lay(); foliage(t,rng,20,4,34,24,16); foliage(t,rng,560,2,26,24,10); foliage(t,rng,30,108,18,24); foliage(t,rng,540,110,22,24); chew(t.a,rng,.3); fg.a.alpha_composite(t.a)
    for (x,h,l) in [(64,22,9),(74,14,-5),(300,18,8),(470,22,-9),(482,14,5)]: blade(fg,x,h,l)
    return dict(name="O1_Camp",ko="1. 숲 속 목책 야영지 (밤)",bg=bg,back=back,mid=mid,gr=ground(48),fg=fg,
        amb=(.24,.28,.40),sky=((.10,.14,.28),(.34,.44,.62)),lights=[(f1[0],f1[1],20,(1,.58,.22),210,2.2),(l2[0],l2[1],24,(1,.72,.40),120,1.3)])

# ============ O2. 무너진 성벽 관문 (ruined gate checkpoint, dusk) ============
def gate():
    rng=random.Random(52)
    bg=Lay(); sky(bg,110,190)
    far=Lay(); ridge(far,rng,70,10,128); far.f([(96,30),(112,30),(112,80),(96,80)],120); far.f([(94,30),(98,24),(102,30),(106,24),(110,30),(114,30),(114,34),(94,34)],120)
    far.f([(470,44),(482,44),(482,80),(470,80)],120); bg.a.alpha_composite(far.a)
    for (x,y,w) in [(180,22,60),(330,34,80),(40,14,40)]: bg.f([(x,y),(x+w,y+2)],200); bg.f([(x+8,y-2),(x+w-12,y)],200)
    back=Lay(); stonewall(back,0,W,42,rng,gaps=[(120,186,22),(420,500,30)])
    back.f([(236,24),(344,GY)],58); 
    for x in range(236,344,12): back.f([(x,18),(x+6,24)],58)
    back.f([(236,24),(344,25)],74); back.ell([258,46,322,110],30); back.f([(258,78),(322,GY)],30)
    for x in range(264,322,8): back.f([(x,50),(x,GY)],44)
    for y in (60,74,88): back.f([(260,y),(320,y)],44)
    mid=Lay(True)
    b1=brazier(mid,216); b2=brazier(mid,364)
    mid.f([(56,78),(120,82)],104); mid.f([(56,78),(120,79)],122,'U',200); mid.f([(56,82),(120,83)],80,'D'); gear(mid,70,88,7,0,96,spokes=6); gear(mid,108,88,7,0,96,spokes=6); mid.line([(120,80),(138,74)],90,2)
    crate(mid,62,64,18,14,116); crate(mid,82,66,16,12,106); barrel(mid,102,62,12,16,110)
    for i in range(4):
        x=436+i*16; mid.line([(x,GY),(x+14,GY-22)],104,2,'UL'); mid.line([(x+14,GY),(x,GY-22)],84,2,'R')
    mid.f([(430,GY-9),(504,GY-7)],96,'U',180)
    rifles(mid,522,60); sack(mid,150,84,18,12); sack(mid,166,86,14,10,108)
    banner(mid,280,26,20,28)
    fg=Lay(); fg.f([(0,96),(30,96),(34,102),(52,102),(56,H),(0,H)],24); fg.f([(8,88),(24,88),(26,96),(6,96)],24)
    fg.f([(520,H),(524,100),(548,98),(552,92),(W,92),(W,H)],24)
    fg.line([(W,0),(520,26)],24,4); fg.line([(540,18),(524,40)],24,2); fg.line([(556,12),(548,34)],24,2); fg.line([(530,22),(506,22)],24,2)
    for (x,h,l) in [(70,18,8),(80,12,-4),(300,14,6),(500,18,-7)]: blade(fg,x,h,l)
    return dict(name="O2_Gate",ko="2. 무너진 성벽 관문 (해 질 녘)",bg=bg,back=back,mid=mid,gr=ground(50),fg=fg,
        amb=(.30,.26,.36),sky=((.16,.14,.30),(.62,.40,.44)),lights=[(b1[0],b1[1],22,(1,.6,.24),170,2.0),(b2[0],b2[1],22,(1,.6,.24),170,2.0)])

# ============ O3. 강변 제재소 (riverside sawmill, sunset) ============
def riverside():
    rng=random.Random(63)
    bg=Lay(); sky(bg,120,215); bg.ell([282,52,310,80],245)
    far=Lay(); ridge(far,rng,76,6,120); treeline(far,rng,84,104); chew(far.a,rng,.25); bg.a.alpha_composite(far.a)
    bg.f([(0,86),(W,GY)],170); 
    for _ in range(40): x=rng.randrange(W-8); y=rng.randrange(87,GY); bg.f([(x,y),(x+rng.randint(3,9),y)],rng.choice([140,200]))
    back=Lay()
    back.f([(420,GY),(420,40),(414,40),(470,16),(530,38),(524,39),(524,GY)],54); back.f([(506,24),(514,24),(514,34),(506,30)],54)       # mill
    back.f([(524,56),(W,GY)],50); back.f([(524,56),(W,48),(W,56)],50)
    back.f([(440,56),(456,74)],96); back.f([(447,56),(448,74)],54); back.f([(476,60),(500,GY)],34)
    cx,cy,r=388,64,27
    for rr,wd in ((r,3),(r-9,2)): back.d.ellipse([cx-rr,cy-rr,cx+rr,cy+rr],outline=(58,58,58,255),width=wd)
    for k in range(8):
        a=k*math.pi/4+.2; 
        if k!=5: back.line([(cx,cy),(cx+math.cos(a)*r,cy+math.sin(a)*r)],58,2)
        b=a+math.pi/8; back.f([(cx+math.cos(b)*(r+2)-2,cy+math.sin(b)*(r+2)-2),(cx+math.cos(b)*(r+2)+2,cy+math.sin(b)*(r+2)+2)],58)
    back.ell([cx-4,cy-4,cx+4,cy+4],58); back.f([(300,34),(372,38),(372,41),(300,37)],56)
    for x in (312,340,364): back.f([(x,37),(x+2,GY)],52)
    for i in range(4): back.f([(8,GY-7-i*7),(84,GY-1-i*7)],50 if i%2 else 58); back.f([(8,GY-7-i*7),(84,GY-7-i*7)],70)
    mid=Lay(True)
    log_side(mid,96,86,66,10); log_side(mid,104,76,54,10,112); log_side(mid,116,67,36,9,104)
    mid.f([(190,GY-12),(230,GY-10)],100,'U',200); mid.line([(194,GY),(200,GY-11)],90,2); mid.line([(226,GY),(220,GY-11)],74,2); gear(mid,210,GY-14,7,14,128)
    banner(mid,250,30,20,30); mid.f([(248,26),(249,GY)],80,'L',120); mid.f([(250,26),(250,GY)],56,'R')
    crate(mid,442,78,22,18); crate(mid,466,84,16,12,108); barrel(mid,486,76,14,20); rifles(mid,512,60); sack(mid,426,86,14,10,110)
    mid.f([(538,54),(539,GY)],76,'L',100); mid.f([(538,54),(546,55)],84,'U',180); l1=lantern(mid,542,56)
    fg=Lay(); t=Lay(); foliage(t,rng,10,0,30,24,14); foliage(t,rng,60,-6,22,24,8); foliage(t,rng,548,110,24,24); chew(t.a,rng,.3); fg.a.alpha_composite(t.a)
    fg.f([(6,H),(9,70),(14,69),(13,H)],24); fg.f([(26,H),(29,78),(33,79),(31,H)],24); fg.f([(0,84),(42,80),(42,83),(0,87)],24)
    for (x,h,l) in [(70,26,10),(82,16,-5),(96,20,7),(300,16,7),(360,22,-8),(470,20,9),(484,12,-4)]: blade(fg,x,h,l)
    for x in (72,98): fg.f([(x+9,H-30),(x+12,H-22)],24)
    return dict(name="O3_Riverside",ko="3. 강변 제재소 (노을)",bg=bg,back=back,mid=mid,gr=ground(50),fg=fg,
        amb=(.36,.26,.28),sky=((.30,.22,.40),(1.0,.62,.34)),lights=[(296,66,14,(1,.55,.25),330,1.5),(l1[0],l1[1],24,(1,.72,.40),110,1.2)])

def lit(sc):
    out=Image.new("RGB",(W,H)); po=out.load()
    comp=Image.new("RGBA",(W,H),(0,0,0,255)); nrm=Image.new("RGBA",(W,H),ncol('F')+(255,)); cover=Image.new("L",(W,H),0)
    for key in ("bg","back","mid","gr"):
        L=sc[key]; comp.alpha_composite(L.a)
        if L.n is not None: nrm.alpha_composite(L.n)
        else: nrm.paste(ncol('F')+(255,),(0,0),L.a.split()[3])
        if key!="bg": cover.paste(255,(0,0),L.a.split()[3])
    pc=comp.load(); pn=nrm.load(); cv=cover.load(); amb=sc['amb']; st,sb=sc['sky']
    for y in range(H):
        for x in range(W):
            r,g,b,_=pc[x,y]
            if not cv[x,y]:
                if r>=225: po[x,y]=tuple(int(.5*255+.5*min(255,sb[i]*255*1.4)) for i in range(3)); continue
                t=y/GY; po[x,y]=tuple(min(255,int(r*(st[i]+(sb[i]-st[i])*t)*1.15)) for i in range(3)); continue
            if (r>200 and b<180 and r-b>60) or (r>=250 and g>=230): po[x,y]=(r,g,b); continue
            n=[pn[x,y][i]/127.5-1 for i in range(3)]; lr,lg,lb=amb
            for (lx,ly,lz,c,rad,it) in sc['lights']:
                dx,dy=lx-x,-(ly-y); d=math.hypot(dx,dy)
                if d>=rad: continue
                ln=math.sqrt(dx*dx+dy*dy+lz*lz); nd=max(0,(n[0]*dx+n[1]*dy+n[2]*lz)/ln); k=it*nd*(1-d/rad)**2
                lr+=c[0]*k; lg+=c[1]*k; lb+=c[2]*k
            po[x,y]=(min(255,int(r*lr*1.5)),min(255,int(g*lg*1.5)),min(255,int(b*lb*1.5)))
    return out

if __name__=="__main__":
    out=sys.argv[1]
    for mk in (camp,gate,riverside):
        sc=mk(); n=sc['name']
        for key,suf in (("bg","BG"),("back","Back"),("mid","Mid"),("gr","Ground"),("fg","FG")): sc[key].a.save(f"{out}/{n}_{suf}.png")
        sc['mid'].n.save(f"{out}/{n}_Mid_Normal.png")
        m=Image.new("RGBA",(W,H),(0,0,0,0)); m.paste(sc['mid'].m,(0,0),sc['mid'].a.split()[3]); m.save(f"{out}/{n}_Mid_Mask.png")
        flat=Image.new("RGBA",(W,H),(0,0,0,255))
        for key in ("bg","back","mid","gr","fg"): flat.alpha_composite(sc[key].a)
        flat.save(f"{out}/{n}_flat.png"); lit(sc).save(f"{out}/{n}_lit_nofg.png")
