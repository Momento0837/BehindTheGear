"""Gang lieutenant v7 — v6 (gang skeleton, broader, better kit) + a little taller + head options.
Taller: whole pixel ROWS duplicated in torso and legs (no resampling). Head options are painted on the designer's head."""
from PIL import Image
import sys
import lt6
from lt6 import K, P, OX, OY, CW, CH, mosin
H=K['H']; HD=(48,29,2); HH=(92,60,16)
STUB=(112,84,56)                         # shaved-side stubble
ROWDUP=[37,45,62,69]                     # source rows duplicated -> +4 px
def Xh(x): return OX+x                   # head rows are not widened
def Yh(y): return OY+y

def stretch(im, rows):
    out=Image.new("RGBA",(im.width,im.height+len(rows)),(0,0,0,0)); oy=0
    for y in range(im.height):
        line=im.crop((0,y,im.width,y+1))
        out.paste(line,(0,oy)); oy+=1
        if y-OY in rows: out.paste(line,(0,oy)); oy+=1
    return out

def beard(im):
    px=im.load()
    skin={K['k'],K['n'],K['m']}
    for y in range(23,29):
        for x in range(8,22):
            p=px[Xh(x),Yh(y)]
            if p[3] and p[:3] in skin:
                # keep the cheek/ear line at the top, fill the jaw
                if y==23 and x>14: continue
                c=HD if (y>=27 or x<=9) else (HH if (y==24 and x%3==0) else H)
                px[Xh(x),Yh(y)]=c+(255,)
    # fuller chin: two rows over the throat
    for y,xs in ((29,range(12,18)),(30,range(13,16))):
        for x in xs:
            p=px[Xh(x),Yh(y)]
            if p[3]: px[Xh(x),Yh(y)]=(HD if x in (12,17) or y==30 else H)+(255,)

def tied_hair(im):
    """lower the crown, shave the back of the head, tie the rest into a knot with a gang-red cord"""
    px=im.load()
    for y in range(4,7):
        for x in range(0,40):
            if px[Xh(x),Yh(y)][:3]==H: px[Xh(x),Yh(y)]=(0,0,0,0)
    for x in range(9,25): 
        if px[Xh(x),Yh(7)][:3]==H: px[Xh(x),Yh(7)]=HH+(255,)      # combed-back crown highlight
    for y in range(7,22):
        for x in range(19,32):
            p=px[Xh(x),Yh(y)]
            if p[3] and p[:3]==H and x>=21+(1 if y<10 else 0):
                px[Xh(x),Yh(y)]=(STUB if (x+y)%5 else HD)+(255,)
    # hair band left on top of the shaved side
    for y in range(7,11):
        for x in range(19,25):
            if px[Xh(x),Yh(y)][:3] in (STUB,HD): px[Xh(x),Yh(y)]=H+(255,)
    # knot + cord
    knot=[(25,6),(26,6),(27,6),(24,7),(25,7),(26,7),(27,7),(28,7),(24,8),(25,8),(26,8),(27,8),(28,8),(25,9),(26,9),(27,9)]
    for x,y in knot: px[Xh(x),Yh(y)]=(HD if y==9 or x==28 else H)+(255,)
    px[Xh(25),Yh(7)]=HH+(255,); px[Xh(26),Yh(6)]=HH+(255,)
    for x,y in ((24,9),(24,10),(25,10)): px[Xh(x),Yh(y)]=P['red']+(255,)
    px[Xh(23),Yh(10)]=P['red_d']+(255,)
    # tail hanging from the knot
    for y in range(10,15): px[Xh(28),Yh(y)]=HD+(255,); px[Xh(27),Yh(y)]=H+(255,)

def kettle_hat(im):
    """iron kettle hat (chapel de fer): dome, riveted band, wide brim. Hair still shows under the brim."""
    px=im.load()
    dome={2:(13,20),3:(11,22),4:(9,24),5:(8,25),6:(7,26),7:(6,27),8:(5,28),9:(5,28),10:(4,29),11:(4,29)}
    for y,(a,b) in dome.items():
        for x in range(a,b+1):
            t=(x-a)/max(1,b-a)
            c=P['iron_h'] if t<.28 else (P['iron'] if t<.78 else P['iron_d'])
            if x in (a,b) and y<10: c=P['iron_d'] if x==b else P['iron']
            px[Xh(x),Yh(y)]=c+(255,)
    for y in range(2,11): px[Xh(15),Yh(y)]=(196,192,184,255) if y<9 else P['iron_h']+(255,)   # raised comb catching light
    px[Xh(13),Yh(2)]=P['iron']+(255,)
    for x in range(4,30): px[Xh(x),Yh(12)]=P['iron_d']+(255,)                            # band
    for x in (6,11,17,23,28): px[Xh(x),Yh(12)]=P['brass']+(255,)
    for x in range(0,34): px[Xh(x),Yh(13)]=(P['iron_h'] if x<20 else P['iron'])+(255,)  # brim, slight droop at both ends
    for x in range(1,33): px[Xh(x),Yh(14)]=P['iron_d']+(255,)
    for x in (0,33): px[Xh(x),Yh(14)]=P['iron_d']+(255,); px[Xh(x),Yh(13)]=P['iron']+(255,)
    # brim shadow on the hair
    for x in range(4,30):
        p=px[Xh(x),Yh(15)]
        if p[3] and p[:3]==H: px[Xh(x),Yh(15)]=HD+(255,)

def make(head=None, taller=True, jerkin='leather'):
    body=lt6.build(jerkin, rifle=False)
    if head:
        for f in head: f(body)
    rows=ROWDUP if taller else []
    body=stretch(body, rows)
    out=Image.new("RGBA",body.size,(0,0,0,0))
    class Cv:
        def px(s,x,y,k):
            if 0<=x<out.width and 0<=y<out.height: out.putpixel((x,y),P[k]+(255,))
    butt=OY+72+sum(1 for r in rows if r<72)
    mosin(Cv(),(51,butt),(63,OY-4),bayonet=0)
    out.alpha_composite(body)
    return out

VARS=[('A_taller',[]),('B_tied_beard',[tied_hair,beard]),('C_kettlehat',[kettle_hat]),('D_kettlehat_beard',[kettle_hat,beard])]
if __name__=="__main__":
    out=sys.argv[1] if len(sys.argv)>1 else "."
    gang=Image.open(lt6.GANG).convert("RGBA").crop((28,0,84,96)); gang=gang.crop(gang.getbbox())
    v6=lt6.build('leather')
    ims=[make(h) for _,h in VARS]
    for (n,_),im in zip(VARS,ims): im.crop(im.getbbox()).save(f"{out}/lt7_{n}.png")
    S=6; H_=CH+12; W=10+60+CW*5
    sh=Image.new("RGBA",(W,H_),(120,130,120,255))
    def put(im,x): bb=im.getbbox(); sh.alpha_composite(im.crop(bb),(x+bb[0]-OX,H_-3-(bb[3]-bb[1])))
    put(gang,4+OX); put(v6,64)
    for i,im in enumerate(ims): put(im,64+(i+1)*CW)
    sh.resize((sh.width*S,sh.height*S),Image.NEAREST).save(f"{out}/lt7_check.png")
