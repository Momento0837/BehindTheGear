"""갱단 부두목 '볼트' 임시 효과음 합성 (Docs/GangLieutenantPlan.md §3.5). 외부 샘플 없이 numpy 로만 만든다.

    uv run --no-project --with numpy python Tools/GangLieutenantArt/lieutenant_audio.py

Assets/Resources/Audio/Lieutenant/ 에 44.1 kHz 16-bit mono WAV 를 쓴다 (MonsterRifleTactics 가 Resources 로 읽음).
  Lieutenant_Aim.wav    조준 시작: 짧은 금속 딸깍
  Lieutenant_Lock.wav   저격 고정: 높고 맑은 '팅' (0.3초 고정 신호)
  Lieutenant_Shot.wav   총성: 날카로운 파열 + 낮은 울림 + 숲에 퍼지는 꼬리
  Lieutenant_Bolt.wav   노리쇠: 철컥 두 번 (당김 / 밀어 넣음)
  Lieutenant_Impact.wav 착탄: 흙에 박히는 둔탁한 소리
  Lieutenant_Guard.wav  막기: 소총에 막히는 금속성 '챙' + 나무 개머리판 소리
임시음이다. 정식 사운드가 생기면 같은 이름으로 바꿔 넣으면 코드는 그대로 동작한다.
"""
import hashlib, os, wave
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Audio', 'Lieutenant')
SR = 44100
rng = np.random.default_rng(20261129)


def t(sec): return np.arange(int(SR * sec)) / SR
def env(x, attack, decay):
    a = np.clip(x / max(attack, 1e-4), 0, 1)
    return a * np.exp(-np.maximum(x - attack, 0) / decay)
def lowpass(x, cutoff):
    alpha = 1 - np.exp(-2 * np.pi * cutoff / SR); y = np.zeros_like(x); acc = 0.0
    for i, v in enumerate(x): acc += alpha * (v - acc); y[i] = acc
    return y
def highpass(x, cutoff): return x - lowpass(x, cutoff)
def place(total, part, at):
    i = int(at * SR); total[i:i + len(part)] += part[:max(0, len(total) - i)]
    return total
def norm(x, peak=.89):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x


def aim_click():
    x = t(.09)
    s = (np.sin(2 * np.pi * 2900 * x) + .6 * np.sin(2 * np.pi * 4300 * x)) * env(x, .0008, .012)
    s += highpass(rng.normal(0, 1, len(x)), 2500) * env(x, .0004, .004) * .5
    return norm(s, .55)

def lock_ping():
    x = t(.42)
    s = (np.sin(2 * np.pi * 1760 * x) + .45 * np.sin(2 * np.pi * 2640 * x) + .2 * np.sin(2 * np.pi * 3520 * x)) * env(x, .002, .11)
    return norm(s, .5)

def shot():
    x = t(.95)
    crack = highpass(rng.normal(0, 1, len(x)), 1200) * env(x, .0005, .018)
    body = lowpass(rng.normal(0, 1, len(x)), 900) * env(x, .002, .07) * 1.4
    thump = np.sin(2 * np.pi * (62 + 40 * np.exp(-x / .03)) * x) * env(x, .001, .09) * 1.1
    tail = lowpass(rng.normal(0, 1, len(x)), 500) * env(x, .02, .35) * .35        # rolling echo through the trees
    return norm(crack + body + thump + tail, .9)

def clack(pitch):
    x = t(.12)
    s = highpass(rng.normal(0, 1, len(x)), 1800) * env(x, .0004, .008)
    s += (np.sin(2 * np.pi * pitch * x) + .5 * np.sin(2 * np.pi * pitch * 1.52 * x)) * env(x, .0008, .025) * .7
    s += lowpass(rng.normal(0, 1, len(x)), 700) * env(x, .001, .03) * .4               # weight of the bolt
    return s

def bolt():
    total = np.zeros(int(SR * .62))
    place(total, clack(1500) * .9, 0.0)          # pull back
    place(total, clack(1150), .36)               # ram home
    return norm(total, .7)

def impact():
    x = t(.3)
    s = lowpass(rng.normal(0, 1, len(x)), 1400) * env(x, .001, .05)
    s += np.sin(2 * np.pi * (110 + 60 * np.exp(-x / .02)) * x) * env(x, .001, .06) * .8
    s += highpass(rng.normal(0, 1, len(x)), 3000) * env(x, .0005, .01) * .3                # grit
    return norm(s, .6)


def guard_clang():
    """Knife or fist on the rifle: bright metal clang with a short ring, plus the wooden knock of the stock."""
    x = t(.5)
    ring = sum(a * np.sin(2 * np.pi * f * x) for f, a in ((1320, 1.), (2010, .6), (3150, .35), (4420, .2)))
    s = ring * env(x, .0006, .09)
    s += highpass(rng.normal(0, 1, len(x)), 2200) * env(x, .0004, .01) * .8
    s += lowpass(rng.normal(0, 1, len(x)), 600) * env(x, .001, .03) * .5
    return norm(s, .7)


SOUNDS = {'Lieutenant_Aim': aim_click, 'Lieutenant_Lock': lock_ping, 'Lieutenant_Shot': shot,
          'Lieutenant_Bolt': bolt, 'Lieutenant_Impact': impact, 'Lieutenant_Guard': guard_clang}

def write_wav(path, samples):
    data = (np.clip(samples, -1, 1) * 32767).astype('<i2').tobytes()
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data)

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    for name, fn in SOUNDS.items():
        s = fn()
        write_wav(os.path.join(OUT, name + '.wav'), s)
        print(f'{name}.wav  {len(s) / SR:.2f}s  peak {np.max(np.abs(s)):.2f}')
