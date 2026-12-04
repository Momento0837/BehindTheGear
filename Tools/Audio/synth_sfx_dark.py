"""
Dark-tone sound effects for the Forest / Volt work (Docs/ForestVoltEntrance_Music_Sfx_Plan.md section C).
Everything is synthesised here from noise, oscillators and filters - no recorded or third-party audio.

Tone rules: metal, leather, steam, dull impacts; low, short, damped. No bright "ding", no major arpeggios,
no 8-bit coin sounds. Peak -3 dBFS, mostly under 0.5 s.

Output: Assets/Resources/Audio/SFX/Dark/*.wav (mono, 44.1 kHz, 16 bit) and a copy plus a level table in
Docs/ForestVoltEntrance/audio_review/sfx/.

    python Tools/Audio/synth_sfx_dark.py
"""
import os
import shutil
import wave

import numpy as np

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Resources", "Audio", "SFX", "Dark")
REVIEW = os.path.join(ROOT, "Docs", "ForestVoltEntrance", "audio_review", "sfx")
PEAK_DB = -3.0


# ---------------------------------------------------------------- building blocks

def t_axis(secs):
    return np.arange(int(secs * SR)) / SR


def pad(x, n):
    return x if len(x) >= n else np.concatenate([x, np.zeros(n - len(x))])


def mix(*parts):
    """parts: (signal, start_seconds, gain)"""
    n = max(int(s * SR) + len(x) for x, s, _ in parts)
    out = np.zeros(n)
    for x, s, g in parts:
        i = int(s * SR)
        out[i:i + len(x)] += x * g
    return out


def fft_filter(x, lo=None, hi=None, slope=4):
    """Smooth band-pass in the frequency domain (lo/hi in Hz, either may be None)."""
    n = len(x)
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(n, 1 / SR)
    g = np.ones_like(f)
    if lo:
        g *= 1 / (1 + (lo / np.maximum(f, 1e-3)) ** (2 * slope))
    if hi:
        g *= 1 / (1 + (f / hi) ** (2 * slope))
    return np.fft.irfft(spec * g, n)


def peak_filter(x, centres, widths, gains):
    """Sum of resonant bands (formants)."""
    n = len(x)
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(n, 1 / SR)
    g = np.zeros_like(f)
    for c, w, a in zip(centres, widths, gains):
        g += a * np.exp(-0.5 * ((f - c) / w) ** 2)
    return np.fft.irfft(spec * g, n)


def env(secs, attack=0.003, decay=0.1, curve=1.0):
    t = t_axis(secs)
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    d = np.exp(-np.maximum(t - attack, 0) / decay) ** curve
    return a * d


def noise(secs, rng):
    return rng.standard_normal(int(secs * SR))


def thud(rng, f0=70, secs=0.22, drop=0.5, click=0.4):
    """Dull body impact: falling sine + muffled noise click."""
    t = t_axis(secs)
    f = f0 * (1 - drop * (1 - np.exp(-t / 0.04)))
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(secs, 0.002, secs * 0.25)
    knock = fft_filter(noise(secs, rng), 80, 900) * env(secs, 0.001, 0.012)
    return body + click * knock


def flesh_hit(rng):
    secs = 0.16
    slap = fft_filter(noise(secs, rng), 200, 2200) * env(secs, 0.001, 0.02)
    return mix((thud(rng, 85 * rng.uniform(.9, 1.1), 0.18, 0.55, 0.6), 0, 1.0), (slap, 0, 0.35))


def voice(rng, secs, f_start, f_end, formants, breath=0.25, rough=0.0, shape=None):
    """Glottal pulse train with a pitch glide through formant bands - grunts, hisses, moans."""
    t = t_axis(secs)
    k = t / secs
    f = f_start * (f_end / f_start) ** k
    f *= 1 + 0.012 * np.sin(2 * np.pi * 5.5 * t) + rough * rng.standard_normal(len(t)) * 0.02
    phase = np.cumsum(f) / SR
    pulse = (phase % 1.0)
    src = (1 - 2 * pulse) + 0.6 * np.sign(np.sin(2 * np.pi * phase)) * 0.3   # buzzy saw-ish source
    src = src + breath * noise(secs, rng)
    cs, ws, gs = zip(*formants)
    out = peak_filter(src, cs, ws, gs)
    amp = shape(t) if shape else env(secs, 0.015, secs * 0.35)
    return fft_filter(out * amp, 60, 3800)


def hiss(rng, secs, lo=1800, hi=6000, attack=0.004, decay=0.08):
    return fft_filter(noise(secs, rng), lo, hi) * env(secs, attack, decay)


def metal(rng, f0, secs=0.4, ratios=(1, 2.76, 5.4, 8.93), decay=0.08, damp_hi=4500, spread=0.02):
    """Inharmonic struck metal - kept low and quickly damped."""
    t = t_axis(secs)
    out = np.zeros(len(t))
    for i, r in enumerate(ratios):
        fr = f0 * r * (1 + rng.uniform(-spread, spread))
        if fr > damp_hi * 1.6:
            continue
        a = 1 / (1 + i * 0.9)
        out += a * np.sin(2 * np.pi * fr * t + rng.uniform(0, 6.28)) * np.exp(-t / (decay / (1 + i * 0.6)))
    tick = fft_filter(noise(secs, rng), 600, damp_hi) * env(secs, 0.0005, 0.004)
    return fft_filter(out + 0.4 * tick, 60, damp_hi)


def cloth(rng, secs=0.14, n=2):
    out = np.zeros(int(secs * SR))
    for _ in range(n):
        s = rng.uniform(0, secs * 0.4)
        b = fft_filter(noise(secs, rng), 250, 2400) * env(secs, 0.006, 0.025)
        i = int(s * SR)
        out[i:] += b[:len(out) - i] * rng.uniform(.5, 1)
    return out


def leather(rng, secs=0.12):
    creak = voice(rng, secs, 95, 70, [(400, 120, 1), (1100, 200, .5)], breath=0.6, rough=1.5)
    return creak + 0.5 * cloth(rng, secs, 1)


def rustle(rng, secs=0.35, density=180):
    """Dry leaves: sparse high crackle grains."""
    n = int(secs * SR)
    grains = np.zeros(n)
    idx = rng.integers(0, n, int(density * secs))
    grains[idx] = rng.standard_normal(len(idx))
    grains = fft_filter(grains, 1200, 5500)
    return grains * env(secs, 0.02, secs * 0.4)


def body_fall(rng, secs=0.4):
    a = thud(rng, 60 * rng.uniform(.9, 1.1), 0.35, 0.6, 0.8)
    b = thud(rng, 75, 0.2, 0.5, 0.5)
    dirt = fft_filter(noise(secs, rng), 150, 1800) * env(secs, 0.003, 0.06)
    return mix((a, 0, 1), (b, 0.09, 0.45), (dirt, 0, 0.45))


def master(x, fade=0.01, drive=0.0):
    x = x - np.mean(x)
    if drive > 0:
        x = x / (np.max(np.abs(x)) or 1)
        x = np.tanh(drive * x) / np.tanh(drive)
    n = int(fade * SR)
    if len(x) > 2 * n:
        x[-n:] *= np.linspace(1, 0, n) ** 2
    x[:16] *= np.linspace(0, 1, 16)
    peak = np.max(np.abs(x)) or 1
    return x * (10 ** (PEAK_DB / 20) / peak)


def write_wav(path, x):
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


# ---------------------------------------------------------------- the sounds

def wildcat_hit(rng):
    h = hiss(rng, 0.2, 1500, 5200, 0.003, 0.05)          # short hiss, top cut
    snarl = voice(rng, 0.14, 330, 260, [(900, 150, 1), (2300, 300, .6)], breath=0.9, rough=2)
    return mix((flesh_hit(rng), 0, 1.0), (h, 0.005, 0.35), (snarl, 0.01, 0.35))


def squeak(rng, secs, f0, f1, formant, rasp=0.5, wobble=0.0):
    """Small-animal yelp: a high glide through one nasal band. Kept far lower than a mouse (700-1400 Hz)."""
    t = t_axis(secs)
    k = t / secs
    f = f0 * (f1 / f0) ** k * (1 + wobble * np.sin(2 * np.pi * 38 * t))
    phase = np.cumsum(f) / SR
    src = np.sin(2 * np.pi * phase) + 0.45 * np.sin(4 * np.pi * phase) + 0.25 * np.sin(6 * np.pi * phase)
    src = src + rasp * fft_filter(noise(secs, rng), 800, 5000)
    shaped = peak_filter(src, [formant, formant * 2.1], [formant * .35, formant * .5], [1, .45])
    amp = np.clip(t / 0.006, 0, 1) * np.exp(-t / (secs * 0.45))
    return fft_filter(shaped * amp, 300, 5200)


def wildcat_death(rng, variant=0):
    v = variant % 3
    if v == 0:      # "찍" - one sharp falling chirp
        cry = squeak(rng, 0.12, 1350, 750, 1900, rasp=0.35)
        parts = [(cry, 0, 1.0)]
    elif v == 1:    # "꽥" - a nasal, slightly longer squawk
        cry = squeak(rng, 0.2, 980, 620, 2400, rasp=0.7, wobble=0.04)
        parts = [(cry, 0, 1.0)]
    else:           # "끼익" - two quick yips, the second lower
        parts = [(squeak(rng, 0.07, 1250, 1050, 2000, rasp=0.4), 0, 0.85),
                 (squeak(rng, 0.13, 1150, 650, 1800, rasp=0.5), 0.085, 1.0)]
    flop = thud(rng, 120, 0.15, 0.4, 0.8)       # a small body, a small thump
    return mix(*parts, (flop, 0.17, 0.45), (rustle(rng, 0.35), 0.18, 0.4))



def gang_hit(rng):
    vowel = [(520, 90, 1), (1150, 140, .55), (2500, 300, .2)]     # "읏"
    grunt = voice(rng, 0.16, 150 * rng.uniform(.9, 1.1), 115, vowel, breath=0.35, rough=0.8,
                  shape=lambda t: np.clip(t / 0.012, 0, 1) * np.exp(-t / 0.05))
    return mix((flesh_hit(rng), 0, 1.0), (cloth(rng, 0.14, 2), 0.004, 0.3), (grunt, 0.012, 0.6))


def gang_death(rng):
    # A choked "크헉": glottal catch, a hard breath, a cut-off low groan - then a heavy fall and his gear clattering.
    catch = thud(rng, 160, 0.05, 0.2, 1.5) * 0.5
    breath = fft_filter(noise(0.22, rng), 500, 3200) * env(0.22, 0.004, 0.06)
    vowel = [(560, 90, 1), (1250, 160, .7), (2600, 300, .35)]
    groan = voice(rng, 0.32, 125 * rng.uniform(.93, 1.07), 85, vowel, breath=0.55, rough=2.2,
                  shape=lambda t: np.clip(t / 0.01, 0, 1) * np.exp(-t / 0.12))
    fall = body_fall(rng)
    blade = metal(rng, 900 * rng.uniform(.95, 1.05), 0.35, (1, 2.6, 4.3), 0.06, 4200)   # knife / buckle hitting the dirt
    blade2 = metal(rng, 1050, 0.2, (1, 2.6), 0.03, 4000)
    return mix((catch, 0, 1.0), (breath, 0.01, 0.9), (groan, 0.03, 2.2), (fall, 0.3, 0.55),
               (blade, 0.36, 0.3), (blade2, 0.46, 0.18))



def volt_hit(rng):
    vowel = [(480, 80, 1), (980, 120, .5), (2300, 300, .15)]
    grunt = voice(rng, 0.12, 105 * rng.uniform(.93, 1.05), 85, vowel, breath=0.3, rough=0.6,
                  shape=lambda t: np.clip(t / 0.01, 0, 1) * np.exp(-t / 0.04))
    return mix((flesh_hit(rng), 0, 1.0), (leather(rng, 0.12), 0.003, 0.35), (grunt, 0.01, 0.65))


def rifle_impact(rng, f0):
    """One hit of a steel rifle on the ground: a sharp crack, a short damped steel 'tak' (no long ring) and a heavy
    low knock under it."""
    crack = fft_filter(noise(0.03, rng), 2200, 7500) * env(0.03, 0.0004, 0.003)
    steel = metal(rng, f0, 0.22, (1, 2.37, 3.81, 5.6), 0.055, 7000, 0.02)
    knock = thud(rng, 105 * rng.uniform(.95, 1.05), 0.18, 0.4, 1.1)
    body = fft_filter(noise(0.08, rng), 60, 420, 3) * env(0.08, 0.001, 0.022)
    return mix((crack, 0, 0.9), (steel, 0, 1.0), (knock, 0, 1.0), (body, 0, 0.6))


def rifle_drop(rng):
    """The rifle hitting the ground, "툭 툭": two separate hits, sharp and heavy, the second a smaller bounce.
    No rattle, no long ring (those read as a machine)."""
    first = rifle_impact(rng, 390 * rng.uniform(.97, 1.03))
    second = rifle_impact(rng, 430 * rng.uniform(.97, 1.03))
    return mix((first, 0, 1.0), (second, 0.19, 0.55))


def volt_death(rng):
    vowel = [(480, 90, 1), (950, 130, .5), (2300, 300, .12)]
    exhale = voice(rng, 0.3, 110, 80, vowel, breath=0.9, rough=0.6,
                   shape=lambda t: np.clip(t / 0.03, 0, 1) * np.exp(-t / 0.09))    # short "흐-" breath, not a scream
    knee = thud(rng, 95, 0.2, 0.45, 1.0)
    # The body stays under the rifle: the rifle drop is the sound that should stand out.
    return mix((exhale, 0, 0.25), (knee, 0.16, 0.45), (leather(rng, 0.2), 0.16, 0.25), (body_fall(rng), 0.42, 0.35),
               (rifle_drop(rng), 0.6, 1.0))



def ricochet(rng):
    dirt = fft_filter(noise(0.25, rng), 200, 3500) * env(0.25, 0.001, 0.05)
    clod = rustle(rng, 0.3, 300)
    secs = 0.32
    t = t_axis(secs)
    f = 2400 * rng.uniform(.9, 1.1) * (1 - 0.45 * t / secs)        # short falling metal whine
    whine = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.06) * np.clip(t / 0.004, 0, 1)
    whine = fft_filter(whine, 400, 3600)
    return mix((thud(rng, 90, 0.12, 0.5, 1.0), 0, 0.6), (dirt, 0, 0.7), (clod, 0.02, 0.4), (whine, 0.008, 0.28))


def shell_casing(rng):
    parts = []
    s, g = 0.0, 1.0
    for _ in range(rng.integers(2, 4)):
        parts.append((metal(rng, 1350 * rng.uniform(.95, 1.05), 0.18, (1, 2.71, 5.2), 0.03, 3600, 0.04), s, g))
        s += rng.uniform(0.07, 0.11) * g
        g *= 0.5
    return mix(*parts)


def coin(rng):
    # two low brass coins knocking + a leather pouch; short ring, dies fast
    c1 = metal(rng, 720 * rng.uniform(.95, 1.05), 0.22, (1, 2.2, 3.6, 5.1), 0.045, 3400)
    c2 = metal(rng, 860 * rng.uniform(.95, 1.05), 0.2, (1, 2.2, 3.6), 0.035, 3400)
    pouch = fft_filter(noise(0.12, rng), 180, 1500) * env(0.12, 0.004, 0.025)
    return mix((pouch, 0, 0.6), (c1, 0.01, 0.7), (c2, 0.01 + rng.uniform(.035, .055), 0.45))


def exp_pickup(rng):
    # low gear "click - whirr" + faint steam breath
    clicks = []
    for i in range(3):
        clicks.append((metal(rng, 300 * rng.uniform(.95, 1.05), 0.06, (1, 3.1, 6.2), 0.01, 2600), i * 0.028, 0.6 - i * 0.12))
    secs = 0.3
    t = t_axis(secs)
    f = 95 * (1 + 0.35 * t / secs)
    whirr = (np.sin(2 * np.pi * np.cumsum(f) / SR) + 0.3 * np.sign(np.sin(2 * np.pi * np.cumsum(f * 6) / SR)))
    whirr = fft_filter(whirr, 60, 1400) * np.sin(np.pi * np.clip(t / secs, 0, 1)) ** 1.5
    breath = hiss(rng, 0.3, 900, 3500, 0.06, 0.08)
    return mix(*clicks, (whirr, 0.05, 0.35), (breath, 0.08, 0.15))


def ap_pickup(rng):
    valve = fft_filter(noise(0.28, rng), 1200, 5000) * env(0.28, 0.01, 0.07)
    latch = metal(rng, 520 * rng.uniform(.95, 1.05), 0.12, (1, 2.9, 5.3), 0.02, 3200)
    knock = thud(rng, 140, 0.08, 0.3, 0.8)
    return mix((valve, 0, 0.45), (knock, 0.12, 0.4), (latch, 0.12, 0.6))


def level_up(rng):
    """Level up, 2nd version (2026-12-04): the first one (level_up_bell) sat in the same low metal range as the
    EXP / coin pickups that fall at the same moment and got buried. This one is built to stand apart from them:
      - a 0.4 s rising swell first (steam pressure + a gear spinning up) - the pickups are all short clicks;
      - then a heavy low hit (boom) and a bright bell chord an octave and more above them: open fifths D5 A5 D6
        with a faint minor third (F5), so it stays dark (no major arpeggio) but rings clearly over the clicks;
      - a long shimmering tail (~1.6 s)."""
    secs_swell = 0.42
    t = t_axis(secs_swell)
    ramp = (t / secs_swell) ** 2
    steam = noise(secs_swell, rng)
    steam = (fft_filter(steam, 700, 2200) * (1 - ramp) + fft_filter(steam, 1800, 6000) * ramp) * ramp
    f = 170 + 430 * (t / secs_swell) ** 1.6
    gear = np.sin(2 * np.pi * np.cumsum(f) / SR) + 0.35 * np.sign(np.sin(2 * np.pi * np.cumsum(f * 3) / SR))
    gear = fft_filter(gear, 120, 3000) * ramp
    hit_at = secs_swell
    secs = 1.9
    tb = t_axis(secs)
    bell = np.zeros(len(tb))
    for f0, a in ((587.33, 1.0), (880.0, 0.7), (1174.66, 0.45), (698.46, 0.22)):
        for r, pa, d in ((0.5, 0.35, 1.2), (1, 1, 0.95), (1.19, 0.3, 0.5), (2.0, 0.4, 0.4), (2.74, 0.2, 0.22)):
            bell += a * pa * np.sin(2 * np.pi * f0 * r * tb + rng.uniform(0, 6.28)) * np.exp(-tb / d)
    bell *= np.clip(tb / 0.002, 0, 1) * (1 + 0.06 * np.sin(2 * np.pi * 5.5 * tb))  # slight shimmer
    bell = fft_filter(bell, 200, 7000)
    strike = fft_filter(noise(0.06, rng), 1500, 7000) * env(0.06, 0.0005, 0.012)
    hit = boom(rng, 170, 58, 0.45, 0.035, 0.12)
    return mix((steam, 0, 0.32), (gear, 0, 0.22), (hit, hit_at, 0.55), (strike, hit_at, 0.55), (bell, hit_at, 1.0))


def level_up_bell(rng):
    # The first level-up (until 2026-12-04, kept to switch back): one low clock-tower bell on a D minor chord
    # (D3 F3 A3) + a spring being wound
    secs = 2.2
    t = t_axis(secs)
    bell = np.zeros(len(t))
    for f0, a in ((293.66, 1.0), (349.23, 0.6), (440.0, 0.55)):
        for r, pa, d in ((0.5, 0.6, 1.6), (1, 1, 1.1), (1.19, 0.35, 0.7), (2.0, 0.45, 0.5), (2.74, 0.25, 0.3), (4.1, 0.1, 0.15)):
            bell += a * pa * np.sin(2 * np.pi * f0 * r * t) * np.exp(-t / d)
    bell *= np.clip(t / 0.003, 0, 1)
    bell = fft_filter(bell, 70, 3600)
    strike = fft_filter(noise(0.05, rng), 300, 3000) * env(0.05, 0.0005, 0.01)
    wind = []
    for i in range(9):
        wind.append((metal(rng, 260 + i * 8, 0.05, (1, 3.3), 0.008, 2400), 0.55 + i * 0.065, 0.22 + i * 0.015))
    return mix((bell, 0, 0.9), (strike, 0, 0.7), *wind)


def boom(rng, f_hi, f_lo, secs=0.32, sweep=0.04, decay=0.09):
    """A pitched low 'kung': a sine falling fast from f_hi to f_lo and dying quickly, like a heavy weight set down."""
    t = t_axis(secs)
    f = f_lo + (f_hi - f_lo) * np.exp(-t / sweep)
    phase = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(phase) + 0.5 * np.sin(2 * phase) + 0.15 * np.sin(3 * phase)) * env(secs, 0.003, decay)


def volt_step(rng):
    """Volt's heavy step: a short deep 'kung' (boom 130 -> 60 Hz) with a soft boot impact on top and a trace of dirt.
    The 2nd / 3rd harmonics keep the boom audible on small speakers."""
    k = rng.uniform(.94, 1.06)
    kung = boom(rng, 130 * k, 60 * k)
    thump = fft_filter(noise(0.1, rng), 40, 260, 3) * env(0.1, 0.002, 0.03)
    impact = fft_filter(noise(0.04, rng), 200, 1400, 3) * env(0.04, 0.001, 0.007)
    dirt = fft_filter(noise(0.08, rng), 500, 2600) * env(0.08, 0.003, 0.025)
    return mix((kung, 0, 1.0), (thump, 0, 0.6), (impact, 0, 0.45), (dirt, 0.004, 0.06))


def volt_shove(rng):
    """Volt slams the player away with the rifle held across his body: a short swish, the heavy body-and-stock impact
    (low boom + wooden knock), the player's grunt-less cloth thump and a rattle of the rifle's steel."""
    swish = fft_filter(noise(0.1, rng), 300, 2400) * env(0.1, 0.035, 0.02)
    impact = boom(rng, 150, 62, 0.34, 0.03, 0.08)
    knock = mix((thud(rng, 200, 0.12, 0.3, 1.4), 0, 1), (fft_filter(noise(0.1, rng), 300, 2400) * env(0.1, 0.001, 0.015), 0, 0.5))
    body = fft_filter(noise(0.18, rng), 120, 900, 3) * env(0.18, 0.002, 0.04)
    rattle = mix(*[(metal(rng, 900 + 170 * i, 0.09, (1, 2.4, 3.9), 0.02, 4200), 0.02 * i, 0.5 - 0.1 * i) for i in range(4)])
    return mix((swish, 0, 0.45), (impact, 0.04, 1.0), (knock, 0.04, 0.55), (body, 0.045, 0.6), (rattle, 0.055, 0.22))


def volt_holster(rng):
    """Volt spins his rifle and slings it on his back: two quick air swishes of the turning rifle, the leather sling
    slapping tight and the steel settling against his back (a short damped clink, no ring)."""
    def whoosh(secs, lo, hi):
        t = t_axis(secs)
        sweep = np.sin(np.pi * t / secs) ** 2
        return fft_filter(noise(secs, rng), lo, hi) * sweep
    slap = mix((fft_filter(noise(0.05, rng), 300, 2600) * env(0.05, 0.001, 0.012), 0, 1.0), (thud(rng, 150, 0.08, 0.3, 0.6), 0, 0.5))
    clink = mix((metal(rng, 540, 0.16, (1, 2.37, 3.81), 0.03, 6000), 0, 1.0), (thud(rng, 110, 0.12, 0.4, 0.8), 0, 0.6))
    return mix((whoosh(0.12, 400, 2600), 0.0, 0.55), (whoosh(0.1, 600, 3200), 0.1, 0.7), (slap, 0.22, 0.8),
               (clink, 0.25, 0.9), (leather(rng, 0.12), 0.27, 0.3))


SOUNDS = [
    ("Wildcat_Hit", 3, wildcat_hit),
    ("Wildcat_Death", 3, wildcat_death, 2.5),
    ("Gang_Hit", 4, gang_hit),
    ("Gang_Death", 2, gang_death, 2.5),
    ("Volt_Hit", 3, volt_hit),
    ("Volt_Death", 1, volt_death, 2.0),
    ("Bullet_Ricochet", 2, ricochet),
    ("Shell_Casing", 2, shell_casing),
    ("Coin_Pickup", 4, coin),
    ("Exp_Pickup", 3, exp_pickup),
    ("AP_Pickup", 2, ap_pickup),
    ("Level_Up", 1, level_up, 2.0),
    ("Volt_Step", 4, volt_step, 1.5),
    ("Volt_Shove", 2, volt_shove, 2.0),
    ("Volt_Holster", 1, volt_holster, 1.8),
]


def main(only=None):
    """only: names to write (e.g. ["Level_Up"]); None writes every sound. Seeds depend on the position in SOUNDS,
    so writing one sound gives the same file as writing all of them."""
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(REVIEW, exist_ok=True)
    rows = []
    for seed, (name, count, fn, *drive) in enumerate(SOUNDS):
        if only and name not in only:
            continue
        for v in range(count):
            rng = np.random.default_rng(1000 + seed * 17 + v)
            x = master(fn(rng, v) if fn is wildcat_death else fn(rng), drive=drive[0] if drive else 0.0)
            fname = f"{name}_{v + 1:02d}.wav" if count > 1 else f"{name}.wav"
            path = os.path.join(OUT, fname)
            write_wav(path, x)
            shutil.copy2(path, os.path.join(REVIEW, fname))
            peak = 20 * np.log10(np.max(np.abs(x)) + 1e-12)
            rms = 20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-12)
            rows.append(f"| {fname} | {len(x) / SR:.2f} s | {peak:.1f} dBFS | {rms:.1f} dBFS |")
            print(rows[-1])
    if not only:
        with open(os.path.join(REVIEW, "_levels.md"), "w", encoding="utf-8") as f:
            f.write("| 파일 | 길이 | 피크 | RMS |\n|---|---|---|---|\n" + "\n".join(rows) + "\n")


if __name__ == "__main__":
    import sys
    # python Tools/Audio/synth_sfx_dark.py            -> every sound
    # python Tools/Audio/synth_sfx_dark.py Level_Up   -> only the named ones
    main(sys.argv[1:] or None)
