"""Gang lieutenant v5 — drawn from scratch (not on the gang skeleton): upright, soldierly, long drab coat with belt and
ammo pouches, tall boots, gang-red armband, Mosin-style long bolt-action rifle with spike bayonet.
Same grain as the new 96px gang (PPU 22): no outline, flat 2-3 tones per material, eyes hidden, gang palette."""
from PIL import Image, ImageDraw
import math, sys
P={'hair':(67,41,3),'hair_d':(48,29,2),'sh_h':(242,229,213),'sh':(230,213,194),'sh_d':(206,188,168),
   'sk':(216,190,159),'sk_m':(206,178,145),'sk_d':(189,163,132),'red':(130,52,52),'red_d':(94,36,36),
   'coat':(114,97,78),'coat_d':(84,71,57),'coat_dd':(60,50,40),'pa':(59,59,59),'pa_d':(43,44,43),'bl':(28,28,28),
   'boot':(79,55,19),'boot_d':(57,38,9),'lea':(74,50,24),'lea_d':(52,34,14),'brass':(156,122,60),
   'iron':(92,88,84),'iron_d':(58,56,54),'iron_h':(132,128,122),'wood':(104,72,40),'wood_d':(76,50,24),'kn':(223,213,213)}
CW,CH=110,126; G=122

class C:
    def __init__(s): s.im=Image.new("RGBA",(CW,CH),(0,0,0,0)); s.d=ImageDraw.Draw(s.im)
    def p(s,pts,k): s.d.polygon(pts,fill=P[k]+(255,))
    def r(s,x0,y0,x1,y1,k): s.d.rectangle([x0,y0,x1,y1],fill=P[k]+(255,))
    def px(s,x,y,k):
        if 0<=x<CW and 0<=y<CH: s.im.putpixel((x,y),P[k]+(255,))

def mosin(c, butt, muzzle, bayonet=14, sling=True):
    (x0,y0),(x1,y1)=butt,muzzle; n=max(abs(y1-y0),abs(x1-x0)); dx=(x1-x0)/n; dy=(y1-y0)/n
    def at(t): i=round(t*n); return round(x0+dx*i), round(y0+dy*i)
    for i in range(n+1):
        t=i/n; x=round(x0+dx*i); y=round(y0+dy*i)
        if t<.20:   w=5 if t<.12 else 4; cols=['wood']*(w-1)+['wood_d']          # butt stock
        elif t<.28: cols=['wood','wood','wood_d']                                   # wrist
        elif t<.37: cols=['iron','iron','iron_d','iron_d']                          # receiver
        elif t<.86: cols=['iron','wood','wood_d']                                   # barrel over the long forestock
        else:       cols=['iron','iron_d']                                          # bare muzzle end
        if i<2: cols=['iron_d']*len(cols)                                           # butt plate
        if abs(t-.60)<.012 or abs(t-.84)<.012: cols=['iron_d']*len(cols)            # barrel bands
        for o,k in enumerate(cols): c.px(x+o-(1 if t<.2 else 0),y,k)
    bx,by=at(.31)                                                                    # bolt handle, turned down
    for o in range(4,7): c.px(bx+o,by,'iron_d'); c.px(bx+o,by+1,'iron_d')
    c.r(bx+6,by+2,bx+8,by+4,'iron_h')
    tx,ty=at(.265); c.px(tx-1,ty,'iron_d'); c.px(tx-2,ty+1,'iron_d'); c.px(tx-2,ty+2,'iron_d'); c.px(tx-1,ty+3,'iron_d')   # trigger guard
    sx,sy=at(.975); c.px(sx-1,sy,'iron_d')                                           # front sight
    for i in range(1,bayonet+1):
        x=round(x1+dx*i); y=round(y1+dy*i); c.px(x,y,'kn' if i>2 else 'iron_d')
        if i<=2: c.px(x+1,y,'iron_d')
    if sling:
        (ax,ay),(bx2,by2)=at(.60),at(.08)
        m=abs(by2-ay)
        for i in range(m+1):
            t=i/m; x=round(ax+(bx2-ax)*t+3+4*math.sin(math.pi*t)); y=round(ay+(by2-ay)*t); c.px(x,y,'lea_d')

import os
GANG=os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","..","Assets","!Animation","Monster","SpriteSheet","GangB_96px_Upscale","96px_Idle.png")
def gang_head():
    """The designer's own head (hair + face) lifted from the gang idle frame, so the face reads as the same crew."""
    src=Image.open(GANG).convert("RGBA").crop((28,0,84,96)); keep={(67,41,3),(216,190,159),(206,178,145),(189,163,132)}
    out=Image.new("RGBA",(30,26),(0,0,0,0))
    for y in range(4,29):
        for x in range(3,30):
            p=src.getpixel((x,y))
            if p[3] and p[:3] in keep and not (y>=24 and x>=22): out.putpixel((x-3,y-4),p)
    return out

def lieutenant(head="bare", pose="order"):
    c=C()
    # ---- coat back panel (behind the legs) ----
    c.p([(50,38),(70,42),(73,70),(75,99),(68,101),(62,98),(57,100),(52,97),(46,99),(42,96),(40,70)],'coat_d')
    c.p([(64,60),(72,66),(75,99),(68,101),(66,80)],'coat_dd')
    # ---- legs: trousers into tall boots, feet apart ----
    c.p([(37,64),(49,64),(48,96),(36,96)],'pa'); c.p([(45,64),(49,64),(48,96),(45,96)],'pa_d')
    c.p([(51,64),(62,64),(65,96),(54,96)],'pa_d')
    c.p([(35,94),(48,94),(47,110),(46,G),(27,G),(27,119),(30,116),(35,113)],'boot'); c.p([(43,97),(48,97),(47,110),(46,G),(42,G)],'boot_d')
    c.r(27,121,46,G,'boot_d'); c.p([(35,94),(48,94),(48,97),(35,97)],'lea_d'); c.r(35,104,42,104,'boot_d'); c.r(36,109,43,109,'boot_d')
    c.p([(53,94),(65,94),(66,110),(67,G),(49,G),(49,119),(52,116),(54,112)],'boot_d'); c.p([(54,97),(58,97),(58,112),(55,112)],'boot'); c.r(49,121,67,G,'bl')
    c.p([(53,94),(65,94),(65,97),(53,97)],'lea_d')
    # ---- far arm (behind the chest) ----
    if pose=="order":
        c.p([(38,37),(44,40),(42,48),(33,61),(26,59),(29,50)],'coat_d'); c.p([(27,56),(33,54),(35,58),(33,61),(26,59)],'coat_dd')
    else:
        c.p([(38,37),(44,40),(42,56),(37,66),(31,64),(33,50)],'coat_d'); c.p([(32,62),(38,62),(37,66),(31,64)],'coat_dd')
        c.p([(30,65),(37,66),(37,72),(33,74),(30,71)],'sk'); c.p([(31,70),(37,70),(37,72),(33,74)],'sk_d'); c.px(32,68,'kn')
    # ---- shirt (the gang's laced cream shirt), open throat ----
    c.p([(39,36),(56,34),(61,44),(61,64),(37,64),(36,50)],'sh'); c.p([(52,35),(56,34),(61,44),(61,64),(54,64),(55,46)],'sh_d')
    c.p([(39,36),(46,35),(42,42),(38,44)],'sh_h'); c.p([(37,60),(54,60),(54,64),(37,64)],'sh_d')
    c.p([(43,34),(50,34),(47,42),(45,42)],'sk'); c.p([(47,34),(50,34),(47,42)],'sk_d')
    for y in (44,48,52,56): c.px(44,y,'coat_d'); c.px(48,y,'coat_d'); c.px(45,y+1,'coat_d'); c.px(47,y+1,'coat_d'); c.px(46,y+2,'coat_d')
    c.r(43,44,43,58,'coat_d'); c.r(49,44,49,58,'coat_d')
    # ---- bandolier with brass rounds, belt, buckle, ammo pouches ----
    for i in range(0,26):
        x,y=58-i*20//26,36+i; c.px(x,y,'lea'); c.px(x+1,y,'lea_d'); c.px(x+2,y,'lea_d')
        if i%4==1: c.px(x,y,'brass'); c.px(x+1,y,'brass')
    c.r(36,62,62,66,'lea_d'); c.r(36,62,62,62,'lea'); c.r(45,61,49,67,'brass'); c.r(46,63,48,65,'lea_d')
    for x in (38,52): c.r(x,60,x+6,69,'lea'); c.r(x+5,61,x+6,69,'lea_d'); c.r(x,60,x+6,61,'boot'); c.px(x+3,65,'brass')
    # ---- coat fronts: left flap hanging open, right flap under the near arm ----
    c.p([(36,38),(41,37),(40,56),(39,80),(37,98),(31,99),(30,82),(33,60)],'coat'); c.p([(39,44),(41,37),(40,56),(39,80),(37,98),(35,98),(37,70)],'coat_d')
    c.p([(37,36),(42,34),(43,40),(40,48)],'coat_d')                                                           # left lapel
    c.p([(57,36),(62,40),(67,60),(73,72),(75,99),(66,101),(62,84),(59,64)],'coat'); c.p([(68,64),(73,72),(75,99),(69,100),(69,80)],'coat_d')
    c.p([(52,34),(57,35),(59,46),(55,42)],'coat_d')                                                           # right lapel
    # ---- near arm with the gang-red armband ----
    if pose=="order":
        c.p([(55,39),(59,34),(66,35),(70,40),(72,52),(71,60),(69,67),(61,67),(60,58),(58,48)],'coat')
        c.p([(66,35),(70,40),(72,52),(71,60),(69,67),(66,67),(68,54),(67,42)],'coat_d')
        c.p([(58,45),(71,44),(72,50),(59,51)],'red'); c.p([(67,44),(71,44),(72,50),(68,50)],'red_d'); c.p([(59,50),(72,49),(72,50),(59,51)],'red_d')
        c.p([(61,65),(70,65),(69,68),(61,68)],'coat_dd')
        c.p([(61,68),(69,68),(70,74),(67,77),(62,76)],'sk'); c.p([(66,68),(69,68),(70,74),(67,77),(65,76)],'sk_d'); c.px(63,71,'kn'); c.px(63,74,'kn')
    else:
        c.p([(55,39),(59,34),(66,35),(70,40),(73,52),(71,60),(64,70),(57,67),(62,58),(58,48)],'coat')
        c.p([(66,35),(70,40),(73,52),(71,60),(64,70),(62,69),(68,56),(67,42)],'coat_d')
        c.p([(58,45),(71,44),(72,50),(59,51)],'red'); c.p([(67,44),(71,44),(72,50),(68,50)],'red_d'); c.p([(59,50),(72,49),(72,50),(59,51)],'red_d')
    c.p([(56,34),(64,33),(67,36),(57,37)],'coat_dd'); c.px(63,35,'brass')                                      # shoulder strap
    # ---- head: the gang's own head, set on a short neck ----
    c.r(44,30,51,35,'sk_d')
    c.im.alpha_composite(gang_head(),(30,7))
    if head=="kettle":
        c.p([(35,14),(38,7),(46,4),(54,6),(58,13)],'iron'); c.p([(50,5),(54,6),(58,13),(53,13)],'iron_d'); c.p([(39,8),(44,5),(43,10)],'iron_h')
        c.p([(28,17),(35,13),(58,12),(64,16),(63,18),(29,19)],'iron'); c.p([(28,18),(63,17),(63,18),(29,19)],'iron_d'); c.r(36,13,58,13,'iron_d')
    # ---- rifle ----
    if pose=="order":
        mosin(c,(20,G-1),(22,30))
        c.p([(20,55),(29,54),(30,61),(21,62)],'sk'); c.p([(20,59),(30,58),(30,61),(21,62)],'sk_d'); c.px(22,57,'kn'); c.px(25,57,'kn'); c.px(28,57,'kn')
    else:
        mosin(c,(58,76),(80,0),bayonet=10,sling=False)
        c.p([(55,66),(64,68),(64,75),(56,74)],'sk'); c.p([(55,72),(64,72),(64,75),(56,74)],'sk_d'); c.px(57,69,'kn'); c.px(60,70,'kn')
    return c.im

if __name__=="__main__":
    out=sys.argv[1] if len(sys.argv)>1 else "."
    A=os.path.dirname(GANG)+os.sep
    gang=Image.open(A+"96px_Idle.png").convert("RGBA").crop((28,0,84,96)); gang=gang.crop(gang.getbbox())
    vs=[("bare","order"),("kettle","order"),("bare","slope")]
    ims=[lieutenant(h,p) for h,p in vs]
    for (h,p),im in zip(vs,ims): im.crop(im.getbbox()).save(f"{out}/lt5_{h}_{p}.png")
    S=6; H=CH+16; sh=Image.new("RGBA",(64+CW*3,H),(120,130,120,255))
    def put(im,x): bb=im.getbbox(); sh.alpha_composite(im.crop(bb),(x+bb[0],H-3-(bb[3]-bb[1])))
    put(gang,4)
    for i,im in enumerate(ims): put(im,60+i*CW)
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save(f"{out}/lt5_check.png")
