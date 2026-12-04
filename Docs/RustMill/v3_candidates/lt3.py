"""Gang lieutenant candidates v3 — built on the designer's NEW 96px gang frame (row/column duplication keeps the
hand-pixel edges), then gear is painted over with the gang's own palette. No outline, flat 2-3 tones, faceless."""
from PIL import Image, ImageDraw
import os
A=os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","..","Assets","!Animation","Monster","SpriteSheet","GangB_96px_Upscale")+os.sep
P={'hair':(67,41,3),'sh_h':(242,229,213),'sh':(230,213,194),'sh_d':(206,188,168),'sk':(216,190,159),'sk_m':(206,178,145),'sk_d':(189,163,132),
   'red':(130,52,52),'red_d':(94,36,36),'lace':(84,71,57),'tan':(114,97,78),'kn':(223,213,213),'pa':(59,59,59),'pa_d':(43,44,43),
   'bl':(28,28,28),'shoe':(79,55,19),'shoe_d':(57,38,9),'lea':(74,50,24),'lea_d':(52,34,14),'iron':(92,88,84),'iron_d':(58,56,54),
   'wood':(104,80,52),'wood_d':(79,55,19),'bone':(223,213,213),'fur':(114,97,78),'fur_d':(84,71,57),'fur_l':(143,126,104),'sack':(189,163,132),'sack_d':(143,126,104)}
CW,CH=160,140; OX,OY=10,26          # canvas and where frame (col 0 = frame x 28, row 0 = frame y 0) lands

class Fig:
    def __init__(s, dup_rows=(), dup_cols=(), col_rows=(20,58), frame=0, sheet="96px_Idle"):
        src=Image.open(A+sheet+".png").convert("RGBA").crop((frame*96+28,0,frame*96+84,96))
        s.dr=sorted(dup_rows); s.dc=sorted(dup_cols); s.cr=col_rows
        s.im=Image.new("RGBA",(CW,CH),(0,0,0,0)); px=s.im.load(); sp=src.load()
        for y in range(96):
            reps=1+s.dr.count(y)
            for x in range(56):
                p=sp[x,y]
                if not p[3]: continue
                xs=[s.X(x,y)]+([s.X(x,y)+1+i for i in range(s.dc.count(x))] if s.cr[0]<=y<=s.cr[1] else [])
                for r in range(reps):
                    for xx in xs: px[xx, s.Y(y)+r]=p
        s.d=ImageDraw.Draw(s.im)
    def Y(s,y): return OY+y+sum(1 for r in s.dr if r<y)
    def X(s,x,y):
        n=sum(1 for c in s.dc if c<x)
        if not (s.cr[0]<=y<=s.cr[1]): n=len(s.dc)//2
        return OX+x+n
    def pt(s,p): return (s.X(p[0],p[1]), s.Y(p[1]))
    def poly(s,pts,k,ref=None): s.d.polygon([s.pt(p) if ref is None else (s.X(p[0],ref),s.Y(p[1])) for p in pts],fill=P[k]+(255,))
    def rawpoly(s,pts,k): s.d.polygon(pts,fill=P[k]+(255,))
    def line(s,a,b,k,w=1): s.d.line([s.pt(a),s.pt(b)],fill=P[k]+(255,),width=w)
    def px(s,x,y,k): s.im.putpixel(s.pt((x,y)),P[k]+(255,))
    def recolor(s,box,mp):
        """box in source coords; mp {from_key: to_key}"""
        x0,y0=s.pt((box[0],box[1])); x1,y1=s.pt((box[2],box[3])); px=s.im.load()
        inv={P[a]+(255,):P[b]+(255,) for a,b in mp.items()}
        for y in range(y0,min(CH,y1+1+len(s.dr))):
            for x in range(min(x0,x1)-2,max(x0,x1)+3+len(s.dc)):
                if 0<=x<CW and px[x,y] in inv: px[x,y]=inv[px[x,y]]
    def erase(s,pts): s.d.polygon([s.pt(p) for p in pts],fill=(0,0,0,0))

def rifle(f,a,b,bayonet=0,thick=3,raw=False):
    """a = butt end, b = muzzle. Wood stock (wider at the butt) for the first 40%, iron barrel after, brass bolt."""
    (x0,y0),(x1,y1)=(a,b) if raw else (f.pt(a),f.pt(b)); n=max(abs(x1-x0),abs(y1-y0)); horiz=abs(x1-x0)>abs(y1-y0)
    px=f.im.load()
    def put(x,y,k):
        if 0<=x<CW and 0<=y<CH: px[x,y]=P[k]+(255,)
    for i in range(n+1):
        t=i/n; x=round(x0+(x1-x0)*t); y=round(y0+(y1-y0)*t)
        wood=t<.42; th=thick+(3 if t<.12 else 2 if t<.22 else 1 if t<.42 else 0)
        if not wood and t>.5: th=max(2,thick-1)
        for o in range(th):
            k=('wood' if o<th-1 else 'wood_d') if wood else ('iron' if o<th-1 else 'iron_d')
            if horiz: put(x,y+o,k)
            else: put(x+o,y,k)
        if .42<=t<.47:
            if horiz: put(x,y-1,'tan'); put(x,y-2,'tan')
            else: put(x-1,y,'tan'); put(x-2,y,'tan')
    dx=(x1-x0)/n; dy=(y1-y0)/n
    for i in range(1,bayonet+1):
        x=round(x1+dx*i); y=round(y1+dy*i); put(x,y,'kn')
        if i<bayonet-3: put(x+(0 if horiz else 1),y+(1 if horiz else 0),'iron')

# ---------- A. 교수대지기 (The Hangman): tall, long coat, wide hat, red scarf over the face, rifle at the hip ----------
def hangman():
    f=Fig(dup_rows=[48,50,66,68,70,72,74,76,78,80,82,84])
    # coat: recolor shirt -> leather, keep a strip of shirt + lacing at the chest
    f.recolor((6,18,52,58),{'sh':'lea','sh_h':'lea','sh_d':'lea_d'})
    f.poly([(19,30),(27,28),(28,42),(26,52),(20,52)],'sh'); f.poly([(19,30),(22,29),(22,52),(20,52)],'sh_d')
    for y in (34,38,42,46): f.line((23,y),(26,y),'lace')
    f.line((24,32),(24,48),'lace')
    # collar turned up + coat skirt to the shins, open at the front
    f.poly([(22,22),(30,18),(40,20),(44,26),(30,27),(24,28)],'lea'); f.poly([(30,18),(40,20),(44,26),(36,25)],'lea_d')
    f.poly([(12,52),(20,52),(22,70),(18,84),(8,84)],'lea_d')                       # front flap
    f.poly([(26,52),(41,52),(46,66),(48,84),(40,86),(30,84),(27,70)],'lea'); f.poly([(36,52),(41,52),(46,66),(48,84),(42,85),(40,66)],'lea_d')
    f.poly([(40,86),(42,85),(44,88),(40,89)],'lea_d')
    # belt + brass buckle, bandolier
    f.poly([(12,50),(42,50),(42,53),(12,53)],'bl'); f.poly([(22,50),(26,50),(26,53),(22,53)],'tan')
    for i in range(0,16,3): f.px(28+i,30+i,'tan'); f.px(29+i,31+i,'bl'); f.px(28+i,31+i,'bl')
    # red scarf over the lower face, tails behind
    f.recolor((8,21,26,29),{'sk':'red','sk_m':'red','sk_d':'red_d'})
    f.poly([(10,24),(22,22),(24,27),(13,29)],'red'); f.poly([(10,27),(22,25),(24,27),(13,29)],'red_d')
    f.poly([(26,21),(34,23),(38,30),(34,32),(30,26)],'red'); f.poly([(32,26),(38,30),(36,36),(33,31)],'red_d')
    # wide-brimmed hat pulled low
    f.poly([(-2,15),(8,10),(26,9),(40,13),(44,17),(30,16),(10,17)],'bl')
    f.poly([(8,10),(10,2),(22,-1),(31,2),(32,11),(20,9)],'pa_d'); f.poly([(22,-1),(31,2),(32,11),(26,10)],'bl')
    f.poly([(8,8),(32,9),(32,11),(8,10)],'red_d')
    f.poly([(-2,15),(10,17),(30,16),(44,17),(30,18),(10,19)],'pa_d')
    # rifle carried low in the back hand, muzzle forward-down
    rifle(f,(56,33),(-2,62),thick=3)
    f.poly([(36,42),(44,40),(46,46),(38,48)],'sk'); f.poly([(40,45),(46,44),(46,46),(38,48)],'sk_d')
    return f.im

# ---------- B. 도살자 (The Butcher): huge back and arms, sack hood, stained apron, heavy gun on the back ----------
def butcher():
    f=Fig(dup_rows=[29,32,35,38,41,44,47,50,62,66,70,74,78,82], dup_cols=[22,24,26,28,30,32,34,36,38,40,42,44,46,48,50], col_rows=(28,58))
    # bare arms: sleeves -> skin (keep the red band)
    f.recolor((4,22,16,58),{'sh_d':'sk_d','sh':'sk','sh_h':'sk'})
    f.recolor((30,18,56,50),{'sh':'sk','sh_h':'sk','sh_d':'sk_d'})
    f.poly([(32,22),(42,19),(50,24),(50,29),(36,28)],'sk_m')
    # leather apron with old stains
    f.poly([(15,28),(29,26),(31,52),(30,78),(12,80),(13,52)],'lea'); f.poly([(25,26),(29,26),(31,52),(30,78),(25,79)],'lea_d')
    f.poly([(15,28),(18,22),(20,22),(18,29)],'lea_d'); f.poly([(26,26),(30,21),(32,22),(29,27)],'lea_d')
    f.poly([(15,40),(21,38),(23,45),(17,48)],'red_d'); f.poly([(18,58),(26,56),(27,68),(20,70)],'red_d'); f.poly([(14,68),(18,66),(19,73),(14,74)],'red')
    f.poly([(13,50),(31,50),(31,53),(13,53)],'bl')
    # sack hood tied at the neck: two torn holes, a stitched seam
    R=10
    f.poly([(4,8),(10,2),(23,2),(29,8),(30,22),(26,28),(9,28),(4,20)],'sack',R)
    f.poly([(23,2),(29,8),(30,22),(26,28),(22,28),(24,14)],'sack_d',R)
    f.poly([(4,8),(10,2),(15,2),(8,10)],'sk',R)
    f.poly([(8,13),(13,13),(13,18),(8,18)],'bl',R); f.poly([(18,14),(22,14),(22,18),(18,18)],'bl',R)
    for x in (9,12,15,18): f.poly([(x,22),(x+1,22),(x+1,25),(x,25)],'lace',R)
    f.poly([(8,23),(21,23),(21,24),(8,24)],'lace',R)
    f.poly([(8,27),(27,26),(27,29),(8,30)],'wood',R); f.poly([(8,29),(27,28),(27,29),(8,30)],'wood_d',R)
    f.poly([(8,30),(27,29),(29,34),(23,33),(18,35),(13,33),(7,35)],'sack_d',R)
    # heavy gun resting on the back shoulder, gripped by the hanging fist
    rifle(f,(49,56),(66,-6),thick=4)
    f.poly([(46,46),(54,44),(55,52),(47,53)],'sk'); f.poly([(46,50),(55,49),(55,52),(47,53)],'sk_d')
    for y in (47,50): f.px(48,y,'kn'); f.px(51,y,'kn')
    # cleaver hung at the belt
    f.poly([(31,53),(37,53),(38,66),(33,68),(31,64)],'iron'); f.poly([(31,64),(38,65),(38,66),(33,68)],'kn'); f.poly([(33,49),(35,49),(35,53),(33,53)],'wood_d')
    return f.im

# ---------- C. 까마귀 (The Crow): beaked mask, black feather mantle, rifle with a long bayonet stood upright ----------
def crow():
    f=Fig(dup_rows=[49,66,69,72,75,78,81,84], dup_cols=[30,36,42,48], col_rows=(18,58))
    # feather mantle over shoulders and back, ragged feather tips
    f.poly([(20,22),(32,17),(46,20),(53,30),(55,48),(52,64),(48,56),(45,66),(41,57),(38,64),(34,52),(31,36),(24,30)],'pa_d')
    f.poly([(40,18),(46,20),(53,30),(55,48),(52,64),(49,56),(49,40),(45,26)],'bl')
    f.poly([(20,22),(32,17),(38,18),(27,25)],'pa')
    for (x,y) in [(34,30),(37,38),(36,46),(42,32),(44,42),(41,50),(47,36)]: f.line((x,y),(x+1,y+4),'bl')
    # hood over the head
    f.recolor((2,2,32,22),{'hair':'pa_d'})
    f.poly([(18,5),(27,7),(30,18),(23,21),(20,12)],'bl')
    f.poly([(6,8),(12,4),(18,4),(10,11)],'pa')
    # bone beak mask, one dark lens with a red glint
    f.poly([(22,19),(12,17),(4,22),(-4,30),(-8,36),(0,33),(10,29),(20,27)],'bone')
    f.poly([(-8,36),(0,33),(10,29),(20,27),(21,24),(8,27),(-2,31)],'sk_d')
    f.poly([(12,19),(17,19),(18,23),(13,24)],'bl'); f.px(14,20,'red'); f.px(15,20,'red')
    f.line((20,19),(22,27),'lace')
    # red sash across the chest
    for i in range(0,20,1): f.px(16+i,30+i,'red'); f.px(16+i,31+i,'red'); f.px(16+i,32+i,'red_d')
    # rifle stood upright in the back hand, long bayonet, red rags tied under the muzzle
    X=f.X(50,30)+8
    rifle(f,(X,OY+99),(X,OY+0),bayonet=16,thick=3,raw=True)
    f.rawpoly([(X-1,OY+4),(X-7,OY+9),(X-5,OY+17),(X-1,OY+11)],'red'); f.rawpoly([(X+3,OY+6),(X+8,OY+13),(X+4,OY+21),(X+3,OY+12)],'red_d')
    f.rawpoly([(X-4,f.Y(42)),(X+4,f.Y(41)),(X+5,f.Y(48)),(X-3,f.Y(49))],'sk'); f.rawpoly([(X-3,f.Y(46)),(X+5,f.Y(45)),(X+5,f.Y(48)),(X-3,f.Y(49))],'sk_d')
    return f.im

if __name__=="__main__":
    import sys
    out=sys.argv[1] if len(sys.argv)>1 else "."
    ims={"A_hangman":hangman(),"B_butcher":butcher(),"C_crow":crow()}
    for k,im in ims.items(): im.crop(im.getbbox()).save(f"{out}/lt_{k}.png")
    gang=Image.open(A+"96px_Idle.png").convert("RGBA").crop((28,0,84,96))
    S=5; H=CH+6; sh=Image.new("RGBA",(64+CW*3,H),(120,130,120,255))
    def put(im,x):
        bb=im.getbbox(); sh.alpha_composite(im.crop(bb),(x,H-3-(bb[3]-bb[1])))
    put(gang,4)
    for i,im in enumerate(ims.values()): put(im,70+i*CW)
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save(f"{out}/lt_check.png")
