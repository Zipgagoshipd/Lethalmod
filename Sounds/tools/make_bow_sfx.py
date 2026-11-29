"""
활/화살 효과음을 합성해서 Plugin/Jeongmonster/Assets 에 저장한다 (외부 음원 없음).

  python3 Sounds/tools/make_bow_sfx.py

  bow_twang.wav : 시위를 놓는 소리 (현 튕김 + 바람 가르는 소리)
  arrow_hit.wav : 화살이 박히는 소리 (둔탁한 쿵 + 딱)
  bow_draw.wav  : 시위를 당기는 소리 (나무 삐걱임)
  arrow_nock.wav: 화살을 활에 거는 소리 (화살대가 활에 스치는 소리 + 오늬가 시위에 딸깍 걸리는 소리)
"""
import os
import wave

import numpy as np

SR = 44100
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Plugin", "Jeongmonster", "Assets")
rng = np.random.default_rng(7)


def save(name, x, peak=0.85):
    x = x / (np.abs(x).max() + 1e-9) * peak
    fade = int(0.004 * SR)
    x[:fade] *= np.linspace(0, 1, fade)
    x[-fade:] *= np.linspace(1, 0, fade)
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())
    print(name, f"{len(x) / SR:.2f}s")


def onepole_lp(x, a):
    y = np.zeros_like(x)
    acc = 0.0
    for i, v in enumerate(x):
        acc += a * (v - acc)
        y[i] = acc
    return y


def band(x, lo, hi):
    """대역 통과 (FFT 마스크)"""
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    X[(f < lo) | (f > hi)] = 0
    return np.fft.irfft(X, len(x))


def karplus(freq, dur, decay=0.996, bright=0.5):
    n = int(dur * SR)
    p = int(SR / freq)
    buf = rng.uniform(-1, 1, p)
    out = np.zeros(n)
    for i in range(n):
        out[i] = buf[i % p]
        nxt = buf[(i + 1) % p]
        buf[i % p] = decay * (bright * buf[i % p] + (1 - bright) * nxt)
    return out


def twang():
    dur = 0.65
    t = np.arange(int(dur * SR)) / SR
    s = karplus(104, dur, 0.9965, 0.55) * np.exp(-t * 7)
    s += 0.6 * karplus(208, dur, 0.995, 0.5) * np.exp(-t * 10)
    thump = np.sin(2 * np.pi * (90 * t - 60 * t * t)) * np.exp(-t * 38)          # 활대가 튕기는 둔한 소리
    whoosh = band(rng.normal(0, 1, len(t)), 900, 5200) * (t / 0.03).clip(0, 1) * np.exp(-t * 14)
    return 0.9 * s + 1.1 * thump + 0.35 * whoosh


def hit():
    dur = 0.32
    t = np.arange(int(dur * SR)) / SR
    thud = np.sin(2 * np.pi * (170 * t - 160 * t * t)) * np.exp(-t * 26)
    crack = band(rng.normal(0, 1, len(t)), 1800, 7000) * np.exp(-t * 160)
    body = onepole_lp(rng.normal(0, 1, len(t)), 0.08) * np.exp(-t * 30) * 3
    quiver = np.sin(2 * np.pi * 34 * t) * np.sin(2 * np.pi * 410 * t) * np.exp(-t * 18) * 0.25  # 박힌 화살 떨림
    return 1.2 * thud + 0.55 * crack + 0.5 * body + quiver


def draw():
    dur = 0.7
    t = np.arange(int(dur * SR)) / SR
    # 불규칙한 삐걱임: 짧은 마찰 펄스 열
    out = np.zeros(len(t))
    pos = 0.02
    while pos < dur - 0.05:
        i = int(pos * SR)
        L = int(rng.uniform(0.006, 0.014) * SR)
        f0 = rng.uniform(380, 620)
        tt = np.arange(L) / SR
        out[i:i + L] += np.sin(2 * np.pi * f0 * tt) * np.hanning(L) * rng.uniform(0.4, 1.0)
        pos += rng.uniform(0.018, 0.045)
    rub = band(rng.normal(0, 1, len(t)), 300, 2500) * 0.25
    env = np.minimum(1, t / 0.08) * np.minimum(1, (dur - t) / 0.12)
    return (out + rub) * env


def nock():
    dur = 0.34
    t = np.arange(int(dur * SR)) / SR
    # 0~0.2초: 화살대가 활 손잡이 위를 미끄러지는 사각거림
    slide_env = np.clip(t / 0.03, 0, 1) * np.clip((0.2 - t) / 0.05, 0, 1)
    slide = band(rng.normal(0, 1, len(t)), 1200, 6000) * slide_env * 0.22
    # 0.22초: 딸깍 (짧고 높은 나무 소리 두 번)
    click = np.zeros(len(t))
    for t0, f0, a in ((0.215, 2400, 1.0), (0.232, 1600, 0.55)):
        tt = t - t0
        m = tt >= 0
        click[m] += a * np.sin(2 * np.pi * f0 * tt[m]) * np.exp(-tt[m] * 300)
        click[m] += a * 0.6 * band(rng.normal(0, 1, len(t)), 2500, 9000)[m] * np.exp(-tt[m] * 500)
    # 시위가 살짝 떨림
    tt = np.clip(t - 0.22, 0, None)
    hum = np.sin(2 * np.pi * 150 * tt) * np.exp(-tt * 30) * (t >= 0.22) * 0.25
    return slide + click + hum


save("bow_twang.wav", twang())
save("arrow_hit.wav", hit())
save("bow_draw.wav", draw(), 0.5)
save("arrow_nock.wav", nock(), 0.6)
