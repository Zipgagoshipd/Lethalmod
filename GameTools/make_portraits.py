"""
Turns the Blender portrait renders (GameTools/out/portraits/*.jpg) into old varnished oil portraits for the
picture frames in the house: painterly smoothing, brush texture, yellowed varnish, craquelure, dark vignette.
Output: Game/Assets/Resources/Tex/portrait_<who>_a.bytes
"""
import os
import sys

import cv2
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from texlib import cracks, norm01, smoothstep, spectral

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
SRC = os.path.join(ROOT, "GameTools", "out", "portraits")
OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "Tex")

for i, who in enumerate(["jeong", "yang", "pig", "chichi", "jw"]):
    img = cv2.imread(os.path.join(SRC, who + ".jpg"))
    img = cv2.resize(img, (512, 640), interpolation=cv2.INTER_AREA)
    paint = cv2.stylization(img, sigma_s=40, sigma_r=0.35)
    paint = cv2.bilateralFilter(paint, 7, 40, 7)
    f = paint.astype(np.float32) / 255.0
    H, W = f.shape[:2]
    # brush strokes: directional noise modulating brightness
    strokes = spectral(H, W, 1.2, 300 + i, fmin=30, ax=1.0, ay=6.0) * 0.035
    f *= (1.0 + strokes[..., None])
    # yellowed varnish and a darker, warmer palette
    lum = f.mean(-1, keepdims=True)
    f = f * 0.75 + lum * 0.25
    f *= np.array([0.62, 0.86, 1.02])[None, None, :]   # BGR: less blue, more red
    f = np.power(np.clip(f, 0, 1), 1.15)
    # vignette into a dark ground
    yy, xx = np.mgrid[0:H, 0:W]
    r = np.sqrt(((xx - W / 2) / (W * 0.55)) ** 2 + ((yy - H * 0.42) / (H * 0.6)) ** 2)
    f *= (1.0 - smoothstep(0.55, 1.05, r) * 0.85)[..., None]
    # craquelure + grime
    cr = np.clip(cv2.GaussianBlur(cracks(H, W, 400 + i, 40, step=(3, 7), length=(40, 160), branch=0.25), (0, 0), 0.6) * 1.5, 0, 1)
    f *= (1.0 - cr * 0.45)[..., None]
    grime = smoothstep(0.4, 1.0, norm01(spectral(H, W, 2.0, 500 + i)))
    f *= (1.0 - grime * 0.25)[..., None]
    # canvas weave
    weave = (np.sin(xx * 2.2) * np.sin(yy * 2.2)) * 0.025
    f *= (1.0 + weave)[..., None]
    out = (np.clip(f, 0, 1) * 255).astype(np.uint8)
    path = os.path.join(OUT, f"portrait_{who}_a.jpg")
    cv2.imwrite(path, out, [cv2.IMWRITE_JPEG_QUALITY, 90])
    os.replace(path, os.path.join(OUT, f"portrait_{who}_a.bytes"))
    print("portrait", who)
