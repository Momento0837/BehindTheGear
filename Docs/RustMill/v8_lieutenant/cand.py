import sys
import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fig import Fig, P, mosin
from PIL import Image


def boot(f, x0, x1, top, G, cuff=True):
    """A boot facing left: shaft x0..x1 from `top`, the foot pointing left on the last 4 rows."""
    f.shade([(x0, top), (x1, top), (x1, G - 1), (x0 - 5, G - 1), (x0 - 5, G - 3), (x0, G - 5)], 'boot', 'boot', 'boot_d', .35, .3)
    f.rect(x0 - 4, G - 1, x1, G - 1, 'boot_d')
    if cuff:
        f.rect(x0 - 1, top, x1 + 1, top + 2, 'lea_h'); f.rect(x0 - 1, top + 3, x1 + 1, top + 3, 'lea')

def brute():
    """A. 곰 같은 하사관: 떡 벌어진 체구, 꼿꼿한 자세, 짧은 목, 털 깃 누빔 갑옷(감베슨), 소총을 어깨에 걸침."""
    f = Fig()
    G = 104
    # rifle first (it rests on his right-hand shoulder, behind the head side)
    mosin(f, (76, 48), (104, 2))
    # legs: wide stance, the far leg darker (as the gang)
    f.shade([(40, 70), (54, 70), (50, 92), (38, 92)], None, 'q', 'bl', 0, .2)
    f.shade([(56, 70), (72, 70), (76, 92), (62, 92)], 'ch', 'p', 'q', .2, .25)
    # boots with turned cuffs
    boot(f, 39, 50, 88, G); boot(f, 63, 75, 88, G)
    # gambeson: broad, padded, quilted rows; skirts to mid-thigh
    body = [(30, 36), (78, 36), (80, 52), (77, 74), (34, 74), (31, 52)]
    f.shade(body, 'oliv_h', 'oliv', 'oliv_d', .30, .30)
    for y in range(41, 73, 5):
        for x in range(31, 80):
            c = f.get(x, y)
            if c[3] and c[:3] in (P['oliv_h'], P['oliv'], P['oliv_d']):
                f.px(x, y, 'oliv' if c[:3] == P['oliv_h'] else 'oliv_d' if c[:3] == P['oliv'] else 'q')
    f.fill([(54, 38), (56, 38), (56, 73), (54, 73)], 'oliv_d')            # front opening
    # belt and buckle, a dagger in a brass-tipped sheath
    f.rect(32, 58, 79, 61, 'lea_d'); f.rect(51, 57, 57, 62, 'brass'); f.rect(53, 59, 55, 60, 'lea_d')
    f.fill([(38, 60), (42, 60), (41, 76), (39, 76)], 'lea'); f.rect(38, 60, 42, 62, 'brass_d'); f.rect(39, 75, 41, 77, 'brass')
    # fur collar heaped over the shoulders
    for i, (x, y, r) in enumerate([(32, 36, 6), (40, 33, 6), (48, 33, 6), (58, 33, 6), (67, 33, 6), (75, 36, 6)]):
        f.ell([x - r, y - r + 1, x + r, y + r - 1], 'fur')
    for (x, y) in [(28, 36), (36, 31), (44, 30), (62, 30), (70, 31), (79, 35)]:
        f.ell([x - 3, y - 2, x + 3, y + 2], 'fur_h')
    for (x, y) in [(31, 40), (77, 40), (52, 38), (60, 38)]:
        f.ell([x - 3, y - 2, x + 3, y + 2], 'fur_d')
    # far arm (character's right): heavy, hanging, fist at the thigh
    f.shade([(26, 38), (36, 40), (36, 62), (27, 62)], 'oliv_h', 'oliv', 'oliv_d', .35, .2)
    f.rect(26, 50, 36, 51, 'oliv_d')
    f.shade([(26, 62), (36, 62), (35, 70), (27, 70)], 'k', 'm', 'n', .4, .3)
    f.rect(27, 69, 34, 70, 'n')
    # near arm: up to the rifle's stock at the shoulder, red armband on the upper arm
    f.shade([(72, 38), (84, 40), (86, 56), (76, 56)], 'oliv_h', 'oliv', 'oliv_d', .2, .35)
    f.rect(73, 43, 85, 47, 'red'); f.rect(73, 47, 85, 47, 'red_d')
    f.shade([(76, 54), (86, 54), (80, 44), (74, 46)], 'k', 'm', 'n', .3, .3)
    f.shade([(72, 44), (80, 44), (80, 50), (72, 51)], 'k', 'k', 'm', .4, .3)    # the fist round the wrist of the stock
    f.rect(73, 50, 79, 51, 'n')
    # head: square jaw, short hair, big beard, brow shadow (eyes stay hidden like the gang's)
    f.shade([(45, 12), (61, 12), (64, 18), (63, 30), (45, 30), (43, 18)], 'k', 'k', 'm', .2, .3)
    f.fill([(45, 8), (60, 8), (64, 11), (65, 17), (62, 16), (58, 19), (52, 18), (47, 20), (43, 17), (42, 12)], 'hair')
    f.rect(46, 9, 52, 10, 'hair_h')
    for x, y in ((47, 21), (48, 21), (49, 20), (52, 19), (53, 19), (54, 20), (58, 20), (59, 20), (60, 19)): f.px(x, y, 'n')   # the fringe's shade
    f.fill([(51, 20), (55, 20), (56, 25), (50, 25)], 'k'); f.rect(54, 21, 55, 24, 'm')   # nose
    f.fill([(43, 24), (64, 24), (65, 31), (60, 37), (48, 37), (42, 31)], 'hair')   # full beard over the collar
    f.fill([(48, 26), (58, 26), (57, 28), (49, 28)], 'hair_d')           # mouth under the moustache
    f.rect(45, 25, 47, 31, 'hair_h')
    f.rect(63, 21, 64, 25, 'm')                                          # ear
    return f.im


def officer():
    """B. 사수 장교: 마르고 꼿꼿함, 챙 넓은 모자, 무릎까지 오는 긴 외투, 한쪽 어깨 망토, 소총을 땅에 세워 짚음."""
    f = Fig()
    G = 104
    # rifle stood on its butt at his near side, his hand round the forestock
    mosin(f, (80, G - 1), (84, 34))
    # legs and tall boots below the coat
    f.shade([(44, 84), (52, 84), (51, 98), (44, 98)], None, 'q', 'bl', 0, .3)
    f.shade([(55, 84), (63, 84), (64, 98), (56, 98)], 'ch', 'p', 'q', .3, .3)
    boot(f, 44, 52, 90, G); boot(f, 57, 65, 90, G)
    # the cape hangs from the far shoulder down his back
    f.shade([(40, 30), (50, 28), (46, 50), (40, 80), (33, 84), (28, 82), (30, 60), (34, 40)], 'tan', 'lace', 'lea_d', .3, .3)
    f.fill([(28, 80), (31, 84), (34, 81), (37, 85), (40, 80), (40, 82), (28, 82)], 'lea_d')
    # long frock coat: narrow shoulders, waist, flared skirt split at the front
    coat = [(41, 30), (65, 30), (67, 50), (64, 56), (70, 88), (37, 88), (43, 56), (40, 50)]
    f.shade(coat, 'ch', 'p', 'q', .30, .32)
    f.fill([(52, 58), (55, 58), (57, 88), (51, 88)], 'bl')               # the split
    f.rect(41, 54, 66, 57, 'lea_d'); f.rect(50, 54, 55, 57, 'brass'); f.rect(52, 55, 53, 56, 'lea_d')
    for y in (36, 41, 46, 51): f.rect(47, y, 48, y + 1, 'brass_d')          # a row of coat buttons
    f.fill([(46, 30), (52, 30), (50, 44), (47, 40)], 's')                # shirt collar and stock showing
    f.fill([(48, 31), (52, 31), (50, 38)], 'w')
    # the cape's fold over the far shoulder
    f.shade([(38, 29), (49, 28), (50, 34), (44, 44), (38, 42), (36, 34)], 'tan', 'lace', 'lea_d', .3, .3)
    # near arm: hanging forward to hold the rifle; red armband
    f.shade([(62, 32), (70, 34), (74, 58), (67, 58)], 'ch', 'p', 'q', .25, .35)
    f.rect(64, 40, 72, 44, 'red'); f.rect(64, 44, 72, 44, 'red_d')
    f.rect(67, 56, 74, 58, 'q')                                          # cuff
    f.shade([(68, 58), (78, 58), (80, 64), (70, 65)], 'k', 'm', 'n', .35, .3)
    f.rect(78, 58, 82, 63, 'm'); f.rect(80, 59, 82, 62, 'n')            # fingers round the forestock
    # head: lean face, long jaw with a narrow moustache, wide-brimmed hat throwing the eyes into shadow
    f.shade([(46, 14), (58, 14), (59, 24), (56, 30), (48, 30), (45, 24)], 'k', 'k', 'm', .25, .3)
    f.rect(45, 16, 59, 20, 'n'); f.rect(45, 16, 59, 17, 'nd')            # the brim's shade over the eyes
    f.fill([(51, 19), (54, 19), (55, 24), (50, 24)], 'm')                # nose catching a little light
    f.fill([(48, 24), (56, 24), (55, 26), (49, 26)], 'hair')             # moustache
    f.rect(46, 18, 47, 26, 'hair'); f.rect(57, 18, 58, 24, 'hair')       # hair at the temples
    f.fill([(46, 26), (49, 30), (47, 30)], 'hair')
    f.fill([(33, 14), (72, 13), (69, 16), (36, 17)], 'bl')               # brim, tilted
    f.fill([(42, 4), (61, 4), (64, 14), (39, 15)], 'q')                  # crown
    f.fill([(42, 4), (48, 4), (46, 14), (40, 14)], 'ch')
    f.rect(40, 11, 63, 13, 'red_d')                                      # hat band
    f.fill([(58, 8), (64, 2), (72, -1), (79, 2), (74, 4), (66, 7), (61, 10)], 'red')     # a plume in the gang's red
    f.fill([(64, 5), (72, 1), (77, 2), (70, 5), (64, 8)], 'red_d')
    return f.im


def scout():
    """C. 척후대장: 낮게 웅크린 사냥꾼 자세, 두건과 목도리로 얼굴을 가림, 짐승 가죽 어깨걸이, 탄띠, 총을 두 손으로 낮게 겨눔."""
    f = Fig()
    G = 104
    # back leg stretched behind, front leg bent forward (a stalking crouch)
    f.shade([(58, 70), (72, 70), (82, 96), (72, 98)], 'ch', 'p', 'q', .2, .3)
    f.shade([(36, 70), (54, 70), (48, 86), (36, 84)], None, 'q', 'bl', 0, .25)
    f.shade([(36, 82), (48, 84), (44, 96), (34, 96)], None, 'q', 'bl', 0, .25)
    boot(f, 35, 45, 93, G); boot(f, 74, 84, 94, G)
    # long leather jerkin under a hide mantle, torso pitched forward
    f.shade([(34, 42), (72, 40), (76, 58), (72, 76), (34, 76), (30, 58)], 'lea_h', 'lea', 'lea_d', .3, .3)
    f.fill([(44, 66), (48, 66), (47, 78), (43, 78)], 'lea_d')
    # bandolier with brass cartridges, a belt
    f.line((40, 44), (70, 70), 'tan', 4)
    for i in range(6):
        x, y = 44 + i * 4.6, 48 + i * 3.9
        f.rect(round(x), round(y) - 1, round(x) + 1, round(y), 'brass')
    f.rect(32, 66, 74, 68, 'lea_d'); f.rect(60, 65, 64, 69, 'iron')
    # hide mantle over the shoulders, ragged
    mantle = [(24, 40), (40, 26), (62, 24), (80, 34), (82, 48), (76, 52), (70, 48), (62, 54), (52, 50), (42, 56), (34, 50), (26, 54)]
    f.shade(mantle, 'fur_h', 'fur', 'fur_d', .3, .32)
    for (x, y) in [(30, 44), (46, 34), (66, 32), (76, 42), (54, 44)]:
        f.rect(x, y, x + 2, y + 1, 'fur_d')
    # rifle held low in both hands, muzzle forward and down
    mosin(f, (76, 58), (16, 80))
    # far hand under the forestock, near hand on the wrist; near arm with the red armband
    f.shade([(34, 52), (44, 50), (40, 66), (32, 66)], 'fur_h', 'fur', 'fur_d', .3, .3)
    f.shade([(30, 64), (40, 64), (38, 71), (30, 71)], 'k', 'm', 'n', .4, .3)
    f.shade([(64, 44), (76, 44), (78, 62), (68, 62)], 'lea_h', 'lea', 'lea_d', .3, .3)
    f.rect(65, 48, 77, 52, 'red'); f.rect(65, 52, 77, 52, 'red_d')
    f.shade([(62, 58), (72, 58), (72, 65), (62, 65)], 'k', 'm', 'n', .4, .3)
    f.rect(63, 63, 71, 64, 'n')
    # head: hood pulled low, a scarf over the nose; only the cheekbones catch the light
    f.shade([(40, 22), (58, 20), (62, 34), (58, 42), (42, 42), (38, 34)], 'oliv_h', 'oliv', 'oliv_d', .3, .3)
    f.ell([43, 24, 57, 40], 'q')                                         # the hood's opening, deep in shade
    f.fill([(45, 30), (54, 29), (55, 34), (46, 35)], 'nd')                # the face inside it
    f.fill([(48, 30), (51, 30), (51, 34), (48, 34)], 'n')                 # nose and cheek catching a little light
    f.shade([(42, 33), (58, 33), (60, 40), (44, 42)], 'tan_h', 'tan', 'lace', .3, .3)   # scarf
    f.fill([(56, 38), (64, 44), (61, 48), (55, 42)], 'tan')                # scarf tail
    f.fill([(40, 22), (50, 18), (58, 20), (46, 23)], 'oliv_h')             # hood peak
    return f.im


if __name__ == '__main__':
    out = sys.argv[1]
    for name, fn in (('A_brute', brute), ('B_officer', officer), ('C_scout', scout)):
        im = fn(); im.save(f'{out}/lt8_{name}.png')
