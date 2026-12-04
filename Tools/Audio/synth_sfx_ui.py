"""
Inventory / reward sounds that sit next to synth_sfx_dark.py (same building blocks, same tone: brass, iron, leather,
clockwork - short and damped). Writes only the files listed in SOUNDS below into Assets/Resources/Audio/SFX/Dark,
where DarkSoundCues loads them by name.

  Exp_Pickup   : the small brass "띠링" that used to ring inside the gang's death (knife / buckle) - now the EXP sound
  Gang_Death   : the same choked fall without that ring, closed by a dull iron thunk and a short steam breath
  UI_Stat_Up   : a ratchet notch turned up          UI_Stat_Down : turned back down
  UI_Equip     : leather pulled on: swish, the hide creaks as it stretches, a soft pat
  UI_Unequip   : leather taken off: the hide gives, slides off, drops softly
  UI_Count_Tick: one escapement tick (numbers counting up)
  UI_Upgrade_Chime: two short brass bell notes, the upgrade "띠링"
  UI_Count_Up / UI_Count_Down: "쭈룩" - a number wheel spun up / down once (the value changing)
  UI_Downgrade : two muted brass notes falling, the stat "-" ending
  UI_Equip_Cloth / UI_Unequip_Cloth: the cloak - fabric swung on with a flap and a soft fwump / pulled off and dropped
  UI_Hover     : a tiny soft "tik" as the pointer passes over an inventory slot

    python Tools/Audio/synth_sfx_ui.py
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from synth_sfx_dark import (OUT, SR, env, fft_filter, hiss, leather, master, metal, mix, noise, t_axis, thud,  # noqa: E402
                            voice, body_fall, write_wav)


def exp_ring(rng):
    # the former gang-death knife / buckle ring, alone: two brass notes, the second a little higher
    a = metal(rng, 900 * rng.uniform(.96, 1.04), 0.35, (1, 2.6, 4.3), 0.06, 4200)
    b = metal(rng, 1050 * rng.uniform(.97, 1.03), 0.22, (1, 2.6), 0.035, 4000)
    return mix((a, 0, 1.0), (b, 0.085, 0.6))


def gang_death(rng):
    catch = thud(rng, 160, 0.05, 0.2, 1.5) * 0.5
    breath = fft_filter(noise(0.22, rng), 500, 3200) * env(0.22, 0.004, 0.06)
    vowel = [(560, 90, 1), (1250, 160, .7), (2600, 300, .35)]
    groan = voice(rng, 0.32, 125 * rng.uniform(.93, 1.07), 85, vowel, breath=0.55, rough=2.2,
                  shape=lambda t: np.clip(t / 0.01, 0, 1) * np.exp(-t / 0.12))
    fall = body_fall(rng)
    iron = metal(rng, 150 * rng.uniform(.95, 1.05), 0.45, (1, 1.48, 2.3), 0.11, 1100)   # dull iron thunk, no ring
    knock = thud(rng, 55, 0.3, 0.45, 0.6)
    steam = hiss(rng, 0.3, 1400, 5200, 0.02, 0.1)
    return mix((catch, 0, 1.0), (breath, 0.01, 0.9), (groan, 0.03, 2.2), (fall, 0.3, 0.55),
               (knock, 0.34, 0.8), (iron, 0.34, 0.55), (steam, 0.4, 0.22))


def ratchet(rng, f_from, f_to, level):
    clicks = [(metal(rng, f, 0.05, (1, 3.1, 6.2), 0.008, 3600), i * 0.045, level - i * 0.15)
              for i, f in enumerate((f_from, f_to))]
    return mix(*clicks, (fft_filter(noise(0.03, rng), 2000, 7000) * env(0.03, 0.001, 0.006), 0, 0.25))


def stat_up(rng):
    return ratchet(rng, 620, 820, 0.9)


def stat_down(rng):
    return ratchet(rng, 760, 520, 0.7)


def leather_creak(rng, secs, rate_from, rate_to, level=1.0):
    # stick-slip creak of stiff leather being bent / pulled: an irregular click train (rate gliding from -> to) rung
    # through a few low, damped "hide" resonances - no metal at all
    t = t_axis(secs)
    x = np.zeros(len(t))
    pos = 0.0
    while pos < secs:
        u = pos / secs
        x[int(pos * SR)] += rng.uniform(.5, 1.0)
        pos += 1.0 / (rate_from + (rate_to - rate_from) * u) * rng.uniform(.7, 1.3)
    kt = t_axis(0.03)
    kernel = sum(a * np.sin(2 * np.pi * f * kt) * np.exp(-kt / d)
                 for f, a, d in ((310, 1, .008), (780, .6, .005), (1650, .3, .003)))
    y = np.convolve(x, kernel)[:len(t)]
    return fft_filter(y, 120, 3200) * env(secs, 0.01, secs * 0.35) * level


def swish(rng, secs, lo_from, lo_to, level=1.0):
    # leather sliding over cloth: band noise whose band glides (up = pulled on, down = slipping off)
    n = noise(secs, rng)
    parts = 6
    out = np.zeros(len(n))
    seg = len(n) // parts
    for i in range(parts):
        lo = lo_from + (lo_to - lo_from) * i / (parts - 1)
        piece = fft_filter(n, lo, lo * 4.5)
        a, b = i * seg, len(n) if i == parts - 1 else (i + 1) * seg
        out[a:b] = piece[a:b]
    return out * env(secs, secs * 0.25, secs * 0.4) * level


def equip(rng):
    # pulled on (swish rising), the hide stretches (creak speeding up), settles with a soft leather pat
    on = swish(rng, 0.2, 350, 900, 0.55)
    creak = leather_creak(rng, 0.22, 40, 95, 0.9)
    pat = thud(rng, 110, 0.07, 0.25, 0.7)
    return mix((on, 0, 1.0), (creak, 0.08, 1.0), (pat, 0.27, 0.6), (cloth_soft(rng), 0.27, 0.3))


def unequip(rng):
    # the hide gives (creak slowing), slides off (swish falling), and drops softly
    creak = leather_creak(rng, 0.18, 90, 35, 0.8)
    off = swish(rng, 0.26, 900, 300, 0.6)
    flop = thud(rng, 85, 0.09, 0.3, 0.6)
    return mix((creak, 0, 1.0), (off, 0.1, 1.0), (flop, 0.33, 0.5))


def fabric_swing(rng, secs, lo_from, lo_to, flutter, level=1.0):
    # a cloak swung through the air: band noise gliding in pitch, with a flapping amplitude flutter (cloth folds)
    t = t_axis(secs)
    body = swish(rng, secs, lo_from, lo_to, 1.0)
    flap = 0.55 + 0.45 * np.abs(np.sin(2 * np.pi * np.cumsum(np.linspace(flutter, flutter * .55, len(t))) / SR))
    return body * flap * level


def equip_cloth(rng):
    # thrown round the shoulders (a rising whoosh that flaps), settles with a soft heavy-cloth "fwump" and a rustle
    swing = fabric_swing(rng, 0.24, 280, 1100, 34, 0.9)
    fwump = thud(rng, 95, 0.1, 0.35, 0.6)
    settle = fft_filter(noise(0.16, rng), 500, 3200) * env(0.16, 0.01, 0.05)
    return mix((swing, 0, 1.0), (fwump, 0.2, 0.75), (settle, 0.21, 0.35), (leather_creak(rng, 0.08, 60, 40, 0.3), 0.23, 1.0))


def unequip_cloth(rng):
    # pulled off over the head (a falling whoosh that flaps) and dropped: a light cloth flop
    swing = fabric_swing(rng, 0.26, 1000, 300, 30, 0.85)
    flop = thud(rng, 80, 0.08, 0.3, 0.45)
    rustle_ = fft_filter(noise(0.12, rng), 400, 2600) * env(0.12, 0.005, 0.04)
    return mix((swing, 0, 1.0), (flop, 0.26, 0.6), (rustle_, 0.27, 0.3))


def slot_hover(rng):
    # pointer over a slot: a tiny, soft, bright "tik" - a short glassy blip and a breath of air, quiet by design
    secs = 0.07
    t = t_axis(secs)
    f0 = 2300 * rng.uniform(.97, 1.03)
    blip = (np.sin(2 * np.pi * f0 * t) + .35 * np.sin(2 * np.pi * f0 * 2.02 * t)) * np.exp(-t / 0.012) * np.clip(t / 0.0015, 0, 1)
    air = fft_filter(noise(secs, rng), 3000, 9000) * np.exp(-t / 0.008)
    return mix((fft_filter(blip, 800, 8000), 0, 0.8), (air, 0, 0.25))


def cloth_soft(rng):
    return fft_filter(noise(0.06, rng), 300, 1800) * env(0.06, 0.003, 0.02)


def count_tick(rng):
    return metal(rng, 1500 * rng.uniform(.97, 1.03), 0.04, (1, 2.9, 5.7), 0.006, 6000)


def zip_roll(rng, up):
    # "쭈룩": a number wheel spun fast - escapement clicks speeding up (or slowing down) over a gliding brass tone,
    # rising when the value goes up, sinking and darker when it goes down. One per change, not one per notch.
    secs = 0.34
    t = t_axis(secs)
    f = np.linspace(560, 1500, len(t)) if up else np.linspace(1150, 430, len(t))
    tone = np.sin(2 * np.pi * np.cumsum(f) / SR) + .3 * np.sin(2 * np.pi * np.cumsum(f * 2.01) / SR)
    shape = np.clip(t / 0.01, 0, 1) * (np.clip((secs - t) / 0.06, 0, 1))
    tone = fft_filter(tone * shape * (0.4 + 0.6 * (t / secs if up else 1 - t / secs)), 250, 5200 if up else 2600)
    clicks = []
    pos, i = 0.0, 0
    while pos < secs - 0.02:
        u = pos / secs
        ff = (900 + 1400 * u) if up else (1600 - 1000 * u)
        clicks.append((metal(rng, ff, 0.03, (1, 2.9, 5.7), 0.004, 6500 if up else 3500), pos, 0.55 + 0.35 * (u if up else 1 - u)))
        rate = (22 + 50 * u) if up else (70 - 48 * u)
        pos += 1.0 / rate
        i += 1
    return mix((tone, 0, 0.5), *clicks)


def count_up(rng):
    return zip_roll(rng, True)


def count_down(rng):
    return zip_roll(rng, False)


def downgrade(rng):
    # the chime's sad twin: two muted brass notes falling (A5 then E5), choked short, with a dull iron knock
    secs = 0.6
    t = t_axis(secs)

    def bell(f0, d):
        x = np.zeros(len(t))
        for r, pa, dd in ((1, 1, d), (2.0, 0.3, d * .5), (2.76, 0.15, d * .3)):
            x += pa * np.sin(2 * np.pi * f0 * r * t) * np.exp(-t / dd)
        return fft_filter(x * np.clip(t / 0.002, 0, 1), 150, 3200)

    knock = thud(rng, 120, 0.12, 0.3, 0.8)
    return mix((bell(880.0, 0.14), 0, 0.7), (bell(659.25, 0.2), 0.12, 0.85), (knock, 0.12, 0.4))


def upgrade_chime(rng):
    # two brass bell notes (A5 then D6), struck, damped - a small "띠링" in the D minor of the level-up bell
    secs = 0.9
    t = t_axis(secs)

    def bell(f0, d):
        x = np.zeros(len(t))
        for r, pa, dd in ((1, 1, d), (2.0, 0.4, d * .5), (2.76, 0.25, d * .35), (5.4, 0.08, d * .2)):
            x += pa * np.sin(2 * np.pi * f0 * r * t) * np.exp(-t / dd)
        return fft_filter(x * np.clip(t / 0.002, 0, 1), 200, 7000)

    strike = fft_filter(noise(0.02, rng), 1500, 6000) * env(0.02, 0.0005, 0.004)
    return mix((bell(880.0, 0.32), 0, 0.75), (strike, 0, 0.4), (bell(1174.66, 0.38), 0.11, 0.9), (strike, 0.11, 0.35))


SOUNDS = [
    ("Exp_Pickup", 3, exp_ring),
    ("Gang_Death", 2, gang_death, 2.5),
    ("UI_Stat_Up", 1, stat_up),
    ("UI_Stat_Down", 1, stat_down),
    ("UI_Equip", 2, equip),
    ("UI_Unequip", 2, unequip),
    ("UI_Count_Tick", 3, count_tick),
    ("UI_Upgrade_Chime", 1, upgrade_chime),
    ("UI_Count_Up", 1, count_up),
    ("UI_Count_Down", 1, count_down),
    ("UI_Downgrade", 1, downgrade),
    ("UI_Equip_Cloth", 2, equip_cloth),
    ("UI_Unequip_Cloth", 2, unequip_cloth),
    ("UI_Hover", 3, slot_hover),
]


def main():
    for seed, (name, count, fn, *drive) in enumerate(SOUNDS):
        for v in range(count):
            rng = np.random.default_rng(5000 + seed * 17 + v)
            x = master(fn(rng), drive=drive[0] if drive else 0.0)
            fname = f"{name}_{v + 1:02d}.wav" if count > 1 else f"{name}.wav"
            write_wav(os.path.join(OUT, fname), x)
            print(f"{fname}: {len(x) / SR:.2f} s, peak {20 * np.log10(np.max(np.abs(x)) + 1e-12):.1f} dBFS")


if __name__ == "__main__":
    main()
