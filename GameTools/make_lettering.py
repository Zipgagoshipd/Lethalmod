"""
Title and menu lettering, pre-rendered as images (the game draws no font at runtime).
Song Myung (SIL OFL, GameTools/fonts/OFL.txt) printed with uneven ink: slight per-glyph jitter,
ink spread, dropouts and density variation, like an old letterpress or film-title card.
Output: Game/Assets/Resources/UI/<id>.bytes (RGBA PNG, white ink; the game tints it).
"""
import os
import sys

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from texlib import norm01, smoothstep, spectral

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "UI")
FONT = os.path.join(ROOT, "GameTools", "fonts", "SongMyung-Regular.ttf")

WORDS = {
    "title": ("정몬스터", 220),
    "start": ("시작", 96),
    "settings": ("설정", 96),
    "quit": ("종료", 96),
    "resume": ("계속", 96),
    "totitle": ("처음으로", 96),
    "back": ("뒤로", 96),
    "sensitivity": ("감도", 80),
    "volume": ("소리", 80),
    "brightness": ("밝기", 80),
    "day1": ("1일차", 170),
    "day2": ("2일차", 170),
    "day3": ("3일차", 170),
    "day4": ("4일차", 170),
    "day5": ("5일차", 170),
}


def render(text, size, seed):
    rng = np.random.default_rng(seed)
    font = ImageFont.truetype(FONT, size)
    pad = size // 2
    widths = [font.getbbox(ch)[2] - font.getbbox(ch)[0] if ch.strip() else size // 3 for ch in text]
    track = int(size * (0.1 if size > 150 else 0.03))
    W = sum(widths) + track * (len(text) - 1) + pad * 2
    H = int(size * 1.6) + pad
    canvas = Image.new("L", (W, H), 0)
    x = pad
    for ch, w in zip(text, widths):
        g = Image.new("L", (int(size * 1.6), int(size * 1.8)), 0)
        ImageDraw.Draw(g).text((size * 0.2, size * 0.1), ch, font=font, fill=255)
        g = g.rotate(rng.normal(0, 1.2), resample=Image.BICUBIC, center=(g.width / 2, g.height / 2))
        dy = int(rng.normal(0, size * 0.012))
        bx = font.getbbox(ch)[0]
        canvas.paste(g, (int(x - size * 0.2 - bx), int(pad * 0.6 + dy)), g)
        x += w + track
    a = np.asarray(canvas, np.float32) / 255.0
    h, w = a.shape
    # ink spread + ragged edge
    spread = cv2.GaussianBlur(a, (0, 0), size * 0.012)
    edge_noise = spectral(h, w, 0.9, seed + 1, fmin=max(4, w // 40)) * 0.12
    ink = smoothstep(0.45, 0.55, spread + edge_noise)
    # density variation and dropouts (paper texture not taking ink)
    dens = 0.72 + 0.28 * norm01(spectral(h, w, 1.8, seed + 2, fmin=2))
    drop = smoothstep(1.6, 2.4, spectral(h, w, 0.7, seed + 3, fmin=max(8, w // 25)))
    ink = ink * dens * (1 - drop * 0.85)
    # a faint ink halo
    halo = cv2.GaussianBlur(ink, (0, 0), size * 0.03) * 0.18
    alpha = np.clip(np.maximum(ink, halo), 0, 1)
    ys, xs = np.nonzero(alpha > 0.02)
    m = int(size * 0.08)
    y0, y1 = max(0, ys.min() - m), min(h, ys.max() + m)
    x0, x1 = max(0, xs.min() - m), min(w, xs.max() + m)
    alpha = alpha[y0:y1, x0:x1]
    rgba = np.zeros(alpha.shape + (4,), np.uint8)
    rgba[..., :3] = 255
    rgba[..., 3] = (alpha * 255 + 0.5).astype(np.uint8)
    return rgba


def main():
    os.makedirs(OUT, exist_ok=True)
    for i, (key, (text, size)) in enumerate(WORDS.items()):
        img = render(text, size, 500 + i * 13)
        path = os.path.join(OUT, key + ".png")
        Image.fromarray(img, "RGBA").save(path, optimize=True)
        os.replace(path, os.path.join(OUT, key + ".bytes"))
        print(key, img.shape)


if __name__ == "__main__":
    main()
