"""갱단 부두목 시안 프레임 (승인된 디자인 초안 v1). Run: python lieutenant_frames.py <out_dir>
All overlays are in GangB-frame pixel coords after the +3px leg stretch; the 48x48 GangB frame sits at (12, 8) in a 72x56 canvas."""
from lieutenant_base import F, C, OX, OY, W, H
from PIL import Image

def behind(f, x0, y0, rows):           # stamp only on empty pixels (behind the body)
    for dy,row in enumerate(rows):
        for dx,ch in enumerate(row):
            if ch!=' ' and (x0+dx+OX, y0+dy+OY) not in f.p: f.put(x0+dx, y0+dy, ch)

def slung_rifle(f):
    # diagonal across the back: muzzle up-right, stock down-left behind the hip
    pts=[]
    for i in range(18):
        x=41-i//2; y=-3+i
        pts.append((x,y,'K' if i==0 else ('I' if i<9 else 'J')))
    for i in range(8):
        x=32-i//3; y=15+i
        pts.append((x,y,'i')); pts.append((x+1,y,'h'))
    for x,y,k in pts:
        if (x+OX,y+OY) not in f.p: f.put(x,y,k)
    f.put(37,6,'B')                                            # bolt handle peeks out

def coat(f, sway=0):
    # upturned collar + leather shoulder piece
    f.art(27,5,[" LL",
                "LLLl",
                "LLlll",
                " lll"])
    f.art(30,8,["LLLLLl",
                "LLLLll",
                " lBlll"])
    # back skirt: falls from the sash and flares out behind the legs
    behind(f,31,19,["Ll",
                    "LLl",
                    "LLll",
                    "LLll",
                    "LLlll",
                    "LLlll",
                    "LLLlll",
                    "LLLlll",
                    "LLLllll",
                    "LLLllll",
                    "LLLLllll",
                    "LLLLllll",
                    "LLLLlllll"[:9-sway],
                    "LLLL llll"[:9-sway],
                    "LLL   lll"[:9-sway],
                    "LL     ll"[:9-sway]])
    f.art(31,19,["Ll","LLl","LLll"])
    # front flap: hangs open in front of the front thigh
    f.art(18,21,["Ll",
                 "Ll",
                 "LLl",
                 "LLl",
                 "LLl",
                 "LLl",
                 "LLl",
                 "LLll",
                 "LLll",
                 "LLll",
                 "LLll",
                 "LLLl",
                 "LL l"])

def gear(f, tail=0):
    # red headband high on the crown + knot tails at the back of the head
    f.only(18,1,25,1,'g',['a','b','c'])
    f.only(17,2,26,2,'G',['a','b','c'])
    f.only(17,2,21,2,'g',['G'])
    f.art(27,1,["gg","Gg G" if tail else "G g"," G  G"[:3+tail]])
    # bandolier: front shoulder -> back hip, brass rounds
    for i in range(11):
        x,y=21+i,8+i
        for k in (0,1):
            if (x+OX,y+k+OY) in f.p and f.p[(x+OX,y+k+OY)] in (C['d'],C['f']): f.put(x,y+k,'l')
        if i%2==0 and f.p.get((x+OX,y+OY))==C['l']: f.put(x,y,'B')
    # red sash over the belt (two rows), tail hangs at the back
    f.only(19,19,31,20,'g',['f','d'])
    f.only(19,21,31,21,'G',['f','d'])
    f.art(30,22,["gG","gG"," G"," G","G "])
    # dagger sheathed on the front hip
    f.art(21,21,["B","l","l","l","l","J"])

def idle(tail=0, frame=0):
    f=F(frame); slung_rifle(f); coat(f, sway=tail); gear(f, tail); return f.img()

def aim(fire=False):
    f=F(0); coat(f); gear(f)
    # front arm raised to hold the fore-end, rifle shouldered pointing left at chest height
    for y in range(13,23):
        for x in range(17,23):
            if f.p.get((x+OX,y+OY)) in (C['a'],C['e'],C['b']): f.p.pop((x+OX,y+OY))
    f.art(13,10,["aaaaaaaa",
                 "eeeeeaae",
                 "    eee"])
    f.art(1,9,["KIIIIIIIIIJJhhiiiiiihh",
               "  J   JJJJJhhhhhhiihhh",
               "            hh    hhh"])
    f.put(15,8,'J'); f.put(19,8,'B')
    if fire:
        f.art(-4,7,["  W  ",
                    " WYW ",
                    "WYOYW",
                    " WYW ",
                    "  W  "])
    return f.img()

def stab():
    f=F(0); coat(f); gear(f)
    for y in range(13,23):
        for x in range(17,23):
            if f.p.get((x+OX,y+OY)) in (C['a'],C['e'],C['b']): f.p.pop((x+OX,y+OY))
    f.art(13,15,["aaaaaaa",
                 "eeeeeae"])
    f.art(4,15,["wWWWWWWJB",
                " wwwwwwJl"])
    f.art(21,21,[".",".",".",".",".","."])   # sheath empty: drop the dagger pixels
    f.art(21,22,["l","l","l","l"])
    return f.img()

if __name__=="__main__":
    import sys, os
    out=sys.argv[1] if len(sys.argv)>1 else "."
    os.makedirs(out, exist_ok=True)
    for n,im in [("idle0",idle(0)),("idle1",idle(1,1)),("aim",aim()),("fire",aim(True)),("stab",stab())]:
        im.save(os.path.join(out, f"lt_{n}.png"))
