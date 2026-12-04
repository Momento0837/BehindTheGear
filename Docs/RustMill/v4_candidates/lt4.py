"""Gang lieutenant candidates v4 — grounded: the SAME outfit family as the current gang (cream laced shirt, dark trousers,
gang red), promoted by build and by plain period gear (jerkin, belt, sash, pauldron, short cape, boots). No masks, no hoods."""
from lt3 import Fig, rifle, P, CW, CH, OX, OY, A
from PIL import Image
P.update({'brass':(156,122,60)})
class Fig2(Fig):
    pad_top=0; pad_bot=7
    def X(s,x,y):
        if y<s.cr[0]: return OX+x+s.pad_top
        if y>s.cr[1]: return OX+x+s.pad_bot
        return OX+x+sum(1 for c in s.dc if c<x)

def boots(f,top=74):
    f.recolor((2,top,46,87),{'pa':'shoe','pa_d':'shoe_d'})
    f.poly([(6,top),(22,top),(22,top+1),(6,top+1)],'lea_d'); f.poly([(24,top),(42,top),(42,top+1),(24,top+1)],'lea_d')
def belt(f,y=50,x0=12,x1=42,sash=True):
    f.poly([(x0,y),(x1,y),(x1,y+3),(x0,y+3)],'bl'); f.poly([(22,y),(26,y),(26,y+3),(22,y+3)],'brass')
    if sash:
        f.poly([(x0,y+3),(x1,y+3),(x1,y+6),(x0,y+6)],'red'); f.poly([(x0,y+5),(x1,y+5),(x1,y+6),(x0,y+6)],'red_d')
        f.poly([(x1-6,y+6),(x1-1,y+6),(x1,y+18),(x1-3,y+15),(x1-5,y+20)],'red'); f.poly([(x1-3,y+6),(x1-1,y+6),(x1,y+18),(x1-3,y+15)],'red_d')
def headband(f):
    f.recolor((2,10,32,12),{'hair':'red'}); f.recolor((2,12,32,12),{'red':'red_d'})
    f.poly([(27,10),(33,12),(37,18),(34,19),(30,14)],'red'); f.poly([(30,13),(34,19),(32,22),(30,17)],'red_d')

# A. 고참 사수: leather jerkin over the gang shirt, bandolier, sash, tall boots, rifle low at the hip
def veteran():
    f=Fig(dup_rows=[48,66,69,72,75,78,81,84], dup_cols=[30,40], col_rows=(18,58))
    f.poly([(14,30),(21,27),(21,52),(13,52)],'lea_d')
    f.poly([(27,26),(35,22),(39,30),(38,52),(27,52)],'lea'); f.poly([(34,23),(35,22),(39,30),(38,52),(35,52)],'lea_d')
    f.poly([(21,27),(23,26),(22,31)],'lea_d'); f.poly([(27,26),(25,26),(26,31)],'lea')
    for i in range(0,18,3): f.px(20+i,29+i,'brass'); f.px(21+i,30+i,'bl'); f.px(20+i,30+i,'bl'); f.px(21+i,31+i,'bl')
    belt(f); boots(f); headband(f)
    rifle(f,(58,33),(-2,60),thick=3)
    f.poly([(38,42),(46,40),(48,46),(40,48)],'sk'); f.poly([(42,45),(48,44),(48,46),(40,48)],'sk_d')
    return f.im

# B. 행동대장: the biggest man in the gang — sleeves torn off, one leather pauldron, forearm wraps, beard, heavy gun on the shoulder
def enforcer():
    f=Fig2(dup_rows=[29,32,35,38,41,44,47,50,62,66,70,74,78,82], dup_cols=list(range(30,58,2)), col_rows=(18,58))
    # beard first (lower face goes hair-brown), then sleeves torn off
    f.poly([(9,22),(22,21),(24,27),(13,29),(9,26)],'hair')
    f.recolor((4,30,16,58),{'sh_d':'sk_d','sh':'sk','sh_h':'sk'})
    f.recolor((36,18,58,50),{'sh':'sk','sh_h':'sk','sh_d':'sk_d'})
    # pauldron strapped on the back shoulder + chest strap
    f.poly([(31,18),(42,15),(52,19),(54,27),(46,25),(34,27)],'lea'); f.poly([(42,15),(52,19),(54,27),(48,26)],'lea_d')
    f.poly([(31,18),(42,15),(43,17),(32,20)],'tan'); f.px(38,21,'brass'); f.px(46,22,'brass')
    f.poly([(32,27),(35,27),(17,50),(14,50)],'lea_d')
    # forearm wraps on the hanging arm, thick belt + sash
    for y in (39,42,45): f.poly([(45,y),(55,y-1),(55,y+1),(45,y+2)],'tan')
    belt(f,50,12,34)
    rifle(f,(50,58),(64,-8),thick=4)
    f.poly([(46,46),(54,44),(55,52),(47,53)],'sk'); f.poly([(46,50),(55,49),(55,52),(47,53)],'sk_d')
    for y in (47,50): f.px(48,y,'kn'); f.px(51,y,'kn')
    return f.im

# C. 부두목 (붉은 망토): short gang-red cape over the back shoulder, gloves, tall boots, rifle stood beside him
def captain():
    f=Fig(dup_rows=[49,66,69,72,75,78,81,84], dup_cols=[30,36,42,48], col_rows=(18,58))
    f.poly([(22,21),(32,17),(46,20),(53,30),(55,48),(53,66),(46,68),(40,62),(35,50),(31,36),(25,29)],'red')
    f.poly([(40,18),(46,20),(53,30),(55,48),(53,66),(49,67),(50,44),(45,26)],'red_d')
    f.poly([(22,21),(32,17),(40,18),(30,24)],'lea'); f.poly([(30,19),(40,18),(34,23)],'lea_d'); f.px(27,23,'brass'); f.px(28,23,'brass')
    f.poly([(46,68),(53,66),(52,70),(47,71)],'red_d')
    # leather jerkin front panel under the cape, belt (no sash: the cape is the rank mark), boots
    f.poly([(14,30),(21,27),(21,52),(13,52)],'lea_d')
    belt(f,sash=False); boots(f,72)
    # rifle stood at his side, gloved hand on it
    X=f.X(50,30)+4
    rifle(f,(X,OY+99),(X,OY+6),bayonet=7,thick=3,raw=True)
    f.rawpoly([(X-4,f.Y(42)),(X+4,f.Y(41)),(X+5,f.Y(48)),(X-3,f.Y(49))],'lea'); f.rawpoly([(X-3,f.Y(46)),(X+5,f.Y(45)),(X+5,f.Y(48)),(X-3,f.Y(49))],'lea_d')
    return f.im

if __name__=="__main__":
    ims={"A_veteran":veteran(),"B_enforcer":enforcer(),"C_captain":captain()}
    for k,im in ims.items(): im.crop(im.getbbox()).save(f"lt4_{k}.png")
    gang=Image.open(A+"96px_Idle.png").convert("RGBA").crop((28,0,84,96))
    S=5; H=CH+6; sh=Image.new("RGBA",(64+CW*3,H),(120,130,120,255))
    def put(im,x):
        bb=im.getbbox(); sh.alpha_composite(im.crop(bb),(x,H-3-(bb[3]-bb[1])))
    put(gang,4)
    for i,im in enumerate(ims.values()): put(im,70+i*CW)
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save("lt4_check.png")
