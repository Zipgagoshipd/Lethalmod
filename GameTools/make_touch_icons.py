"""
Icons for the phone's touch controls (no words): white pictograms with a worn, hand-printed edge like the title
lettering. The game tints them.

    python3 GameTools/make_touch_icons.py

Output: Game/Assets/Resources/UI/touch_<name>.bytes (PNG, 256 x 256).
"""
import io
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "UI")
S = 256          # output size
K = 4            # supersampling
N = S * K
W = int(0.075 * N)   # stroke width
RNG = np.random.default_rng(7)


def canvas():
    img = Image.new("L", (N, N), 0)
    return img, ImageDraw.Draw(img)


def P(x, y):
    """Icon coordinates are 0..1 (y down)."""
    return (x * N, y * N)


def line(d, pts, w=W):
    pts = [P(*p) for p in pts]
    d.line(pts, fill=255, width=w, joint="curve")
    for p in (pts[0], pts[-1]):
        d.ellipse([p[0] - w / 2, p[1] - w / 2, p[0] + w / 2, p[1] + w / 2], fill=255)


def arc_pts(cx, cy, r, a0, a1, n=48):
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def head(d, tip, angle, size=0.13, w=W):
    """An arrowhead at tip pointing along angle (degrees, y down)."""
    a = math.radians(angle)
    for s in (150, -150):
        b = a + math.radians(s)
        line(d, [tip, (tip[0] + size * math.cos(b), tip[1] + size * math.sin(b))], w)


def smooth_noise(n, scale, rng):
    g = rng.standard_normal((n // scale + 3, n // scale + 3))
    img = Image.fromarray(((g - g.min()) / (np.ptp(g) + 1e-9) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC)
    return np.asarray(img, np.float32) / 255.0


def worn(mask):
    """Rough, slightly uneven edges and a little ink grain, then down to the output size."""
    m = np.asarray(mask, np.float32) / 255.0
    # wobble the edges: displace by smooth noise
    dx = (smooth_noise(N, 48, RNG) - 0.5) * 0.012 * N
    dy = (smooth_noise(N, 48, RNG) - 0.5) * 0.012 * N
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    sx = np.clip(xx + dx, 0, N - 1).astype(np.int32)
    sy = np.clip(yy + dy, 0, N - 1).astype(np.int32)
    m = m[sy, sx]
    img = Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(K * 0.8))
    m = np.asarray(img, np.float32) / 255.0
    grain = smooth_noise(N, 6, RNG)
    speck = smooth_noise(N, 3, RNG)
    m = np.clip((m - 0.5) * 3.0 + 0.5, 0, 1)                 # crisp, but not vector-perfect
    m *= 0.82 + 0.18 * grain                                 # uneven ink
    m *= np.where(speck > 0.86, 0.35, 1.0)                   # a few worn specks
    a = Image.fromarray((m * 255).astype(np.uint8)).resize((S, S), Image.LANCZOS)
    rgba = Image.new("RGBA", (S, S), (255, 255, 255, 0))
    rgba.putalpha(a)
    return rgba


# ====================================================================== the icons

def ring():
    img, d = canvas()
    for r, w in ((0.46, 0.045), (0.36, 0.012)):
        c = N / 2
        d.ellipse([c - r * N, c - r * N, c + r * N, c + r * N], outline=255, width=int(w * N))
    return img


def knob():
    img, d = canvas()
    c, r = N / 2, 0.44 * N
    d.ellipse([c - r, c - r, c + r, c + r], fill=255)
    r2 = 0.30 * N
    d.ellipse([c - r2, c - r2, c + r2, c + r2], fill=150)
    return img


def hand():
    img, d = canvas()
    # palm
    d.rounded_rectangle([P(0.30, 0.50), P(0.70, 0.86)], radius=0.10 * N, fill=255)
    # fingers
    for x, top in ((0.315, 0.28), (0.415, 0.18), (0.515, 0.16), (0.615, 0.24)):
        d.rounded_rectangle([P(x, top), P(x + 0.075, 0.62)], radius=0.04 * N, fill=255)
    # thumb, out to the side and up
    line(d, [(0.36, 0.74), (0.24, 0.56), (0.21, 0.46)], int(0.085 * N))
    # the gaps between the fingers
    d = ImageDraw.Draw(img)
    for x in (0.39, 0.49, 0.59):
        d.line([P(x, 0.30), P(x, 0.58)], fill=0, width=int(0.012 * N))
    return img


def throw():
    img, d = canvas()
    pts = arc_pts(0.56, 0.70, 0.36, 200, 312)
    line(d, pts)
    end = pts[-1]
    head(d, end, 312 + 90 - 8, 0.15)
    c = P(0.18, 0.64)
    r = 0.07 * N
    d.ellipse([c[0] - r, c[1] - r, c[0] + r, c[1] + r], fill=255)
    return img


def shoot():
    img, d = canvas()
    a, b = (0.20, 0.80), (0.80, 0.20)
    line(d, [a, b], int(W * 0.8))
    head(d, b, -45, 0.17)
    for k in (0.0, 0.07):   # fletching
        p = (a[0] + k + 0.02, a[1] - k - 0.02)
        line(d, [p, (p[0] - 0.09, p[1] - 0.02)], int(W * 0.6))
        line(d, [p, (p[0] + 0.02, p[1] + 0.09)], int(W * 0.6))
    return img


def drop():
    img, d = canvas()
    line(d, [(0.5, 0.14), (0.5, 0.62)])
    head(d, (0.5, 0.66), 90, 0.17)
    line(d, [(0.20, 0.84), (0.80, 0.84)])
    return img


def crouch():
    img, d = canvas()
    c = P(0.56, 0.22)
    r = 0.085 * N
    d.ellipse([c[0] - r, c[1] - r, c[0] + r, c[1] + r], fill=255)
    line(d, [(0.52, 0.34), (0.40, 0.58)])                 # back, bent forward
    line(d, [(0.40, 0.58), (0.62, 0.62), (0.54, 0.84)])  # thigh forward, shin down
    line(d, [(0.40, 0.58), (0.34, 0.84)])                # the other leg kneeling
    line(d, [(0.49, 0.40), (0.66, 0.50)])                # arm on the knee
    line(d, [(0.22, 0.88), (0.80, 0.88)], int(W * 0.6))  # floor
    return img


def light():
    img, d = canvas()
    body = Image.new("L", (N, N), 0)
    bd = ImageDraw.Draw(body)
    bd.rounded_rectangle([P(0.40, 0.42), P(0.56, 0.84)], radius=0.04 * N, fill=255)
    bd.polygon([P(0.36, 0.42), P(0.60, 0.42), P(0.64, 0.30), P(0.32, 0.30)], fill=255)
    bd.rectangle([P(0.43, 0.55), P(0.53, 0.60)], fill=0)
    body = body.rotate(-35, center=P(0.48, 0.57), resample=Image.BICUBIC)
    img = body
    d = ImageDraw.Draw(img)
    for ang in (-65, -40, -15):
        a = math.radians(ang)
        o = (0.66, 0.30)
        line(d, [(o[0] + 0.06 * math.cos(a), o[1] + 0.06 * math.sin(a)), (o[0] + 0.22 * math.cos(a), o[1] + 0.22 * math.sin(a))], int(W * 0.7))
    return img


def pause():
    img, d = canvas()
    for x in (0.33, 0.57):
        d.rounded_rectangle([P(x, 0.24), P(x + 0.10, 0.76)], radius=0.035 * N, fill=255)
    return img


def swing():
    """The hammer, raised, with the arc of the blow."""
    img = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(img)
    line(d, [(0.30, 0.84), (0.60, 0.34)], int(W * 0.9))                                  # handle
    a = math.atan2(0.34 - 0.84, 0.60 - 0.30)                                             # along the handle
    n = (math.cos(a + math.pi / 2), math.sin(a + math.pi / 2))
    tip = (0.60 + 0.03 * math.cos(a), 0.34 + 0.03 * math.sin(a))
    head_pts = [(tip[0] + n[0] * s * 0.17 + math.cos(a) * t * 0.075, tip[1] + n[1] * s * 0.17 + math.sin(a) * t * 0.075)
                for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    d.polygon([P(*p) for p in head_pts], fill=255)                                       # head across the handle
    for r, w in ((0.30, 0.55), (0.40, 0.45)):                                            # the blow
        line(d, arc_pts(0.36, 0.70, r, 250, 300, 24), int(W * w))
    return img


def gun():
    """A pump shotgun in profile."""
    img = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(img)
    line(d, [(0.36, 0.44), (0.93, 0.44)], int(W * 0.7))                                  # barrel
    d.rounded_rectangle([P(0.52, 0.48), P(0.76, 0.57)], radius=0.02 * N, fill=255)        # pump
    d.rounded_rectangle([P(0.28, 0.40), P(0.47, 0.55)], radius=0.015 * N, fill=255)       # receiver
    d.polygon([P(0.30, 0.42), P(0.30, 0.55), P(0.07, 0.68), P(0.04, 0.55)], fill=255)    # stock
    line(d, arc_pts(0.37, 0.56, 0.055, 0, 180, 16), int(W * 0.4))                        # trigger guard
    return img


def shove():
    """An open hand pushing forward, the lines of the shove behind it."""
    img = hand().rotate(-90, center=P(0.5, 0.5), resample=Image.BICUBIC)   # fingers to the right
    img = img.transform(img.size, Image.AFFINE, (1, 0, -0.08 * N, 0, 1, 0), resample=Image.BICUBIC)   # a little to the right
    d = ImageDraw.Draw(img)
    for y, x0, ln in ((0.34, 0.07, 0.15), (0.5, 0.03, 0.19), (0.66, 0.07, 0.15)):
        line(d, [(x0, y), (x0 + ln, y)], int(W * 0.5))
    return img


ICONS = dict(ring=ring, knob=knob, hand=hand, throw=throw, shoot=shoot, drop=drop, crouch=crouch, light=light, pause=pause,
             swing=swing, gun=gun, shove=shove)

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    sheet = Image.new("RGBA", (S * len(ICONS), S), (40, 34, 30, 255))
    for i, (name, fn) in enumerate(ICONS.items()):
        icon = worn(fn())
        buf = io.BytesIO()
        icon.save(buf, "PNG", optimize=True)
        with open(os.path.join(OUT, f"touch_{name}.bytes"), "wb") as f:
            f.write(buf.getvalue())
        sheet.alpha_composite(icon, (i * S, 0))
        print("touch_" + name, len(buf.getvalue()), "bytes")
    os.makedirs(os.path.join(ROOT, "GameTools", "out"), exist_ok=True)
    sheet.save(os.path.join(ROOT, "GameTools", "out", "touch_icons.png"))
