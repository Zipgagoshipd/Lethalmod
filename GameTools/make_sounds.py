"""
Synthesises the game's sound effects and ambience (numpy + scipy) into Game/Assets/Resources/Audio/<name>.bytes
(16-bit mono WAV). The monsters' voices are the user's own recordings from the mods and are not touched here.

usage: python3 make_sounds.py [name ...]
"""
import io
import os
import sys
import wave

import numpy as np
from scipy import signal

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "Audio")
R = np.random.default_rng(1234)


# ====================================================================== building blocks

def t_(dur):
    return np.arange(int(dur * SR)) / SR


def white(dur, rng=R):
    return rng.standard_normal(int(dur * SR))


def pink(dur, rng=R):
    n = int(dur * SR)
    f = np.fft.rfftfreq(n, 1 / SR)
    f[0] = 1
    spec = (rng.standard_normal(len(f)) + 1j * rng.standard_normal(len(f))) / np.sqrt(f)
    x = np.fft.irfft(spec, n)
    return x / (np.std(x) + 1e-9)


def brown(dur, rng=R):
    n = int(dur * SR)
    f = np.fft.rfftfreq(n, 1 / SR)
    f[0] = 1
    spec = (rng.standard_normal(len(f)) + 1j * rng.standard_normal(len(f))) / f
    x = np.fft.irfft(spec, n)
    return x / (np.std(x) + 1e-9)


def bp(x, lo, hi, order=2):
    sos = signal.butter(order, [lo, min(hi, SR / 2 - 100)], btype="band", fs=SR, output="sos")
    return signal.sosfilt(sos, x)


def lp(x, f, order=2):
    sos = signal.butter(order, min(f, SR / 2 - 100), btype="low", fs=SR, output="sos")
    return signal.sosfilt(sos, x)


def hp(x, f, order=2):
    sos = signal.butter(order, f, btype="high", fs=SR, output="sos")
    return signal.sosfilt(sos, x)


def reson(x, f, q):
    b, a = signal.iirpeak(f, q, fs=SR)
    return signal.lfilter(b, a, x)


def env_exp(n, decay, attack=0.002):
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-t / decay)


def pad(x, dur):
    n = int(dur * SR)
    if len(x) >= n:
        return x[:n]
    return np.concatenate([x, np.zeros(n - len(x))])


def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[:len(p)] += p
    return out


def at(x, t0, total=None):
    """Delay a sound by t0 seconds."""
    z = np.zeros(int(t0 * SR))
    y = np.concatenate([z, x])
    return pad(y, total) if total else y


def modal(freqs, decays, amps, dur, rng=R, strike=0.003):
    """Sum of exponentially decaying sinusoids (wood, metal, glass, ceramic)."""
    t = t_(dur)
    out = np.zeros(len(t))
    for f, d, a in zip(freqs, decays, amps):
        ph = rng.uniform(0, 2 * np.pi)
        out += a * np.sin(2 * np.pi * f * t + ph) * np.exp(-t / d)
    exc = lp(white(strike + 0.001, rng), 6000) * np.hanning(int((strike + 0.001) * SR))
    out[:len(exc)] += exc * 0.3
    return out * np.clip(t / 0.0008, 0, 1)


def stickslip(dur, rate0, rate1, res, rng=R, jitter=0.25, amp_curve=None):
    """Creak: a pulse train (stick-slip friction) whose rate glides, through wooden resonances."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    rate = np.interp(t, [0, dur * 0.3, dur * 0.7, dur], [rate0, (rate0 + rate1) / 2 * (1 + rng.uniform(-0.2, 0.2)), rate1, rate1 * 0.8])
    phase = np.cumsum(rate * (1 + jitter * rng.standard_normal(n) * 0.2) / SR)
    pulses = np.zeros(n)
    idx = np.nonzero(np.diff(np.floor(phase)) > 0)[0]
    pulses[idx] = rng.uniform(0.5, 1.0, len(idx))
    pulses = lp(pulses, 5000)
    out = np.zeros(n)
    for (f, q, g) in res:
        out += reson(pulses, f, q) * g
    e = amp_curve(t) if amp_curve else np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 0.6
    return out * e


def norm(x, peak=0.9):
    m = np.max(np.abs(x)) + 1e-9
    return x / m * peak


def fade(x, fin=0.003, fout=0.02):
    n = len(x)
    a, b = int(fin * SR), int(fout * SR)
    if a > 0:
        x[:a] *= np.linspace(0, 1, a)
    if b > 0:
        x[-b:] *= np.linspace(1, 0, b)
    return x


def loopable(x, xfade=0.5):
    """Crossfade the tail into the head so the clip loops without a click."""
    n = int(xfade * SR)
    head, tail = x[:n].copy(), x[-n:].copy()
    w = np.linspace(0, 1, n)
    y = x[:-n].copy()
    y[:n] = head * w + tail * (1 - w)
    return y


def save(name, x, peak=0.9, loop=False):
    x = np.asarray(x, dtype=np.float64)
    if not loop:
        x = fade(x.copy())
    x = norm(x, peak)
    pcm = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    os.makedirs(OUT, exist_ok=True)
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    with open(os.path.join(OUT, name + ".bytes"), "wb") as f:
        f.write(buf.getvalue())


# ====================================================================== impacts & foley

def thud(dur=0.25, f=90, rng=R, bright=600):
    n = int(dur * SR)
    body = np.sin(2 * np.pi * f * t_(dur) * np.exp(-t_(dur) * 6)) * env_exp(n, 0.07)
    noise = lp(white(dur, rng), bright) * env_exp(n, 0.025)
    return body * 0.8 + noise * 0.5


def wood_knock(rng, dur=0.3, base=None, decay=0.05):
    base = base or rng.uniform(170, 260)
    fr = [base, base * 2.43, base * 4.1, base * 6.7]
    return modal(fr, [decay, decay * 0.6, decay * 0.4, decay * 0.25], [1, 0.6, 0.35, 0.2], dur, rng)


def metal_ping(rng, dur=0.8, base=None, n=6, decay=0.4):
    base = base or rng.uniform(1800, 3200)
    ratios = [1, 2.76, 5.4, 8.93, 13.3, 18.6][:n]
    fr = [base * r * rng.uniform(0.98, 1.02) for r in ratios]
    return modal(fr, [decay / (1 + i * 0.6) for i in range(n)], [1 / (1 + i * 0.7) for i in range(n)], dur, rng)


def make_steps():
    for i in range(6):
        rng = np.random.default_rng(100 + i)
        # wood: soft heel thud + board resonance, sometimes a tiny creak
        x = thud(0.22, rng.uniform(70, 95), rng, 900) * 0.8 + wood_knock(rng, 0.22, rng.uniform(140, 210), 0.03) * 0.35
        if i % 3 == 0:
            x = mix(x, at(stickslip(0.12, 60, 90, [(700, 8, 1), (1400, 10, 0.5)], rng) * 0.08, 0.03))
        save(f"step_wood_{i}", x, 0.6)
        # tile: sharper heel click
        x = thud(0.15, rng.uniform(110, 140), rng, 2500) * 0.6 + modal([rng.uniform(900, 1300), rng.uniform(2300, 3000)], [0.02, 0.012], [0.5, 0.25], 0.15, rng)
        save(f"step_tile_{i}", x, 0.55)
        # carpet: muffled
        x = lp(thud(0.18, rng.uniform(60, 80), rng, 400), 500)
        save(f"step_carpet_{i}", x, 0.4)
        # concrete: grit scuff
        scuff = bp(white(0.12, rng), 1800, 6000) * env_exp(int(0.12 * SR), 0.03)
        x = mix(thud(0.16, rng.uniform(80, 110), rng, 1500) * 0.6, scuff * 0.35)
        save(f"step_concrete_{i}", x, 0.55)


WOOD_RES = [(520, 9, 1.0), (1150, 11, 0.7), (2100, 14, 0.35), (3400, 18, 0.15)]


def make_creaks():
    for i in range(4):
        rng = np.random.default_rng(200 + i)
        d = rng.uniform(0.35, 0.7)
        x = stickslip(d, rng.uniform(25, 45), rng.uniform(80, 160), [(f * rng.uniform(0.85, 1.15), q, g) for f, q, g in WOOD_RES], rng)
        save(f"creak_{i}", x, 0.7)
    rng = np.random.default_rng(250)
    x = stickslip(0.5, 30, 60, [(f * 0.8, q, g) for f, q, g in WOOD_RES], rng)
    save("rocker_creak", x, 0.5)


def latch(rng, dur=0.12):
    return metal_ping(rng, dur, rng.uniform(2500, 3500), 4, 0.02) * 0.6 + hp(white(dur, rng), 3000) * env_exp(int(dur * SR), 0.004) * 0.3


def make_doors():
    for i in range(3):
        rng = np.random.default_rng(300 + i)
        d = rng.uniform(0.9, 1.4)
        creak = stickslip(d, rng.uniform(18, 30), rng.uniform(60, 120), [(f * rng.uniform(0.8, 1.0), q, g) for f, q, g in WOOD_RES], rng)
        x = mix(latch(rng) * 0.5, at(creak * 0.8, 0.08))
        save(f"door_open_{i}", x, 0.75)
    for i in range(2):
        rng = np.random.default_rng(320 + i)
        x = mix(wood_knock(rng, 0.5, rng.uniform(85, 110), 0.09) * 0.9, thud(0.4, 60, rng, 700) * 0.8, at(latch(rng) * 0.6, 0.02))
        save(f"door_close_{i}", x, 0.8)
    rng = np.random.default_rng(330)
    x = np.zeros(int(0.7 * SR))
    for k in range(4):
        x = mix(x, at(latch(rng) * rng.uniform(0.5, 1), k * 0.11 + rng.uniform(0, 0.03)))
    x = mix(x, at(thud(0.3, 70, rng, 600) * 0.6, 0.45))
    save("door_locked", x, 0.7)
    x = np.zeros(int(1.2 * SR))
    for k in range(7):
        x = mix(x, at(latch(rng) * rng.uniform(0.6, 1), k * 0.08 + rng.uniform(0, 0.03)))
        x = mix(x, at(wood_knock(rng, 0.25, 95, 0.06) * 0.7, k * 0.16))
    save("door_rattle", x, 0.85)
    x = stickslip(2.6, 12, 45, [(f * 0.65, q, g) for f, q, g in WOOD_RES], rng)
    x = mix(x * 0.8, thud(0.6, 45, rng, 300) * 0.7)
    save("door_heavy", x, 0.85)
    for name, d in (("cabinet_open", 0.45), ("cabinet_close", 0.3)):
        rng = np.random.default_rng(hash(name) % 1000)
        if name == "cabinet_open":
            x = mix(latch(rng) * 0.3, at(stickslip(d, 40, 90, [(f * 1.4, q, g) for f, q, g in WOOD_RES], rng) * 0.6, 0.03))
        else:
            x = mix(wood_knock(rng, 0.25, 220, 0.04), latch(rng) * 0.3)
        save(name, x, 0.6)
    for name in ("drawer_open", "drawer_close"):
        rng = np.random.default_rng(hash(name) % 1000)
        d = 0.38
        n = int(d * SR)
        slide = bp(white(d, rng), 700, 2600) * (0.6 + 0.4 * np.sin(2 * np.pi * 23 * t_(d)) ** 2) * np.sin(np.pi * np.arange(n) / n) ** 0.5
        knock = wood_knock(rng, 0.2, 240, 0.03)
        x = mix(slide * 0.35, at(knock * 0.7, d - 0.05)) if name == "drawer_close" else mix(knock * 0.3, at(slide * 0.35, 0.02))
        save(name, x, 0.55)


def make_locks():
    rng = np.random.default_rng(400)
    x = np.zeros(int(0.6 * SR))
    for k in range(5):
        x = mix(x, at(metal_ping(rng, 0.2, rng.uniform(1800, 2600), 5, 0.05) * rng.uniform(0.4, 0.9), k * 0.09 + rng.uniform(0, 0.02)))
    save("lock_rattle", x, 0.7)
    x = mix(wood_knock(rng, 0.4, 120, 0.06), at(wood_knock(rng, 0.4, 125, 0.06) * 0.8, 0.18))
    save("plank_knock", x, 0.7)
    x = np.zeros(int(0.7 * SR))
    for k in range(6):
        x = mix(x, at(metal_ping(rng, 0.12, rng.uniform(3000, 4200), 4, 0.015) * 0.5, 0.05 + k * 0.08))
    grind = bp(white(0.5, rng), 2000, 6000) * env_exp(int(0.5 * SR), 0.25, 0.1) * 0.15
    save("lock_turn", mix(x, at(grind, 0.05)), 0.6)
    x = mix(metal_ping(rng, 0.6, 700, 5, 0.12) * 0.7, thud(0.3, 90, rng, 1500) * 0.6)
    save("lock_clunk", x, 0.75)
    x = np.zeros(int(1.4 * SR))
    for k in range(26):
        tk = 0.02 + (k / 26) ** 1.4 * 0.9 + rng.uniform(0, 0.04)
        x = mix(x, at(metal_ping(rng, 0.25, rng.uniform(2200, 4500), 4, 0.04) * rng.uniform(0.2, 0.7), tk))
    x = mix(x, at(thud(0.4, 75, rng, 900) * 0.7, 0.95))
    save("chain_fall", x, 0.85)
    # nail screech + wood crack + board falling
    d = 0.9
    t = t_(d)
    f = np.interp(t, [0, d], [1700, 2600]) * (1 + 0.03 * np.sin(2 * np.pi * 9 * t))
    screech = np.sin(2 * np.pi * np.cumsum(f) / SR) * env_exp(len(t), 0.5, 0.05) * 0.5
    screech = mix(screech, bp(white(d, rng), 1500, 4000) * env_exp(len(t), 0.4, 0.05) * 0.2)
    crack = hp(white(0.08, rng), 800) * env_exp(int(0.08 * SR), 0.015)
    x = mix(screech, at(crack * 0.9, 0.7), at(mix(wood_knock(rng, 0.5, 130, 0.08), thud(0.4, 70, rng, 800)), 1.0))
    save("plank_pry", x, 0.9)


def make_items():
    for i in range(3):
        rng = np.random.default_rng(500 + i)
        save(f"key_drop_{i}", mix(metal_ping(rng, 0.6, rng.uniform(3500, 5000), 5, 0.12), at(metal_ping(rng, 0.4, rng.uniform(3500, 5000), 4, 0.08) * 0.5, 0.09)), 0.6)
        save(f"metal_drop_{i}", mix(metal_ping(rng, 0.8, rng.uniform(800, 1200), 6, 0.2) * 0.7, thud(0.3, 80, rng, 1200)), 0.8)
        save(f"wood_drop_{i}", mix(wood_knock(rng, 0.35, rng.uniform(150, 230), 0.05), thud(0.25, 85, rng, 1000) * 0.7), 0.7)
        save(f"ceramic_knock_{i}", mix(modal([rng.uniform(1500, 2200), rng.uniform(3600, 4800), rng.uniform(6500, 8000)], [0.05, 0.03, 0.02], [1, 0.5, 0.3], 0.3, rng), thud(0.2, 120, rng, 2000) * 0.4), 0.6)
        save(f"soft_drop_{i}", lp(thud(0.25, 70, rng, 500), 600), 0.5)
        # wet splat
        d = 0.45
        sq = bp(white(d, rng), 300, 2500) * env_exp(int(d * SR), 0.08) * (1 + 0.5 * np.sin(2 * np.pi * 37 * t_(d)))
        save(f"splat_{i}", mix(reson(sq, 700, 3) * 0.6, thud(0.3, 65, rng, 500)), 0.75)
        # breaking: crash + shards
        x = hp(white(0.25, rng), 1200) * env_exp(int(0.25 * SR), 0.05) * 0.8
        for k in range(18):
            x = mix(x, at(modal([rng.uniform(2500, 7000)], [rng.uniform(0.02, 0.08)], [1], 0.15, rng) * rng.uniform(0.1, 0.5), rng.uniform(0, 0.5) ** 1.5))
        save(f"ceramic_break_{i}", mix(x, thud(0.3, 110, rng, 2500) * 0.5), 0.9)
        x = hp(white(0.3, rng), 2500) * env_exp(int(0.3 * SR), 0.06)
        for k in range(30):
            x = mix(x, at(modal([rng.uniform(4000, 10000), rng.uniform(4000, 10000)], [rng.uniform(0.04, 0.15)] * 2, [1, 0.5], 0.3, rng) * rng.uniform(0.1, 0.5), rng.uniform(0, 0.9) ** 1.6))
        save(f"glass_break_{i}", x, 0.9)
    rng = np.random.default_rng(560)
    d = 0.45
    t = t_(d)
    f = np.interp(t, [0, 0.12, d], [850, 1350, 1100]) * (1 + 0.02 * np.sin(2 * np.pi * 30 * t))
    sq = signal.sawtooth(2 * np.pi * np.cumsum(f) / SR) * env_exp(len(t), 0.25, 0.02)
    save("squeak", reson(lp(sq, 4000), 1800, 2) + sq * 0.2, 0.6)
    save("pickup", bp(white(0.12, rng), 1500, 7000) * env_exp(int(0.12 * SR), 0.03), 0.35)
    save("put_down", mix(wood_knock(rng, 0.2, 260, 0.03) * 0.5, thud(0.15, 100, rng, 1500) * 0.4), 0.45)
    d = 0.35
    w = bp(white(d, rng), 400, 3000) * np.sin(np.pi * np.arange(int(d * SR)) / int(d * SR)) ** 2
    save("whoosh", w, 0.5)
    save("flash_click", mix(modal([3200, 5100], [0.01, 0.006], [1, 0.6], 0.06, rng), hp(white(0.02, rng), 3000) * 0.3), 0.5)
    save("tv_click", mix(modal([2100, 4300], [0.012, 0.008], [1, 0.5], 0.08, rng), at(hp(white(0.3, rng), 2000) * env_exp(int(0.3 * SR), 0.08) * 0.4, 0.02)), 0.5)
    x = np.zeros(int(1.6 * SR))
    for k in range(22):
        x = mix(x, at(metal_ping(rng, 0.9, rng.uniform(2800, 5200), 5, rng.uniform(0.2, 0.5)) * rng.uniform(0.2, 0.6), rng.uniform(0, 0.6)))
    save("chandelier", x, 0.7)
    for i in range(4):
        # out-of-tune upright piano: a few detuned strings, inharmonic partials, hammer thump
        rng = np.random.default_rng(600 + i)
        notes = [[36, 37, 43], [41, 42], [30, 31, 36], [48, 49, 55]][i]
        d = 4.0
        t = t_(d)
        x = np.zeros(len(t))
        for m in notes:
            f0 = 440 * 2 ** ((m - 69) / 12)
            for s in range(3):
                fd = f0 * (1 + rng.uniform(-0.004, 0.004) + 0.006 * (s - 1))
                for k in range(1, 12):
                    fk = fd * k * np.sqrt(1 + 0.0004 * k * k)
                    if fk > 9000:
                        break
                    x += np.sin(2 * np.pi * fk * t + rng.uniform(0, 6.28)) * np.exp(-t / (1.8 / k ** 0.7)) / k ** 1.1
        x = mix(x * np.clip(t / 0.003, 0, 1), thud(0.1, 120, rng, 1500) * 0.2)
        save(f"piano_{i}", lp(x, 6000), 0.8)


def make_body():
    rng = np.random.default_rng(700)
    save("land", mix(thud(0.35, 60, rng, 700), wood_knock(rng, 0.3, 110, 0.05) * 0.4), 0.75)
    save("body_fall", mix(thud(0.5, 50, rng, 600), at(thud(0.4, 65, rng, 800) * 0.6, 0.12), at(bp(white(0.4, rng), 800, 4000) * env_exp(int(0.4 * SR), 0.12) * 0.25, 0.05)), 0.9)
    for i in range(3):
        rng = np.random.default_rng(710 + i)
        # breath: formant-filtered noise
        d = rng.uniform(0.55, 0.8)
        n = int(d * SR)
        b = white(d, rng)
        b = reson(b, rng.uniform(750, 900), 4) * 0.6 + reson(b, rng.uniform(1700, 2100), 5) * 0.4 + hp(b, 3000) * 0.15
        e = np.sin(np.pi * np.arange(n) / n) ** 0.7 * np.exp(-np.arange(n) / n * 1.5)
        save(f"gasp_{i}", b * e, 0.6)
        # pain: impact + sharp exhale
        d2 = 0.5
        ex = white(d2, rng)
        ex = reson(ex, 600, 3) * 0.7 + reson(ex, 1400, 4) * 0.4
        x = mix(thud(0.3, 70, rng, 900) * 0.8, at(ex * env_exp(int(d2 * SR), 0.12, 0.01) * 0.6, 0.03))
        save(f"hurt_{i}", x, 0.8)
    d = 0.7
    x = bp(white(d, rng), 500, 4000) * (0.6 + 0.4 * np.abs(np.sin(2 * np.pi * 7 * t_(d)))) * np.sin(np.pi * np.arange(int(d * SR)) / int(d * SR))
    save("slide_under", x, 0.45)
    for i in range(2):
        rng = np.random.default_rng(730 + i)
        d = 0.5
        x = np.zeros(int(d * SR))
        for k in range(5):
            g = bp(white(0.08, rng), 900, 6000) * env_exp(int(0.08 * SR), 0.03)
            x = mix(x, at(g * rng.uniform(0.3, 1), rng.uniform(0, 0.4)))
        save(f"cloth_rustle_{i}", x, 0.4)
    # heavy breathing loop (in / out)
    d = 3.2
    n = int(d * SR)
    t = t_(d)
    b = white(d, rng)
    b = reson(b, 820, 3) * 0.6 + reson(b, 1900, 4) * 0.35 + hp(b, 3500) * 0.1
    cyc = np.sin(2 * np.pi * t / 1.6)
    e = np.where(cyc > 0, np.abs(cyc) ** 0.8, np.abs(cyc) ** 1.2 * 0.7)
    save("breath_loop", loopable(b * e, 0.2), 0.5, loop=True)
    # heartbeat loop (1 s)
    d = 1.0
    x = mix(thud(0.18, 48, rng, 200), at(thud(0.16, 55, rng, 220) * 0.7, 0.26))
    save("heartbeat_loop", lp(pad(x, d), 300), 0.85, loop=True)
    # grabbed / pulled out
    save("grab", mix(thud(0.3, 70, rng, 900), bp(white(0.25, rng), 700, 5000) * env_exp(int(0.25 * SR), 0.06) * 0.5), 0.8)
    save("pulled_out", mix(bp(white(0.5, rng), 400, 3000) * env_exp(int(0.5 * SR), 0.2, 0.02) * 0.6, at(thud(0.4, 60, rng, 700), 0.35)), 0.85)
    save("arrow_flesh", mix(thud(0.25, 90, rng, 1200), reson(white(0.15, rng), 600, 3) * env_exp(int(0.15 * SR), 0.03) * 0.5), 0.8)


def crunch(rng, d=0.55):
    x = np.zeros(int(d * SR))
    for k in range(int(rng.uniform(14, 24))):
        c = hp(white(0.02, rng), rng.uniform(800, 2000)) * env_exp(int(0.02 * SR), rng.uniform(0.002, 0.006))
        x = mix(x, at(c * rng.uniform(0.3, 1.0), rng.uniform(0, d * 0.8)))
    return mix(x, thud(0.25, 75, rng, 600) * 0.5, at(reson(white(0.2, rng), 400, 2) * env_exp(int(0.2 * SR), 0.05) * 0.3, 0.1))


def make_monsters():
    for i in range(3):
        rng = np.random.default_rng(800 + i)
        save(f"crunch_{i}", crunch(rng), 0.9)
        # Chichimonster's dance feet
        d = 0.18
        x = mix(bp(white(d, rng), 600, 3500) * env_exp(int(d * SR), 0.05), thud(0.12, 90, rng, 800) * 0.5)
        save(f"shuffle_{i}", x, 0.5)
        # rat squeaks
        d = rng.uniform(0.15, 0.3)
        t = t_(d)
        f = np.interp(t, [0, d * 0.3, d], [3200, 4400, 3600]) * (1 + 0.05 * np.sin(2 * np.pi * 40 * t))
        x = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.sin(np.pi * t / d) ** 0.5
        save(f"rat_{i}", x, 0.5)
    for i in range(4):
        rng = np.random.default_rng(850 + i)
        x = np.zeros(int(0.25 * SR))
        for k in range(int(rng.uniform(2, 5))):
            c = mix(hp(white(0.012, rng), 2500) * env_exp(int(0.012 * SR), 0.003), modal([rng.uniform(2000, 3800)], [0.01], [0.4], 0.03, rng))
            x = mix(x, at(c * rng.uniform(0.4, 1.0), k * rng.uniform(0.03, 0.06)))
        save(f"skitter_{i}", x, 0.5)
    rng = np.random.default_rng(870)
    d = 0.7
    t = t_(d)
    f0 = 65 * (1 + 0.15 * np.sin(2 * np.pi * 5 * t))
    pulses = signal.sawtooth(2 * np.pi * np.cumsum(f0) / SR)
    burp = reson(pulses, 500, 3) * 0.6 + reson(pulses, 900, 4) * 0.3 + bp(white(d, rng), 200, 1500) * 0.2
    save("burp", burp * np.sin(np.pi * t / d) ** 0.4, 0.8)
    # dizziness: a warped, wobbling chord
    d = 1.6
    t = t_(d)
    x = sum(np.sin(2 * np.pi * f * (1 + 0.02 * np.sin(2 * np.pi * 3.3 * t + k)) * t) for k, f in enumerate((440, 466, 622, 880)))
    save("dizzy", x * np.sin(np.pi * t / d) ** 2 * 0.25, 0.45)


def make_ambience():
    rng = np.random.default_rng(900)
    # clock: tick-tock, 2 s loop
    x = np.zeros(int(2.0 * SR))
    x = mix(x, wood_knock(rng, 0.1, 1900, 0.012) * 0.8, at(wood_knock(rng, 0.1, 1500, 0.012) * 0.7, 1.0))
    save("amb_clock", pad(x, 2.0), 0.55, loop=True)
    # fire: roar + crackles
    d = 8.0
    roar = lp(brown(d, rng), 400) * 0.6 + bp(pink(d, rng), 200, 1200) * 0.15
    cr = np.zeros(int(d * SR))
    for k in range(260):
        c = hp(white(0.01, rng), 1500) * env_exp(int(0.01 * SR), rng.uniform(0.0015, 0.005))
        cr = mix(cr, at(c * rng.uniform(0.2, 1) ** 2, rng.uniform(0, d - 0.02)))
    save("amb_fire", loopable(pad(roar * 0.5 + cr[:int(d * SR)] * 0.8, d), 0.5), 0.6, loop=True)
    # tv static
    d = 4.0
    s = hp(white(d, rng), 900) * (0.85 + 0.15 * np.sin(2 * np.pi * 0.7 * t_(d)))
    save("amb_tv", loopable(s, 0.3), 0.35, loop=True)
    # boiler: low hum with rumbles and an occasional pipe knock
    d = 8.0
    t = t_(d)
    hum = sum(np.sin(2 * np.pi * f * t) / (k + 1) for k, f in enumerate((50, 100, 150, 200)))
    rum = lp(brown(d, rng), 120) * 0.6
    knocks = mix(at(metal_ping(rng, 0.8, 300, 5, 0.25) * 0.5, 2.3), at(metal_ping(rng, 0.8, 340, 5, 0.25) * 0.4, 6.1))
    save("amb_boiler", loopable(pad(mix(hum * 0.3 + rum, knocks), d), 0.5), 0.55, loop=True)
    # water drips
    d = 5.0
    x = np.zeros(int(d * SR))
    for tk in (0.4, 1.8, 2.9, 4.1):
        dd = 0.15
        tt = t_(dd)
        f = np.interp(tt, [0, dd], [1800, 900])
        x = mix(x, at(np.sin(2 * np.pi * np.cumsum(f) / SR) * env_exp(len(tt), 0.03) * rng.uniform(0.5, 1), tk))
    save("amb_drip", pad(x, d), 0.4, loop=True)
    # fridge hum
    d = 4.0
    t = t_(d)
    hum = sum(np.sin(2 * np.pi * f * t) / (k + 1) ** 1.5 for k, f in enumerate((60, 120, 180, 240, 300)))
    save("amb_hum", loopable(hum * (1 + 0.05 * np.sin(2 * np.pi * 0.3 * t)) + bp(white(d, rng), 2000, 6000) * 0.01, 0.3), 0.3, loop=True)
    # rain: steady pink wash + many tiny drops + window drips
    d = 12.0
    wash = bp(pink(d, rng), 300, 9000) * 0.5
    drops = np.zeros(int(d * SR))
    for k in range(2500):
        dd = 0.006
        c = hp(white(dd, rng), rng.uniform(1500, 5000)) * env_exp(int(dd * SR), 0.0015)
        drops = mix(drops, at(c * rng.uniform(0.05, 0.4), rng.uniform(0, d - 0.01)))
    rain = loopable(pad(wash + drops[:int(d * SR)] * 0.7, d), 1.0)
    save("rain_loop", lp(rain, 7000), 0.6, loop=True)
    # wind: resonant noise with slowly moving peaks
    d = 14.0
    t = t_(d)
    base = pink(d, rng)
    out = np.zeros(len(t))
    for (f0, depth, rate) in ((320, 120, 0.07), (560, 200, 0.05), (880, 260, 0.11)):
        seg = int(0.05 * SR)
        y = np.zeros(len(t))
        for s0 in range(0, len(t), seg):
            fc = f0 + depth * np.sin(2 * np.pi * rate * s0 / SR + f0)
            b, a = signal.iirpeak(fc, 6, fs=SR)
            y[s0:s0 + seg] = signal.lfilter(b, a, base[s0:s0 + seg])
        out += y
    gust = 0.6 + 0.4 * np.sin(2 * np.pi * 0.06 * t) ** 2
    save("wind_loop", loopable(lp(out * gust, 2500), 1.5), 0.5, loop=True)
    # thunder
    for i in range(3):
        rng = np.random.default_rng(950 + i)
        d = 7.0
        n = int(d * SR)
        t = t_(d)
        rumble = lp(brown(d, rng), 180) * np.exp(-t / rng.uniform(1.8, 2.8))
        crack = lp(white(d, rng), 2500) * np.exp(-t / 0.25) * (rng.uniform(0.4, 0.9))
        rolls = np.zeros(n)
        for k in range(6):
            rolls = mix(rolls, at(lp(brown(1.5, rng), 250) * env_exp(int(1.5 * SR), 0.5, 0.2) * rng.uniform(0.2, 0.6), rng.uniform(0.3, 3.5)))
        x = pad(rumble + crack + rolls[:n], d) * np.clip(t / 0.02, 0, 1)
        save(f"thunder_{i}", x, 0.95)


def make_music():
    rng = np.random.default_rng(1000)

    def strings(freqs, d, attack=0.02, decay=1.5, bright=3000):
        t = t_(d)
        x = np.zeros(len(t))
        for f in freqs:
            for k in range(4):
                det = 1 + rng.uniform(-0.006, 0.006)
                x += signal.sawtooth(2 * np.pi * f * det * t * (1 + 0.003 * np.sin(2 * np.pi * 5.5 * t + k))) * 0.25
        x = lp(x, bright)
        e = np.clip(t / attack, 0, 1) * np.exp(-t / decay)
        return x * e

    # stinger: sharp dissonant cluster + screech
    s = strings([110, 116.5, 155.6, 233], 3.5, 0.01, 1.4, 4000)
    t = t_(1.2)
    screech = np.sin(2 * np.pi * np.cumsum(np.interp(t, [0, 1.2], [2400, 2900])) / SR) * env_exp(len(t), 0.4, 0.005)
    save("stinger", mix(s, screech * 0.25, thud(0.6, 40, rng, 300) * 0.8), 0.9)
    s = strings([55, 58.3, 82.4], 4.0, 0.05, 1.8, 1200)
    save("stinger_low", mix(s, thud(1.0, 35, rng, 200)), 0.85)
    # waking up: low drone swelling in, a distant chime
    d = 5.0
    t = t_(d)
    drone = lp(sum(np.sin(2 * np.pi * f * t * (1 + 0.002 * np.sin(t * 0.7 + f))) for f in (55, 82.4, 110.3)) + brown(d, rng) * 0.3, 600)
    drone *= np.sin(np.pi * t / d) ** 1.5
    chime = metal_ping(rng, 3.0, 880, 6, 1.2) * 0.25
    save("wake", mix(drone * 0.6, at(chime, 1.5)), 0.6)
    # the last day: long descending cluster
    d = 7.0
    t = t_(d)
    x = np.zeros(len(t))
    for f in (220, 233, 311, 466):
        ff = f * np.exp(-t * 0.12)
        x += signal.sawtooth(2 * np.pi * np.cumsum(ff) / SR) * 0.2
    x = lp(x, 2500) * np.clip(t / 0.3, 0, 1) * np.exp(-t / 3.5)
    save("final", mix(x, thud(1.2, 30, rng, 200)), 0.9)
    # progress: a low wooden knock with a faint music-box note
    save("progress", mix(wood_knock(rng, 0.6, 90, 0.12) * 0.6, at(metal_ping(rng, 1.5, 1320, 4, 0.6) * 0.2, 0.05)), 0.5)
    # scratching a mark into the wall
    d = 0.6
    t = t_(d)
    sc = bp(white(d, rng), 2500, 9000) * (0.5 + 0.5 * np.abs(np.sin(2 * np.pi * 31 * t))) * np.sin(np.pi * t / d) ** 0.5
    save("scratch", sc, 0.6)
    save("ui_click", mix(wood_knock(rng, 0.25, 420, 0.03), lp(white(0.02, rng), 3000) * 0.2), 0.5)
    # a new day: one deep, slightly out-of-tune bell toll from the hall clock
    d = 6.0
    t = t_(d)
    bell = np.zeros(len(t))
    for ratio, dec, amp in ((0.5, 3.2, 0.7), (1.0, 2.6, 1.0), (1.19, 2.0, 0.5), (1.5, 1.6, 0.4), (2.0, 1.2, 0.35), (2.74, 0.8, 0.25), (3.76, 0.5, 0.15)):
        f = 196.0 * ratio * (1 + rng.uniform(-0.003, 0.003))
        bell += amp * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-t / dec) * (1 + 0.15 * np.sin(2 * np.pi * 1.3 * t))
    bell = mix(bell * np.clip(t / 0.004, 0, 1), thud(0.3, 60, rng, 400) * 0.3)
    save("day", lp(bell, 5000), 0.7)


GROUPS = {
    "steps": make_steps,
    "creaks": make_creaks,
    "doors": make_doors,
    "locks": make_locks,
    "items": make_items,
    "body": make_body,
    "monsters": make_monsters,
    "ambience": make_ambience,
    "music": make_music,
}

if __name__ == "__main__":
    only = sys.argv[1:]
    for name, fn in GROUPS.items():
        if only and name not in only:
            continue
        print("sounds:", name, flush=True)
        fn()
