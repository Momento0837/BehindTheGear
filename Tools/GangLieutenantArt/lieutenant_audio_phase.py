"""볼트 2페이즈 개편용 임시 효과음 합성. lieutenant_audio.py 와 같은 방식(외부 샘플 없이 numpy), 어두운 톤.

    uv run --offline --no-project --with numpy python Tools/GangLieutenantArt/lieutenant_audio_phase.py [이름 ...]   # 이름을 주면 그 소리만

Assets/Resources/Audio/Lieutenant/ 에 44.1 kHz 16-bit mono WAV (MonsterRifleTactics 가 Resources 로 읽음).
  Lieutenant_BurstReady.wav   연발 시작: 낮은 쇠 톱니 소리 세 번 + 가라앉는 울림 (게이지가 다 찼다는 신호)
  Lieutenant_BurstShot.wav    연발 한 발: 본 총성보다 짧고 마른 파열 (0.7~1.2초 간격으로 겹치지 않게)
  Lieutenant_Flicker.wav      5연발 예고: 총구 반짝임에 맞춘 아주 짧은 쇠 긁힘
  Lieutenant_ChargeUp.wav     방패 돌진 예고: 방패를 땅에 끌며 버티는 낮은 긁힘 + 숨
  Lieutenant_ChargeHit.wav    방패 돌진 적중: 무거운 쇠 타격 + 낮은 충격
  Lieutenant_Knife.wav        칼 휘두름: '칭/챙' 하는 짧은 쇳날 울림(어긋난 배음, 0.2초쯤에 사라짐) + 짧은 휘두름 바람
  Lieutenant_RoundThud.wav    2페이즈 탄 아이콘이 하나 늘 때: 맑고 짧은 탄피 '띵' (두 개 늘면 '띵 띵')
  Lieutenant_LogLift.wav      통나무 더미에서 한 개 끌어냄: 나무끼리 부딪는 둔탁한 소리 + 굴러 긁히는 소리
  Lieutenant_CoverPlant.wav   통나무를 한 번에 세게 박음 '팍': 날카로운 파열 + 통나무 울림 + 땅에 박히는 묵직한 쿵 + 흙 떨어지는 소리
  Lieutenant_CoverHit.wav     엄폐물 피격: 속이 빈 나무 타격 + 쇠테 울림
  Lieutenant_CoverBreak.wav   엄폐물 파괴: 쪼개지는 나무 + 흩어지는 파편
  Lieutenant_Ember.wav        2페이즈 전환: 게이지가 불꽃색으로 물드는 낮은 숨결 같은 부풀음
밝은 '딩' 계열은 쓰지 않는다. 정식 사운드가 생기면 같은 이름으로 바꿔 넣으면 코드는 그대로 동작한다.
"""
import os, wave
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Audio', 'Lieutenant')
SR = 44100
rng = np.random.default_rng(20261204)


def t(sec): return np.arange(int(SR * sec)) / SR
def env(x, attack, decay):
    a = np.clip(x / max(attack, 1e-4), 0, 1)
    return a * np.exp(-np.maximum(x - attack, 0) / decay)
def lowpass(x, cutoff):
    alpha = 1 - np.exp(-2 * np.pi * cutoff / SR); y = np.zeros_like(x); acc = 0.0
    for i, v in enumerate(x): acc += alpha * (v - acc); y[i] = acc
    return y
def highpass(x, cutoff): return x - lowpass(x, cutoff)
def noise(n): return rng.normal(0, 1, n)
def place(total, part, at):
    i = int(at * SR); n = min(len(part), len(total) - i)
    if n > 0: total[i:i + n] += part[:n]
    return total
def norm(x, peak=.8):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x
def tone(x, f): return np.sin(2 * np.pi * f * x)


def ratchet(pitch):
    x = t(.07)
    s = highpass(noise(len(x)), 1200) * env(x, .0005, .006) * .6
    s += (tone(x, pitch) + .5 * tone(x, pitch * 1.41)) * env(x, .0008, .02)
    return s + lowpass(noise(len(x)), 500) * env(x, .001, .02) * .5

def burst_ready():
    total = np.zeros(int(SR * .7))
    for i, at in enumerate((0, .09, .18)): place(total, ratchet(620 - i * 60) * (.7 + .15 * i), at)
    x = t(.5)
    place(total, (tone(x, 82) + .4 * tone(x, 123)) * env(x, .02, .16) * .7, .2)   # the weight settling
    return norm(total, .7)

def burst_shot():
    x = t(.5)
    crack = highpass(noise(len(x)), 900) * env(x, .0005, .014)
    body = lowpass(noise(len(x)), 800) * env(x, .002, .05) * 1.3
    thump = np.sin(2 * np.pi * (58 + 36 * np.exp(-x / .025)) * x) * env(x, .001, .07)
    tail = lowpass(noise(len(x)), 420) * env(x, .015, .14) * .3
    return norm(crack + body + thump + tail, .85)

def flicker():
    x = t(.06)
    s = highpass(noise(len(x)), 2200) * env(x, .0004, .008) * .7 + tone(x, 1350) * env(x, .0006, .012) * .5
    return norm(s, .35)

def charge_up():
    x = t(.62)
    scrape = lowpass(highpass(noise(len(x)), 300), 1400) * (.4 + .6 * np.abs(tone(x, 13))) * env(x, .05, .3)
    growl = (tone(x, 70) + .5 * tone(x, 105) + .3 * tone(x, 141)) * env(x, .12, .28) * .8
    breath = lowpass(noise(len(x)), 600) * env(x, .2, .2) * .5
    return norm(scrape + growl + breath, .7)

def charge_hit():
    x = t(.55)
    slam = lowpass(noise(len(x)), 700) * env(x, .001, .05) * 1.5
    iron = (tone(x, 196) + .6 * tone(x, 293) + .35 * tone(x, 451)) * env(x, .001, .1) * .6
    thump = np.sin(2 * np.pi * (48 + 50 * np.exp(-x / .03)) * x) * env(x, .001, .12) * 1.3
    grit = highpass(noise(len(x)), 1500) * env(x, .0005, .012) * .5
    return norm(slam + iron + thump + grit, .9)

def wood_knock(pitch, length=.3):
    x = t(length)
    s = (tone(x, pitch) + .55 * tone(x, pitch * 1.63) + .25 * tone(x, pitch * 2.4)) * env(x, .001, .045)
    return s + lowpass(noise(len(x)), 900) * env(x, .0008, .02) * .8

def cover_plant():
    """The log driven into the ground in one blow, "PAK": a hard crack on the attack, the log's hollow wooden knock,
    a heavy thump into the earth and dirt raining back down."""
    total = np.zeros(int(SR * .9))
    x = t(.06)
    place(total, highpass(noise(len(x)), 1800) * env(x, .0003, .006) * 1.6, 0)               # the crack
    place(total, wood_knock(132, .4) * 1.3, 0)                                               # the log itself
    place(total, wood_knock(88, .45) * .8, .004)
    x = t(.55)
    place(total, np.sin(2 * np.pi * (40 + 55 * np.exp(-x / .03)) * x) * env(x, .001, .16) * 1.8, 0)   # into the ground
    place(total, lowpass(noise(len(x)), 420) * env(x, .001, .07) * 1.2, 0)
    for i in range(10):                                                                      # dirt falling back
        c = t(.05)
        place(total, highpass(noise(len(c)), 1200) * env(c, .0005, .01) * .25 * (1 - i / 12), .12 + i * .04 + rng.uniform(0, .02))
    return norm(total, .92)

def cover_hit():
    x = t(.34)
    s = wood_knock(150, .34)
    s += (tone(x, 410) + .5 * tone(x, 655)) * env(x, .001, .07) * .25      # the iron band
    return norm(s, .75)

def cover_break():
    total = np.zeros(int(SR * 1.1))
    x = t(.5)
    place(total, highpass(noise(len(x)), 700) * env(x, .0005, .03) * 1.2 + wood_knock(88, .5) * 1.1, 0)
    for i in range(9):                                                    # splinters and falling pieces
        c = t(.09); at = .05 + i * .07 + rng.uniform(0, .04)
        place(total, (highpass(noise(len(c)), 1200) * env(c, .0004, .012) * .5 + tone(c, rng.uniform(180, 420)) * env(c, .001, .02) * .5) * (1 - i / 12), at)
    y = t(.7)
    place(total, lowpass(noise(len(y)), 350) * env(y, .01, .2) * .6, .05)
    return norm(total, .88)

def ember():
    x = t(1.3)
    swell = np.clip(x / .7, 0, 1) * np.exp(-np.maximum(x - .7, 0) / .22)
    s = lowpass(noise(len(x)), 500) * swell * (.6 + .4 * np.abs(tone(x, 7)))
    s += (tone(x, 55) + .5 * tone(x, 82.5) + .25 * tone(x, 110)) * swell * .7
    s += highpass(noise(len(x)), 3000) * swell * (rng.uniform(0, 1, len(x)) > .997) * 6      # sparse crackle
    return norm(s, .6)


def log_lift():
    total = np.zeros(int(SR * .7))
    place(total, wood_knock(105, .35) * .9, 0)
    place(total, wood_knock(140, .3) * .6, .09)
    x = t(.45)
    place(total, lowpass(highpass(noise(len(x)), 250), 1100) * env(x, .03, .16) * .7, .12)    # rolling off the stack
    return norm(total, .7)


def knife():
    """A blade drawn and swung, "ching": a short metallic ring (inharmonic steel partials, quick to start, about a fifth
    of a second to die away, the upper ones first) over a brief swish of the swing."""
    x = t(.42)
    ring = np.zeros(len(x))
    for f, g, d in ((2380, 1.0, .16), (3610, .75, .11), (5230, .5, .07), (6890, .3, .045), (1590, .35, .2)):
        ring += np.sin(2 * np.pi * f * x * (1 + .004 * np.exp(-x / .02))) * g * env(x, .0015, d)   # a slight pitch drop
    shimmer = 1 + .15 * np.sin(2 * np.pi * 23 * x)                     # the blade still trembling
    strike = highpass(noise(len(x)), 3000) * env(x, .0005, .006) * .6  # the edge catching
    swish = lowpass(highpass(noise(len(x)), 1400), 4200) * env(x, .02, .05) * .35
    return norm(ring * shimmer + strike + swish, .65)


def round_thud():
    """A round added to the gauge, "ding": a brass cartridge set down on metal, a clear short ring (a few bright partials,
    the high ones fading first) over a tiny tap. Played once per added round, so two rounds give "ding, ding"."""
    x = t(.5)
    ring = np.zeros(len(x))
    for f, g, d in ((2960, 1.0, .22), (4430, .55, .14), (6120, .3, .08), (1480, .25, .18)):
        ring += np.sin(2 * np.pi * f * x) * g * env(x, .001, d)
    tap = highpass(noise(len(x)), 2500) * env(x, .0004, .004) * .5
    return norm(ring + tap, .6)


SOUNDS = [('RoundThud', round_thud), ('Knife', knife), ('LogLift', log_lift), ('BurstReady', burst_ready), ('BurstShot', burst_shot), ('Flicker', flicker), ('ChargeUp', charge_up),
          ('ChargeHit', charge_hit), ('CoverPlant', cover_plant), ('CoverHit', cover_hit), ('CoverBreak', cover_break), ('Ember', ember)]


def main():
    # Only the names given (e.g. CoverPlant Knife) are written; with none, all of them. The sounds share one random
    # generator, so regenerating everything also nudges sounds that were not changed: name the ones you mean.
    import sys
    wanted = set(sys.argv[1:])
    os.makedirs(OUT, exist_ok=True)
    for name, fn in SOUNDS:
        data = np.clip(fn(), -1, 1)
        if wanted and name not in wanted: continue
        fade = min(len(data), int(SR * .01)); data[-fade:] *= np.linspace(1, 0, fade)
        path = os.path.join(OUT, f'Lieutenant_{name}.wav')
        with wave.open(path, 'wb') as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
            w.writeframes((data * 32767).astype('<i2').tobytes())
        print(f'Lieutenant_{name}.wav  {len(data) / SR:.2f}s')


if __name__ == '__main__':
    main()
