"""Base layer for the gang lieutenant: loads a GangB frame (legs +3px) into an editable pixel map.
Palette keys in C. Used by lieutenant_frames.py."""

from PIL import Image
import os
# Docs/GangLieutenantArt/ -> repo root -> GangB sheets (the designer's hand-drawn frames are the base)
A=os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","Assets","!Animation","Monster","SpriteSheet")+os.sep
C={'.':None,'a':(216,190,159),'b':(198,170,137),'c':(181,151,116),'d':(54,54,54),'e':(189,163,132),'f':(39,39,39),
   'g':(158,0,0),'G':(118,0,0),'h':(122,68,6),'i':(141,79,8),
   'L':(83,59,45),'l':(60,41,30),'B':(176,137,63),'b2':(138,106,46),'I':(92,88,84),'J':(47,45,44),'K':(33,32,31),
   'W':(245,240,237),'w':(203,196,199),'Y':(240,194,122),'O':(208,99,42)}
W,H=72,56
OX,OY=12,8   # where the 48x48 gang frame sits

def gang(frame=0, sheet="GangB_Idle"):
    src=Image.open(A+sheet+".png").convert("RGBA").crop((frame*48,0,frame*48+48,48))
    g={}
    for y in range(48):
        for x in range(48):
            p=src.getpixel((x,y))
            if p[3]: g[(x,y)]=p[:3]
    # taller: legs 3px longer (repeat thigh rows 30..32)
    out={}
    for (x,y),c in g.items():
        if y<=32: out[(x,y-3)]=c
        else: out[(x,y)]=c
    for y in range(30,33):
        for x in range(48):
            if (x,y) in g: out[(x,y)]=g[(x,y)]
    return out

class F:
    """Pixel map of one GangB frame on the 72x56 canvas. `off` shifts every overlay call (per-frame anchors)."""
    def __init__(s,frame=0,sheet="GangB_Idle"):
        s.p={(x+OX,y+OY):c for (x,y),c in gang(frame,sheet).items()}
        s.base=dict(s.p); s.off=(0,0); s.touched=set()   # touched = pixels an overlay wrote/removed (style_lint)
    def at(s,off): s.off=off; return s
    def has(s,x,y): return (x+s.off[0]+OX,y+s.off[1]+OY) in s.p
    def get(s,x,y): return s.p.get((x+s.off[0]+OX,y+s.off[1]+OY))
    def put(s,x,y,k):
        x+=OX+s.off[0];y+=OY+s.off[1]
        s.touched.add((x,y))
        if C[k] is None: s.p.pop((x,y),None)
        else: s.p[(x,y)]=C[k]
    def rect(s,x0,y0,x1,y1,k):
        for y in range(y0,y1+1):
            for x in range(x0,x1+1): s.put(x,y,k)
    def only(s,x0,y0,x1,y1,k,on):   # recolor existing pixels of given colors
        on=[C[o] for o in on]
        for y in range(y0,y1+1):
            for x in range(x0,x1+1):
                q=(x+OX+s.off[0],y+OY+s.off[1])
                if s.p.get(q) in on: s.p[q]=C[k]; s.touched.add(q)
    def art(s,x0,y0,rows):            # stamp ascii art; ' ' = keep
        for dy,row in enumerate(rows):
            for dx,ch in enumerate(row):
                if ch!=' ': s.put(x0+dx,y0+dy,ch)
    def img(s):
        im=Image.new("RGBA",(W,H),(0,0,0,0))
        for (x,y),c in s.p.items():
            if 0<=x<W and 0<=y<H: im.putpixel((x,y),c+(255,))
        return im

