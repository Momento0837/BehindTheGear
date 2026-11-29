# Chosen concepts re-framed for "ratio 1" with the treatment-booth UI on top:
# the panel covers the right 34% and the dialogue box the bottom 23%, so the room is composed into the area left over.
import sys
import gen, gen2
from gen import H, light
from gen2 import *

gen.Ht = 196                      # taller canvas so there is floor left to show above the dialogue box
gen2.YT = 46
CROP = (0, 46, 256, 190)          # 16:9 window, 256x144 native

def floor(s):
    s.R(0, FL, 320, gen.Ht - FL, H("4a4543")); s.R(0, FL, 320, 1, H("3d3937"))
    ys = [FL, FL + 7, FL + 16, FL + 27, FL + 40, FL + 54, gen.Ht]
    for k in range(len(ys) - 1):
        if k: s.R(0, ys[k], 320, 1, H("423e3c"))
        for x in range((k * 29) % 53, 320, 53 + k * 6): s.R(x, ys[k] + 1, 1, ys[k + 1] - ys[k] - 1, H("423e3c"))

def bed_b(saved):      # bed + writing desk with the diary
    s = F(); wall(s, stains=[(120, 40, 22, 12), (40, 110, 20, 8), (210, 108, 22, 8)], cracks=[[(96, 12), (98, 21), (96, 29), (99, 38)]])
    window(s, 28, 66, 40, 26)
    pipes(s, drops=[(162, FL - 4)]); floor(s)
    cloak(s, 86, 74)
    note(s, 106, 76); note(s, 118, 72, 8, 9); note(s, 132, 78, 10, 12)
    bed(s, 6, 145, 86)
    top = bench(s, 100, 145, 56, 20, back=False)
    jar(s, 104, top, 5, 6, ("8f7973", "a58f84", "5c4a42")); book(s, 116, top, not saved); lx, ly = desk_lamp(s, 144, top, not saved)
    stool(s, 120, 156)
    crate(s, 196, 143, 30, 16); crate(s, 202, 125, 20, 11)
    litter(s, [(70, 152, 'p'), (150, 154, 'g'), (30, 155, 'g')])
    light(s, lx - 50, ly + 20, .36 if saved else .60, 150 if saved else 190)
    return s.im

def pot_c(n):          # the white shelf of the base's potion room, enlarged
    s = F(); wall(s, stains=[(150, 44, 20, 11), (210, 108, 22, 8)], cracks=[[(140, 10), (142, 18), (140, 26), (143, 36)]], brick=(130, 80, 34, 18))
    pipes(s, drops=[(3, FL - 4)]); floor(s)
    lx, ly = bulb(s, 126, 64, True)
    ys = shelf(s, 10, 143, 108, 78, (2, 27, 52))
    crate(s, 17, ys[0], 26, 12); jar(s, 50, ys[0], 8, 11); jar(s, 62, ys[0], 6, 8, ("8f7973", "a58f84", "5c4a42")); crate(s, 82, ys[0], 28, 10)
    jar(s, 17, ys[1], 6, 8, ("9ba476", "b6bf91", "7d875c")); rack(s, 34, ys[1], 4, n); medbox(s, 92, ys[1])
    crate(s, 18, ys[2], 30, 10); jar(s, 60, ys[2], 6, 8, ("7b78a9", "9a98c4", "625f8c")); jar(s, 70, ys[2], 7, 10); jar(s, 96, ys[2], 6, 7, ("8f7973", "a58f84", "5c4a42"))
    top = bench(s, 128, 145, 34, 16, back=False); s.R(134, top - 1, 9, 1, PAPER); jar(s, 150, top, 5, 6)
    crate(s, 196, 143, 30, 16)
    litter(s, [(124, 154, 'p'), (60, 153, 'g'), (168, 156, 'g')])
    light(s, lx - 40, ly + 30, .60, 190)
    return s.im

if __name__ == "__main__":
    out = sys.argv[1]
    for name, fn, states in (("bed", bed_b, (False, True)), ("pot", pot_c, (2, 0))):
        for i, st in enumerate(states):
            im = fn(st).crop(CROP); im.save(f"{out}/g_{name}{i}.png")
            if i == 0: im.resize((1024, 576), Image.NEAREST).convert("RGB").save(f"{out}/g_{name}_big.png")
