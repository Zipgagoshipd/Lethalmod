"""
Furniture and prop builders for build_house.py (inside Blender).

Convention: every builder returns a Part whose origin is the floor centre of its footprint;
the front faces local -Y, the back +Y. `rot` (degrees about Z) turns it into place.
"""
import math
import random

from house_lib import Part, define_tint

R = random.Random(7)

define_tint("cloth_dark", "sheet", (0.25, 0.22, 0.2))
define_tint("cloth_white", "sheet", (1.0, 1.0, 1.0))
define_tint("shade", "sheet", (1.05, 0.9, 0.72))
define_tint("bulb", "ceramic", (1, 1, 1), emission=[2.4, 1.9, 1.3])
define_tint("bulb_cold", "ceramic", (1, 1, 1), emission=[1.6, 1.9, 1.8])
define_tint("flame", "ceramic", (1, 1, 1), emission=[3.0, 1.6, 0.5])
define_tint("screen", "glass", (0.6, 0.65, 0.7), emission=[0.6, 0.7, 0.8], mode="opaque")
define_tint("mirror", "steel", (0.9, 0.9, 0.92), smooth=1.0)
define_tint("water", "ceramic", (0.22, 0.2, 0.12), smooth=1.0)
define_tint("black", "iron", (0.25, 0.25, 0.25))
define_tint("red", "paint_white", (0.75, 0.12, 0.1))
define_tint("straw", "wood_raw", (1.25, 1.1, 0.7))
define_tint("meat", "velvet", (1.3, 0.75, 0.7), smooth=1.6)
define_tint("fur", "velvet", (1.4, 1.5, 1.2))
define_tint("bone", "ceramic", (0.92, 0.86, 0.72))
define_tint("canvas_back", "cardboard", (0.9, 0.85, 0.75))
define_tint("piano_key", "ceramic", (1.0, 0.97, 0.88))
define_tint("glass_green", "ceramic", (0.12, 0.22, 0.14), smooth=1.05)
define_tint("glass_brown", "ceramic", (0.26, 0.14, 0.06), smooth=1.05)
define_tint("vase_blue", "ceramic", (0.55, 0.62, 0.82))
define_tint("leather", "velvet", (0.6, 0.9, 0.8))


# ====================================================================== tables & chairs

def table(name, loc, rot=0, w=1.4, d=0.8, h=0.76, mat="wood_dark", turned=True):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, h - 0.02), (w, d, 0.04), mat, bevel=0.012)
    p.box((0, 0, h - 0.09), (w - 0.12, d - 0.12, 0.1), mat, bevel=0.005)
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * (w / 2 - 0.08), sy * (d / 2 - 0.08)
            if turned:
                p.cyl((x, y, (h - 0.1) / 2), 0.03, h - 0.1, mat, segs=10, radius2=0.022)
                p.cyl((x, y, h * 0.62), 0.04, 0.08, mat, segs=10)
            else:
                p.box((x, y, (h - 0.1) / 2), (0.05, 0.05, h - 0.1), mat, bevel=0.005)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def chair(name, loc, rot=0, mat="wood_dark", seat="velvet", big=1.0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    s = big
    w, d, sh = 0.46 * s, 0.46 * s, 0.46
    p.box((0, 0, sh), (w, d, 0.05), mat, bevel=0.01)
    p.box((0, -0.01, sh + 0.04), (w - 0.06, d - 0.08, 0.05), seat, bevel=0.02)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (w / 2 - 0.03), sy * (d / 2 - 0.03), sh / 2), (0.04, 0.04, sh), mat, bevel=0.004)
    bh = 0.5 * s
    for sx in (-1, 1):
        p.box((sx * (w / 2 - 0.03), d / 2 - 0.03, sh + bh / 2), (0.04, 0.04, bh), mat, bevel=0.004)
    p.box((0, d / 2 - 0.03, sh + bh - 0.04), (w, 0.04, 0.08), mat, bevel=0.008)
    for i in range(3):
        p.box(((i - 1) * w * 0.25, d / 2 - 0.03, sh + bh * 0.45), (0.035, 0.025, bh * 0.75), mat, bevel=0.003)
    p.collider((0, 0, (sh + bh) / 2), (w, d, sh + bh))
    return p


def sofa(name, loc, rot=0, w=2.0, d=0.9, fabric="velvet", arms=True):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.27), (w, d, 0.28), fabric, bevel=0.04, segments=2)
    n = 3 if w > 1.5 else 1
    cw = (w - (0.36 if arms else 0.1)) / n
    for i in range(n):
        x = -((n - 1) * cw) / 2 + i * cw
        p.box((x, -0.05, 0.47), (cw - 0.02, d - 0.25, 0.14), fabric, bevel=0.05, segments=2)
        p.box((x, d / 2 - 0.14, 0.72), (cw - 0.03, 0.2, 0.5), fabric, bevel=0.06, segments=2, rot=0)
    p.box((0, d / 2 - 0.06, 0.55), (w, 0.12, 0.65), fabric, bevel=0.03)
    if arms:
        for sx in (-1, 1):
            p.box((sx * (w / 2 - 0.09), 0, 0.5), (0.18, d, 0.36), fabric, bevel=0.06, segments=2)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.cyl((sx * (w / 2 - 0.08), sy * (d / 2 - 0.08), 0.06), 0.03, 0.12, "wood_dark", segs=8, radius2=0.02)
    p.collider((0, 0, 0.45), (w, d, 0.9))
    return p


def bed(name, loc, rot=0, w=1.0, l=2.05, sheet="sheet", frame="wood_dark", posts=True, torn=False, hide_side=1):
    """Bed with ~0.33 m of free space underneath. The player can slide under it from the hide_side (+1 = local +X)."""
    p = Part(name, "furniture;bed", loc=loc, rot=rot)
    under = 0.33
    p.box((0, 0, under + 0.06), (w, l, 0.12), frame, bevel=0.01)
    p.box((0, 0, under + 0.2), (w - 0.06, l - 0.1, 0.18), "mattress", bevel=0.05, segments=2)
    # blanket and pillow
    p.box((0, -0.25, under + 0.31), (w + 0.02, l * 0.62, 0.06), sheet if not torn else "cloth_dark", bevel=0.025, segments=2)
    p.box((0, l / 2 - 0.3, under + 0.34), (w * 0.7, 0.36, 0.1), "cloth_white", bevel=0.045, segments=2)
    hb = 1.1 if posts else 0.95
    p.box((0, l / 2 + 0.03, hb / 2), (w + 0.08, 0.06, hb), frame, bevel=0.012)
    p.box((0, l / 2 + 0.03, hb + 0.02), (w + 0.14, 0.09, 0.05), frame, bevel=0.012)
    p.box((0, -l / 2 - 0.03, 0.35), (w + 0.08, 0.06, 0.7), frame, bevel=0.012)
    for sx in (-1, 1):
        for sy in (-1, 1):
            h = (hb + 0.12) if sy > 0 else 0.82
            p.cyl((sx * (w / 2 + 0.03), sy * (l / 2 + 0.03), h / 2), 0.035, h, frame, segs=10)
            p.sphere((sx * (w / 2 + 0.03), sy * (l / 2 + 0.03), h + 0.03), 0.045, frame, segs=10, rings=6)
    if torn:
        for i in range(5):
            p.box((R.uniform(-0.3, 0.3), R.uniform(-0.7, 0.5), under + 0.33), (R.uniform(0.15, 0.4), R.uniform(0.1, 0.3), 0.03),
                  "cloth_dark", rot=R.uniform(0, 180), bevel=0.01)
    # collider leaves the space under the bed free
    p.collider((0, 0, under + 0.25 + 0.1), (w + 0.1, l + 0.1, 0.5))
    p.collider((0, l / 2 + 0.03, hb / 2), (w + 0.1, 0.08, hb))
    p.collider((0, -l / 2 - 0.03, 0.35), (w + 0.1, 0.08, 0.7))
    # hiding place: eyes under the bed looking out of the open side; the way out is beside the bed on that side
    ex = hide_side * (w / 2 + 0.5)
    Part(name + "_hide", f"hide;type=bed;exitlocal={ex:.3f},-0.15", parent=p, loc=(hide_side * w * 0.12, -0.15, 0.16),
         rot=90 * hide_side, static=False)
    return p


def nightstand(name, loc, rot=0, mat="wood_dark"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.3), (0.45, 0.38, 0.6), mat, bevel=0.012)
    p.box((0, -0.192, 0.45), (0.38, 0.012, 0.14), mat, bevel=0.004)
    p.sphere((0, -0.205, 0.45), 0.014, "brass")
    p.collider((0, 0, 0.3), (0.45, 0.38, 0.6))
    return p


# ====================================================================== storage

def wardrobe(name, loc, rot=0, w=1.0, d=0.6, h=2.0, mat="wood_dark", louvre=True):
    """Hollow wardrobe with two hinged doors (children 'door' parts). A 'hide' marker sits inside."""
    p = Part(name, "furniture;wardrobe", loc=loc, rot=rot)
    th = 0.025
    p.box((0, d / 2 - th / 2, h / 2), (w, th, h), mat)                       # back
    for sx in (-1, 1):
        p.box((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h), mat, bevel=0.005)   # sides
    p.box((0, 0, h - th / 2), (w + 0.04, d + 0.04, th), mat, bevel=0.008)     # top
    p.box((0, 0, h + 0.04), (w + 0.1, d + 0.08, 0.06), mat, bevel=0.012)     # cornice
    p.box((0, 0, 0.06), (w, d, 0.12), mat, bevel=0.006)                       # plinth
    p.box((0, 0.0, h - 0.25), (w - 0.06, 0.02, 0.02), "brass")               # hanging rail (front-back centre)
    p.cyl((0, 0.05, h - 0.27), 0.012, w - 0.08, "brass", segs=8, axis="X")
    for sx in (-1, 1):
        p.collider((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h))
    p.collider((0, d / 2 - th / 2, h / 2), (w, th, h))
    p.collider((0, 0, h - th / 2), (w, d, th))
    p.collider((0, 0, 0.06), (w, d, 0.12))
    dw = w / 2 - 0.01
    for sx in (-1, 1):
        hinge_x = sx * (w / 2 - 0.005)
        door = Part(name + "_door" + ("L" if sx < 0 else "R"), f"door;sign={sx};angle=105;small=1",
                    parent=p, loc=(hinge_x, -d / 2 - 0.01, 0.12), rot=0, static=False)
        cx = -sx * dw / 2
        dh = h - 0.16
        door.box((cx, 0, dh / 2), (dw, 0.022, dh), mat, bevel=0.004)
        if louvre:
            for i in range(14):
                z = 0.25 + i * (dh * 0.55) / 14
                door.box((cx, -0.006, z + dh * 0.1), (dw - 0.1, 0.012, 0.025), mat, bevel=0.002)
        door.box((cx, -0.012, dh * 0.82), (dw - 0.1, 0.006, dh * 0.22), mat, bevel=0.003)
        door.sphere((-sx * (dw - 0.06), -0.025, dh * 0.5), 0.016, "brass")
        door.collider((cx, 0, dh / 2), (dw, 0.03, dh))
    Part(name + "_hide", "hide;type=wardrobe", parent=p, loc=(0, 0.02, 1.55), rot=0, static=False)
    return p


def bookshelf(name, loc, rot=0, w=1.4, d=0.34, h=2.0, mat="wood_dark", fill=0.85):
    p = Part(name, "furniture", loc=loc, rot=rot)
    th = 0.025
    p.box((0, d / 2 - 0.01, h / 2), (w, 0.02, h), mat)
    for sx in (-1, 1):
        p.box((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h), mat, bevel=0.004)
    shelves = 5
    for i in range(shelves + 1):
        z = 0.08 + i * (h - 0.12) / shelves
        p.box((0, 0, z), (w - 0.01, d, th), mat, bevel=0.004)
        if i == shelves:
            break
        # books
        x = -w / 2 + th + 0.01
        shelf_h = (h - 0.12) / shelves - 0.04
        while x < w / 2 - th - 0.04:
            if R.random() > fill:
                x += R.uniform(0.05, 0.15)
                continue
            bw = R.uniform(0.025, 0.06)
            bh = R.uniform(0.6, 0.95) * min(0.32, shelf_h)
            bd = R.uniform(0.18, d - 0.04)
            lean = R.uniform(-8, 8) if R.random() < 0.15 else 0
            col = R.randrange(8)
            p.box_rot((x + bw / 2, -d / 2 + bd / 2 + 0.01, z + th / 2 + bh / 2), (bw, bd, bh), "books", (0, lean, 0))
            x += bw + 0.002
    p.box((0, 0, h + 0.02), (w + 0.04, d + 0.03, 0.04), mat, bevel=0.008)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def sideboard(name, loc, rot=0, w=1.6, d=0.45, h=0.9, mat="wood_dark", drawers=2):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, h / 2 + 0.05), (w, d, h - 0.1), mat, bevel=0.008)
    p.box((0, 0, h - 0.01), (w + 0.04, d + 0.03, 0.03), mat, bevel=0.01)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (w / 2 - 0.04), sy * (d / 2 - 0.04), 0.05), (0.05, 0.05, 0.1), mat)
    p.collider((0, 0, h / 2), (w, d, h))
    # front panels (cabinet doors) and drawers (children, can be pulled open)
    dw = (w - 0.06) / drawers
    for i in range(drawers):
        x = -w / 2 + 0.03 + dw * (i + 0.5)
        dr = Part(f"{name}_drawer{i}", "drawer;slide=0.32", parent=p, loc=(x, -d / 2, h - 0.17), static=False)
        dr.box((0, -0.012, 0), (dw - 0.02, 0.025, 0.14), mat, bevel=0.004)
        dr.box((0, d / 2 - 0.02, -0.04), (dw - 0.06, d - 0.06, 0.012), mat)
        for sx in (-1, 1):
            dr.box((sx * (dw / 2 - 0.04), d / 2 - 0.02, -0.01), (0.012, d - 0.06, 0.08), mat)
        dr.box((0, d - 0.05, -0.01), (dw - 0.06, 0.012, 0.08), mat)
        dr.cyl((0, -0.03, 0), 0.008, 0.09, "brass", segs=8, axis="X")
        dr.collider((0, -0.012, 0), (dw - 0.02, 0.03, 0.14))
        p.box((x, -d / 2 - 0.005, h * 0.42), (dw - 0.03, 0.012, h * 0.55), mat, bevel=0.004)
        p.sphere((x + (dw * 0.3 if i % 2 else -dw * 0.3), -d / 2 - 0.018, h * 0.45), 0.013, "brass")
    return p


def dresser(name, loc, rot=0, w=1.2, d=0.5, h=0.95, mat="wood_dark", mirror=True):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, h / 2), (w, d, h), mat, bevel=0.008)
    p.box((0, 0, h + 0.015), (w + 0.04, d + 0.03, 0.03), mat, bevel=0.01)
    p.collider((0, 0, h / 2), (w, d, h))
    for i in range(3):
        z = h - 0.16 - i * 0.27
        dr = Part(f"{name}_drawer{i}", "drawer;slide=0.35", parent=p, loc=(0, -d / 2, z), static=False)
        dr.box((0, -0.012, 0), (w - 0.06, 0.025, 0.22), mat, bevel=0.005)
        dr.box((0, d / 2 - 0.02, -0.06), (w - 0.1, d - 0.06, 0.012), mat)
        for sx in (-1, 1):
            dr.box((sx * (w / 2 - 0.06), d / 2 - 0.02, -0.02), (0.012, d - 0.06, 0.14), mat)
        dr.box((0, d - 0.05, -0.02), (w - 0.1, 0.012, 0.14), mat)
        for sx in (-1, 1):
            dr.cyl((sx * w * 0.25, -0.03, 0), 0.008, 0.1, "brass", segs=8, axis="X")
        dr.collider((0, -0.012, 0), (w - 0.06, 0.03, 0.22))
    if mirror:
        p.box((0, d / 2 - 0.03, h + 0.55), (w * 0.7, 0.03, 0.85), mat, bevel=0.01)
        p.box((0, d / 2 - 0.05, h + 0.55), (w * 0.6, 0.01, 0.75), "mirror")
    return p


def shelf_unit(name, loc, rot=0, w=1.6, d=0.45, h=1.9, mat="rust", props=True, jar_mat="glass_brown"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (w / 2 - 0.02), sy * (d / 2 - 0.02), h / 2), (0.035, 0.035, h), mat)
    for i in range(5):
        z = 0.1 + i * (h - 0.15) / 4
        p.box((0, 0, z), (w, d, 0.02), mat)
        if props and i < 4:
            x = -w / 2 + 0.1
            while x < w / 2 - 0.1:
                k = R.random()
                if k < 0.35:
                    r = R.uniform(0.04, 0.06)
                    hh = R.uniform(0.12, 0.22)
                    p.cyl((x + r, R.uniform(-0.1, 0.1), z + 0.01 + hh / 2), r, hh, jar_mat, segs=10)
                    p.cyl((x + r, 0, z + 0.01 + hh + 0.01), r * 0.8, 0.02, "rust", segs=10)
                    x += r * 2 + 0.03
                elif k < 0.55:
                    r = 0.09
                    p.cyl((x + r, 0, z + 0.12), r, 0.22, "rust", segs=12)
                    x += r * 2 + 0.03
                elif k < 0.75:
                    bw = R.uniform(0.2, 0.35)
                    p.box((x + bw / 2, 0, z + 0.12), (bw, d * 0.8, 0.22), "cardboard", bevel=0.004)
                    x += bw + 0.03
                else:
                    x += R.uniform(0.1, 0.25)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def crate(name, loc, rot=0, s=0.6, h=None, mat="wood_raw"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    h = h or s
    p.box((0, 0, h / 2), (s - 0.02, s - 0.02, h - 0.02), mat)
    for i in range(3):
        z = 0.05 + i * (h - 0.1) / 2
        for sy in (-1, 1):
            p.box((0, sy * s / 2, z), (s, 0.02, 0.08), mat, bevel=0.004)
        for sx in (-1, 1):
            p.box((sx * s / 2, 0, z), (0.02, s, 0.08), mat, bevel=0.004)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (s / 2 - 0.02), sy * (s / 2 - 0.02), h / 2), (0.05, 0.05, h), mat, bevel=0.004)
    p.collider((0, 0, h / 2), (s, s, h))
    return p


def barrel(name, loc, rot=0, r=0.3, h=0.85, mat="rust"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.cyl((0, 0, h * 0.25), r * 0.92, h * 0.5, mat, segs=16, radius2=r)
    p.cyl((0, 0, h * 0.75), r, h * 0.5, mat, segs=16, radius2=r * 0.92)
    for z in (0.08, h * 0.35, h * 0.65, h - 0.08):
        p.cyl((0, 0, z), r * (0.95 if z in (0.08, h - 0.08) else 1.0) + 0.008, 0.03, "iron", segs=16)
    p.collider((0, 0, h / 2), (r * 2, r * 2, h))
    return p


# ====================================================================== rooms' feature pieces

def fireplace(name, loc, rot=0, w=1.6, d=0.5, h=1.25):
    p = Part(name, "furniture;fireplace", loc=loc, rot=rot)
    # brick surround with an opening
    ow, oh = 0.8, 0.75
    p.box((-(w + ow) / 4, 0, oh / 2), ((w - ow) / 2, d, oh), "brick_sooty")
    p.box(((w + ow) / 4, 0, oh / 2), ((w - ow) / 2, d, oh), "brick_sooty")
    p.box((0, 0, (oh + h) / 2), (w, d, h - oh), "brick_sooty")
    p.box((0, 0.05, oh / 2), (ow, d - 0.1, oh), "brick_sooty")   # back of the firebox (recessed)
    p.box((0, 0.08, 0.02), (ow, d - 0.16, 0.04), "embers")
    p.box((0, -d / 2 - 0.02, h + 0.03), (w + 0.25, 0.28, 0.06), "wood_dark", bevel=0.012)   # mantel
    p.box((0, -d / 2 - 0.06, 0.02), (w + 0.3, 0.45, 0.04), "stone")                        # hearth
    for i in range(3):
        p.cyl((R.uniform(-0.2, 0.2), R.uniform(-0.05, 0.1), 0.09), 0.05, 0.45, "wood_raw", segs=8, axis="X", rot=R.uniform(-30, 30))
    p.collider((0, 0, h / 2), (w, d, h))
    p.collider((0, -d / 2 - 0.02, h + 0.03), (w + 0.25, 0.28, 0.06))   # the mantel (things stand on it)
    p.collider((0, -d / 2 - 0.06, 0.02), (w + 0.3, 0.45, 0.04))
    return p


def grandfather_clock(name, loc, rot=0):
    p = Part(name, "furniture;clock", loc=loc, rot=rot)
    p.box((0, 0, 0.12), (0.52, 0.32, 0.24), "wood_dark", bevel=0.01)
    p.box((0, 0, 0.95), (0.42, 0.26, 1.45), "wood_dark", bevel=0.008)
    p.box((0, -0.135, 0.95), (0.3, 0.01, 1.0), "glass")
    p.box((0, 0, 1.92), (0.5, 0.3, 0.5), "wood_dark", bevel=0.01)
    p.box((0, 0, 2.2), (0.56, 0.34, 0.08), "wood_dark", bevel=0.015)
    p.cyl((0, -0.152, 1.93), 0.17, 0.01, "piano_key", segs=24, axis="Y")
    for k in range(12):
        a = k / 12 * 2 * math.pi
        p.box((math.sin(a) * 0.14, -0.158, 1.93 + math.cos(a) * 0.14), (0.008, 0.004, 0.025), "black", rot=0)
    hands = Part(name + "_hands", "clockhands", parent=p, loc=(0, -0.162, 1.93), static=False)
    hands.box((0, 0, 0.05), (0.008, 0.004, 0.1), "black")
    hands.box((0, -0.002, 0.07), (0.006, 0.004, 0.14), "black")
    pend = Part(name + "_pendulum", "pendulum", parent=p, loc=(0, -0.06, 1.62), static=False)
    pend.box((0, 0, -0.35), (0.012, 0.008, 0.7), "brass")
    pend.cyl((0, 0, -0.72), 0.07, 0.015, "brass", segs=16, axis="Y")
    p.collider((0, 0, 1.1), (0.52, 0.34, 2.24))
    return p


def chandelier(name, loc):
    """Hangs from loc (ceiling point). The brass key hangs from it on a string (added by the caller)."""
    p = Part(name, "chandelier", loc=loc, rot=0, static=False)
    p.cyl((0, 0, -0.15), 0.008, 0.3, "iron", segs=6)
    p.sphere((0, 0, -0.38), 0.07, "brass", segs=12, rings=8, scale=(1, 1, 1.4))
    for k in range(6):
        a = k / 6 * 2 * math.pi
        x, y = math.cos(a) * 0.32, math.sin(a) * 0.32
        p.cyl_dir((math.cos(a) * 0.05, math.sin(a) * 0.05, -0.45), (x, y, -0.4), 0.01, 0.01, "brass", segs=6)
        p.cyl((x, y, -0.38), 0.03, 0.04, "brass", segs=10)
        p.cyl((x, y, -0.32), 0.012, 0.09, "bulb", segs=8)
    p.cyl((0, 0, -0.55), 0.03, 0.12, "brass", segs=10, radius2=0.005)
    return p


def crt_tv(name, loc, rot=0):
    p = Part(name, "furniture;tv", loc=loc, rot=rot)
    p.box((0, 0, 0.3), (0.7, 0.45, 0.6), "wood_mid", bevel=0.01)
    p.box((0, 0.02, 0.82), (0.62, 0.5, 0.46), "black", bevel=0.04, segments=2)
    p.box((0, 0.2, 0.82), (0.45, 0.25, 0.36), "black", bevel=0.04)
    scr = Part(name + "_screen", "tvscreen", parent=p, loc=(0, -0.233, 0.83), static=False)
    scr.box((0, 0, 0), (0.46, 0.012, 0.34), "screen", bevel=0.02)
    for sx in (-1, 1):
        p.cyl_dir((sx * 0.05, 0.1, 1.05), (sx * 0.25, 0.15, 1.4), 0.004, 0.003, "steel", segs=5)
    p.collider((0, 0, 0.52), (0.7, 0.5, 1.05))
    return p


def piano(name, loc, rot=0):
    p = Part(name, "furniture;piano", loc=loc, rot=rot)
    w, d, h = 1.45, 0.55, 1.25
    p.box((0, 0.08, h / 2), (w, d - 0.16, h), "wood_dark", bevel=0.01)
    p.box((0, -0.12, 0.7), (w, 0.36, 0.06), "wood_dark", bevel=0.008)
    p.box((0, -0.12, 0.745), (w - 0.12, 0.2, 0.03), "piano_key")
    for i in range(36):
        x = -w / 2 + 0.1 + i * (w - 0.2) / 36
        if i % 7 in (0, 1, 3, 4, 5):
            p.box((x + 0.02, -0.08, 0.77), (0.012, 0.11, 0.02), "black")
    p.box((0, -0.27, 0.35), (w - 0.12, 0.04, 0.7), "wood_dark", bevel=0.006)
    for sx in (-1, 1):
        p.box((sx * (w / 2 - 0.03), -0.2, 0.36), (0.06, 0.06, 0.72), "wood_dark", bevel=0.006)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def floor_lamp(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.cyl((0, 0, 0.02), 0.16, 0.04, "brass", segs=16)
    p.cyl((0, 0, 0.8), 0.015, 1.55, "brass", segs=8)
    p.cyl((0, 0, 1.6), 0.22, 0.28, "shade", segs=16, radius2=0.13, cap=False)
    p.sphere((0, 0, 1.52), 0.04, "bulb")
    p.collider((0, 0, 0.8), (0.3, 0.3, 1.6))
    return p


def table_lamp(part, pos, shade="shade"):
    x, y, z = pos
    part.cyl((x, y, z + 0.015), 0.08, 0.03, "brass", segs=12)
    part.cyl((x, y, z + 0.17), 0.04, 0.28, "vase_blue", segs=12, radius2=0.025)
    part.cyl((x, y, z + 0.39), 0.15, 0.18, shade, segs=16, radius2=0.09, cap=False)
    part.sphere((x, y, z + 0.34), 0.03, "bulb")


def desk(name, loc, rot=0, w=1.3, d=0.65, h=0.76, mat="wood_dark"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, h - 0.02), (w, d, 0.04), mat, bevel=0.01)
    p.box((w / 2 - 0.22, 0, (h - 0.04) / 2), (0.42, d - 0.04, h - 0.04), mat, bevel=0.006)
    p.box((-w / 2 + 0.03, 0, (h - 0.04) / 2), (0.04, d - 0.04, h - 0.04), mat)
    p.box((0, d / 2 - 0.03, h * 0.6), (w - 0.06, 0.02, h * 0.6), mat)
    p.collider((0, 0, h / 2), (w, d, h))
    for i in range(3):
        z = h - 0.14 - i * 0.2
        dr = Part(f"{name}_drawer{i}", "drawer;slide=0.4", parent=p, loc=(w / 2 - 0.22, -d / 2, z), static=False)
        dr.box((0, -0.012, 0), (0.38, 0.025, 0.16), mat, bevel=0.004)
        dr.box((0, d / 2 - 0.03, -0.05), (0.34, d - 0.08, 0.012), mat)
        for sx in (-1, 1):
            dr.box((sx * 0.17, d / 2 - 0.03, -0.015), (0.012, d - 0.08, 0.1), mat)
        dr.box((0, d - 0.07, -0.015), (0.34, 0.012, 0.1), mat)
        dr.cyl((0, -0.03, 0), 0.008, 0.08, "brass", segs=8, axis="X")
        dr.collider((0, -0.012, 0), (0.38, 0.03, 0.16))
    return p


# ====================================================================== kitchen & bath

def counter(name, loc, rot=0, w=2.0, d=0.6, h=0.9, sink_x=None, top="stone"):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0.02, h / 2), (w, d - 0.04, h - 0.04), "paint_green", bevel=0.006)
    p.box((0, -0.01, 0.05), (w - 0.02, d - 0.1, 0.1), "black")
    if sink_x is None:
        p.box((0, 0, h - 0.02), (w + 0.02, d + 0.02, 0.04), top, bevel=0.006)
    else:
        for (a, b) in ((-w / 2 - 0.01, sink_x - 0.3), (sink_x + 0.3, w / 2 + 0.01)):
            p.box(((a + b) / 2, 0, h - 0.02), (b - a, d + 0.02, 0.04), top, bevel=0.004)
        for sy in (-1, 1):
            p.box((sink_x, sy * (d / 2 - 0.04), h - 0.02), (0.6, 0.1, 0.04), top)
        p.box((sink_x, 0, h - 0.13), (0.56, d - 0.16, 0.02), "ceramic")
        for sx in (-1, 1):
            p.box((sink_x + sx * 0.28, 0, h - 0.08), (0.02, d - 0.16, 0.12), "ceramic")
        for sy in (-1, 1):
            p.box((sink_x, sy * (d / 2 - 0.09), h - 0.08), (0.56, 0.02, 0.12), "ceramic")
        p.cyl((sink_x, d / 2 - 0.06, h + 0.12), 0.015, 0.25, "steel", segs=8)
        p.cyl((sink_x, d / 2 - 0.15, h + 0.24), 0.012, 0.18, "steel", segs=8, axis="Y")
    n = max(1, int(w / 0.5))
    for i in range(n):
        x = -w / 2 + (i + 0.5) * w / n
        p.box((x, -d / 2 + 0.005, h * 0.45), (w / n - 0.03, 0.012, h * 0.62), "paint_green", bevel=0.004)
        p.cyl((x + w / n * 0.35, -d / 2 - 0.01, h * 0.68), 0.008, 0.06, "brass", segs=6)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def wall_cabinet(name, loc, rot=0, w=1.2, d=0.32, h=0.7):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, h / 2), (w, d, h), "paint_green", bevel=0.006)
    n = max(1, int(w / 0.5))
    for i in range(n):
        x = -w / 2 + (i + 0.5) * w / n
        p.box((x, -d / 2 - 0.004, h / 2), (w / n - 0.03, 0.012, h - 0.05), "paint_green", bevel=0.004)
        p.cyl((x + w / n * 0.35, -d / 2 - 0.015, 0.08), 0.008, 0.06, "brass", segs=6)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def stove(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.45), (0.7, 0.62, 0.9), "iron", bevel=0.02)
    p.box((0, -0.312, 0.42), (0.55, 0.01, 0.4), "black", bevel=0.01)
    p.cyl((0, -0.33, 0.66), 0.012, 0.5, "steel", segs=8, axis="X")
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.cyl((sx * 0.17, sy * 0.15, 0.91), 0.1, 0.02, "black", segs=16)
    p.box((0, 0.28, 1.05), (0.7, 0.06, 0.3), "iron", bevel=0.01)
    p.cyl((0.1, 0.05, 0.98), 0.12, 0.12, "rust", segs=14)
    p.collider((0, 0, 0.45), (0.7, 0.62, 0.9))
    return p


def fridge(name, loc, rot=0):
    p = Part(name, "furniture;fridge", loc=loc, rot=rot)
    w, d, h = 0.72, 0.68, 1.65
    th = 0.03
    p.box((0, d / 2 - th / 2, h / 2), (w, th, h), "steel", bevel=0.01)
    for sx in (-1, 1):
        p.box((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h), "steel", bevel=0.02)
    p.box((0, 0, h - th / 2), (w, d, th), "steel", bevel=0.04, segments=2)
    p.box((0, 0, 0.06), (w, d, 0.12), "steel", bevel=0.01)
    for z in (0.5, 0.9, 1.25):
        p.box((0, 0.02, z), (w - 0.07, d - 0.08, 0.012), "steel")
    p.collider((0, 0, h / 2), (w, d, h))
    door = Part(name + "_door", "door;sign=1;angle=110;small=1", parent=p, loc=(w / 2, -d / 2 - 0.01, 0.12), static=False)
    door.box((-w / 2, -0.03, (h - 0.12) / 2), (w, 0.07, h - 0.12), "steel", bevel=0.03, segments=2)
    door.box((-w + 0.07, -0.075, (h - 0.12) * 0.6), (0.03, 0.03, 0.35), "steel", bevel=0.01)
    door.collider((-w / 2, -0.03, (h - 0.12) / 2), (w, 0.07, h - 0.12))
    Part(name + "_shelf", "spot;inside=fridge", parent=p, loc=(0, 0.05, 0.92), static=False)
    return p


def bathtub(name, loc, rot=0, l=1.7, w=0.76, h=0.6):
    p = Part(name, "furniture;tub", loc=loc, rot=rot)
    t = 0.06
    p.box((0, 0, 0.14), (l - 0.1, w - 0.1, 0.06), "ceramic", bevel=0.02)
    for sy in (-1, 1):
        p.box((0, sy * (w / 2 - t / 2), (h + 0.12) / 2), (l, t, h - 0.12), "ceramic", bevel=0.025, segments=2)
    for sx in (-1, 1):
        p.box((sx * (l / 2 - t / 2), 0, (h + 0.12) / 2), (t, w, h - 0.12), "ceramic", bevel=0.025, segments=2)
    p.box((0, 0, h * 0.62), (l - t * 2, w - t * 2, 0.01), "water")
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.sphere((sx * (l / 2 - 0.15), sy * (w / 2 - 0.12), 0.07), 0.07, "brass", segs=10, rings=6, scale=(1, 1, 1.3))
    p.cyl((l / 2 - 0.12, 0, h + 0.1), 0.015, 0.25, "brass", segs=8)
    p.collider((0, 0, h / 2), (l, w, h))
    return p


def toilet(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.cyl((0, -0.05, 0.2), 0.16, 0.4, "ceramic", segs=16, radius2=0.2)
    p.cyl((0, -0.05, 0.42), 0.2, 0.04, "wood_dark", segs=16)
    p.box((0, 0.2, 0.62), (0.42, 0.18, 0.38), "ceramic", bevel=0.02)
    p.box((0, 0.2, 0.82), (0.44, 0.2, 0.03), "ceramic", bevel=0.01)
    p.collider((0, 0.05, 0.45), (0.45, 0.6, 0.9))
    return p


def basin(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.cyl((0, 0.05, 0.4), 0.08, 0.8, "ceramic", segs=12, radius2=0.06)
    p.box((0, 0, 0.84), (0.55, 0.42, 0.12), "ceramic", bevel=0.04, segments=2)
    p.box((0, -0.01, 0.89), (0.42, 0.3, 0.02), "water")
    p.cyl((0, 0.15, 0.95), 0.012, 0.12, "brass", segs=8)
    p.collider((0, 0, 0.45), (0.55, 0.45, 0.9))
    return p


def mirror(name, loc, rot=0, w=0.5, h=0.7):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0), (w + 0.08, 0.03, h + 0.08), "wood_dark", bevel=0.01)
    p.box((0, -0.017, 0), (w, 0.005, h), "mirror")
    return p


# ====================================================================== nursery, misc

def crib(name, loc, rot=0, l=1.2, w=0.65):
    p = Part(name, "furniture", loc=loc, rot=rot)
    h = 1.0
    p.box((0, 0, 0.35), (l - 0.05, w - 0.05, 0.08), "mattress", bevel=0.02)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (l / 2), sy * (w / 2), h / 2), (0.05, 0.05, h), "paint_white", bevel=0.008)
    for sy in (-1, 1):
        p.box((0, sy * w / 2, h - 0.03), (l, 0.05, 0.05), "paint_white", bevel=0.008)
        p.box((0, sy * w / 2, 0.3), (l, 0.04, 0.05), "paint_white", bevel=0.006)
        for i in range(12):
            x = -l / 2 + 0.08 + i * (l - 0.16) / 11
            p.box((x, sy * w / 2, (0.3 + h - 0.03) / 2), (0.02, 0.02, h - 0.33), "paint_white")
    for sx in (-1, 1):
        p.box((sx * l / 2, 0, h - 0.03), (0.05, w, 0.05), "paint_white", bevel=0.008)
        p.box((sx * l / 2, 0, 0.55), (0.03, w, 0.5), "paint_white")
    p.box((R.uniform(-0.3, 0.3), 0, 0.42), (0.5, 0.45, 0.04), "cloth_dark", bevel=0.015, rot=R.uniform(-20, 20))
    p.collider((0, 0, h / 2), (l + 0.05, w + 0.05, h))
    return p


def rocking_chair(name, loc, rot=0):
    p = Part(name, "furniture;rocker", loc=loc, rot=rot, static=False)
    for sx in (-1, 1):
        for k in range(8):
            a0 = math.radians(-40 + k * 10)
            a1 = math.radians(-40 + (k + 1) * 10)
            r = 1.0
            p.cyl_dir((sx * 0.22, math.sin(a0) * r * 0.6, 1.0 - math.cos(a0) * r + 0.02),
                      (sx * 0.22, math.sin(a1) * r * 0.6, 1.0 - math.cos(a1) * r + 0.02), 0.018, 0.018, "wood_mid", segs=6)
    p.box((0, 0, 0.45), (0.5, 0.48, 0.04), "wood_mid", bevel=0.008)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.cyl((sx * 0.22, sy * 0.2, 0.24), 0.018, 0.42, "wood_mid", segs=6)
        p.cyl((sx * 0.22, 0.22, 0.75), 0.018, 0.6, "wood_mid", segs=6)
    for i in range(5):
        p.cyl(((i - 2) * 0.09, 0.23, 0.72), 0.01, 0.5, "wood_mid", segs=5)
    p.box((0, 0.23, 1.05), (0.5, 0.04, 0.06), "wood_mid", bevel=0.01)
    p.collider((0, 0, 0.55), (0.55, 0.6, 1.1))
    return p


def toy_box(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.25), (0.8, 0.45, 0.5), "paint_white", bevel=0.01)
    p.box((0, 0.02, 0.52), (0.82, 0.48, 0.04), "paint_white", bevel=0.01, rot=0)
    p.collider((0, 0, 0.27), (0.82, 0.48, 0.54))
    return p


def archery_target(name, loc, rot=0):
    p = Part(name, "furniture;target", loc=loc, rot=rot)
    p.box((0, 0.1, 0.25), (0.8, 0.5, 0.5), "straw", bevel=0.02)
    p.cyl((0, -0.06, 0.95), 0.42, 0.25, "straw", segs=24, axis="Y")
    for i, (r, m) in enumerate(((0.38, "cloth_white"), (0.3, "black"), (0.22, "cloth_white"), (0.14, "red"), (0.06, "piano_key"))):
        p.cyl((0, -0.19 - i * 0.002, 0.95), r, 0.004, m, segs=24, axis="Y")
    p.collider((0, 0, 0.6), (0.85, 0.5, 1.2))
    return p


def portrait(name, loc, rot=0, who="jeong", w=0.5, h=0.65):
    """Framed portrait on a wall: origin at the frame centre, picture faces -Y."""
    p = Part(name, f"portrait;who={who}", loc=loc, rot=rot)
    f = 0.07
    for (cx, cz, sw, sh) in ((0, h / 2 + f / 2, w + f * 2, f), (0, -h / 2 - f / 2, w + f * 2, f),
                             (-w / 2 - f / 2, 0, f, h), (w / 2 + f / 2, 0, f, h)):
        p.box((cx, 0, cz), (sw, 0.04, sh), "brass", bevel=0.012)
    p.quad((-w / 2, -0.005, -h / 2), (w / 2, -0.005, -h / 2), (w / 2, -0.005, h / 2), (-w / 2, -0.005, h / 2),
           "portrait_" + who, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)], flip=True)
    p.box((0, 0.012, 0), (w, 0.01, h), "canvas_back")
    return p


def rug(name, loc, rot=0, w=2.4, l=1.7, mat="rug"):
    p = Part(name, "rug;surface=carpet", loc=loc, rot=rot)
    p.box((0, 0, 0.006), (w, l, 0.012), mat, bevel=0.004)
    # stretch the rug texture once over the whole rug
    p.uvfn = lambda co, n: (co.x / w + 0.5, co.y / l + 0.5)
    p.collider((0, 0, 0.006), (w, l, 0.012))
    return p


def pipes(part, a, b, r=0.05, mat="rust"):
    part.cyl_dir(a, b, r, r, mat, segs=10)


def workbench(name, loc, rot=0, w=2.0, d=0.7):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.88), (w, d, 0.06), "wood_raw", bevel=0.006)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * (w / 2 - 0.05), sy * (d / 2 - 0.05), 0.43), (0.08, 0.08, 0.86), "wood_raw")
    p.box((0, 0, 0.18), (w - 0.1, d - 0.1, 0.03), "wood_raw")
    p.box((w / 2 - 0.25, -d / 2 + 0.08, 0.98), (0.2, 0.14, 0.12), "iron", bevel=0.01)
    p.cyl((w / 2 - 0.25, -d / 2 - 0.02, 0.97), 0.012, 0.25, "steel", segs=8, axis="Y")
    p.collider((0, 0, 0.46), (w, d, 0.92))
    return p


def boiler(name, loc, rot=0):
    p = Part(name, "furniture;boiler", loc=loc, rot=rot)
    p.cyl((0, 0, 0.95), 0.55, 1.9, "rust", segs=24)
    p.cyl((0, 0, 1.92), 0.45, 0.08, "rust", segs=24)
    p.box((0, -0.53, 0.55), (0.3, 0.06, 0.22), "iron", bevel=0.01)
    p.box((0, -0.565, 0.55), (0.22, 0.01, 0.14), "embers")
    for z in (0.35, 1.0, 1.65):
        p.cyl((0, 0, z), 0.565, 0.04, "iron", segs=24)
    p.cyl((0, 0, 2.05), 0.12, 0.5, "rust", segs=12)
    p.cyl((0.42, 0.25, 1.3), 0.06, 0.2, "steel", segs=10, axis="Y")
    p.collider((0, 0, 0.95), (1.1, 1.1, 1.9))
    return p


def locker(name, loc, rot=0, w=0.6, d=0.55, h=1.95):
    p = Part(name, "furniture;locker", loc=loc, rot=rot)
    th = 0.02
    p.box((0, d / 2 - th / 2, h / 2), (w, th, h), "steel")
    for sx in (-1, 1):
        p.box((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h), "steel")
    p.box((0, 0, h - th / 2), (w, d, th), "steel")
    p.box((0, 0, 0.05), (w, d, 0.1), "steel")
    for sx in (-1, 1):
        p.collider((sx * (w / 2 - th / 2), 0, h / 2), (th, d, h))
    p.collider((0, d / 2 - th / 2, h / 2), (w, th, h))
    p.collider((0, 0, h - th / 2), (w, d, th))
    door = Part(name + "_door", "door;sign=-1;angle=100;small=1", parent=p, loc=(-w / 2, -d / 2 - 0.01, 0.1), static=False)
    door.box((w / 2, 0, (h - 0.12) / 2), (w - 0.01, 0.02, h - 0.12), "steel", bevel=0.004)
    for i in range(6):
        door.box((w / 2, -0.012, h * 0.7 + i * 0.03), (w * 0.6, 0.006, 0.012), "black")
    door.cyl((w - 0.07, -0.025, h * 0.5), 0.01, 0.08, "steel", segs=6)
    door.collider((w / 2, 0, (h - 0.12) / 2), (w, 0.03, h - 0.12))
    Part(name + "_hide", "hide;type=locker", parent=p, loc=(0, 0.02, 1.58), static=False)
    return p


def sheet_covered(name, loc, rot=0, size=(0.9, 0.8, 1.0)):
    p = Part(name, "furniture", loc=loc, rot=rot)
    w, d, h = size
    p.box((0, 0, h / 2), (w, d, h), "cloth_white", bevel=0.12, segments=3)
    p.box((0, 0, 0.04), (w + 0.12, d + 0.12, 0.08), "cloth_white", bevel=0.03)
    p.collider((0, 0, h / 2), (w, d, h))
    return p


def mattress_floor(name, loc, rot=0):
    p = Part(name, "furniture", loc=loc, rot=rot)
    p.box((0, 0, 0.08), (0.9, 1.8, 0.16), "mattress", bevel=0.05, segments=2)
    p.box((0.1, 0.2, 0.18), (0.6, 0.8, 0.04), "cloth_dark", bevel=0.02, rot=12)
    return p


def candle(part, pos, h=0.18):
    x, y, z = pos
    part.cyl((x, y, z + 0.01), 0.05, 0.02, "brass", segs=10)
    part.cyl((x, y, z + 0.02 + h / 2), 0.018, h, "piano_key", segs=10)
    part.sphere((x, y, z + 0.04 + h), 0.008, "flame", scale=(1, 1, 2.2))


def plank_boards(part, center, length, axis, n=2, spacing=0.35, mat="wood_raw", angle=0.0, th=0.025, depth_axis_sign=1):
    """Boards nailed across an opening. axis: 'x' (boards run along x) or 'y'."""
    cx, cy, cz = center
    for i in range(n):
        z = cz + (i - (n - 1) / 2) * spacing
        a = angle * (1 if i % 2 == 0 else -1)
        if axis == "x":
            part.box_rot((cx, cy, z), (length, th, 0.14), mat, (0, a, 0), bevel=0.006)
        else:
            part.box_rot((cx, cy, z), (th, length, 0.14), mat, (a, 0, 0), bevel=0.006)
