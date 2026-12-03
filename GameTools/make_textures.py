"""
Generates every surface texture of the house (tileable, procedural) into Game/Assets/Resources/Tex
and writes GameTools/out/materials.json (tiling size in metres + shading values) for the Blender
level builder and the Unity loader.

Per material:
  <name>_a  albedo (sRGB JPG, RGBA PNG for alpha materials)
  <name>_n  tangent-space normal map (linear JPG, +Y up)
  <name>_s  R = metallic, G = smoothness (linear JPG)

usage: python3 make_textures.py [only_name ...]
"""
import json
import os
import sys

import cv2
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from texlib import (blur, cells, clusters, cracks, lines_mask, mix, norm01, normal_map, rgb, rng, save_jpg, save_png,
                    scratches, smoothstep, spectral, stains, tint_noise)

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "Tex")
META = os.path.join(ROOT, "GameTools", "out")

MATERIALS = {}


def material(name, tile, metallic=0.0, normal=1.0, mode="opaque", emission=None, wall=False, color=(1, 1, 1),
             smooth=1.0, cull=True):
    MATERIALS[name] = dict(name=name, tile=list(tile), metallic=metallic, normal=normal, mode=mode,
                           emission=emission, wall=wall, color=list(color), smooth=smooth, cull=cull)


def write(name, albedo, height=None, nstrength=4.0, metal=None, smooth=None, alpha=None, normal=None):
    os.makedirs(OUT, exist_ok=True)
    h, w = albedo.shape[:2]
    if alpha is not None:
        save_png(os.path.join(OUT, name + "_a.png"), np.concatenate([albedo, alpha[..., None]], -1))
        os.replace(os.path.join(OUT, name + "_a.png"), os.path.join(OUT, name + "_a.bytes"))
    else:
        save_jpg(os.path.join(OUT, name + "_a.jpg"), albedo, 90)
        os.replace(os.path.join(OUT, name + "_a.jpg"), os.path.join(OUT, name + "_a.bytes"))
    if normal is None and height is not None:
        normal = normal_map(height, nstrength)
    if normal is not None:
        save_jpg(os.path.join(OUT, name + "_n.jpg"), normal, 93)
        os.replace(os.path.join(OUT, name + "_n.jpg"), os.path.join(OUT, name + "_n.bytes"))
    if smooth is not None:
        m = metal if metal is not None else np.zeros_like(smooth)
        sm = np.stack([m, smooth, np.zeros_like(smooth)], -1)
        sm = cv2.resize(sm, (w // 2, h // 2), interpolation=cv2.INTER_AREA)
        save_jpg(os.path.join(OUT, name + "_s.jpg"), sm, 88)
        os.replace(os.path.join(OUT, name + "_s.jpg"), os.path.join(OUT, name + "_s.bytes"))


def grid(h, w):
    yy, xx = np.mgrid[0:h, 0:w]
    return yy.astype(np.float32), xx.astype(np.float32)


# ====================================================================== walls

def aging_wall(col, height, smooth, seed, H, W, yellow=0.6, stain_cov=0.14, grime=1.0, peel=0.05, plaster_col=(0.66, 0.64, 0.58)):
    """Shared wallpaper decay: yellowing, water stains (tide lines), floor grime, peeling, scuffs."""
    yy, xx = grid(H, W)
    v = yy / H  # 0 = ceiling, 1 = floor
    # yellowing / sun fade
    f = norm01(spectral(H, W, 2.2, seed + 1, fmin=1))
    col = col * mix(rgb((1, 1, 1), (H, W)), rgb((1.0, 0.93, 0.74), (H, W)), f * yellow)
    col *= tint_noise((H, W), seed + 2, 0.035)
    # water stains, more near the ceiling
    body, tide = stains(H, W, seed + 3, stain_cov)
    top = 0.35 + 0.65 * (1 - smoothstep(0.0, 0.55, v))
    body *= top
    tide *= top
    stain_col = rgb((0.62, 0.48, 0.28), (H, W))
    col = mix(col, col * stain_col * 1.25, body * 0.4)
    col = mix(col, col * np.array([0.6, 0.47, 0.3]), tide * 0.45)
    smooth = smooth + body * 0.08
    # grime near the floor and along the wall (hands, furniture)
    g = norm01(spectral(H, W, 1.6, seed + 4, fmin=2, ax=3.0, ay=1.0))
    floor = smoothstep(0.72, 1.0, v) * (0.55 + 0.45 * g)
    col *= (1 - floor[..., None] * 0.45 * grime)
    mid = smoothstep(0.35, 0.6, v) * (1 - smoothstep(0.75, 0.9, v))
    smud = smoothstep(0.55, 0.9, norm01(spectral(H, W, 1.4, seed + 5, fmin=3))) * mid
    col *= (1 - smud[..., None] * 0.18)
    # scuffs
    sc = scratches(H, W, seed + 6, 120, (8, 60), 1, 0.25)
    sc *= smoothstep(0.45, 0.75, v)
    col = mix(col, col * 1.25, sc * 0.35)
    # peeling paper
    if peel > 0:
        pn = spectral(H, W, 2.4, seed + 7, fmin=2) + spectral(H, W, 1.4, seed + 8, fmin=20) * 0.12
        thr = np.quantile(pn, 1 - peel)
        pm = smoothstep(thr, thr + 0.03, pn)
        curl = np.exp(-((pn - thr + 0.02) ** 2) / (2 * 0.02 ** 2)).astype(np.float32)
        pc = rgb(plaster_col, (H, W)) * np.array([0.86, 0.80, 0.72]) * tint_noise((H, W), seed + 9, 0.04)
        pc *= (1 - clusters(H, W, seed + 11, 0.4, cluster_cov=0.3)[..., None] * 0.25)
        col = mix(col, pc, pm)
        rim = np.exp(-((pn - thr - 0.012) ** 2) / (2 * 0.006 ** 2)).astype(np.float32)
        col = mix(col, rgb((0.80, 0.77, 0.68), (H, W)), rim * 0.6)   # white paper backing at the tear
        col = mix(col, col * 0.5, curl * 0.6)   # shadow under the curled edge
        height = height * (1 - pm) - pm * 0.25 + curl * 0.6
        smooth = smooth * (1 - pm) + pm * 0.08
    return col, height, smooth


def wallpaper_damask(seed=11):
    H, W = 1024, 2048
    r = rng(seed)
    base = np.array((0.52, 0.49, 0.37))
    ink = np.array((0.33, 0.31, 0.22))
    cw, ch = W // 16, H // 8
    half = cw // 2
    # one symmetric ink-blot motif (rorschach damask)
    n = blur(r.normal(0, 1, (ch, half)).astype(np.float32), 3.2)
    n = norm01(n)
    uu, vv = np.mgrid[0:ch, 0:half]
    u = 1 - uu * 0 - (half - 1 - vv) / half   # 0 at centre line ... 1 at edge
    u = (half - 1 - vv) / half
    v = (uu - ch / 2) / (ch / 2)
    env = 1 - smoothstep(0.55, 1.0, u * 0.9 + np.abs(v) * 0.75)
    m = smoothstep(0.5, 0.56, n * env + env * 0.25)
    motif = np.concatenate([m, m[:, ::-1]], 1)
    outline = np.clip(blur(motif, 1.2) - motif, 0, 1) * 3
    tilecell = np.zeros((H, W), np.float32)
    tileline = np.zeros((H, W), np.float32)
    for c in range(W // cw):
        off = (ch // 2) if c % 2 else 0
        col = np.tile(motif, (H // ch, 1))
        lin = np.tile(outline, (H // ch, 1))
        tilecell[:, c * cw:(c + 1) * cw] = np.roll(col, off, 0)
        tileline[:, c * cw:(c + 1) * cw] = np.roll(lin, off, 0)
    # print imperfection
    pr = smoothstep(-1.2, 0.6, spectral(H, W, 1.0, seed + 1, fmin=60))
    ink_a = tilecell * (0.75 + 0.25 * pr)
    col = mix(rgb(base, (H, W)), rgb(ink, (H, W)), ink_a * 0.6)
    col = mix(col, col * 1.12, np.clip(tileline, 0, 1) * 0.5)
    # roll seams every 256 px (0.7 m)
    seams = lines_mask(H, W, list(range(0, W, 256)), 2.5, 1)
    height = spectral(H, W, 1.0, seed + 2, fmin=80) * 0.03 + tilecell * 0.12 + seams * 0.3
    col = mix(col, col * 0.8, seams * 0.4)
    smooth = 0.14 + tilecell * 0.12
    col, height, smooth = aging_wall(col, height, smooth, seed + 10, H, W)
    write("wallpaper_damask", col, height, 6.0, smooth=smooth)
    material("wallpaper_damask", (5.6, 2.8), wall=True)


def wallpaper_stripe(seed=21):
    H, W = 1024, 2048
    yy, xx = grid(H, W)
    base = np.array((0.62, 0.48, 0.45))
    stripe = np.array((0.50, 0.36, 0.35))
    period = W / 28
    s = 0.5 + 0.5 * np.sin(xx / period * 2 * np.pi)
    st = smoothstep(0.55, 0.62, s)
    thin = lines_mask(H, W, [p * period + period * 0.25 for p in range(28)], 1.6, 1)
    col = mix(rgb(base, (H, W)), rgb(stripe, (H, W)), st * 0.7)
    col = mix(col, rgb((0.7, 0.6, 0.48), (H, W)), thin * 0.5)
    # small flower sprigs between the stripes
    r = rng(seed)
    fl = np.zeros((H, W), np.float32)
    for k in range(28):
        x0 = int(k * period + period * 0.75)
        for j in range(9):
            y0 = int(j * H / 9 + (k % 2) * H / 18)
            for p in range(5):
                a = p / 5 * 2 * np.pi + 0.3
                cv2.circle(fl, (int(x0 + np.cos(a) * 5) % W, int(y0 + np.sin(a) * 5) % H), 3, 1.0, -1, cv2.LINE_AA)
    fl = blur(fl, 0.8)
    col = mix(col, rgb((0.46, 0.22, 0.24), (H, W)), np.clip(fl, 0, 1) * 0.75)
    seams = lines_mask(H, W, list(range(0, W, 256)), 2.5, 1)
    height = spectral(H, W, 1.0, seed + 2, fmin=80) * 0.03 + seams * 0.3 + fl * 0.05
    col = mix(col, col * 0.82, seams * 0.4)
    smooth = np.full((H, W), 0.12, np.float32)
    col, height, smooth = aging_wall(col, height, smooth, seed + 10, H, W, yellow=0.7, stain_cov=0.16, peel=0.06)
    write("wallpaper_stripe", col, height, 6.0, smooth=smooth)
    material("wallpaper_stripe", (5.6, 2.8), wall=True)


def wallpaper_green(seed=31):
    H, W = 1024, 2048
    yy, xx = grid(H, W)
    base = np.array((0.16, 0.24, 0.19))
    gold = np.array((0.52, 0.44, 0.26))
    p = W / 32
    a = (xx / p + yy / p) % 1.0
    b = (xx / p - yy / p) % 1.0
    lat = np.maximum(1 - smoothstep(0.0, 0.05, np.minimum(a, 1 - a)), 1 - smoothstep(0.0, 0.05, np.minimum(b, 1 - b)))
    dots = ((np.abs(((xx / p) % 1) - 0.5) < 0.09) & (np.abs(((yy / p) % 1) - 0.5) < 0.09)).astype(np.float32)
    dots = blur(dots, 0.7)
    col = mix(rgb(base, (H, W)), rgb(gold, (H, W)), np.clip(lat * 0.55 + dots * 0.8, 0, 1))
    seams = lines_mask(H, W, list(range(0, W, 256)), 2.5, 1)
    height = spectral(H, W, 1.0, seed + 2, fmin=80) * 0.03 + seams * 0.3 + lat * 0.05
    smooth = 0.16 + lat * 0.2 + dots * 0.2
    col, height, smooth = aging_wall(col, height, smooth, seed + 10, H, W, yellow=0.35, stain_cov=0.16, peel=0.06,
                                     plaster_col=(0.6, 0.58, 0.52))
    write("wallpaper_green", col, height, 6.0, smooth=smooth)
    material("wallpaper_green", (5.6, 2.8), wall=True)


def plaster(name="plaster", seed=41, color=(0.72, 0.70, 0.64), H=1024, W=1024, tile=(2.0, 2.0), wall=False, damp=1.0):
    h = spectral(H, W, 2.1, seed) * 0.4 + spectral(H, W, 1.2, seed + 1, fmin=40) * 0.12
    crack = cracks(H, W, seed + 2, int(10 * (H * W) / (1024 * 1024)) + 3, length=(60, 300), branch=0.12)
    crack = np.clip(blur(crack, 0.6) * 1.4, 0, 1)
    col = rgb(color, (H, W)) * tint_noise((H, W), seed + 5, 0.03)
    col *= (1 - norm01(h)[..., None] * 0.07)
    col = mix(col, col * 0.4, crack * 0.75)
    body, tide = stains(H, W, seed + 6, 0.18 * damp, fmin=2)
    col = mix(col, col * np.array([0.86, 0.76, 0.58]), body * 0.45)
    col = mix(col, col * np.array([0.58, 0.46, 0.30]), tide * 0.45)
    mold = clusters(H, W, seed + 7, density=0.6, cluster_cov=0.08 * damp)
    col = mix(col, rgb((0.10, 0.11, 0.08), (H, W)), mold * 0.55)
    height = h * 0.4 - crack * 0.5 + mold * 0.1
    smooth = 0.1 + body * 0.05
    write(name, col, height, 5.0, smooth=smooth)
    material(name, tile, wall=wall)


# ====================================================================== wood

def wood_grain(H, W, seed, ax=0.08, rings=40.0):
    """Long grain along x. Returns (pattern 0..1 [late-wood lines], pores 0..1)."""
    warp = spectral(H, W, 3.0, seed, fmin=1, ax=2.5, ay=1.0) * 1.1
    warp2 = spectral(H, W, 2.2, seed + 1, fmin=2, ax=4.0, ay=1.0) * 0.18
    yy, xx = grid(H, W)
    ph = yy / H * rings + warp + warp2
    expo = 3.0 + 3.0 * norm01(spectral(H, W, 2.0, seed + 5, fmin=1, ax=3.0, ay=1.0))
    late = np.power(0.5 + 0.5 * np.sin(ph * 2 * np.pi), expo)
    var = 0.55 + 0.45 * norm01(spectral(H, W, 2.0, seed + 3, fmin=2, ax=5.0, ay=1.0))
    streak = norm01(spectral(H, W, 1.2, seed + 4, fmin=20, ax=30.0, ay=1.0))
    g = np.clip(late * var * 0.85 + streak * 0.2, 0, 1)
    pores = smoothstep(1.2, 2.6, spectral(H, W, 0.8, seed + 2, fmin=40, ax=25.0, ay=1.0))
    return g, pores


def wood_floor(seed=51):
    H, W = 1024, 1024   # 2 m x 2 m, 14 planks
    r = rng(seed)
    rows = 14
    ph = H / rows
    grain, pores = wood_grain(H, W * 2, seed, 0.05, 70)
    col = np.zeros((H, W, 3), np.float32)
    height = np.zeros((H, W), np.float32)
    smooth = np.zeros((H, W), np.float32)
    yy, xx = grid(H, W)
    base = np.array((0.27, 0.165, 0.095))
    for k in range(rows):
        y0, y1 = int(round(k * ph)), int(round((k + 1) * ph))
        cuts = sorted(r.uniform(0, W, 2).tolist())
        if cuts[1] - cuts[0] < 300:
            cuts[1] = (cuts[0] + 300 + r.uniform(0, 200)) % W
            cuts = sorted(cuts)
        segs = [(cuts[0], cuts[1]), (cuts[1], cuts[0] + W)]
        for (a, b) in segs:
            tone = r.uniform(0.75, 1.2)
            hue = np.array([1.0, r.uniform(0.92, 1.05), r.uniform(0.85, 1.05)])
            off = int(r.uniform(0, W))
            xs = np.arange(W)
            inseg = ((xs - a) % W) < (b - a)
            gx = (xs + off) % (W * 2)
            g = grain[y0:y1][:, gx]
            po = pores[y0:y1][:, gx]
            c = base * tone * hue
            pc = c[None, None, :] * (1.08 - 0.5 * g[..., None]) * (1 - 0.25 * po[..., None])
            sl = (slice(y0, y1), inseg)
            col[y0:y1][:, inseg] = pc[:, inseg]
            height[y0:y1][:, inseg] = g[:, inseg] * 0.15
            # end joints + nails
            for e in (a % W,):
                ex = int(e)
                col[y0:y1, max(0, ex - 1):ex + 1] = c * 0.25
                height[y0:y1, max(0, ex - 1):ex + 1] = -0.6
                for ny in (y0 + ph * 0.3, y0 + ph * 0.7):
                    cv2.circle(col, (int(ex + 10) % W, int(ny)), 2, (0.08, 0.07, 0.065), -1, cv2.LINE_AA)
    # gaps between plank rows
    gap = lines_mask(H, W, [], 1, 1)
    gap = np.zeros((H, W), np.float32)
    for k in range(rows):
        y = int(round(k * ph))
        gap[max(0, y - 1):y + 1, :] = 1.0
    gap = np.maximum(gap, np.roll(gap, 0, 0))
    col = mix(col, rgb((0.04, 0.03, 0.02), (H, W)), gap * 0.9)
    height = height - gap * 0.8
    # wear + dust
    wear = smoothstep(0.2, 1.0, norm01(spectral(H, W, 2.0, seed + 3)) * 1.3 - 0.2)
    dust = smoothstep(0.3, 0.9, norm01(spectral(H, W, 1.5, seed + 4, fmin=2)))
    col = mix(col, col * np.array([1.35, 1.3, 1.2]) + 0.03, wear * 0.45)
    col = mix(col, rgb((0.33, 0.30, 0.26), (H, W)), dust * 0.22)
    sc = scratches(H, W, seed + 5, 260, (10, 80), 1, 0.4)
    col = mix(col, col * 1.6, sc * 0.4)
    st, tide = stains(H, W, seed + 6, 0.06, fmin=4)
    col = mix(col, col * 0.7, st * 0.35)
    smooth = 0.55 - wear * 0.3 - dust * 0.2 - gap * 0.4 + st * 0.1
    write("wood_floor", col, height, 5.0, smooth=np.clip(smooth, 0, 1))
    material("wood_floor", (2.0, 2.0))


def wood_furniture(name="wood_dark", seed=61, base=(0.20, 0.11, 0.06), gloss=0.55, H=1024, W=1024):
    grain, pores = wood_grain(H, W, seed, 0.06, 26)
    col = rgb(base, (H, W)) * (1.15 - 0.55 * grain[..., None]) * (1 - 0.25 * pores[..., None])
    col *= tint_noise((H, W), seed + 2, 0.05)
    sc = scratches(H, W, seed + 3, 140, (6, 50), 1, 0.6)
    col = mix(col, col * 1.7 + 0.02, sc * 0.3)
    wear = smoothstep(0.6, 1.0, norm01(spectral(H, W, 1.8, seed + 4)))
    col = mix(col, col * 1.25, wear * 0.35)
    height = -grain * 0.15 - pores * 0.2 - sc * 0.3
    smooth = gloss - wear * 0.25 - sc * 0.2 - pores * 0.1
    write(name, col, height, 3.0, smooth=np.clip(smooth, 0, 1))
    material(name, (1.0, 1.0))


def painted_wood(name="paint_white", seed=71, paint=(0.70, 0.67, 0.58), H=1024, W=1024, chips=0.035):
    grain, pores = wood_grain(H, W, seed, 0.06, 30)
    wood = rgb((0.30, 0.24, 0.17), (H, W)) * (1.1 - 0.5 * grain[..., None])
    brush = spectral(H, W, 1.3, seed + 1, fmin=20, ax=15.0, ay=1.0) * 0.06
    col = rgb(paint, (H, W)) * tint_noise((H, W), seed + 2, 0.03)
    col *= (1 + brush[..., None])
    cn = spectral(H, W, 2.2, seed + 3, fmin=14) + spectral(H, W, 1.2, seed + 4, fmin=60) * 0.08
    thr = np.quantile(cn, 1 - chips)
    chip = smoothstep(thr, thr + 0.01, cn)
    edge = np.exp(-((cn - thr) ** 2) / (2 * 0.02 ** 2)).astype(np.float32)
    col = mix(col, wood, chip)
    col = mix(col, col * 0.75, edge * 0.5)
    grime = smoothstep(0.4, 1.0, norm01(spectral(H, W, 1.7, seed + 5, fmin=2)))
    col *= 1 - grime[..., None] * 0.3
    height = brush * 2 + (1 - chip) * 0.3 + grain * chip * 0.1
    smooth = 0.32 * (1 - chip) + 0.12 * chip - grime * 0.1
    write(name, col, height, 4.0, smooth=np.clip(smooth, 0, 1))
    material(name, (1.0, 1.0))


# ====================================================================== tiles, stone

def tiles(name, seed, tile_m, tile_size, grout_px, colors, H=1024, W=1024, checker=False, gloss=0.8, dirt=1.0):
    yy, xx = grid(H, W)
    tp = H / (tile_m / tile_size)
    iy = np.floor(yy / tp).astype(int)
    ix = np.floor(xx / tp).astype(int)
    ly = yy - iy * tp
    lx = xx - ix * tp
    d = np.minimum(np.minimum(ly, tp - ly), np.minimum(lx, tp - lx))
    grout = 1 - smoothstep(grout_px * 0.5, grout_px * 0.5 + 1.5, d)
    bevel = smoothstep(grout_px * 0.5, grout_px * 0.5 + 6, d)
    r = rng(seed)
    nt = int(tile_m / tile_size) + 2
    var = r.uniform(0.88, 1.1, (nt, nt))
    pick = (ix + iy) % 2 if checker else np.zeros_like(ix)
    c0, c1 = np.array(colors[0]), np.array(colors[1] if len(colors) > 1 else colors[0])
    col = np.where(pick[..., None] == 1, c1, c0).astype(np.float32)
    col *= var[iy % nt, ix % nt][..., None]
    glaze = spectral(H, W, 1.4, seed + 1, fmin=20)
    col *= 1 + glaze[..., None] * 0.025
    # cracked tiles
    cr = np.zeros((H, W), np.float32)
    for _ in range(int(6 * dirt)):
        cy, cx = r.integers(0, H), r.integers(0, W)
        pts = [(cx, cy)]
        for _ in range(4):
            cx = cx + r.integers(-25, 26)
            cy = cy + r.integers(-25, 26)
            pts.append((cx, cy))
        cv2.polylines(cr, [np.array(pts, np.int32)], False, 1.0, 1, cv2.LINE_AA)
    col = mix(col, col * 0.35, cr * 0.8)
    gcol = rgb((0.30, 0.29, 0.26), (H, W)) * (0.8 + 0.4 * norm01(spectral(H, W, 1.5, seed + 2, fmin=4)))[..., None]
    col = mix(col, gcol, grout)
    grime = smoothstep(0.45, 1.0, norm01(spectral(H, W, 1.6, seed + 3, fmin=3))) * dirt
    col *= 1 - grime[..., None] * 0.25
    body, tide = stains(H, W, seed + 4, 0.08 * dirt, fmin=4)
    col = mix(col, col * np.array([0.78, 0.72, 0.56]), body * 0.3)
    height = bevel * 0.5 + glaze * 0.01 - cr * 0.2
    smooth = gloss * bevel * (1 - grime * 0.5) + 0.08 * grout
    write(name, col, height, 6.0, smooth=np.clip(smooth, 0, 1))
    material(name, (tile_m, tile_m))


def concrete(name="concrete", seed=81, H=1024, W=1024, tone=(0.40, 0.39, 0.36), wet=1.0):
    h = spectral(H, W, 2.2, seed) * 0.5 + spectral(H, W, 1.0, seed + 1, fmin=60) * 0.2
    col = rgb(tone, (H, W)) * (0.8 + 0.25 * norm01(h))[..., None] * tint_noise((H, W), seed + 2, 0.03)
    agg = smoothstep(2.0, 2.8, spectral(H, W, 0.5, seed + 3, fmin=150))
    col = mix(col, col * 0.7, agg * 0.6)
    crack = np.clip(blur(cracks(H, W, seed + 4, 6, step=(5, 12), length=(150, 500), branch=0.15, width=2), 0.7) * 1.3, 0, 1)
    col = mix(col, col * 0.3, crack * 0.85)
    oil, tide = stains(H, W, seed + 7, 0.08, fmin=4)
    col = mix(col, col * np.array([0.55, 0.52, 0.48]), oil * 0.5)
    wetm = smoothstep(0.62, 0.8, norm01(spectral(H, W, 2.4, seed + 8))) * wet
    col = mix(col, col * 0.62, wetm * 0.8)
    height = h * 0.4 - crack * 0.8 - agg * 0.1
    smooth = 0.12 + oil * 0.25 + wetm * 0.7
    write(name, col, height, 5.0, smooth=np.clip(smooth, 0, 1))
    material(name, (2.5, 2.5))


def brick(name="brick", seed=91, H=1024, W=1024, soot=0.5, tone=(0.42, 0.20, 0.13)):
    # 0.9 m tile: 4 bricks across (0.225), 12 courses (0.075)
    yy, xx = grid(H, W)
    cw, chh = W / 4, H / 12
    row = np.floor(yy / chh).astype(int)
    xo = xx + (row % 2) * cw * 0.5
    col_i = np.floor(xo / cw).astype(int)
    lx = xo - col_i * cw
    ly = yy - row * chh
    mort = 10
    d = np.minimum(np.minimum(lx, cw - lx), np.minimum(ly, chh - ly))
    chipn = spectral(H, W, 1.2, seed + 1, fmin=30) * 2.5
    m = 1 - smoothstep(mort * 0.5, mort * 0.5 + 2, d + chipn)
    r = rng(seed)
    var = r.uniform(0.75, 1.2, (12, 5))
    hue = r.uniform(0.9, 1.1, (12, 5))
    bcol = np.array(tone)[None, None, :] * var[row % 12, col_i % 5][..., None]
    bcol = bcol * np.stack([np.ones_like(yy), hue[row % 12, col_i % 5], np.ones_like(yy)], -1)
    bcol *= 1 + spectral(H, W, 1.0, seed + 2, fmin=40)[..., None] * 0.08
    mcol = rgb((0.52, 0.50, 0.46), (H, W)) * (0.85 + 0.3 * norm01(spectral(H, W, 1.0, seed + 3, fmin=40)))[..., None]
    col = mix(bcol, mcol, m)
    s = smoothstep(0.3, 1.0, norm01(spectral(H, W, 2.0, seed + 4))) * soot
    col *= 1 - s[..., None] * 0.7
    eff = smoothstep(0.6, 0.95, norm01(spectral(H, W, 1.8, seed + 5)))
    col = mix(col, rgb((0.7, 0.68, 0.62), (H, W)), eff * 0.35)
    height = (1 - m) * 0.6 + spectral(H, W, 1.0, seed + 6, fmin=50) * 0.05 * (1 - m)
    smooth = 0.12 - s * 0.05 + 0.05 * m
    write(name, col, height, 6.0, smooth=np.clip(smooth, 0, 1))
    material(name, (0.9, 0.9))


# ====================================================================== fabrics, soft

def velvet(name="velvet", seed=101, base=(0.30, 0.06, 0.07), H=512, W=512):
    yy, xx = grid(H, W)
    weave = (np.sin(xx * 2 * np.pi / 3.0) * np.sin(yy * 2 * np.pi / 3.0)) * 0.5 + 0.5
    pile = spectral(H, W, 1.3, seed, fmin=8, ax=1.0, ay=3.0)
    col = rgb(base, (H, W)) * (0.8 + 0.3 * norm01(pile))[..., None]
    worn = smoothstep(0.55, 1.0, norm01(spectral(H, W, 2.0, seed + 1)))
    col = mix(col, col * np.array([1.6, 1.4, 1.35]) + 0.03, worn * 0.5)
    st, tide = stains(H, W, seed + 2, 0.12)
    col = mix(col, col * 0.55, st * 0.5)
    height = weave * 0.2 + pile * 0.1
    smooth = 0.18 + worn * 0.1
    write(name, col, height, 2.0, smooth=smooth)
    material(name, (0.6, 0.6))


def sheet(name="sheet", seed=111, base=(0.70, 0.67, 0.60), H=1024, W=1024, filth=1.0):
    wr = spectral(H, W, 2.6, seed, fmin=2, ax=2.0, ay=1.0)
    yy, xx = grid(H, W)
    weave = (np.sin(xx * 2 * np.pi / 2.0) + np.sin(yy * 2 * np.pi / 2.0)) * 0.25 + 0.5
    col = rgb(base, (H, W)) * (0.85 + 0.2 * norm01(wr))[..., None]
    st, tide = stains(H, W, seed + 1, 0.16 * filth, fmin=3)
    col = mix(col, col * np.array([0.84, 0.72, 0.48]), st * 0.45)
    col = mix(col, col * np.array([0.6, 0.47, 0.32]), tide * 0.4)
    st2, t2 = stains(H, W, seed + 2, 0.04 * filth, fmin=5)
    col = mix(col, col * np.array([0.40, 0.16, 0.10]), st2 * 0.55)   # old blood
    height = wr * 0.5 + weave * 0.05
    write(name, col, height, 3.0, smooth=np.full((H, W), 0.12, np.float32))
    material(name, (1.2, 1.2))


def rug(name="rug", seed=121, H=1024, W=1024, pal=((0.40, 0.08, 0.07), (0.09, 0.11, 0.22), (0.66, 0.57, 0.40), (0.20, 0.25, 0.18))):
    yy, xx = grid(H, W)
    u = (xx / W - 0.5) * 2
    v = (yy / H - 0.5) * 2
    red, navy, cream, green = [np.array(p) for p in pal]
    col = rgb(red, (H, W))
    # borders
    bu = np.maximum(np.abs(u), np.abs(v))
    col = mix(col, rgb(navy, (H, W)), ((bu > 0.86) & (bu < 0.95)).astype(np.float32))
    col = mix(col, rgb(cream, (H, W)), ((bu > 0.95) | ((bu > 0.82) & (bu < 0.84))).astype(np.float32))
    # border motif
    bm = (np.sin(np.where(np.abs(u) > np.abs(v), v, u) * 40) > 0.3) & (bu > 0.87) & (bu < 0.94)
    col = mix(col, rgb(cream, (H, W)) * 0.85, bm.astype(np.float32) * 0.8)
    # medallion
    rr = np.sqrt(u * u * 1.0 + v * v * 1.4)
    ang = np.arctan2(v, u)
    petal = 0.38 + 0.08 * np.cos(ang * 8)
    med = (rr < petal).astype(np.float32)
    col = mix(col, rgb(navy, (H, W)), med)
    inner = (rr < petal * 0.55).astype(np.float32)
    col = mix(col, rgb(cream, (H, W)), inner)
    core = (rr < 0.1).astype(np.float32)
    col = mix(col, rgb(red, (H, W)), core)
    # field motifs
    fx = (np.abs(((u * 6) % 2) - 1) + np.abs(((v * 6) % 2) - 1)) < 0.35
    field = fx & (bu < 0.8) & (rr > petal + 0.05)
    col = mix(col, rgb(green, (H, W)), field.astype(np.float32) * 0.8)
    corner = ((np.abs(u) > 0.55) & (np.abs(v) > 0.55) & (bu < 0.8)).astype(np.float32)
    col = mix(col, rgb(navy, (H, W)) * 1.2, corner * 0.35)
    # pile, fade, wear, dirt
    pile = spectral(H, W, 0.8, seed, fmin=100)
    col *= (0.85 + 0.15 * norm01(pile))[..., None]
    col = mix(col, col.mean(-1, keepdims=True) * np.array([1.05, 0.98, 0.9]), 0.25)
    wear = smoothstep(0.4, 1.0, (1 - rr * 0.8) * norm01(spectral(H, W, 1.8, seed + 1)) * 1.6)
    col = mix(col, rgb((0.55, 0.47, 0.38), (H, W)), wear * 0.45)
    st, tide = stains(H, W, seed + 2, 0.12)
    col = mix(col, col * np.array([0.5, 0.4, 0.3]), st * 0.5)
    height = norm01(pile) * 0.3 + spectral(H, W, 0.6, seed + 3, fmin=200) * 0.05
    write(name, col, height, 2.0, smooth=np.full((H, W), 0.08, np.float32))
    material(name, (1.0, 1.0))


# ====================================================================== metals, ceramics

def metal(name, seed, base, rust=0.5, gloss=0.5, metal_v=0.85, H=1024, W=1024, tile=(1.0, 1.0), brushed=False):
    n = spectral(H, W, 1.2, seed, fmin=40, ax=(20.0 if brushed else 1.0), ay=1.0)
    col = rgb(base, (H, W)) * (0.9 + 0.12 * n[..., None])
    rn = spectral(H, W, 2.0, seed + 1, fmin=2) + spectral(H, W, 1.0, seed + 2, fmin=50) * 0.4
    thr = np.quantile(rn, 1 - rust)
    rm = smoothstep(thr - 0.1, thr + 0.25, rn)
    rc0, rc1 = ((0.20, 0.17, 0.10), (0.12, 0.13, 0.08)) if base[0] > 0.6 and base[2] < 0.35 else ((0.38, 0.17, 0.07), (0.22, 0.10, 0.05))
    rcol = mix(rgb(rc0, (H, W)), rgb(rc1, (H, W)), norm01(spectral(H, W, 1.0, seed + 3, fmin=30)))
    col = mix(col, rcol, rm)
    pit = smoothstep(2.4, 3.0, spectral(H, W, 0.4, seed + 4, fmin=120)) * rm
    col = mix(col, col * 0.4, pit)
    height = n * 0.05 + rm * 0.3 + norm01(spectral(H, W, 1.0, seed + 5, fmin=60)) * rm * 0.3 - pit * 0.3
    smooth = gloss * (1 - rm) + 0.12 * rm
    metal_m = metal_v * (1 - rm)
    write(name, col, height, 3.0, metal=metal_m, smooth=np.clip(smooth, 0, 1))
    material(name, tile, metallic=1.0)


def ceramic(name="ceramic", seed=141, H=512, W=512):
    col = rgb((0.80, 0.80, 0.76), (H, W)) * tint_noise((H, W), seed, 0.02)
    f1, cid, edge = cells(H, W, 90, seed + 1)
    craze = (1 - smoothstep(0.2, 0.9, edge)) * 0.6
    col = mix(col, col * 0.7, craze * 0.4)
    yy, xx = grid(H, W)
    drip = np.zeros((H, W), np.float32)
    r = rng(seed + 2)
    for _ in range(12):
        x = r.integers(0, W)
        y0 = r.integers(0, H)
        L = r.integers(40, 200)
        for y in range(y0, y0 + L):
            drip[y % H, (x + int(np.sin(y * 0.05) * 2)) % W] = 1.0 - (y - y0) / L
    drip = blur(drip, 2.0) * 6
    col = mix(col, col * np.array([0.62, 0.42, 0.25]), np.clip(drip, 0, 1) * 0.7)
    grime = smoothstep(0.45, 1.0, norm01(spectral(H, W, 1.8, seed + 3)))
    col *= 1 - grime[..., None] * 0.25
    height = craze * 0.1
    smooth = 0.85 - grime * 0.4 - np.clip(drip, 0, 1) * 0.3
    write(name, col, height, 2.0, smooth=np.clip(smooth, 0, 1))
    material(name, (0.6, 0.6))


# ====================================================================== exterior

def siding(name="siding", seed=151, H=1024, W=1024):
    yy, xx = grid(H, W)
    boards = 14
    bh = H / boards
    ly = yy % bh
    lap = smoothstep(0, bh, ly)
    grain, pores = wood_grain(H, W, seed, 0.05, 50)
    wood = rgb((0.36, 0.34, 0.31), (H, W)) * (1.1 - 0.4 * grain[..., None])
    paint = rgb((0.62, 0.62, 0.58), (H, W)) * tint_noise((H, W), seed + 1, 0.03)
    pn = spectral(H, W, 2.0, seed + 2, fmin=3, ax=3.0, ay=1.0) + spectral(H, W, 1.0, seed + 5, fmin=40) * 0.2
    peel = smoothstep(0.9, 1.0, pn)
    col = mix(paint, wood, peel)
    col *= (0.6 + 0.4 * lap)[..., None]
    streak = smoothstep(0.5, 1.0, norm01(spectral(H, W, 1.5, seed + 3, fmin=4, ax=1.0, ay=12.0)))
    col *= 1 - streak[..., None] * 0.2
    height = lap * 0.8 + grain * peel * 0.1
    smooth = 0.25 * (1 - peel) + 0.1 * peel + 0.3 * streak
    write(name, col, height, 5.0, smooth=np.clip(smooth, 0, 1))
    material(name, (2.0, 2.0))


def shingles(name="roof", seed=161, H=1024, W=1024):
    yy, xx = grid(H, W)
    rows = 12
    rh = H / rows
    row = np.floor(yy / rh).astype(int)
    ly = (yy - row * rh) / rh
    tw = W / 8
    xo = xx + (row % 2) * tw * 0.5
    ti = np.floor(xo / tw).astype(int)
    lx = (xo - ti * tw) / tw
    r = rng(seed)
    var = r.uniform(0.7, 1.2, (rows, 9))
    col = rgb((0.17, 0.16, 0.16), (H, W)) * var[row % rows, ti % 9][..., None]
    gap = 1 - smoothstep(0.0, 0.04, np.minimum(lx, 1 - lx))
    col *= (1 - gap * 0.6)[..., None]
    col *= (0.55 + 0.45 * ly)[..., None]
    moss = smoothstep(0.55, 0.95, norm01(spectral(H, W, 2.0, seed + 1)))
    col = mix(col, rgb((0.16, 0.2, 0.09), (H, W)), moss * 0.5)
    height = ly * 0.7 - gap * 0.4 + spectral(H, W, 1.0, seed + 2, fmin=60) * 0.05
    write(name, col, height, 5.0, smooth=np.full((H, W), 0.2, np.float32) + moss * 0.1)
    material(name, (2.0, 2.0))


def ground(name="ground", seed=171, H=1024, W=1024):
    h = spectral(H, W, 2.0, seed) * 0.6 + spectral(H, W, 1.0, seed + 1, fmin=60) * 0.2
    mud = rgb((0.17, 0.12, 0.08), (H, W)) * (0.8 + 0.3 * norm01(h))[..., None]
    grass = smoothstep(0.45, 0.8, norm01(spectral(H, W, 1.6, seed + 2)))
    blades = smoothstep(1.4, 2.2, spectral(H, W, 0.5, seed + 3, fmin=120, ax=1.0, ay=0.25))
    gcol = rgb((0.10, 0.13, 0.06), (H, W)) * (0.7 + 0.6 * blades[..., None])
    col = mix(mud, gcol, grass * 0.85)
    pud = smoothstep(0.7, 0.78, norm01(spectral(H, W, 2.5, seed + 4)))
    col = mix(col, col * 0.4, pud)
    height = h * 0.5 + blades * grass * 0.3 - pud * 0.4
    smooth = 0.3 + pud * 0.65
    write(name, col, height, 4.0, smooth=np.clip(smooth, 0, 1))
    material(name, (3.0, 3.0))


def stone(name="stone", seed=181, H=1024, W=1024):
    f1, cid, edge = cells(H, W, 0, seed, jitter=0.6, grid=(4, 4))
    r = rng(seed + 1)
    tone = r.uniform(0.75, 1.15, cid.max() + 1)[cid]
    h = spectral(H, W, 1.8, seed + 2) * 0.3 + spectral(H, W, 1.0, seed + 3, fmin=50) * 0.1
    col = rgb((0.36, 0.35, 0.33), (H, W)) * tone[..., None] * (0.85 + 0.25 * norm01(h))[..., None]
    joint = 1 - smoothstep(1.0, 4.0, edge)
    col = mix(col, col * 0.3, joint)
    moss = smoothstep(0.6, 0.95, norm01(spectral(H, W, 2.0, seed + 4))) * joint
    col = mix(col, rgb((0.12, 0.15, 0.07), (H, W)), moss * 0.6)
    height = h + (1 - joint) * 0.5
    write(name, col, height, 4.0, smooth=np.full((H, W), 0.2, np.float32))
    material(name, (1.5, 1.5))


# ====================================================================== misc props

def cardboard(name="cardboard", seed=191, H=512, W=512):
    yy, xx = grid(H, W)
    corr = 0.5 + 0.5 * np.sin(xx * 2 * np.pi / 7.0)
    col = rgb((0.47, 0.34, 0.20), (H, W)) * (0.92 + 0.08 * corr[..., None]) * tint_noise((H, W), seed, 0.05)
    st, tide = stains(H, W, seed + 1, 0.14, fmin=3)
    col = mix(col, col * np.array([0.7, 0.6, 0.5]), st * 0.4)
    col = mix(col, col * 0.6, tide * 0.4)
    height = corr * 0.1 + spectral(H, W, 1.5, seed + 2, fmin=3) * 0.2
    write(name, col, height, 3.0, smooth=np.full((H, W), 0.1, np.float32))
    material(name, (0.8, 0.8))


def pegboard(name="pegboard", seed=201, H=1024, W=1024):
    yy, xx = grid(H, W)
    p = W / 20
    d = np.sqrt(((xx % p) - p / 2) ** 2 + ((yy % p) - p / 2) ** 2)
    hole = 1 - smoothstep(4, 6, d)
    col = rgb((0.38, 0.27, 0.16), (H, W)) * tint_noise((H, W), seed, 0.06)
    col = mix(col, rgb((0.02, 0.02, 0.02), (H, W)), hole)
    grime = smoothstep(0.4, 1.0, norm01(spectral(H, W, 1.8, seed + 1)))
    col *= 1 - grime[..., None] * 0.35
    write(name, col, -hole, 6.0, smooth=np.full((H, W), 0.15, np.float32))
    material(name, (1.2, 1.2))


def books(name="books", seed=211, H=512, W=1024):
    """Spine atlas: 8 columns of book spines (u 0..1 across a book picks a column)."""
    r = rng(seed)
    cols = [(0.30, 0.06, 0.05), (0.08, 0.13, 0.10), (0.10, 0.10, 0.18), (0.36, 0.26, 0.14),
            (0.14, 0.05, 0.08), (0.25, 0.24, 0.20), (0.05, 0.05, 0.05), (0.42, 0.33, 0.18)]
    col = np.zeros((H, W, 3), np.float32)
    yy, xx = grid(H, W)
    cw = W // 8
    for i, c in enumerate(cols):
        sl = slice(i * cw, (i + 1) * cw)
        col[:, sl] = c
        for b in r.uniform(0.1, 0.9, r.integers(2, 4)):
            y = int(b * H)
            col[y:y + 6, sl] = (0.55, 0.45, 0.22)
    leather = spectral(H, W, 1.0, seed + 1, fmin=60)
    col *= (0.85 + 0.1 * leather[..., None])
    worn = smoothstep(0.5, 1.0, norm01(spectral(H, W, 1.6, seed + 2)))
    col = mix(col, col * 1.4 + 0.02, worn * 0.4)
    write(name, col, leather * 0.1, 2.0, smooth=np.full((H, W), 0.3, np.float32))
    material(name, (1.0, 1.0))


def fire(name="embers", seed=221, H=512, W=512):
    n = norm01(spectral(H, W, 1.6, seed, fmin=3))
    f1, cid, edge = cells(H, W, 60, seed + 1)
    coal = smoothstep(1.0, 4.0, edge)
    glow = np.clip((1 - coal) * 1.2 + n * 0.4 - 0.3, 0, 1)
    col = rgb((0.05, 0.04, 0.035), (H, W)) * (0.6 + 0.6 * coal[..., None])
    emis = np.stack([glow, glow ** 2 * 0.45, glow ** 4 * 0.12], -1)
    write(name, col + emis * 0.2, coal * 0.6, 4.0, smooth=np.full((H, W), 0.1, np.float32))
    save_jpg(os.path.join(OUT, name + "_e.jpg"), emis, 90)
    os.replace(os.path.join(OUT, name + "_e.jpg"), os.path.join(OUT, name + "_e.bytes"))
    material(name, (0.8, 0.8), emission=[3.0, 1.2, 0.35])


# ====================================================================== alpha decals

def decals(seed=231):
    S = 512
    yy, xx = grid(S, S)
    u = (xx / S - 0.5) * 2
    v = (yy / S - 0.5) * 2
    r = np.sqrt(u * u + v * v)

    def blobby(sd, falloff=0.9):
        n = spectral(S, S, 1.9, sd, fmin=2) * 0.35
        return smoothstep(falloff, falloff - 0.4, r + n)

    # grime smudge (dark, soft)
    a = blobby(seed) * norm01(spectral(S, S, 1.3, seed + 1, fmin=6)) * 0.85
    write("decal_grime", rgb((0.06, 0.05, 0.04), (S, S)), alpha=np.clip(a, 0, 1))
    material("decal_grime", (1.0, 1.0), mode="fade", smooth=0.2)

    # slime puddle (Jeongmonster trail): glossy, dark green-grey, raised edge
    body = blobby(seed + 2, 0.95)
    edge = np.clip(body - smoothstep(0.85, 0.35, r + spectral(S, S, 1.9, seed + 2, fmin=2) * 0.35) * 0, 0, 1)
    bubbles = smoothstep(2.3, 2.9, spectral(S, S, 0.6, seed + 3, fmin=80)) * body
    col = rgb((0.10, 0.11, 0.07), (S, S)) * (0.8 + 0.4 * norm01(spectral(S, S, 1.5, seed + 4, fmin=4)))[..., None]
    h = body * 0.6 + bubbles * 0.5
    write("decal_slime", col, h, 8.0, smooth=np.clip(body * 0.95, 0, 1), alpha=np.clip(body * 0.92, 0, 1))
    material("decal_slime", (1.0, 1.0), mode="fade")

    # dried blood
    b = blobby(seed + 5, 0.85)
    spat = smoothstep(2.0, 2.6, spectral(S, S, 1.0, seed + 6, fmin=20)) * smoothstep(1.0, 0.5, r)
    a = np.clip(b * 0.9 + spat * 0.8, 0, 1)
    col = rgb((0.20, 0.03, 0.02), (S, S)) * (0.6 + 0.5 * norm01(spectral(S, S, 1.5, seed + 7, fmin=4)))[..., None]
    write("decal_blood", col, a * 0.2, 3.0, smooth=np.full((S, S), 0.35, np.float32), alpha=a)
    material("decal_blood", (1.0, 1.0), mode="fade")

    # cobweb
    cw = np.zeros((S, S), np.float32)
    rr = rng(seed + 8)
    cx, cy = 0, 0
    spokes = []
    for k in range(11):
        ang = (k / 10) * (np.pi / 2) + rr.normal(0, 0.03)
        L = S * rr.uniform(0.75, 1.0) * 1.35
        spokes.append(ang)
        cv2.line(cw, (cx, cy), (int(cx + np.cos(ang) * L), int(cy + np.sin(ang) * L)), 0.9, 1, cv2.LINE_AA)
    for ring in np.linspace(30, S * 1.2, 16):
        pts = []
        for ang in spokes:
            rad = ring * rr.uniform(0.92, 1.05)
            pts.append((int(cx + np.cos(ang) * rad), int(cy + np.sin(ang) * rad)))
        cv2.polylines(cw, [np.array(pts, np.int32)], False, 0.6, 1, cv2.LINE_AA)
    cw = np.clip(cw * (0.6 + 0.6 * norm01(spectral(S, S, 1.0, seed + 9, fmin=4))), 0, 1)
    write("decal_web", rgb((0.75, 0.75, 0.72), (S, S)), alpha=cw)
    material("decal_web", (1.0, 1.0), mode="fade", cull=False, smooth=0.0)

    # window glass in the rain: smudges, beads of water and the trails they leave running down.
    # tiles vertically, the game scrolls it so the water keeps running down the panes
    r2 = rng(seed + 12)
    g = smoothstep(0.3, 1.0, norm01(spectral(S, S, 1.8, seed + 10, fmin=2)))
    big = np.zeros((S * 3, S), np.float32)
    trail = np.zeros((S * 3, S), np.float32)
    for k in range(170):
        x = r2.uniform(0, S)
        y = r2.uniform(S, 2 * S)
        rad = r2.uniform(1.5, 5.5)
        if r2.uniform() < 0.45:
            L = r2.uniform(30, 160)
            pts = [(x + np.sin(t * 0.08 + k) * 2.0, y - t) for t in np.arange(0, L, 4)]
            cv2.polylines(trail, [np.array(pts, np.int32)], False, float(r2.uniform(0.4, 0.9)), max(1, int(rad * 0.5)), cv2.LINE_AA)
        cv2.circle(big, (int(x), int(y)), int(rad), 1.0, -1, cv2.LINE_AA)
    drops = big[S:2 * S] + big[:S] + big[2 * S:]
    trails = trail[S:2 * S] + trail[:S] + trail[2 * S:]
    drops = np.clip(drops, 0, 1)
    trails = np.clip(cv2.GaussianBlur(trails, (0, 0), 0.8), 0, 1)
    height = cv2.GaussianBlur(drops, (0, 0), 1.6) * 1.5 + trails * 0.3
    a = 0.14 + g * 0.25 + trails * 0.22 + drops * 0.4
    col = rgb((0.30, 0.33, 0.35), (S, S)) * (0.9 + 0.2 * g[..., None]) + drops[..., None] * 0.18
    write("glass", col, height, 9.0, smooth=np.clip(np.full((S, S), 0.95, np.float32) - g * 0.35 + drops * 0.05, 0, 1),
          alpha=np.clip(a, 0, 1))
    material("glass", (1.0, 1.0), mode="fade", cull=False)


def tally(seed=241):
    """Five scratched tally strokes, one per day, each in its own quarter-width cell (atlas 5 x 1)."""
    H, W = 256, 640
    a = np.zeros((H, W), np.float32)
    r = rng(seed)
    for k in range(5):
        cx = k * 128 + 64
        if k < 4:
            x0, y0 = cx + r.uniform(-10, 10), 30 + r.uniform(-8, 8)
            x1, y1 = cx + r.uniform(-14, 14), 226 + r.uniform(-8, 8)
        else:
            x0, y0, x1, y1 = cx - 60, 200, cx + 60, 60
        for pas in range(3):
            j = r.normal(0, 1.4, 2)
            cv2.line(a, (int(x0 + j[0]), int(y0)), (int(x1 + j[1]), int(y1)), float(r.uniform(0.5, 1.0)),
                     int(r.integers(2, 4)), cv2.LINE_AA)
    a = np.clip(a * (0.7 + 0.5 * norm01(spectral(H, W, 1.0, seed + 1, fmin=20))), 0, 1)
    col = rgb((0.86, 0.80, 0.68), (H, W))
    write("decal_tally", col, None, smooth=np.full((H, W), 0.1, np.float32), alpha=a)
    material("decal_tally", (1.0, 1.0), mode="fade")


# ====================================================================== main

GENERATORS = {
    "wallpaper_damask": wallpaper_damask,
    "wallpaper_stripe": wallpaper_stripe,
    "wallpaper_green": wallpaper_green,
    "plaster": lambda: plaster(),
    "plaster_wall": lambda: plaster("plaster_wall", 43, (0.66, 0.65, 0.60), H=1024, W=2048, tile=(5.6, 2.8), wall=True),
    "plaster_basement": lambda: plaster("plaster_basement", 45, (0.52, 0.51, 0.47), tile=(2.0, 2.0), damp=1.8),
    "wood_floor": wood_floor,
    "wood_dark": lambda: wood_furniture(),
    "wood_mid": lambda: wood_furniture("wood_mid", 63, (0.30, 0.19, 0.10), 0.45),
    "wood_raw": lambda: wood_furniture("wood_raw", 65, (0.42, 0.33, 0.22), 0.18),
    "paint_white": lambda: painted_wood(),
    "paint_green": lambda: painted_wood("paint_green", 73, (0.25, 0.33, 0.27), chips=0.08),
    "tiles_wall": lambda: tiles("tiles_wall", 81, 1.2, 0.15, 5, [(0.74, 0.78, 0.70)], gloss=0.85),
    "tiles_checker": lambda: tiles("tiles_checker", 83, 1.2, 0.3, 4, [(0.72, 0.70, 0.64), (0.07, 0.07, 0.07)], checker=True, gloss=0.6),
    "tiles_bath": lambda: tiles("tiles_bath", 85, 0.8, 0.05, 3, [(0.62, 0.68, 0.70)], gloss=0.7, dirt=1.4),
    "concrete": lambda: concrete(),
    "brick": lambda: brick(),
    "brick_sooty": lambda: brick("brick_sooty", 93, soot=1.2, tone=(0.36, 0.17, 0.11)),
    "velvet": lambda: velvet(),
    "velvet_green": lambda: velvet("velvet_green", 103, (0.08, 0.16, 0.12)),
    "sheet": lambda: sheet(),
    "mattress": lambda: sheet("mattress", 113, (0.62, 0.58, 0.48), filth=1.8),
    "rug": lambda: rug(),
    "rug_blue": lambda: rug("rug_blue", 123, pal=((0.10, 0.14, 0.25), (0.35, 0.08, 0.07), (0.62, 0.55, 0.40), (0.12, 0.20, 0.20))),
    "iron": lambda: metal("iron", 131, (0.16, 0.16, 0.17), rust=0.15, gloss=0.45),
    "rust": lambda: metal("rust", 133, (0.25, 0.25, 0.26), rust=0.6, gloss=0.35),
    "brass": lambda: metal("brass", 135, (0.66, 0.50, 0.26), rust=0.05, gloss=0.7, metal_v=1.0),
    "steel": lambda: metal("steel", 137, (0.52, 0.52, 0.53), rust=0.08, gloss=0.6, brushed=True),
    "ceramic": lambda: ceramic(),
    "siding": lambda: siding(),
    "roof": lambda: shingles(),
    "ground": lambda: ground(),
    "stone": lambda: stone(),
    "cardboard": lambda: cardboard(),
    "pegboard": lambda: pegboard(),
    "books": lambda: books(),
    "embers": lambda: fire(),
    "decals": decals,
    "tally": tally,
}


def main(only):
    os.makedirs(META, exist_ok=True)
    meta_path = os.path.join(META, "materials.json")
    old = {}
    if os.path.exists(meta_path):
        old = {m["name"]: m for m in json.load(open(meta_path))}
    for name, fn in GENERATORS.items():
        if only and name not in only:
            continue
        print("texture", name, flush=True)
        fn()
    old.update(MATERIALS)
    json.dump(sorted(old.values(), key=lambda m: m["name"]), open(meta_path, "w"), indent=1)
    # the Unity loader reads the same list (without nulls: JsonUtility is strict)
    clean = [{k: v for k, v in m.items() if v is not None} for m in sorted(old.values(), key=lambda m: m["name"])]
    json.dump(clean, open(os.path.join(ROOT, "Game", "Assets", "Resources", "Level", "materials.txt"), "w"), indent=1)
    print("materials:", len(old))


if __name__ == "__main__":
    main(sys.argv[1:])
