"""
Behind the Gear - dark "medieval + clockwork" music, synthesized from scratch (no samples, no outside audio).
Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md  B.2

  BTG_Forest_Clockwork.wav   Forest field loop   (D dorian, 72 BPM, 20 bars ~ 66.7 s)
  BTG_Volt_Battle.wav        Volt fight loop     (D minor, 132 BPM, 24 bars ~ 43.6 s)
  BTG_Volt_Reveal_Sting.wav  title-card sting    (~4.2 s, not a loop)

Additive / FM-style synthesis, Karplus-Strong plucks and filtered noise; FFT filtering and an FFT-convolution reverb.
44.1 kHz, 16-bit, stereo. Loops: everything that rings past the loop end is crossfaded into the start (2 s, equal
power), so the loop point is seamless; the script measures the jump at the loop point.

Usage:  python Tools/Audio/synth_music.py [out_dir]     (default: Docs/ForestVoltEntrance/audio_review/music)
Requires numpy.
"""
import os, sys, wave
import numpy as np

SR = 44100
TAU = 2 * np.pi
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join("Docs", "ForestVoltEntrance", "audio_review", "music")


# ------------------------------------------------------------------ basics

def midi(n):
    return 440.0 * 2 ** ((n - 69) / 12.0)


def tt(seconds):
    return np.arange(int(round(seconds * SR))) / SR


def fft_filter(x, lo=None, hi=None, order=2):
    """Static Butterworth-like magnitude filter applied in the frequency domain (zero phase)."""
    n = len(x)
    size = 1 << int(np.ceil(np.log2(n + 1)))
    spectrum = np.fft.rfft(x, size)
    f = np.fft.rfftfreq(size, 1 / SR)
    gain = np.ones_like(f)
    if hi:
        gain *= 1 / np.sqrt(1 + (f / hi) ** (2 * order))
    if lo:
        gain *= 1 / np.sqrt(1 + (lo / np.maximum(f, 1e-3)) ** (2 * order))
    return np.fft.irfft(spectrum * gain, size)[:n]


def add(buffer, signal, at, gain=1.0, pan=0.0):
    """Mix a mono signal into a stereo buffer at time `at` (seconds), constant-power pan (-1 left .. 1 right)."""
    start = int(round(at * SR))
    if start >= buffer.shape[1]:
        return
    end = min(buffer.shape[1], start + len(signal))
    part = signal[: end - start] * gain
    left = np.cos((pan + 1) * np.pi / 4)
    right = np.sin((pan + 1) * np.pi / 4)
    buffer[0, start:end] += part * left * 1.4142
    buffer[1, start:end] += part * right * 1.4142


def envelope(n, attack, release, hold=None):
    """Linear attack, flat hold, cosine release, in seconds; n samples."""
    e = np.ones(n)
    a = int(attack * SR)
    r = int(release * SR)
    if a > 0:
        e[:a] = np.linspace(0, 1, a)
    if r > 0:
        r = min(r, n)
        e[n - r:] *= 0.5 * (1 + np.cos(np.linspace(0, np.pi, r)))
    return e


def bowed(freq, seconds, cutoff, vibrato=0.004, harmonics=28, seed=0, detune=0.0, bow_noise=0.02):
    """Band-limited sawtooth by additive synthesis whose harmonics roll off above `cutoff` (a number or an array over
    time), with slow vibrato and a little bow noise: a dark cello / low string voice."""
    rng = np.random.default_rng(seed)
    t = tt(seconds)
    f = freq * (1 + detune)
    vib = 1 + vibrato * np.sin(TAU * (4.8 + rng.random()) * t + rng.random() * TAU)
    phase = TAU * np.cumsum(f * vib) / SR
    fc = np.broadcast_to(np.asarray(cutoff, dtype=float), t.shape)
    out = np.zeros_like(t)
    for k in range(1, harmonics + 1):
        if k * f > SR * 0.45:
            break
        out += np.sin(k * phase + rng.random() * 0.3) / k / np.sqrt(1 + (k * f / fc) ** 4)
    if bow_noise:
        noise = fft_filter(rng.standard_normal(len(t)), lo=freq * 2, hi=freq * 8)
        out += noise * bow_noise * np.std(out) / max(np.std(noise), 1e-9)
    return out


def pluck(freq, seconds, damping=0.9965, brightness=0.45, seed=0):
    """Karplus-Strong string, darkened: a lute / harp pluck."""
    rng = np.random.default_rng(seed)
    period = max(2, int(round(SR / freq)))
    n = int(seconds * SR)
    burst = fft_filter(rng.uniform(-1, 1, period * 4), hi=freq * 6)[:period]
    out = np.zeros(n)
    buf = list(burst)
    blend = 0.5 + brightness * 0.5
    for i in range(n):
        first = buf[i % period]
        nxt = buf[(i + 1) % period]
        out[i] = first
        buf[i % period] = damping * (blend * first + (1 - blend) * nxt)
    out = fft_filter(out, lo=freq * 0.7, hi=3200)
    return out * envelope(n, 0.002, 0.25)


def metal(freq, seconds, ratios, amps, decays, seed=0, click=0.3):
    """Inharmonic struck metal (anvil, gear, bell, casing) with a short noise transient."""
    rng = np.random.default_rng(seed)
    t = tt(seconds)
    out = np.zeros_like(t)
    for r, a, d in zip(ratios, amps, decays):
        out += a * np.sin(TAU * freq * r * (1 + rng.uniform(-0.003, 0.003)) * t + rng.random() * TAU) * np.exp(-t / d)
    if click:
        burst = rng.standard_normal(len(t)) * np.exp(-t / 0.003)
        out += click * fft_filter(burst, lo=freq, hi=freq * 6)
    return out


def drum(start_hz, end_hz, seconds, decay, noise=0.3, noise_hi=1500, seed=0):
    """Pitched skin drum: falling sine plus a short filtered noise slap."""
    rng = np.random.default_rng(seed)
    t = tt(seconds)
    freq = end_hz + (start_hz - end_hz) * np.exp(-t / 0.045)
    body = np.sin(TAU * np.cumsum(freq) / SR) * np.exp(-t / decay)
    slap = fft_filter(rng.standard_normal(len(t)), lo=60, hi=noise_hi) * np.exp(-t / 0.03)
    return body + noise * slap / max(np.max(np.abs(slap)), 1e-9)


def reverb(stereo, seconds=2.4, wet=0.25, seed=1, darkness=3500):
    """Convolution with decaying, darkened stereo noise (a stone-hall tail)."""
    rng = np.random.default_rng(seed)
    n = int(seconds * SR)
    t = np.arange(n) / SR
    out = np.zeros((2, stereo.shape[1] + n))
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 6.9 / seconds)
        ir[: int(0.012 * SR)] = 0  # pre-delay
        ir = fft_filter(ir, lo=120, hi=darkness)
        ir /= np.sqrt(np.sum(ir ** 2))
        size = 1 << int(np.ceil(np.log2(stereo.shape[1] + n)))
        wet_sig = np.fft.irfft(np.fft.rfft(stereo[ch], size) * np.fft.rfft(ir, size), size)[: stereo.shape[1] + n]
        out[ch, : stereo.shape[1]] += stereo[ch]
        out[ch] += wet * wet_sig
    return out


# ------------------------------------------------------------------ mastering

def master(stereo, target_rms_db, ceiling_db=-1.0):
    """Scale to a target RMS, soft-limit the peaks, never exceed the ceiling."""
    rms = np.sqrt(np.mean(stereo ** 2))
    stereo = stereo * (10 ** (target_rms_db / 20) / max(rms, 1e-12))
    ceiling = 10 ** (ceiling_db / 20)
    knee = ceiling * 0.7
    mag = np.abs(stereo)
    over = mag > knee
    mag[over] = knee + (ceiling - knee) * np.tanh((mag[over] - knee) / (ceiling - knee))
    stereo = np.sign(stereo) * mag
    peak = np.max(np.abs(stereo))
    if peak > ceiling:
        stereo *= ceiling / peak
    return stereo


def loop_seamless(stereo, loop_samples, fade_seconds=2.0):
    """Everything after the loop end (the musical continuation plus reverb tails) crossfades into the start."""
    x = int(fade_seconds * SR)
    out = stereo[:, :loop_samples].copy()
    tail = stereo[:, loop_samples: loop_samples + x]
    if tail.shape[1] < x:
        tail = np.pad(tail, ((0, 0), (0, x - tail.shape[1])))
    u = np.linspace(0, 1, x)
    fade_in, fade_out = np.sin(u * np.pi / 2), np.cos(u * np.pi / 2)
    out[:, :x] = out[:, :x] * fade_in + tail * fade_out
    return out


def write_wav(path, stereo):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = np.clip(stereo.T, -1, 1)
    pcm = (data * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def report(name, stereo, loop=False):
    rms = 20 * np.log10(np.sqrt(np.mean(stereo ** 2)))
    peak = 20 * np.log10(np.max(np.abs(stereo)))
    line = f"{name}: {stereo.shape[1] / SR:.2f} s, peak {peak:.1f} dBFS, RMS {rms:.1f} dBFS"
    if loop:
        step = np.abs(np.diff(stereo, axis=1))
        typical = np.percentile(step, 99.9)
        seam = np.max(np.abs(stereo[:, 0] - stereo[:, -1]))
        line += f", loop seam jump {seam:.4f} (99.9th pct sample step {typical:.4f}) -> {'OK' if seam <= typical else 'CHECK'}"
    print(line)
    return line


# ------------------------------------------------------------------ Forest: clockwork in the dark wood

def forest():
    bpm, bars = 72, 20
    beat = 60 / bpm
    bar = beat * 4
    loop_s = bars * bar
    total = loop_s + 4.0
    mix = np.zeros((2, int(total * SR)))
    rng = np.random.default_rng(72)

    # Low cello drone D2 + A2, the filter breathing over 16 s; slightly detuned left / right.
    t = tt(total)
    breath = 420 + 260 * (0.5 + 0.5 * np.sin(TAU * t / 16.0 - np.pi / 2))
    for note, gain in ((38, 0.55), (45, 0.32)):
        for pan, det, seed in ((-0.35, -0.0012, 1), (0.35, 0.0012, 2)):
            voice = bowed(midi(note), total, breath, vibrato=0.0025, seed=seed + note, detune=det, bow_noise=0.015)
            swell = 0.85 + 0.15 * np.sin(TAU * t / 9.0 + seed)
            add(mix, voice * swell, 0, gain * 0.5, pan)

    # A slow cello line above it (half to whole notes), D dorian, legato.
    line = [(62, 2), (65, 2), (64, 2), (60, 2), (62, 4), (57, 2), (59, 2), (60, 2), (64, 2), (62, 4),
            (57, 2), (58, 1), (60, 1), (62, 4)]
    at = 0.0
    while at < total:
        for note, beats in line:
            if at >= total:
                break
            length = beats * beat * 2
            voice = bowed(midi(note - 12), length + 0.9, 900, vibrato=0.005, seed=int(at * 10), bow_noise=0.03)
            voice *= envelope(len(voice), 0.7, 0.9)
            add(mix, voice, at, 0.16, -0.1)
            at += length

    # Clockwork: tick-tock on every beat, very quiet, with a "broken clock" missing / stuttering beat now and then.
    skip = {(5, 2), (11, 3), (17, 1)}
    stutter = {(8, 3), (14, 0)}
    for b in range(int(total / bar) + 1):
        for k in range(4):
            if (b % bars, k) in skip:
                continue
            at = b * bar + k * beat
            tock = k % 2 == 1
            tick = metal(2350 * (0.84 if tock else 1.0), 0.09, [1, 1.62, 2.31], [1, .5, .25], [.012, .009, .006],
                         seed=b * 4 + k, click=0.6)
            tick = fft_filter(tick, hi=5200)
            add(mix, tick, at, 0.035, 0.45 if tock else 0.3)
            if (b % bars, k) in stutter:
                add(mix, tick, at + beat * 0.22, 0.022, 0.4)

    # Gear ratchet every 4 bars, on the last beat (very quiet).
    for b in range(3, int(total / bar) + 1, 4):
        at = b * bar + 3 * beat
        for i in range(9):
            click = metal(1750, 0.04, [1, 1.7, 2.6], [1, .5, .3], [.006, .004, .003], seed=900 + b * 10 + i, click=0.8)
            add(mix, fft_filter(click, hi=4500), at + i * 0.034, 0.02, -0.5)

    # Lute / harp phrase, D minor (dorian colour), every 8 bars, darker each time it repeats.
    phrases = [
        [(57, 1), (60, 1), (62, 1), (64, 1), (65, 2), (64, 1), (62, 1), (57, 4)],
        [(57, 1), (62, 1), (65, 1), (64, 1), (62, 2), (60, 1), (59, 1), (62, 4)],
        [(62, 1), (60, 1), (57, 1), (55, 1), (57, 2), (53, 1), (55, 1), (50, 4)],
    ]
    for p, start_bar in enumerate(range(0, int(total / bar) + 1, 8)):
        at = start_bar * bar + beat * 0.5
        for i, (note, beats) in enumerate(phrases[p % len(phrases)]):
            length = beats * beat * 0.5
            string = pluck(midi(note), 2.2, damping=0.9962, brightness=0.35, seed=start_bar * 20 + i)
            add(mix, string, at, 0.32, -0.25 + 0.05 * (i % 3))
            at += length

    # A distant anvil every 16 bars (and once in between), far away: dull and in the reverb.
    for at in (2 * bar, 12 * bar + 2 * beat, 18 * bar):
        anvil = metal(310, 3.0, [1, 2.76, 5.40, 8.93], [1, .6, .35, .2], [1.4, .9, .5, .3], seed=int(at), click=0.5)
        add(mix, fft_filter(anvil, hi=2400), at, 0.12, 0.15)

    mix = reverb(mix, seconds=3.2, wet=0.32, darkness=3200)
    mix = fft_filter_stereo(mix, lo=35)
    out = loop_seamless(mix, int(loop_s * SR))
    return master(out, -16.5)


# ------------------------------------------------------------------ Volt fight: iron and powder

def bolt_clack(seed):
    """Rifle bolt "click-clack" used as percussion: a gritty slide then two metal clacks."""
    rng = np.random.default_rng(seed)
    slide = fft_filter(rng.standard_normal(int(0.07 * SR)), lo=900, hi=3800) * np.linspace(0.2, 1, int(0.07 * SR))
    clack = metal(1380, 0.18, [1, 1.66, 2.61, 3.9], [1, .7, .4, .2], [.03, .022, .014, .01], seed=seed, click=1.2)
    clack2 = metal(1050, 0.16, [1, 1.7, 2.5], [1, .6, .3], [.025, .02, .012], seed=seed + 1, click=1.0)
    out = np.zeros(int(0.32 * SR))
    out[: len(slide)] += slide * 0.25
    o = int(0.07 * SR)
    out[o: o + len(clack)] += clack[: len(out) - o]
    o2 = int(0.15 * SR)
    out[o2: o2 + len(clack2)] += clack2[: len(out) - o2] * 0.8
    return fft_filter(out, lo=150, hi=6000)


def brass_stab(notes, seconds, seed, open_hz=2200):
    """Short low brass chord: saws whose filter opens fast and closes (bwaap), slight growl."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    cutoff = 300 + open_hz * np.exp(-t / 0.09) * (1 - np.exp(-t / 0.012))
    out = np.zeros(n)
    for i, note in enumerate(notes):
        for det in (-0.004, 0.004):
            out += bowed(midi(note), seconds, cutoff, vibrato=0.002, harmonics=30, seed=seed + i * 7, detune=det, bow_noise=0.0)
    out *= envelope(n, 0.012, 0.12)
    return out / len(notes)


def volt_battle():
    bpm, bars = 132, 24
    beat = 60 / bpm
    bar = beat * 4
    loop_s = bars * bar
    total = loop_s + 4.0
    mix = np.zeros((2, int(total * SR)))
    nbars = int(total / bar) + 1

    def chord_for(b):
        b %= bars
        if b < 8: return [50, 53, 57]        # Dm
        if b < 12: return [43, 46, 50]       # Gm
        if b < 16: return [45, 48, 52]       # Am
        return [50, 53, 57]                  # Dm

    # Low string staccato ostinato D-F-E-D in eighths (octave doubled), accents on the beat.
    pattern = [38, 41, 40, 38]
    eighth = beat / 2
    for b in range(nbars):
        for i in range(8):
            at = b * bar + i * eighth
            note = pattern[i % 4]
            accent = 1.0 if i % 2 == 0 else 0.7
            length = eighth * 0.85
            for octave, gain, pan in ((0, 1.0, -0.15), (12, 0.45, 0.15)):
                v = bowed(midi(note + octave), length + 0.05, 1300 if octave == 0 else 1800, vibrato=0.0, seed=b * 16 + i + octave, bow_noise=0.04)
                v *= envelope(len(v), 0.006, 0.06) * np.exp(-np.arange(len(v)) / SR / 0.16)
                add(mix, v, at, 0.22 * gain * accent, pan)

    # Big drum on 1 and 3 (+ the "and" of 4 every other bar); frame drum on 2 and 4; a 16th fill every 8 bars.
    for b in range(nbars):
        for k in (0, 2):
            add(mix, drum(105, 47, 0.7, 0.42, noise=0.35, noise_hi=1100, seed=b * 4 + k), b * bar + k * beat, 0.55, 0)
        if b % 2 == 1:
            add(mix, drum(100, 50, 0.6, 0.35, noise=0.3, noise_hi=1100, seed=500 + b), b * bar + 3.5 * beat, 0.38, 0)
        for k in (1, 3):
            add(mix, drum(210, 150, 0.35, 0.16, noise=0.6, noise_hi=2600, seed=700 + b * 4 + k), b * bar + k * beat, 0.26, 0.25)
        if b % 8 == 7:
            for s in range(4):
                add(mix, drum(230, 160, 0.25, 0.1, noise=0.7, noise_hi=3000, seed=900 + b * 8 + s), b * bar + 3 * beat + s * beat / 4, 0.18 + 0.04 * s, -0.25)

    # Rifle bolt "click-clack" as percussion: every 2 bars on beat 4 (the gun motif).
    for b in range(1, nbars, 2):
        add(mix, bolt_clack(1000 + b), b * bar + 3 * beat, 0.36, 0.35)

    # Anvil every 4 bars on 1; a chain rattle at the end of every 8 bars.
    for b in range(0, nbars, 4):
        anvil = metal(392, 1.6, [1, 2.76, 5.40, 8.93], [1, .55, .3, .15], [.7, .45, .25, .15], seed=2000 + b, click=0.9)
        add(mix, fft_filter(anvil, hi=4200), b * bar, 0.2, -0.3)
    rng = np.random.default_rng(3)
    for b in range(7, nbars, 8):
        start = b * bar + 2 * beat
        for i in range(12):
            link = metal(rng.uniform(1300, 2100), 0.08, [1, 1.9, 2.8], [1, .4, .2], [.02, .012, .008], seed=3000 + b * 20 + i, click=0.9)
            add(mix, fft_filter(link, hi=4800), start + i * rng.uniform(0.018, 0.05), 0.05, rng.uniform(-0.6, 0.6))

    # Low brass stabs (minor triads) on 1 every 2 bars, plus a pickup on the "and" of 2 in the second half.
    for b in range(nbars):
        chord = chord_for(b)
        if b % 2 == 0 and (b % bars) >= 2:
            add(mix, brass_stab(chord, 0.42, seed=4000 + b), b * bar, 0.42, 0.05)
        if (b % bars) >= 12 and b % 2 == 1:
            add(mix, brass_stab(chord, 0.22, seed=4500 + b, open_hz=1600), b * bar + 1.5 * beat, 0.3, -0.05)

    # Steam hiss every 8 bars.
    for b in range(4, nbars, 8):
        n = int(1.1 * SR)
        rng2 = np.random.default_rng(6000 + b)
        steam = fft_filter(rng2.standard_normal(n), lo=1600, hi=6500) * np.exp(-np.arange(n) / SR / 0.35) * envelope(n, 0.04, 0.3)
        add(mix, steam, b * bar + 2 * beat, 0.05, 0.55)

    # Sub drone on D for weight.
    t = tt(total)
    sub = 0.6 * np.sin(TAU * midi(26) * t) + 0.25 * np.sin(TAU * midi(38) * t)
    add(mix, sub, 0, 0.1, 0)

    mix = reverb(mix, seconds=1.8, wet=0.2, darkness=4000)
    mix = fft_filter_stereo(mix, lo=28)
    out = loop_seamless(mix, int(loop_s * SR))
    return master(out, -14.5)


# ------------------------------------------------------------------ reveal sting

def reveal_sting():
    total = 4.6
    mix = np.zeros((2, int(total * SR)))
    rng = np.random.default_rng(11)

    # Low boom.
    boom = drum(70, 32, 2.5, 0.9, noise=0.45, noise_hi=700, seed=1)
    add(mix, boom, 0.0, 0.9, 0)

    # Brass D minor crescendo, swelling into the title.
    n = int(2.6 * SR)
    t = np.arange(n) / SR
    cutoff = 250 + 1700 * np.clip(t / 1.5, 0, 1) ** 2
    brass = np.zeros(n)
    for i, note in enumerate([38, 50, 53, 57]):
        for det in (-0.005, 0.0, 0.005):
            brass += bowed(midi(note), 2.6, cutoff, vibrato=0.003, harmonics=30, seed=20 + i * 5, detune=det, bow_noise=0.0)
    swell = np.clip(t / 1.5, 0, 1) ** 1.8
    swell[t > 1.5] = 1.0
    brass *= swell * envelope(n, 0.0, 0.9)
    add(mix, brass, 0.1, 0.12, 0)

    # A low tower bell at the peak.
    bell = metal(midi(38) * 2, 3.0, [0.5, 1, 1.19, 1.5, 2.0, 2.52, 3.0], [.6, 1, .5, .45, .35, .2, .12],
                 [2.2, 1.8, 1.2, 1.0, .7, .5, .35], seed=3, click=0.2)
    add(mix, fft_filter(bell, hi=3800), 1.6, 0.32, -0.1)

    # Gunshot with its echo rolling away across the wood.
    shot_n = int(0.25 * SR)
    shot = fft_filter(rng.standard_normal(shot_n), lo=180, hi=5000) * np.exp(-np.arange(shot_n) / SR / 0.035)
    shot += 0.8 * drum(160, 60, 0.25, 0.08, noise=0.0, seed=5)
    for i, delay in enumerate([0.0, 0.31, 0.62, 0.95, 1.3]):
        echo = fft_filter(shot, hi=5000 / (1 + i * 1.4))
        add(mix, echo, 1.6 + delay, 0.55 * (0.48 ** i), (-0.4 if i % 2 else 0.4) * (i > 0))

    mix = reverb(mix, seconds=2.6, wet=0.3, darkness=3000)[:, : int(total * SR)]
    fade = int(0.4 * SR)
    mix[:, -fade:] *= np.linspace(1, 0, fade)
    return master(mix, -15.0)


def fft_filter_stereo(stereo, lo=None, hi=None):
    return np.vstack([fft_filter(stereo[0], lo, hi), fft_filter(stereo[1], lo, hi)])


if __name__ == "__main__":
    lines = []
    for name, build, loop in (("BTG_Forest_Clockwork.wav", forest, True),
                              ("BTG_Volt_Battle.wav", volt_battle, True),
                              ("BTG_Volt_Reveal_Sting.wav", reveal_sting, False)):
        audio = build()
        write_wav(os.path.join(OUT, name), audio)
        lines.append(report(name, audio, loop))
    with open(os.path.join(OUT, "_levels.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
