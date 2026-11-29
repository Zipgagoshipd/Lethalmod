"""
Pigmonster 효과음 합성 (외부 음원 없음). 목소리는 사용자가 보낸 Sounds/source/pig_voice.m4a 를 그대로 쓴다.

  python3 Sounds/tools/make_pig_sfx.py

  pig_snort.wav : 돌진 직전 예고 - 콧김 두 번 (거친 숨소리)
  pig_slam.wav  : 몸통 박치기 - 묵직한 쿵 + 옷/살 부딪히는 소리
"""
import os
import wave

import numpy as np

SR = 44100
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Plugin", "Jeongmonster", "Assets")
rng = np.random.default_rng(21)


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


def band(x, lo, hi):
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    X[(f < lo) | (f > hi)] = 0
    return np.fft.irfft(X, len(x))


def snort():
    dur = 0.9
    t = np.arange(int(dur * SR)) / SR
    out = np.zeros(len(t))
    for t0, L, f0 in ((0.02, 0.22, 95), (0.36, 0.34, 80)):
        m = (t >= t0) & (t < t0 + L)
        tt = t[m] - t0
        env = np.sin(np.pi * np.clip(tt / L, 0, 1)) ** 0.6 * np.exp(-tt * 3)
        noise = band(rng.normal(0, 1, m.sum()), 250, 2600)
        # 콧구멍이 떨리는 거친 소리: 낮은 주파수로 진폭이 흔들리는 바람 소리
        flutter = 0.55 + 0.45 * np.sign(np.sin(2 * np.pi * f0 * tt))
        out[m] += noise * env * flutter
    return out


def slam():
    dur = 0.7
    t = np.arange(int(dur * SR)) / SR
    thump = np.sin(2 * np.pi * (70 * t - 40 * t * t)) * np.exp(-t * 9)
    body = band(rng.normal(0, 1, len(t)), 80, 900) * np.exp(-t * 22) * 1.4
    slap = band(rng.normal(0, 1, len(t)), 1500, 6000) * np.exp(-t * 70) * 0.6
    return 1.3 * thump + body + slap


save("pig_snort.wav", snort(), 0.8)
save("pig_slam.wav", slam(), 0.9)
