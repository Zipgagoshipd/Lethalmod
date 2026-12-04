"""
Builds the whole house level in Blender and exports it for the Unity game.

    blender -b -P GameTools/build_house.py -- [--preview] [--no-export]

Output: Game/Assets/Resources/Level/house.bytes (format: see write_level) and, with --preview,
preview renders in GameTools/out/preview_*.jpg.

Coordinates here are Blender metres (X east, Y north, Z up). The exporter converts to Unity
(x, y, z) = (X, Z, Y) and flips triangle winding.
"""
import json
import math
import os
import struct
import sys

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import house_lib as H  # noqa: E402
from house_lib import Part, define_tint  # noqa: E402
import house_furniture as F  # noqa: E402

ROOT = H.ROOT
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

# ====================================================================== dimensions

T_EXT = 0.30
T_INT = 0.14
T_BASE = 0.20
LV = {"B": (-2.6, -0.25), "G": (0.0, 2.8), "U": (3.05, 5.75)}   # floor z, ceiling z
GRADE = -0.35
EAVE = 5.95
RIDGE = 8.2
# The plan scale: every room, wall, doorway and every piece of furniture's place is spread out by this much (the
# furniture, wall thickness and storey heights keep their size), for more room round the doors and in the corridors.
S = 1.25
W_, D_ = 14 * S, 10 * S          # the outer walls' centre lines: x 0..W_, y 0..D_
DOOR_S = 1.15                    # doorways and arches are also this much wider (their leaves too)


class Room:
    def __init__(self, name, level, rect, wall, floor, ceil, dado=None, surface="wood", holes=(), ceil_holes=(),
                 crown=True, base_mat="paint_white"):
        self.name, self.level, self.rect = name, level, rect
        self.wall, self.floor, self.ceil = wall, floor, ceil
        self.dado = dado
        self.surface = surface
        self.holes = list(holes)
        self.ceil_holes = list(ceil_holes)
        self.crown = crown
        self.base_mat = base_mat


class Opening:
    def __init__(self, pos, w, b, h, kind, **kw):
        self.pos, self.w, self.b, self.h, self.kind = pos, w, b, h, kind
        self.kw = kw


class Wall:
    def __init__(self, level, a, b, t, openings=(), ext=False):
        self.level, self.a, self.b, self.t = level, a, b, t
        self.openings = list(openings)
        self.ext = ext
        self.axis = "x" if abs(a[1] - b[1]) < 1e-6 else "y"   # direction the wall runs along
        if self.axis == "x" and a[0] > b[0] or self.axis == "y" and a[1] > b[1]:
            self.a, self.b = b, a

    @property
    def coord(self):   # the fixed coordinate (y for x-walls, x for y-walls)
        return self.a[1] if self.axis == "x" else self.a[0]

    @property
    def start(self):
        return self.a[0] if self.axis == "x" else self.a[1]

    @property
    def end(self):
        return self.b[0] if self.axis == "x" else self.b[1]


def D(pos, w=0.9, h=2.1, **kw):
    return Opening(pos, w, 0.0, h, "door", **kw)


def A(pos, w=1.3, h=2.3):
    return Opening(pos, w, 0.0, h, "arch")


def Wn(pos, w=1.2, b=0.85, h=2.15, **kw):
    return Opening(pos, w, b, h, "window", **kw)


STAIR_X = (9 * S - T_INT / 2 - 1.15 * S, 9 * S - T_INT / 2)       # main stair, against the hall's east wall
STAIR_Y = (3.4 * S, 8.6 * S)
CELLAR_X = (10.0 * S, 13.1 * S)                               # cellar stair, kitchen landing -> boiler room
CELLAR_Y = (8.8 * S + T_INT / 2, D_ - T_EXT / 2)
STAIR_HOLE = (STAIR_X[0], STAIR_Y[0], STAIR_X[1], STAIR_Y[1])
CELLAR_HOLE = (CELLAR_X[0], CELLAR_Y[0], W_ - T_EXT / 2, CELLAR_Y[1])

ROOMS = [
    # ground floor
    Room("hall", "G", (5, 0, 9, 10), "wallpaper_damask", "wood_floor", "plaster", dado=("wood_mid", 1.0), ceil_holes=[STAIR_HOLE]),
    Room("living", "G", (0, 0, 5, 6), "wallpaper_damask", "wood_floor", "plaster"),
    Room("study", "G", (0, 6, 5, 10), "wallpaper_green", "wood_floor", "plaster", base_mat="wood_dark"),
    Room("dining", "G", (9, 0, 14, 5), "wallpaper_stripe", "wood_floor", "plaster", dado=("paint_white", 0.9)),
    Room("kitchen", "G", (9, 5, 14, 8.8), "plaster_wall", "tiles_checker", "plaster", dado=("tiles_wall", 1.35), surface="tile", crown=False),
    Room("landing", "G", (9, 8.8, 14, 10), "plaster_wall", "wood_floor", "plaster", holes=[CELLAR_HOLE], crown=False),
    # upper floor
    Room("uphall", "U", (5, 0, 9, 10), "wallpaper_damask", "wood_floor", "plaster", dado=("wood_mid", 1.0), holes=[STAIR_HOLE]),
    Room("bedroom", "U", (0, 6, 5, 10), "wallpaper_stripe", "wood_floor", "plaster"),
    Room("bath", "U", (0, 3.5, 5, 6), "plaster_wall", "tiles_bath", "plaster", dado=("tiles_wall", 1.4), surface="tile", crown=False),
    Room("yangroom", "U", (0, 0, 5, 3.5), "wallpaper_green", "wood_floor", "plaster", base_mat="wood_dark"),
    Room("master", "U", (9, 4, 14, 10), "wallpaper_damask", "wood_floor", "plaster"),
    Room("nursery", "U", (9, 0, 14, 4), "wallpaper_stripe", "wood_floor", "plaster", dado=("paint_white", 0.9)),
    # basement
    Room("storage", "B", (0, 0, 14, 5), "brick", "concrete", "plaster_basement", surface="concrete", crown=False, base_mat=None),
    Room("workshop", "B", (0, 5, 6, 10), "brick", "concrete", "plaster_basement", surface="concrete", crown=False, base_mat=None),
    Room("corridor", "B", (6, 5, 9, 10), "brick", "concrete", "plaster_basement", surface="concrete", crown=False, base_mat=None),
    Room("boiler", "B", (9, 5, 14, 10), "brick_sooty", "concrete", "plaster_basement", surface="concrete", crown=False, base_mat=None,
         ceil_holes=[CELLAR_HOLE]),
]

BW = dict(w=0.8, b=1.75, h=2.2)   # small basement windows

WALLS = [
    # ---- ground floor
    Wall("G", (0, 0), (14, 0), T_EXT, [Wn(2.0), Opening(7.0, 1.1, 0.0, 2.3, "front"), Wn(11.5)], ext=True),
    Wall("G", (14, 0), (14, 10), T_EXT, [Wn(2.5), Wn(7.0)], ext=True),
    Wall("G", (0, 10), (14, 10), T_EXT, [Wn(1.8), Wn(7.0), Wn(12.0, w=0.7, b=1.3)], ext=True),
    Wall("G", (0, 0), (0, 10), T_EXT, [Wn(1.2), Wn(8.6)], ext=True),
    Wall("G", (5, 0), (5, 10), T_INT, [A(3.0, 1.4), D(8.4, hinge=-1, swing=-1)]),
    Wall("G", (0, 6), (5, 6), T_INT, [D(1.6, hinge=1, swing=1)]),
    # the cellar landing is a tiny vestibule (0.9 m) at the top of the cellar stair: its two doorways have no doors,
    # a door swung into it would block the way down
    Wall("G", (9, 0), (9, 10), T_INT, [D(1.6, hinge=1, swing=1), D(9.4, 0.84, 2.05, hinge=-1, swing=1, leaf=False)]),
    Wall("G", (9, 5), (14, 5), T_INT, [A(11.8 - 9, 1.3)]),
    Wall("G", (9, 8.8), (14, 8.8), T_INT, [D(0.55, 0.8, 2.05, hinge=-1, swing=-1, leaf=False)]),
    # ---- upper floor
    Wall("U", (0, 0), (14, 0), T_EXT, [Wn(2.5), Wn(7.0), Wn(11.5)], ext=True),
    Wall("U", (14, 0), (14, 10), T_EXT, [Wn(2.0), Wn(7.0)], ext=True),
    Wall("U", (0, 10), (14, 10), T_EXT, [Wn(3.0), Wn(7.0), Wn(11.5)], ext=True),
    Wall("U", (0, 0), (0, 10), T_EXT, [Wn(2.8), Wn(4.75, w=0.7, b=1.2, h=2.0), Wn(8.0)], ext=True),
    Wall("U", (5, 0), (5, 10), T_INT, [D(1.75, hinge=1, swing=-1), D(4.75, 0.8, hinge=1, swing=-1), D(8.0, hinge=-1, swing=-1, start=True)]),
    Wall("U", (0, 3.5), (5, 3.5), T_INT),
    Wall("U", (0, 6), (5, 6), T_INT),
    Wall("U", (9, 0), (9, 10), T_INT, [D(1.6, hinge=1, swing=1), D(9.3, hinge=-1, swing=1)]),
    Wall("U", (9, 4), (14, 4), T_INT, [D(3.5, hinge=1, swing=1)]),
    # ---- basement
    Wall("B", (0, 0), (14, 0), T_EXT, [Wn(3.0, **BW), Wn(11.0, **BW)], ext=True),
    Wall("B", (14, 0), (14, 10), T_EXT, [Wn(2.5, **BW)], ext=True),
    Wall("B", (0, 10), (14, 10), T_EXT, [], ext=True),
    Wall("B", (0, 0), (0, 10), T_EXT, [Wn(7.5, **BW)], ext=True),
    Wall("B", (0, 5), (14, 5), T_BASE, [D(3.0, hinge=1, swing=1), A(7.5, 1.2, 2.1), D(12.0, hinge=-1, swing=1)]),
    Wall("B", (6, 5), (6, 10), T_BASE, [D(2.5, hinge=1, swing=1)]),
    Wall("B", (9, 5), (9, 10), T_BASE, [A(2.0, 1.2, 2.1)]),
]


def _spread_plan():
    """The plan above is drawn at 14 x 10 m: scale it by S (rooms, walls, where the openings are), doorways and
    arches also by DOOR_S. Wall thicknesses, heights and windows keep their size."""
    for r in ROOMS:
        r.rect = tuple(v * S for v in r.rect)
    for w in WALLS:
        w.a, w.b = (w.a[0] * S, w.a[1] * S), (w.b[0] * S, w.b[1] * S)
        for o in w.openings:
            o.pos *= S
            if o.kind in ("door", "arch"):
                o.w *= DOOR_S


_spread_plan()


def room_at(level, x, y):
    for r in ROOMS:
        x0, y0, x1, y1 = r.rect
        if r.level == level and x0 <= x <= x1 and y0 <= y <= y1:
            return r
    return None


def walls_on(level, axis, coord, lo, hi):
    out = []
    for w in WALLS:
        if w.level == level and w.axis == axis and abs(w.coord - coord) < 1e-6 and w.start < hi - 1e-6 and w.end > lo + 1e-6:
            out.append(w)
    return out


def wall_thickness(level, axis, coord, lo, hi):
    ws = walls_on(level, axis, coord, lo, hi)
    return max((w.t for w in ws), default=T_INT)


# ====================================================================== plane helper

def rect_minus(r, holes):
    """Axis-aligned rectangle minus holes -> list of rectangles (grid decomposition)."""
    x0, y0, x1, y1 = r
    xs = sorted({x0, x1} | {c for h in holes for c in (h[0], h[2]) if x0 < c < x1})
    ys = sorted({y0, y1} | {c for h in holes for c in (h[1], h[3]) if y0 < c < y1})
    out = []
    for i in range(len(xs) - 1):
        for j in range(len(ys) - 1):
            cx, cy = (xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2
            if any(h[0] < cx < h[2] and h[1] < cy < h[3] for h in holes):
                continue
            out.append((xs[i], ys[j], xs[i + 1], ys[j + 1]))
    # merge vertical neighbours with equal x span
    merged = True
    while merged:
        merged = False
        for a in out:
            for b in out:
                if a is not b and abs(a[0] - b[0]) < 1e-6 and abs(a[2] - b[2]) < 1e-6 and abs(a[3] - b[1]) < 1e-6:
                    out.remove(a)
                    out.remove(b)
                    out.append((a[0], a[1], a[2], b[3]))
                    merged = True
                    break
            if merged:
                break
    return out


def plane(part, origin, U, V, u0, v0, u1, v1, holes, mat, uvfn):
    """Quads covering the (u, v) rectangle minus holes on the plane origin + U*u + V*v (normal = U x V)."""
    O, U, V = Vector(origin), Vector(U), Vector(V)
    for (a0, b0, a1, b1) in rect_minus((u0, v0, u1, v1), holes):
        pts = [O + U * a0 + V * b0, O + U * a1 + V * b0, O + U * a1 + V * b1, O + U * a0 + V * b1]
        part.quad(*pts, mat, uvs=[uvfn(p) for p in pts])


# ====================================================================== shell

SHELL = {}


def shell_part(level):
    if level not in SHELL:
        SHELL[level] = Part("shell_" + level, "shell")
    return SHELL[level]


def trim_part(level):
    key = "trim_" + level
    if key not in SHELL:
        SHELL[key] = Part(key, "shell")
    return SHELL[key]


def wall_uv(mat, floor_z, height):
    info = H.MATS.get(mat, {})
    tu, tv = info.get("tile", [1, 1])
    if info.get("wall"):
        return lambda U: (lambda p: (p.dot(U) / tu, (p.z - floor_z) / height))
    return lambda U: (lambda p: (p.dot(U) / tu, p.z / tv))


SIDES = {
    # side: (axis of the wall line, outward normal into the room, U vector)
    "S": ("x", Vector((0, 1, 0)), Vector((-1, 0, 0))),   # wall at the room's south edge faces north
    "N": ("x", Vector((0, -1, 0)), Vector((1, 0, 0))),
    "W": ("y", Vector((1, 0, 0)), Vector((0, 1, 0))),
    "E": ("y", Vector((-1, 0, 0)), Vector((0, -1, 0))),
}


def room_faces(r):
    part = shell_part(r.level)
    trim = trim_part(r.level)
    fz, cz = LV[r.level]
    hgt = cz - fz
    x0, y0, x1, y1 = r.rect
    # inner rectangle (inset by half wall thickness on each side)
    tS = wall_thickness(r.level, "x", y0, x0, x1) / 2
    tN = wall_thickness(r.level, "x", y1, x0, x1) / 2
    tW = wall_thickness(r.level, "y", x0, y0, y1) / 2
    tE = wall_thickness(r.level, "y", x1, y0, y1) / 2
    ix0, iy0, ix1, iy1 = x0 + tW, y0 + tS, x1 - tE, y1 - tN
    V = Vector((0, 0, 1))
    for side, (axis, nrm, U) in SIDES.items():
        if side == "S":
            line, lo, hi, plane_c = y0, ix0, ix1, iy0
        elif side == "N":
            line, lo, hi, plane_c = y1, ix0, ix1, iy1
        elif side == "W":
            line, lo, hi, plane_c = x0, iy0, iy1, ix0
        else:
            line, lo, hi, plane_c = x1, iy0, iy1, ix1
        holes = []
        for w in walls_on(r.level, axis, line, lo, hi):
            for o in w.openings:
                c = w.start + o.pos
                if lo - 0.01 <= c <= hi + 0.01:
                    holes.append((c - o.w / 2, fz + o.b, c + o.w / 2, fz + o.h, o, w))
        # parametrise along the wall: u = world coordinate along the axis, but the plane's U may be reversed
        sgn = U.x + U.y   # +1 or -1
        origin = Vector((0, plane_c, 0)) if axis == "x" else Vector((plane_c, 0, 0))
        hu = [((h[0] * sgn, h[1], h[2] * sgn, h[3])) for h in holes]
        hu = [(min(a, c), b, max(a, c), d) for (a, b, c, d) in hu]
        ulo, uhi = sorted((lo * sgn, hi * sgn))
        bands = [(fz, cz, r.wall)]
        if r.dado:
            bands = [(fz, fz + r.dado[1], r.dado[0]), (fz + r.dado[1], cz, r.wall)]
        for (bz0, bz1, mat) in bands:
            uvf = wall_uv(mat, fz, hgt)(U)
            plane(part, origin, U, V, ulo, bz0, uhi, bz1, hu, mat, uvf)
        # trims: baseboard, dado rail, crown, with gaps at openings
        def strip(z0, z1, depth, mat, skip_low):
            segs = [(lo, hi)]
            for h in holes:
                o = h[4]
                if skip_low and o.b > 0.05:
                    continue
                if not skip_low and not (o.b - 0.01 <= (z0 - fz) <= o.h + 0.01 or o.b <= (z1 - fz) <= o.h):
                    continue
                cut = (h[0] - (0.08 if o.kind in ("door", "front") else 0.0), h[2] + (0.08 if o.kind in ("door", "front") else 0.0))
                nxt = []
                for (a, b) in segs:
                    if cut[1] <= a or cut[0] >= b:
                        nxt.append((a, b))
                    else:
                        if cut[0] > a:
                            nxt.append((a, cut[0]))
                        if cut[1] < b:
                            nxt.append((cut[1], b))
                segs = nxt
            for (a, b) in segs:
                if b - a < 0.05:
                    continue
                mid = (a + b) / 2
                if axis == "x":
                    c = (mid, plane_c + nrm.y * depth / 2, (z0 + z1) / 2)
                    sz = (b - a, depth, z1 - z0)
                else:
                    c = (plane_c + nrm.x * depth / 2, mid, (z0 + z1) / 2)
                    sz = (depth, b - a, z1 - z0)
                trim.box(c, sz, mat, bevel=0.004)
        if r.base_mat:
            strip(fz, fz + 0.13, 0.022, r.base_mat, True)
        if r.dado:
            strip(fz + r.dado[1] - 0.02, fz + r.dado[1] + 0.03, 0.03, "wood_dark" if r.dado[0] != "wood_mid" else "wood_dark", False)
        if r.crown:
            strip(cz - 0.09, cz, 0.05, "paint_white", False)
    # floor & ceiling (centre-line rectangle, walls hide the overlap)
    fm = H.MATS.get(r.floor, {"tile": [1, 1]})
    plane(part, (0, 0, fz), (1, 0, 0), (0, 1, 0), x0, y0, x1, y1, [(h[0], h[1], h[2], h[3]) for h in r.holes], r.floor,
          lambda p: (p.x / fm["tile"][0], p.y / fm["tile"][1]))
    cm = H.MATS.get(r.ceil, {"tile": [1, 1]})
    plane(part, (0, 0, cz), (1, 0, 0), (0, -1, 0), x0, -y1, x1, -y0, [(h[0], -h[3], h[2], -h[1]) for h in r.ceil_holes], r.ceil,
          lambda p: (p.x / cm["tile"][0], p.y / cm["tile"][1]))


def opening_reveals(w):
    """Jambs, head and sill inside each opening + door/window casings on both faces."""
    part = shell_part(w.level)
    trim = trim_part(w.level)
    fz, cz = LV[w.level]
    t = w.t
    for o in w.openings:
        c = w.start + o.pos
        a, b = c - o.w / 2, c + o.w / 2
        z0, z1 = fz + o.b, fz + o.h
        if w.level == "G" and w.ext and o.kind == "front":
            z0 = fz
        mat = "paint_white" if w.level != "B" else "plaster_basement"
        if w.axis == "x":
            y = w.coord
            # jambs, head and sill: every face points into the opening (seen from the doorway, never see-through)
            part.quad((a, y - t / 2, z0), (a, y + t / 2, z0), (a, y + t / 2, z1), (a, y - t / 2, z1), mat,
                      uvs=[(0, z0), (t, z0), (t, z1), (0, z1)])
            part.quad((b, y - t / 2, z0), (b, y + t / 2, z0), (b, y + t / 2, z1), (b, y - t / 2, z1), mat,
                      uvs=[(0, z0), (t, z0), (t, z1), (0, z1)], flip=True)
            part.quad((a, y - t / 2, z1), (b, y - t / 2, z1), (b, y + t / 2, z1), (a, y + t / 2, z1), mat,
                      uvs=[(a, 0), (b, 0), (b, t), (a, t)], flip=True)
            if o.b > 0.01:
                part.quad((a, y - t / 2, z0), (b, y - t / 2, z0), (b, y + t / 2, z0), (a, y + t / 2, z0), mat,
                          uvs=[(a, 0), (b, 0), (b, t), (a, t)])
        else:
            x = w.coord
            part.quad((x - t / 2, a, z0), (x + t / 2, a, z0), (x + t / 2, a, z1), (x - t / 2, a, z1), mat,
                      uvs=[(0, z0), (t, z0), (t, z1), (0, z1)], flip=True)
            part.quad((x - t / 2, b, z0), (x + t / 2, b, z0), (x + t / 2, b, z1), (x - t / 2, b, z1), mat,
                      uvs=[(0, z0), (t, z0), (t, z1), (0, z1)])
            part.quad((x - t / 2, a, z1), (x + t / 2, a, z1), (x + t / 2, b, z1), (x - t / 2, b, z1), mat,
                      uvs=[(a, 0), (a, t), (b, t), (b, 0)], flip=True)
            if o.b > 0.01:
                part.quad((x - t / 2, a, z0), (x + t / 2, a, z0), (x + t / 2, b, z0), (x - t / 2, b, z0), mat,
                          uvs=[(a, 0), (a, t), (b, t), (b, 0)])
        # casings on both faces (not in the basement, not on the outside of exterior walls)
        if w.level == "B":
            continue
        cw, cd = 0.075, 0.022
        for sgn in (-1, 1):
            if w.ext and sgn == -1 and w.axis == "x" and w.coord < 1:
                continue
            face = w.coord + sgn * t / 2
            if w.ext:
                inside = (w.coord < 1 and sgn > 0) or (w.coord > 1 and sgn < 0)
                if not inside:
                    continue
            off = face + sgn * cd / 2
            casing_mat = "paint_white"
            top = z1 + cw
            if o.kind == "window":
                pieces = [(a - cw / 2, z0 - cw, top, cw), (b + cw / 2, z0 - cw, top, cw)]
            else:
                pieces = [(a - cw / 2, fz, top, cw), (b + cw / 2, fz, top, cw)]
            for (pc, pz0, pz1, pw) in pieces:
                if w.axis == "x":
                    trim.box((pc, off, (pz0 + pz1) / 2), (pw, cd, pz1 - pz0), casing_mat, bevel=0.005)
                else:
                    trim.box((off, pc, (pz0 + pz1) / 2), (cd, pw, pz1 - pz0), casing_mat, bevel=0.005)
            hw = o.w + cw * 2
            if w.axis == "x":
                trim.box((c, off, z1 + cw / 2), (hw, cd, cw), casing_mat, bevel=0.005)
            else:
                trim.box((off, c, z1 + cw / 2), (cd, hw, cw), casing_mat, bevel=0.005)
            if o.kind == "window":
                sill_d = 0.06
                so = face + sgn * sill_d / 2
                if w.axis == "x":
                    trim.box((c, so, z0 - 0.015), (o.w + 0.2, sill_d, 0.03), "paint_white", bevel=0.006)
                else:
                    trim.box((so, c, z0 - 0.015), (sill_d, o.w + 0.2, 0.03), "paint_white", bevel=0.006)


def wall_colliders(w, coll):
    fz, cz = LV[w.level]
    top = cz if w.level != "U" else cz + 0.2
    if w.level == "G":
        top = LV["U"][0]
    if w.level == "B":
        top = 0.0
    lo, hi = w.start - w.t / 2, w.end + w.t / 2
    holes = []
    for o in w.openings:
        c = w.start + o.pos
        holes.append((c - o.w / 2, fz + o.b, c + o.w / 2, fz + o.h))
    for (a, b, c, d) in rect_minus((lo, fz, hi, top), holes):
        if w.axis == "x":
            coll.collider(((a + c) / 2, w.coord, (b + d) / 2), (c - a, w.t, d - b))
        else:
            coll.collider((w.coord, (a + c) / 2, (b + d) / 2), (w.t, c - a, d - b))


def exterior_faces():
    """Siding on the outside of the house, stone band at the bottom, gables, roof, porch."""
    ext = Part("exterior", "shell")
    zs = [(GRADE, 0.35, "stone"), (0.35, EAVE, "siding")]
    for wall_g in [w for w in WALLS if w.ext and w.level == "G"]:
        wall_u = [w for w in WALLS if w.ext and w.level == "U" and w.axis == wall_g.axis and abs(w.coord - wall_g.coord) < 1e-6][0]
        t = wall_g.t
        holes = []
        for lvw in (wall_g, wall_u):
            fz = LV[lvw.level][0]
            for o in lvw.openings:
                c = lvw.start + o.pos
                z0 = fz + o.b if o.kind != "front" else GRADE + 0.33
                holes.append((c - o.w / 2, z0, c + o.w / 2, fz + o.h))
        if wall_g.axis == "x":
            outward = -1 if wall_g.coord < 1 else 1
            plane_c = wall_g.coord + outward * t / 2
            U = Vector((1, 0, 0)) if outward < 0 else Vector((-1, 0, 0))
            origin = Vector((0, plane_c, 0))
        else:
            outward = -1 if wall_g.coord < 1 else 1
            plane_c = wall_g.coord + outward * t / 2
            U = Vector((0, -1, 0)) if outward < 0 else Vector((0, 1, 0))
            origin = Vector((plane_c, 0, 0))
        sgn = U.x + U.y
        lo, hi = wall_g.start - t / 2, wall_g.end + t / 2
        ulo, uhi = sorted((lo * sgn, hi * sgn))
        hu = [(min(h[0] * sgn, h[2] * sgn), h[1], max(h[0] * sgn, h[2] * sgn), h[3]) for h in holes]
        for (z0, z1, mat) in zs:
            tu, tv = H.mat_tile(mat)
            plane(ext, origin, U, Vector((0, 0, 1)), ulo, z0, uhi, z1, hu, mat,
                  lambda p, U=U, tu=tu, tv=tv: (p.dot(U) / tu, p.z / tv))
        # reveals of the outside part are covered by opening_reveals (full thickness)
    # corner boards
    for (cx, cy) in ((0, 0), (W_, 0), (0, D_), (W_, D_)):
        ox = -T_EXT / 2 if cx == 0 else T_EXT / 2
        oy = -T_EXT / 2 if cy == 0 else T_EXT / 2
        ext.box((cx + ox, cy + oy, (0.35 + EAVE) / 2), (0.16, 0.16, EAVE - 0.35), "paint_white", bevel=0.01)
    # gables (triangles at the west and east ends), roof along X
    half = D_ / 2 + T_EXT / 2
    for gx, sgn in ((-T_EXT / 2, -1), (W_ + T_EXT / 2, 1)):
        p0 = Vector((gx, -T_EXT / 2, EAVE))
        p1 = Vector((gx, D_ + T_EXT / 2, EAVE))
        p2 = Vector((gx, D_ / 2, RIDGE))
        tu, tv = H.mat_tile("siding")
        pts = [p0, p1, p2] if sgn > 0 else [p1, p0, p2]
        base = len(ext.verts)
        for p in pts:
            ext.verts.append(tuple(p))
        ext.faces.append(((base, base + 1, base + 2), "siding", [(p.y / tu * -sgn, p.z / tv) for p in pts]))
    over = 0.5
    slope = math.atan2(RIDGE - EAVE, half)
    L = math.hypot(half + over, (RIDGE - EAVE) * (half + over) / half)
    for s in (-1, 1):
        cy = D_ / 2 + s * (half + over) / 2
        cz = RIDGE - (RIDGE - EAVE) * ((half + over) / half) / 2 + 0.08
        ext.box_rot((W_ / 2, cy, cz), (W_ + T_EXT + over * 2, L + 0.05, 0.12), "roof", (-s * math.degrees(slope), 0, 0))
    ext.box((W_ / 2, D_ / 2, RIDGE + 0.1), (W_ + T_EXT + over * 2, 0.25, 0.12), "iron")
    # chimney above the living-room fireplace
    ext.box((-0.05, 3.6 * S, (EAVE + RIDGE + 1.6) / 2), (0.75, 0.9, RIDGE + 1.6 - EAVE), "brick_sooty")
    ext.box((-0.05, 3.6 * S, RIDGE + 1.65), (0.85, 1.0, 0.1), "stone")
    # attic floor/ceiling slab top (seen through nothing, keeps the roof closed for light)
    ext.box((W_ / 2, D_ / 2, EAVE - 0.1), (W_ + T_EXT, D_ + T_EXT, 0.2), "plaster")
    return ext


def slab_colliders(coll):
    def slab(z0, z1, holes):
        for (a, b, c, d) in rect_minus((-T_EXT / 2, -T_EXT / 2, W_ + T_EXT / 2, D_ + T_EXT / 2), holes):
            coll.collider(((a + c) / 2, (b + d) / 2, (z0 + z1) / 2), (c - a, d - b, z1 - z0))
    slab(LV["B"][0] - 0.3, LV["B"][0], [])
    slab(LV["B"][1], LV["G"][0], [CELLAR_HOLE])
    slab(LV["G"][1], LV["U"][0], [STAIR_HOLE])
    slab(LV["U"][1], LV["U"][1] + 0.2, [])
    # slab edges around the holes (visual)
    for (hole, z0, z1, mat) in ((STAIR_HOLE, LV["G"][1], LV["U"][0], "plaster"), (CELLAR_HOLE, LV["B"][1], LV["G"][0], "plaster_basement")):
        part = shell_part("G")
        x0, y0, x1, y1 = hole
        for (p, q, flip) in (((x0, y0), (x1, y0), False), ((x1, y0), (x1, y1), False), ((x1, y1), (x0, y1), False), ((x0, y1), (x0, y0), False)):
            a = Vector((p[0], p[1], z0))
            b = Vector((q[0], q[1], z0))
            c = Vector((q[0], q[1], z1))
            d = Vector((p[0], p[1], z1))
            part.quad(a, b, c, d, mat, uvs=[(0, 0), ((b - a).length, 0), ((b - a).length, z1 - z0), (0, z1 - z0)], flip=True)


# ====================================================================== stairs & railings

def stairs():
    st = Part("stairs_main", "stairs;surface=wood")
    x0, x1 = STAIR_X
    y0, y1 = STAIR_Y
    rise = LV["U"][0] - LV["G"][0]
    n = 17
    rz, ty = rise / n, (y1 - y0) / n
    for i in range(n):
        top = (i + 1) * rz
        ya, yb = y0 + i * ty, y0 + (i + 1) * ty
        st.box(((x0 + x1) / 2, (ya + yb) / 2 - 0.015, top - 0.02), (x1 - x0, ty + 0.03, 0.04), "wood_floor", bevel=0.006)
        st.box(((x0 + x1) / 2, ya + 0.01, top - rz / 2 - 0.02), (x1 - x0 - 0.02, 0.02, rz), "paint_white")
    slope = math.degrees(math.atan2(rise, y1 - y0))
    L = math.hypot(rise, y1 - y0)
    mid = Vector(((x0 + x1) / 2, (y0 + y1) / 2, rise / 2))
    nrm = Vector((0, -math.sin(math.radians(slope)), math.cos(math.radians(slope))))
    # soffit under the steps and stringers on both sides
    st.box_rot(tuple(mid - nrm * 0.28), (x1 - x0, L, 0.04), "plaster", (slope, 0, 0))
    for sx, x in ((-1, x0 - 0.02), (1, x1 - 0.02)):
        st.box_rot(tuple(Vector((x, mid.y, mid.z)) - nrm * 0.08), (0.04, L + 0.2, 0.42), "wood_dark", (slope, 0, 0), bevel=0.006)
    # walk ramp collider (top surface through the nosings) and the soffit
    st.collider(tuple(mid - nrm * 0.06), (x1 - x0, L + 0.1, 0.12), euler=(slope, 0, 0))
    st.collider(tuple(mid - nrm * 0.3), (x1 - x0, L, 0.06), euler=(slope, 0, 0))
    # banister on the open (west) side, sloped
    rail = Part("stairs_rail", "furniture")
    xr = x0 - 0.03
    rail.cyl((xr, y0 + 0.05, 0.55), 0.05, 1.1, "wood_dark", segs=10)
    rail.sphere((xr, y0 + 0.05, 1.14), 0.07, "wood_dark")
    hy0, hz0, hy1, hz1 = y0 + 0.05, 0.95, y1, rise + 0.92
    rail.cyl_dir((xr, hy0, hz0), (xr, hy1, hz1), 0.035, 0.035, "wood_dark", segs=10)
    k = 0
    y = y0 + 0.2
    while y < y1 - 0.05:
        zb = (y - y0) / (y1 - y0) * rise + 0.02
        zt = hz0 + (y - hy0) / (hy1 - hy0) * (hz1 - hz0)
        rail.cyl((xr, y, (zb + zt) / 2), 0.014, zt - zb, "paint_white", segs=6)
        y += 0.15
        k += 1
    rail.collider((xr, mid.y, mid.z + 0.5), (0.06, L, 1.0), euler=(slope, 0, 0))
    # upper-floor balustrade around the stairwell (west side and south end)
    up = Part("stairwell_rail", "furniture")
    zf = LV["U"][0]
    for (a, b) in (((x0 - 0.03, y0 - 0.03), (x0 - 0.03, y1)), ((x0 - 0.03, y0 - 0.03), (x1, y0 - 0.03))):
        A_, B_ = Vector((*a, zf)), Vector((*b, zf))
        up.cyl_dir(A_ + Vector((0, 0, 0.92)), B_ + Vector((0, 0, 0.92)), 0.035, 0.035, "wood_dark", segs=10)
        up.cyl_dir(A_ + Vector((0, 0, 0.04)), B_ + Vector((0, 0, 0.04)), 0.03, 0.03, "wood_dark", segs=8)
        seg = (B_ - A_)
        n_b = int(seg.length / 0.15)
        for i in range(1, n_b):
            p = A_ + seg * (i / n_b)
            up.cyl((p.x, p.y, zf + 0.48), 0.014, 0.86, "paint_white", segs=6)
        c = (A_ + B_) / 2
        if abs(seg.x) > abs(seg.y):
            up.collider((c.x, c.y, zf + 0.5), (seg.length + 0.06, 0.08, 1.0))
        else:
            up.collider((c.x, c.y, zf + 0.5), (0.08, seg.length + 0.06, 1.0))
    for p in ((x0 - 0.03, y0 - 0.03), (x1 - 0.02, y0 - 0.03)):
        up.box((p[0], p[1], zf + 0.55), (0.09, 0.09, 1.1), "wood_dark", bevel=0.01)

    # cellar stair: kitchen landing (z 0) down to the boiler room, going +x
    cs = Part("stairs_cellar", "stairs;surface=wood")
    cx0, cx1 = CELLAR_X
    cy0, cy1 = CELLAR_Y
    drop = LV["G"][0] - LV["B"][0]
    n = 14
    rz, tx = drop / n, (cx1 - cx0) / n
    for i in range(n):
        top = -(i + 1) * rz
        xa, xb = cx0 + i * tx, cx0 + (i + 1) * tx
        cs.box(((xa + xb) / 2 + 0.015, (cy0 + cy1) / 2, top - 0.02), (tx + 0.03, cy1 - cy0, 0.045), "wood_raw", bevel=0.005)
    # bottom landing
    cs.box(((cx1 + W_ - T_EXT / 2) / 2, (cy0 + cy1) / 2, LV["B"][0] + 0.01), (W_ - T_EXT / 2 - cx1, cy1 - cy0, 0.02), "wood_raw")
    slope = math.degrees(math.atan2(drop, cx1 - cx0))
    L = math.hypot(drop, cx1 - cx0)
    mid = Vector(((cx0 + cx1) / 2, (cy0 + cy1) / 2, -drop / 2))
    nrm = Vector((math.sin(math.radians(slope)), 0, math.cos(math.radians(slope))))
    for y in (cy0 + 0.03, cy1 - 0.03):
        cs.box_rot(tuple(Vector((mid.x, y, mid.z)) - nrm * 0.1), (L + 0.2, 0.05, 0.3), "wood_raw", (0, slope, 0))
    cs.collider(tuple(mid - nrm * 0.06), (L + 0.1, cy1 - cy0, 0.12), euler=(0, slope, 0))
    # railing on the open (south) side, down in the boiler room. It stops short of the foot of the stair, so the
    # way off the bottom step into the boiler room stays wide open (it used to leave only 0.43 m: nobody got through)
    yr = cy0 - 0.02
    xa, xb = cx0 + 0.3, cx1 - 0.45
    za, zb = -(xa - cx0) / (cx1 - cx0) * drop, -(xb - cx0) / (cx1 - cx0) * drop
    cs.cyl_dir((xa, yr, za + 0.9), (xb, yr, zb + 0.9), 0.025, 0.025, "iron", segs=8)
    for i in range(6):
        t = i / 5
        x = xa + t * (xb - xa)
        zs = -(x - cx0) / (cx1 - cx0) * drop
        cs.cyl((x, yr, zs + 0.45), 0.012, 0.9, "iron", segs=6)
    lr = math.hypot(xb - xa, zb - za)
    cs.collider(((xa + xb) / 2, yr, (za + zb) / 2 + 0.45), (lr, 0.06, 0.9), euler=(0, slope, 0))


# ====================================================================== doors & windows

def door_leaf(part, w, h, style):
    t = 0.045
    if style == "plank":
        part.box((w / 2, 0, h / 2), (w, t, h), "wood_raw", bevel=0.004)
        for i in range(int(w / 0.14)):
            part.box((0.07 + i * 0.14, -t / 2 - 0.002, h / 2), (0.006, 0.004, h - 0.02), "black")
        for z in (0.3, h - 0.3):
            for s in (-1, 1):
                part.box((w / 2, s * (t / 2 + 0.012), z), (w - 0.06, 0.025, 0.12), "wood_raw", bevel=0.004)
        mat = "wood_raw"
    else:
        mat = "wood_dark" if style == "front" else "paint_white"
        part.box((w / 2, 0, h / 2), (w, t - 0.012, h), mat, bevel=0.003)
        for s in (-1, 1):
            y = s * (t / 2 - 0.002)
            for (cx, cz, sw, sh) in ((0.06, h / 2, 0.12, h), (w - 0.06, h / 2, 0.12, h), (w / 2, h - 0.06, w, 0.12),
                                     (w / 2, h * 0.47, w, 0.16), (w / 2, 0.1, w, 0.2), (w / 2, h * 0.73, 0.1, h * 0.38),
                                     (w / 2, h * 0.21, 0.1, h * 0.3)):
                part.box((cx, y, cz), (sw, 0.012, sh), mat, bevel=0.004)
    for s in (-1, 1):
        y = s * (t / 2 + 0.03)
        part.sphere((w - 0.07, y, 1.0), 0.028, "brass", segs=12, rings=8)
        part.cyl((w - 0.07, s * (t / 2 + 0.012), 1.0), 0.012, 0.03, "brass", segs=8, axis="Y")
        part.box((w - 0.07, s * (t / 2 + 0.003), 0.92), (0.035, 0.006, 0.09), "brass", bevel=0.002)
    for z in (0.25, h - 0.25):
        part.cyl((0.0, 0, z), 0.012, 0.1, "brass", segs=8)
    part.collider((w / 2, 0, h / 2), (w, t + 0.01, h))


def build_doors():
    doors = []
    for w in WALLS:
        fz = LV[w.level][0]
        for o in w.openings:
            if o.kind not in ("door", "front") or o.kw.get("leaf", True) is False:
                continue
            c = w.start + o.pos
            hinge = o.kw.get("hinge", -1)
            swing = o.kw.get("swing", 1)
            lw, lh = o.w - 0.02, o.h - 0.012
            if w.axis == "x":
                px = c - o.w / 2 + 0.01 if hinge < 0 else c + o.w / 2 - 0.01
                pos = (px, w.coord, fz + 0.004)
                rot = 0 if hinge < 0 else 180
                local_swing = swing if rot == 0 else -swing
            else:
                py = c - o.w / 2 + 0.01 if hinge < 0 else c + o.w / 2 - 0.01
                pos = (w.coord, py, fz + 0.004)
                rot = 90 if hinge < 0 else -90
                local_swing = -swing if rot == 90 else swing
            if o.kind == "front":
                part = Part("door_front", "frontdoor;sign=-1;angle=100", loc=pos, rot=rot, static=False)
                door_leaf(part, lw, lh, "front")
                doors.append(part)
                continue
            style = "plank" if w.level == "B" else "panel"
            tags = f"door;sign={local_swing};angle=95"
            if o.kw.get("start"):
                tags += ";start=1"
            part = Part(f"door_{w.level}_{len(doors)}", tags, loc=pos, rot=rot, static=False)
            door_leaf(part, lw, lh, style)
            doors.append(part)
    return doors


def front_door_locks():
    """The three locks on the front door (x = 7 S, y = 0): chain + padlock, nailed planks, mortise lock."""
    yi = T_EXT / 2 + 0.01        # inside face of the wall
    fx = 7.0 * S                 # the front door's middle
    pad = Part("lock_padlock", "lock;kind=padlock", static=False)
    # chain from the door frame to an eye on the wall, sagging, with the padlock in the middle
    pts = [(fx - 0.58, yi + 0.02, 1.35), (fx - 0.3, yi + 0.06, 1.22), (fx, yi + 0.07, 1.18), (fx + 0.3, yi + 0.06, 1.22), (fx + 0.58, yi + 0.02, 1.35)]
    for a, b in zip(pts, pts[1:]):
        steps = 6
        for i in range(steps):
            t0 = i / steps
            p0 = Vector(a).lerp(Vector(b), t0)
            p1 = Vector(a).lerp(Vector(b), t0 + 1 / steps)
            pad.cyl_dir(p0, p1, 0.012, 0.012, "iron", segs=6)
    pad.box((fx, yi + 0.09, 1.08), (0.09, 0.035, 0.1), "iron", bevel=0.01)
    pad.cyl((fx, yi + 0.09, 1.15), 0.03, 0.012, "steel", segs=10, axis="Y")
    for x in (fx - 0.58, fx + 0.58):
        pad.cyl((x, yi + 0.01, 1.35), 0.025, 0.04, "iron", segs=8, axis="Y")
    pad.collider((fx, yi + 0.06, 1.25), (1.2, 0.1, 0.25))
    planks = Part("lock_planks", "lock;kind=planks", static=False)
    for (z, a) in ((1.75, 9), (0.65, -7)):
        planks.box_rot((fx, yi + 0.04, z), (1.45, 0.03, 0.15), "wood_raw", (0, a, 0), bevel=0.006)
        for s in (-1, 1):
            planks.cyl((fx + s * 0.62, yi + 0.06, z + s * math.tan(math.radians(a)) * 0.62), 0.008, 0.02, "iron", segs=6, axis="Y")
    planks.collider((fx, yi + 0.04, 1.2), (1.45, 0.06, 1.4))
    key = Part("lock_keyhole", "lock;kind=keyhole", static=False)
    key.box((fx + 0.48, yi + 0.03, 1.0), (0.07, 0.012, 0.18), "brass", bevel=0.004)
    key.box((fx + 0.48, yi + 0.037, 0.97), (0.012, 0.004, 0.035), "black")
    key.collider((fx + 0.48, yi + 0.03, 1.0), (0.1, 0.05, 0.22))


def build_windows():
    win = {}
    for w in WALLS:
        if not w.ext:
            continue
        fz = LV[w.level][0]
        part = win.setdefault(w.level, Part("windows_" + w.level, "windows"))
        bars = Part(f"windowbars_{w.level}_{len(win)}", "furniture") if False else part
        for o in w.openings:
            if o.kind != "window":
                continue
            c = w.start + o.pos
            z0, z1 = fz + o.b, fz + o.h
            zc = (z0 + z1) / 2
            ft = 0.05
            if w.axis == "x":
                y = w.coord
                part.box((c, y, zc), (o.w - 0.02, 0.008, z1 - z0 - 0.02), "glass")
                for (cx, cz, sw, sh) in ((c, z0 + ft / 2, o.w, ft), (c, z1 - ft / 2, o.w, ft), (c - o.w / 2 + ft / 2, zc, ft, z1 - z0),
                                         (c + o.w / 2 - ft / 2, zc, ft, z1 - z0), (c, zc, 0.035, z1 - z0), (c, zc, o.w, 0.035)):
                    part.box((cx, y, cz), (sw, 0.07, sh), "paint_white", bevel=0.004)
                inside = y + (T_EXT / 2 + 0.03) * (1 if y < 5 else -1)
                if w.level == "G":
                    plank_boards_x(part, (c, inside, zc), o.w + 0.35, z1 - z0)
                elif w.level == "U":
                    for i in range(5):
                        part.cyl((c - o.w / 2 + (i + 0.5) * o.w / 5, inside, zc), 0.012, z1 - z0, "iron", segs=6)
                    part.box((c, inside, z0 + 0.05), (o.w, 0.03, 0.03), "iron")
                    part.box((c, inside, z1 - 0.05), (o.w, 0.03, 0.03), "iron")
                part.collider((c, y, zc), (o.w, w.t, z1 - z0))
            else:
                x = w.coord
                part.box((x, c, zc), (0.008, o.w - 0.02, z1 - z0 - 0.02), "glass")
                for (cy, cz, sw, sh) in ((c, z0 + ft / 2, o.w, ft), (c, z1 - ft / 2, o.w, ft), (c - o.w / 2 + ft / 2, zc, ft, z1 - z0),
                                         (c + o.w / 2 - ft / 2, zc, ft, z1 - z0), (c, zc, 0.035, z1 - z0), (c, zc, o.w, 0.035)):
                    part.box((x, cy, cz), (0.07, sw, sh), "paint_white", bevel=0.004)
                inside = x + (T_EXT / 2 + 0.03) * (1 if x < 7 else -1)
                if w.level == "G":
                    plank_boards_y(part, (inside, c, zc), o.w + 0.35, z1 - z0)
                elif w.level == "U":
                    for i in range(5):
                        part.cyl((inside, c - o.w / 2 + (i + 0.5) * o.w / 5, zc), 0.012, z1 - z0, "iron", segs=6)
                    part.box((inside, c, z0 + 0.05), (0.03, o.w, 0.03), "iron")
                    part.box((inside, c, z1 - 0.05), (0.03, o.w, 0.03), "iron")
                part.collider((x, c, zc), (w.t, o.w, z1 - z0))


def plank_boards_x(part, center, length, height):
    cx, cy, cz = center
    for i, (dz, a) in enumerate(((height * 0.3, 6), (0.0, -4), (-height * 0.3, 8))):
        part.box_rot((cx, cy, cz + dz), (length, 0.025, 0.14), "wood_raw", (0, a, 0), bevel=0.006)


def plank_boards_y(part, center, length, height):
    cx, cy, cz = center
    for i, (dz, a) in enumerate(((height * 0.3, 6), (0.0, -4), (-height * 0.3, 8))):
        part.box_rot((cx, cy, cz + dz), (0.025, length, 0.14), "wood_raw", (a, 0, 0), bevel=0.006)


# ====================================================================== outside

def outside():
    out = Part("outside", "outside")
    gz = GRADE
    fx = 7.0 * S          # the front door's middle
    # ground with a hole under the house
    for (a, b, c, d) in rect_minus((-40, -40, 54, 50), [(-T_EXT / 2, -T_EXT / 2, W_ + T_EXT / 2, D_ + T_EXT / 2)]):
        out.quad((a, b, gz), (c, b, gz), (c, d, gz), (a, d, gz), "ground", uvs=[(a / 3, b / 3), (c / 3, b / 3), (c / 3, d / 3), (a / 3, d / 3)])
    for (a, b, c, d) in rect_minus((-40, -40, 54, 50), [(-T_EXT / 2, -T_EXT / 2, W_ + T_EXT / 2, D_ + T_EXT / 2)]):
        out.collider(((a + c) / 2, (b + d) / 2, gz - 0.25), (c - a, d - b, 0.5))
    # porch
    py0, py1 = -2.0, -T_EXT / 2
    out.box_c((fx, (py0 + py1) / 2, (gz - 0.02) / 2), (3.2, py1 - py0, -gz - 0.02 + 0.0001), "wood_raw", bevel=0.01)
    for i, (y, z) in enumerate(((py0 - 0.17, gz + 0.22), (py0 - 0.45, gz + 0.11))):
        out.box_c((fx, y, (gz + z) / 2), (1.6, 0.3 if i == 0 else 0.26, z - gz), "stone", bevel=0.01)
    for x in (fx - 1.45, fx + 1.45):
        out.box_c((x, py0 + 0.1, (gz + 2.6) / 2 + 0.05), (0.14, 0.14, 2.6 - gz), "paint_white", bevel=0.01)
    out.box_rot((fx, (py0 + py1) / 2 - 0.1, 2.75), (3.5, 2.4, 0.1), "roof", (-12, 0, 0))
    # porch rails
    for x in (fx - 1.45, fx + 1.45):
        out.box((x, (py0 + py1) / 2, 0.75), (0.06, py1 - py0, 0.06), "paint_white")
        for i in range(10):
            yy = py0 + 0.15 + i * (py1 - py0 - 0.3) / 9
            out.box((x, yy, 0.38), (0.03, 0.03, 0.75), "paint_white")
        out.collider((x, (py0 + py1) / 2, 0.4), (0.08, py1 - py0, 0.9))
    # gravel path to the gate
    out.box((fx, (-12 + py0 - 0.6) / 2, gz + 0.01), (1.4, abs(-12 - py0 + 0.6), 0.02), "concrete")
    # picket fence around the yard, with a gate opening in front
    fx0, fy0, fx1, fy1 = -9, -12, W_ + 9, D_ + 7
    def fence_run(a, b, gap=None):
        a, b = Vector(a), Vector(b)
        L = (b - a).length
        d = (b - a).normalized()
        n = int(L / 0.16)
        for i in range(n):
            p = a + d * (i * 0.16 + 0.08)
            if gap and gap[0] < (p.x if abs(d.x) > 0.5 else p.y) < gap[1]:
                continue
            h = 1.15 + (0.08 if i % 2 else 0)
            out.box((p.x, p.y, gz + h / 2), (0.08 if abs(d.x) > 0.5 else 0.025, 0.025 if abs(d.x) > 0.5 else 0.08, h), "siding")
        for z in (0.3, 0.9):
            mid = (a + b) / 2
            out.box((mid.x, mid.y, gz + z), (L if abs(d.x) > 0.5 else 0.04, 0.04 if abs(d.x) > 0.5 else L, 0.07), "wood_raw")
        mid = (a + b) / 2
        out.collider((mid.x, mid.y, gz + 0.8), (L if abs(d.x) > 0.5 else 0.1, 0.1 if abs(d.x) > 0.5 else L, 1.6))
    fence_run((fx0, fy0), (fx - 0.8, fy0))
    fence_run((fx + 0.8, fy0), (fx1, fy0))
    fence_run((fx0, fy1), (fx1, fy1))
    fence_run((fx0, fy0), (fx0, fy1))
    fence_run((fx1, fy0), (fx1, fy1))
    gate = Part("gate", "gate", loc=(fx - 0.8, fy0, gz), static=False)
    for i in range(10):
        gate.box((0.08 + i * 0.16, 0, 0.6), (0.08, 0.025, 1.2), "siding")
    gate.box((0.8, 0, 0.3), (1.6, 0.04, 0.07), "wood_raw")
    gate.box((0.8, 0, 0.9), (1.6, 0.04, 0.07), "wood_raw")
    # dead trees
    rnd = __import__("random").Random(11)
    for (tx, ty, th) in ((-4, -6, 7.5), (18, -7, 8.5), (-5, 9, 9.0), (19, 12, 7.0), (11, -9, 6.0), (-6, 2, 8.0), (2, 14, 7.5)):
        tree(out, (tx, ty, gz), th, rnd)
    return out


def tree(part, base, h, rnd):
    def branch(p0, d, length, r, depth):
        p1 = Vector(p0) + d * length
        part.cyl_dir(p0, p1, r, r * 0.65, "wood_raw", segs=6 if depth > 1 else 5)
        if depth == 0 or r < 0.02:
            return
        for k in range(rnd.randint(2, 3)):
            nd = (d + Vector((rnd.uniform(-0.9, 0.9), rnd.uniform(-0.9, 0.9), rnd.uniform(-0.1, 0.5)))).normalized()
            branch(p1, nd, length * rnd.uniform(0.55, 0.75), r * 0.6, depth - 1)
    branch(Vector(base), Vector((0, 0, 1)), h * 0.45, 0.22, 4)
    part.collider((base[0], base[1], base[2] + h * 0.25), (0.5, 0.5, h * 0.5))


# ====================================================================== items (pickable)

def item(kind, loc, rot=0, extra=""):
    p = Part(f"item_{kind}_{sum(1 for q in H.PARTS if q.name.startswith('item_' + kind))}", f"item;kind={kind}{extra}",
             loc=loc, rot=rot, static=False)
    if kind == "brasskey":
        p.cyl((0, 0, 0.0), 0.022, 0.006, "brass", segs=14, axis="Y")
        p.cyl((0, 0, 0.0), 0.011, 0.008, "black", segs=10, axis="Y")
        p.cyl((0, 0, -0.07), 0.005, 0.1, "brass", segs=8)
        p.box((0.009, 0, -0.105), (0.018, 0.004, 0.012), "brass")
        p.box((0.007, 0, -0.088), (0.014, 0.004, 0.008), "brass")
        p.collider((0.004, 0, -0.05), (0.05, 0.02, 0.14))
    elif kind == "padkey":
        p.cyl((0, 0, 0.0), 0.016, 0.005, "steel", segs=12, axis="Y")
        p.cyl((0, 0, -0.045), 0.004, 0.065, "steel", segs=6)
        p.box((0.006, 0, -0.07), (0.012, 0.003, 0.014), "steel")
        p.collider((0, 0, -0.03), (0.04, 0.02, 0.1))
    elif kind == "hammer":
        p.cyl((0, 0, 0.0), 0.016, 0.34, "wood_mid", segs=8, axis="X")
        p.box((0.19, 0, 0.0), (0.03, 0.03, 0.11), "iron", bevel=0.004)
        p.cyl((0.19, 0, 0.065), 0.016, 0.04, "iron", segs=8)
        p.box_rot((0.19, 0, -0.07), (0.022, 0.03, 0.06), "iron", (0, 20, 0))
        p.collider((0.03, 0, 0), (0.38, 0.04, 0.16))
    elif kind == "vase":
        prof = [(0.0, 0.05), (0.04, 0.07), (0.1, 0.085), (0.16, 0.07), (0.2, 0.035), (0.24, 0.04), (0.26, 0.048)]
        for (z0, r0), (z1, r1) in zip(prof, prof[1:]):
            p.cyl((0, 0, (z0 + z1) / 2), r0, z1 - z0, "vase_blue", segs=14, radius2=r1, cap=(z0 == 0.0))
        p.collider((0, 0, 0.13), (0.15, 0.15, 0.26))
    elif kind == "bottle":
        p.cyl((0, 0, 0.1), 0.035, 0.2, "glass_green", segs=12)
        p.cyl((0, 0, 0.22), 0.035, 0.04, "glass_green", segs=12, radius2=0.013)
        p.cyl((0, 0, 0.28), 0.013, 0.08, "glass_green", segs=10)
        p.collider((0, 0, 0.15), (0.07, 0.07, 0.3))
    elif kind == "plate":
        p.cyl((0, 0, 0.008), 0.12, 0.016, "ceramic", segs=20, radius2=0.1)
        p.collider((0, 0, 0.008), (0.24, 0.24, 0.02))
    elif kind == "book":
        p.box((0, 0, 0.018), (0.16, 0.23, 0.036), "books", bevel=0.003)
        p.box((0.004, 0, 0.018), (0.152, 0.226, 0.03), "cloth_white")
        p.collider((0, 0, 0.018), (0.16, 0.23, 0.036))
    elif kind == "meat":
        p.sphere((0, 0, 0.05), 0.08, "meat", segs=10, rings=7, scale=(1.3, 0.9, 0.6))
        p.cyl((0.1, 0, 0.05), 0.012, 0.08, "bone", segs=6, axis="X")
        p.collider((0, 0, 0.05), (0.24, 0.15, 0.1))
    elif kind == "teddy":
        p.sphere((0, 0, 0.11), 0.07, "fur", scale=(1, 0.8, 1.1))
        p.sphere((0, -0.01, 0.23), 0.055, "fur")
        for s in (-1, 1):
            p.sphere((s * 0.045, 0, 0.28), 0.02, "fur")
            p.sphere((s * 0.07, -0.01, 0.12), 0.025, "fur", scale=(1, 1, 1.6))
            p.sphere((s * 0.04, -0.03, 0.03), 0.028, "fur", scale=(1, 1.4, 1))
            p.sphere((s * 0.02, -0.055, 0.245), 0.007, "black")
        p.collider((0, 0, 0.14), (0.16, 0.14, 0.3))
    elif kind == "shotgun":
        # an old pump shotgun (like a Winchester Model 12): origin at the trigger, barrel along +x; the pump is its
        # own part so the game can slide it
        p.cyl((0.255, 0, 0.034), 0.0105, 0.56, "steel", segs=10, axis="X")                     # barrel
        p.cyl((0.2, 0, 0.009), 0.0095, 0.44, "steel", segs=10, axis="X")                       # magazine tube
        p.box((0.52, 0, 0.0215), (0.022, 0.022, 0.036), "steel")                              # band at the muzzle
        p.sphere((0.528, 0, 0.0465), 0.0028, "brass", segs=6, rings=4)                         # bead sight
        p.box((-0.065, 0, 0.022), (0.2, 0.034, 0.066), "iron", bevel=0.004)                   # receiver
        p.box((-0.085, 0, -0.016), (0.075, 0.006, 0.006), "iron")                             # trigger guard
        p.box((-0.12, 0, -0.006), (0.006, 0.006, 0.026), "iron")
        p.box((-0.068, 0, -0.006), (0.005, 0.004, 0.022), "iron")                             # trigger
        p.box_rot((-0.215, 0, 0.003), (0.11, 0.03, 0.05), "wood_dark", (0, -12, 0), bevel=0.006)   # wrist
        p.box_rot((-0.37, 0, -0.014), (0.26, 0.038, 0.088), "wood_dark", (0, -5, 0), bevel=0.008)  # stock
        p.box_rot((-0.505, 0, -0.026), (0.016, 0.041, 0.102), "black", (0, -5, 0))             # butt pad
        pump = Part(p.name + "_pump", "", parent=p, loc=(0.16, 0, 0.004), static=False)
        pump.box((0, 0, 0), (0.17, 0.042, 0.036), "wood_dark", bevel=0.006)
        for k in range(4):
            pump.box((-0.054 + k * 0.036, 0, -0.0185), (0.008, 0.043, 0.004), "black")       # grip grooves
        p.collider((0.01, 0, 0.012), (1.06, 0.05, 0.12))
    elif kind == "shells":
        p.box((0, 0, 0.03), (0.105, 0.07, 0.06), "cardboard", bevel=0.003)
        p.box((0, 0, 0.03), (0.107, 0.072, 0.022), "red")
        p.collider((0, 0, 0.03), (0.105, 0.07, 0.06))
    elif kind == "arrow":
        p.cyl((0, 0, 0), 0.0045, 0.7, "wood_raw", segs=6, axis="Y")
        p.cyl((0, -0.36, 0), 0.008, 0.04, "steel", segs=6, axis="Y", radius2=0.0)
        for k in range(3):
            a = k * 120
            p.box_rot((math.cos(math.radians(a)) * 0.012, 0.3, math.sin(math.radians(a)) * 0.012), (0.002, 0.08, 0.018), "red", (0, a, 0))
        p.collider((0, 0, 0), (0.03, 0.72, 0.03))
    return p


# ====================================================================== markers

def marker(name, tags, loc, rot=0, parent=None):
    return Part(name, tags, loc=loc, rot=rot, parent=parent, static=False)


_FURNISHING = False


def light(name, pos, color, intensity, rng, shadows=False, flicker=0.0, kind="point", spot=0.0, rot=0):
    if _FURNISHING:
        rng *= S   # the rooms are bigger: the same light reaches as far into them
    c = ",".join(f"{v:.3f}" for v in color)
    marker(name, f"light;type={kind};color={c};intensity={intensity};range={rng};shadows={int(shadows)};flicker={flicker};spot={spot}", pos, rot)


def decal(name, mat, center, size, normal="z", rot=0.0, tags="decal", uv=(0, 0, 1, 1)):
    """Flat quad slightly off a surface. normal: 'z' floor, '-z' ceiling, 'x','-x','y','-y' walls."""
    p = Part(name, tags, loc=center, rot=0)
    w, h = size
    u0, v0, u1, v1 = uv
    if normal == "z":
        q = [(-w / 2, -h / 2, 0.003), (w / 2, -h / 2, 0.003), (w / 2, h / 2, 0.003), (-w / 2, h / 2, 0.003)]
    elif normal == "x":
        q = [(0.003, w / 2, -h / 2), (0.003, -w / 2, -h / 2), (0.003, -w / 2, h / 2), (0.003, w / 2, h / 2)]
        q = [(0.003, -w / 2, -h / 2), (0.003, w / 2, -h / 2), (0.003, w / 2, h / 2), (0.003, -w / 2, h / 2)]
    elif normal == "-x":
        q = [(-0.003, w / 2, -h / 2), (-0.003, -w / 2, -h / 2), (-0.003, -w / 2, h / 2), (-0.003, w / 2, h / 2)]
    elif normal == "y":
        q = [(w / 2, 0.003, -h / 2), (-w / 2, 0.003, -h / 2), (-w / 2, 0.003, h / 2), (w / 2, 0.003, h / 2)]
    elif normal == "-y":
        q = [(-w / 2, -0.003, -h / 2), (w / 2, -0.003, -h / 2), (w / 2, -0.003, h / 2), (-w / 2, -0.003, h / 2)]
    else:   # -z ceiling
        q = [(-w / 2, h / 2, -0.003), (w / 2, h / 2, -0.003), (w / 2, -h / 2, -0.003), (-w / 2, -h / 2, -0.003)]
    cr, sr = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    if normal in ("z", "-z"):
        q = [(x * cr - y * sr, x * sr + y * cr, z) for (x, y, z) in q]
    p.quad(*q, mat, uvs=[(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    # make sure the quad faces along the requested normal
    a, b, c = (Vector(q[i]) for i in range(3))
    n = (b - a).cross(c - b)
    want = {"z": Vector((0, 0, 1)), "-z": Vector((0, 0, -1)), "x": Vector((1, 0, 0)), "-x": Vector((-1, 0, 0)),
            "y": Vector((0, 1, 0)), "-y": Vector((0, -1, 0))}[normal]
    if n.dot(want) < 0:
        idx, m, uvs = p.faces[-1]
        p.faces[-1] = (idx[::-1], m, uvs[::-1])
    return p


# ====================================================================== furnishing

def furnish():
    G, U, B = LV["G"][0], LV["U"][0], LV["B"][0]
    yi = T_EXT / 2          # inner offset of exterior walls
    ii = T_INT / 2

    # ---------------- hall
    F.table("hall_console", (5 + ii + 0.2, 1.3, G), 90, w=1.0, d=0.38, h=0.8, mat="wood_dark")
    item("vase", (5 + ii + 0.2, 1.15, G + 0.8))
    F.grandfather_clock("hall_clock", (5 + ii + 0.18, 5.0, G), 90)
    coat = Part("hall_coatrack", "furniture", loc=(5.4, 0.5, G))
    coat.cyl((0, 0, 0.9), 0.02, 1.8, "wood_dark", segs=8)
    coat.cyl((0, 0, 0.02), 0.2, 0.04, "wood_dark", segs=12)
    for k in range(4):
        a = k * 90
        coat.cyl_dir((0, 0, 1.7), (math.cos(math.radians(a)) * 0.15, math.sin(math.radians(a)) * 0.15, 1.78), 0.01, 0.01, "brass", segs=6)
    coat.box((0.1, 0.0, 1.25), (0.35, 0.12, 0.85), "cloth_dark", bevel=0.05, segments=2)
    coat.collider((0, 0, 0.9), (0.4, 0.4, 1.8))
    ch = F.chandelier("hall_chandelier", (7.0, 2.0, LV["G"][1]))
    key = item("brasskey", (0, 0, -0.62 - 0.35), extra=";hanging=1")
    key.parent = ch
    ch.children.append(key)
    key.loc = Vector((0.0, 0.0, -0.72))
    string = Part("hall_keystring", "string", parent=ch, loc=(0, 0, 0), static=False)
    string.cyl((0, 0, -0.64), 0.0025, 0.16, "cloth_white", segs=4)
    F.rug("hall_rug", (6.6, 1.8, G), 0, w=1.1, l=2.8, mat="rug_blue")
    for i, (yy, who) in enumerate(((6.4, "jeong"), (7.35, "pig"))):
        F.portrait(f"hall_portrait{i}", (5 + ii + 0.03, yy, G + 1.65), 90, who=who)
    F.table("hall_backtable", (7.0, 10 - yi - 0.22, G), 0, w=0.9, d=0.4, h=0.78)
    lamp = Part("hall_backlamp", "furniture", loc=(7.0, 10 - yi - 0.22, G + 0.78))
    F.table_lamp(lamp, (0, 0, 0))
    F.crate("hall_crate0", (8.4, 7.9, G), 10, s=0.5)
    F.crate("hall_crate1", (8.45, 7.3, G), -5, s=0.45, h=0.35)
    light("L_hall_chandelier", (7.0, 2.0, 2.3), (1.0, 0.72, 0.45), 1.5, 7.5, True, 0.12)
    light("L_hall_back", (7.0, 9.6, 1.2), (1.0, 0.75, 0.5), 0.7, 4.0, False, 0.05)
    marker("S_clock", "sound;kind=clock", (5.3, 5.0, 1.0))

    # ---------------- living room
    F.fireplace("living_fireplace", (yi + 0.25, 3.6, G), 90)
    item("vase", (0.7, 3.1, G + 1.31))
    F.sofa("living_sofa", (2.6, 3.6, G), -90)
    F.table("living_coffeetable", (1.6, 3.6, G), 90, w=1.0, d=0.55, h=0.42)
    item("book", (1.55, 3.4, G + 0.42), 20)
    F.chair("living_armchair0", (1.3, 5.05, G), -33, mat="wood_dark", seat="velvet", big=1.3)
    F.sofa("living_armchair1", (1.25, 2.1, G), -147, w=0.95, d=0.85)
    F.crt_tv("living_tv", (4.45, 5.4, G), -46)
    F.piano("living_piano", (3.9, yi + 0.3, G), 180)
    F.bookshelf("living_shelf", (3.1, 6 - ii - 0.18, G), 0, w=1.5)
    F.rug("living_rug", (2.2, 3.6, G), 0, w=2.6, l=2.0)
    F.floor_lamp("living_lamp", (4.6, 1.35, G))
    light("L_living_fire", (0.75, 3.6, 0.45), (1.0, 0.45, 0.15), 2.2, 6.0, True, 0.55)
    light("L_living_lamp", (4.6, 1.35, 1.5), (1.0, 0.72, 0.45), 0.55, 4.0, False, 0.0)
    light("L_living_tv", (4.2, 5.15, 0.85), (0.55, 0.65, 1.0), 0.9, 4.5, False, 0.9, kind="tv")
    marker("S_fire", "sound;kind=fire", (0.6, 3.6, 0.4))
    marker("S_tv", "sound;kind=tv", (4.4, 5.3, 0.85))
    marker("spawn_chichi", "spawn;who=chichi", (3.0, 1.6, G), 0)

    # ---------------- study
    F.desk("study_desk", (3.6, 10 - yi - 0.33, G), 0)
    item("bottle", (3.1, 9.55, G + 0.76))
    item("book", (4.0, 9.45, G + 0.76), -10)
    F.chair("study_chair", (3.6, 8.95, G), 180)
    F.wardrobe("study_wardrobe", (yi + 0.31, 6.95, G), 90)
    F.bookshelf("study_shelf", (5 - ii - 0.18, 6.85, G), -90, w=1.3)
    F.sofa("study_armchair", (1.3, 9.2, G), 30, w=0.95, d=0.85, fabric="velvet_green")
    side = F.table("study_sidetable", (0.55, 9.55, G), 0, w=0.45, d=0.45, h=0.6)
    F.table_lamp(Part("study_lamp", "furniture", loc=(0.55, 9.55, G + 0.6)), (0, 0, 0))
    F.rug("study_rug", (2.6, 8.1, G), 0, w=2.2, l=1.6, mat="rug_blue")
    light("L_study_lamp", (0.55, 9.55, 1.0), (1.0, 0.85, 0.55), 0.8, 4.5, True, 0.03)

    # ---------------- dining room
    F.table("dining_table", (11.3, 2.6, G), 0, w=2.1, d=1.0, h=0.76)
    # the chairs are pushed in under the table so they never stand in the way round it; none at the door end
    for x in (10.8, 11.8):
        F.chair(f"dining_chairN{x}", (x, 3.12, G), 0)
        F.chair(f"dining_chairS{x}", (x, 2.08, G), 180)
    F.chair("dining_pigchair", (12.62, 2.6, G), -90, big=1.6, seat="leather")
    F.sideboard("dining_sideboard", (9 + ii + 0.23, 3.6, G), 90, w=1.6)
    item("plate", (9.35, 3.2, G + 0.935))
    item("plate", (9.35, 3.95, G + 0.935))
    item("bottle", (9.3, 4.25, G + 0.935))
    item("plate", (11.0, 2.4, G + 0.77))
    item("meat", (11.9, 2.75, G + 0.78), 40)
    F.sideboard("dining_cabinet", (14 - yi - 0.23, 4.1, G), -90, w=1.0, h=1.8, drawers=1)
    tabletop = Part("dining_mess", "furniture", loc=(11.3, 2.6, G + 0.76))
    for k in range(5):
        tabletop.cyl((R_(-0.75, 0.75), R_(-0.35, 0.35), 0.01), 0.11, 0.02, "ceramic", segs=16)
        tabletop.sphere((R_(-0.75, 0.75), R_(-0.3, 0.3), 0.03), 0.04, "meat", scale=(1.3, 1, 0.5))
    F.candle(tabletop, (-0.3, 0.05, 0.0))
    F.candle(tabletop, (0.4, -0.05, 0.0))
    light("L_dining_candles", (11.35, 2.6, 1.05), (1.0, 0.62, 0.3), 0.6, 3.5, False, 0.35)
    marker("spawn_pig", "spawn;who=pig", (12.3, 4.2, G), 0)
    marker("pig_home", "home;who=pig", (12.4, 1.2, G), 0)
    item("padkey", (12.4, 1.2, G + 0.05))

    # ---------------- kitchen
    F.stove("kitchen_stove", (14 - yi - 0.32, 5.5, G), -90)
    F.counter("kitchen_counter", (14 - yi - 0.3, 6.9, G), -90, w=2.1, sink_x=-0.1)
    F.wall_cabinet("kitchen_upper0", (14 - yi - 0.17, 5.75, G + 1.5), -90, w=1.0)
    F.wall_cabinet("kitchen_upper1", (14 - yi - 0.17, 7.85, G + 1.5), -90, w=0.5)
    F.fridge("kitchen_fridge", (14 - yi - 0.36, 8.8 - ii - 0.37, G), -90)
    item("meat", (14 - yi - 0.36, 8.8 - ii - 0.37 - 0.05, G + 0.95), 0, extra=";infridge=1")
    item("bottle", (14 - yi - 0.3, 6.3, G + 0.9))
    item("bottle", (14 - yi - 0.25, 7.6, G + 0.9))
    F.table("kitchen_table", (11.3, 6.9, G), 0, w=1.2, d=0.8, h=0.76, mat="wood_raw", turned=False)
    F.chair("kitchen_chair0", (11.3, 7.55, G), 0, mat="wood_raw", seat="wood_raw")
    F.chair("kitchen_chair1", (10.5, 6.9, G), 90, mat="wood_raw", seat="wood_raw")
    F.shelf_unit("kitchen_pantry", (9 + ii + 0.2, 6.6, G), 90, w=1.4, d=0.35, h=1.8, mat="wood_raw", jar_mat="glass_green")
    trough = Part("kitchen_trough", "furniture", loc=(12.2, 5.6, G))
    trough.cyl((0, 0, 0.08), 0.28, 0.16, "rust", segs=16, radius2=0.32)
    trough.cyl((0, 0, 0.13), 0.26, 0.01, "water", segs=16)
    trough.collider((0, 0, 0.08), (0.6, 0.6, 0.16))
    light("L_kitchen_bulb", (11.5, 6.9, 2.3), (1.0, 0.82, 0.6), 1.3, 6.5, True, 0.25)
    hang = Part("kitchen_bulb", "furniture", loc=(11.5, 6.9, LV["G"][1]))
    hang.cyl((0, 0, -0.22), 0.006, 0.44, "black", segs=4)
    hang.cyl((0, 0, -0.47), 0.05, 0.06, "black", segs=10, radius2=0.03)
    hang.sphere((0, 0, -0.52), 0.035, "bulb")
    marker("S_fridge", "sound;kind=hum", (13.4, 8.3, 1.0))

    # ---------------- landing (cellar door) - dark
    hang = Part("landing_bulb", "furniture", loc=(9.6, 9.4, LV["G"][1]))
    hang.cyl((0, 0, -0.15), 0.006, 0.3, "black", segs=4)
    hang.sphere((0, 0, -0.33), 0.035, "ceramic")

    # ---------------- upstairs hall
    F.rug("uphall_rug", (6.4, 5.0, U), 0, w=1.0, l=7.6, mat="rug")
    for i, (yy, who) in enumerate(((3.1, "yang"), (6.3, "chichi"), (9.3, "jw"))):
        F.portrait(f"uphall_portrait{i}", (5 + ii + 0.03, yy, U + 1.65), 90, who=who)
    F.table("uphall_table", (5 + ii + 0.2, 3.1, U), 90, w=0.8, d=0.36, h=0.78)
    item("vase", (5 + ii + 0.2, 3.25, U + 0.78))
    chest = Part("uphall_chest", "furniture", loc=(7.0, 10 - yi - 0.3, U))
    chest.box((0, 0, 0.25), (0.9, 0.5, 0.5), "wood_mid", bevel=0.015)
    chest.cyl((0, 0, 0.5), 0.25, 0.9, "wood_mid", segs=12, axis="X")
    for x in (-0.3, 0.3):
        chest.box((x, 0, 0.4), (0.04, 0.52, 0.8), "iron")
    chest.collider((0, 0, 0.35), (0.9, 0.5, 0.75))
    item("book", (7.2, 10 - yi - 0.3, U + 0.728), 15)
    sconce = Part("uphall_sconce", "furniture", loc=(7.0, 10 - yi, U + 1.9))
    sconce.box((0, -0.03, 0), (0.1, 0.06, 0.16), "brass", bevel=0.01)
    sconce.cyl((0, -0.12, 0.08), 0.08, 0.12, "shade", segs=12, radius2=0.05, cap=False)
    light("L_uphall_sconce", (7.0, 9.65, U + 2.0), (1.0, 0.7, 0.45), 0.7, 5.0, False, 0.08)
    light("L_uphall_front", (6.6, 0.6, U + 2.2), (0.55, 0.62, 0.9), 0.25, 4.0, False, 0.0)

    # ---------------- bedroom (start)
    F.bed("bedroom_bed", (1.35, 10 - yi - 1.05, U), 0, w=1.0, l=2.05, hide_side=1)
    F.nightstand("bedroom_nightstand", (0.42, 10 - yi - 0.25, U), 0)
    F.table_lamp(Part("bedroom_lamp", "furniture", loc=(0.42, 10 - yi - 0.25, U + 0.6)), (0, 0, 0))
    F.wardrobe("bedroom_wardrobe", (3.5, 6 + ii + 0.31, U), 180)
    F.desk("bedroom_desk", (yi + 0.33, 6.75, U), 90, w=1.0)
    F.chair("bedroom_chair", (0.95, 6.75, U), -90)
    F.rug("bedroom_rug", (2.4, 8.4, U), 90, w=1.6, l=1.1)
    item("book", (0.42, 10 - yi - 0.32, U + 0.6), 70)
    marker("spawn_player", "spawn;who=player", (1.35, 9.3, U + 0.65), 0)
    for k in range(5):
        decal(f"tally_{k}", "decal_tally", (yi + 0.001, 9.0 - k * 0.07, U + 1.15), (0.065, 0.13), "x",
              tags=f"decal;tally={k + 1}", uv=(k / 5, 0, (k + 1) / 5, 1))
    light("L_bedroom_lamp", (0.42, 9.55, U + 0.95), (1.0, 0.72, 0.45), 0.75, 4.5, True, 0.04)

    # ---------------- bathroom
    F.bathtub("bath_tub", (yi + 0.4, 4.75, U), 90)
    F.toilet("bath_toilet", (2.5, 6 - ii - 0.3, U), 0)
    F.basin("bath_basin", (1.4, 6 - ii - 0.25, U), 0)
    F.mirror("bath_mirror", (1.4, 6 - ii - 0.02, U + 1.55), 0)
    curtain = Part("bath_curtain", "furniture", loc=(yi + 0.8, 4.75, U))
    curtain.cyl((0, 0, 2.0), 0.01, 1.8, "steel", segs=6, axis="Y")
    for k in range(9):
        y = -0.8 + k * 0.2
        curtain.box((0.02 * (k % 2), y, 1.05), (0.03, 0.22, 1.9), "cloth_white", bevel=0.01)
    light("L_bath", (2.5, 4.75, U + 2.3), (0.5, 0.58, 0.85), 0.15, 3.0, False, 0.0)
    marker("S_drip", "sound;kind=drip", (0.9, 4.2, U + 0.8))

    # ---------------- Yangmonster's room
    F.archery_target("yang_target", (yi + 0.3, 1.2, U), 90)
    item("arrow", (0.93, 1.12, U + 0.98), -86, extra=";stuck=1")
    item("arrow", (0.93, 1.32, U + 0.88), -95, extra=";stuck=1")
    F.bed("yang_bed", (2.55, 3.5 - ii - 1.05, U), 0, w=0.95, l=2.0, sheet="sheet", hide_side=1)
    F.desk("yang_desk", (4.0, yi + 0.33, U), 180, w=1.0)
    F.candle(Part("yang_candle", "furniture", loc=(4.2, yi + 0.33, U + 0.76)), (0, 0, 0))
    rack = Part("yang_bowrack", "furniture", loc=(yi + 0.02, 2.4, U + 1.4))
    for z in (0.0, 0.3):
        for yy in (-0.2, 0.2):
            rack.cyl((0.04, yy, z), 0.012, 0.08, "wood_dark", segs=6, axis="X")
    rack.box((0.01, 0, 0.15), (0.02, 0.5, 0.45), "wood_dark")
    light("L_yang_candle", (4.2, yi + 0.33, U + 1.05), (1.0, 0.6, 0.3), 0.45, 3.0, False, 0.35)
    marker("spawn_yang", "spawn;who=yang", (4.1, 2.4, U), 0)

    # ---------------- master bedroom (Jeongmonster's nest)
    F.bed("master_bed", (14 - yi - 1.08, 7.4, U), -90, w=1.6, l=2.1, sheet="cloth_dark", torn=True, hide_side=1)
    F.crib("master_crib", (10.0, 5.0, U), 90)
    F.wardrobe("master_wardrobe", (13.2, 10 - yi - 0.31, U), 0)
    F.dresser("master_dresser", (10.4, 4 + ii + 0.26, U), 180)
    F.nightstand("master_nightstand", (14 - yi - 0.25, 9.2, U), -90)
    lamp = Part("master_lamp", "furniture", loc=(14 - yi - 0.25, 9.2, U + 0.6))
    F.table_lamp(lamp, (0, 0, 0), shade="red")
    marker("jeong_nest", "nest;who=jeong", (12.0, 7.4, U + 0.05), 0)
    marker("spawn_jeong", "spawn;who=jeong", (11.2, 7.0, U), 0)
    for k, (x, y, s, r) in enumerate(((11.0, 7.6, 1.4, 20), (10.2, 8.8, 0.9, 70), (12.0, 5.6, 1.0, 140), (10.7, 6.1, 0.7, 10))):
        decal(f"master_slime{k}", "decal_slime", (x, y, U), (s, s * 0.8), "z", rot=r)
    for k, (x, y, s) in enumerate(((12.6, 6.3, 0.8), (11.6, 8.4, 0.6))):
        decal(f"master_blood{k}", "decal_blood", (x, y, U + 0.001), (s, s), "z", rot=k * 70)
    light("L_master_lamp", (13.6, 9.2, U + 1.0), (1.0, 0.25, 0.18), 0.9, 5.0, True, 0.06)

    # ---------------- nursery
    F.crib("nursery_crib0", (9.9, 4 - ii - 0.36, U), 0)
    F.crib("nursery_crib1", (11.25, 4 - ii - 0.36, U), 0)
    F.rocking_chair("nursery_rocker", (11.4, 0.85, U), 160)
    item("teddy", (11.41, 0.87, U + 0.47), 160)
    F.toy_box("nursery_toys", (14 - yi - 0.25, 3.2, U), -90)
    F.wardrobe("nursery_wardrobe", (13.2, yi + 0.31, U), 180, w=0.9)
    nl = Part("nursery_nightlight", "furniture", loc=(14 - yi - 0.02, 3.65, U + 0.35))
    nl.sphere((-0.03, 0, 0), 0.04, "bulb_cold", scale=(0.6, 1, 1))
    light("L_nursery", (13.75, 3.65, U + 0.4), (0.45, 0.55, 1.0), 0.45, 3.5, False, 0.0)
    decal("nursery_slime", "decal_slime", (11.0, 2.5, U), (1.0, 0.8), "z", rot=60)

    # ---------------- basement: storage
    for k, x in enumerate((1.4, 5.6, 9.2, 12.6)):
        F.shelf_unit(f"storage_shelf{k}", (x, yi + 0.25, B), 180)
    for k, (x, y, r) in enumerate(((3.8, 3.6, 12), (4.4, 4.2, -8), (6.8, 2.4, 30), (10.3, 3.7, 5), (8.0, 3.9, -15))):
        F.crate(f"storage_crate{k}", (x, y, B), r, s=0.6 if k % 2 == 0 else 0.5)
    for k, (x, y) in enumerate(((1.1, 3.9), (1.7, 4.3), (12.9, 1.4))):
        F.barrel(f"storage_barrel{k}", (x, y, B))
    for k, x in enumerate((4.7, 9.3)):
        pil = Part(f"storage_pillar{k}", "furniture", loc=(x, 2.5, B))
        pil.box_c((0, 0, (LV["B"][1] - B) / 2), (0.32, 0.32, LV["B"][1] - B), "brick")
    F.locker("storage_locker", (14 - yi - 0.3, 3.8, B), -90)
    # a pump shotgun on a rack on the south wall (two shells in it), a box of four more on the crate in front
    rack = Part("storage_gunrack", "furniture", loc=(3.3, yi + 0.01, B + 1.3))
    rack.box((0, 0.01, 0), (0.8, 0.02, 0.1), "wood_dark", bevel=0.004)
    for sx in (-0.28, 0.28):
        rack.cyl((sx, 0.06, -0.012), 0.011, 0.09, "iron", segs=8, axis="Y")
        rack.cyl((sx, 0.1, 0.0), 0.009, 0.035, "iron", segs=8)
    item("shotgun", (3.3, yi + 0.065, B + 1.3 + 0.024), 0, extra=";hanging=1;loaded=2")
    item("shells", (3.72, 3.52, B + 0.6), 25, extra=";count=4")
    F.sheet_covered("storage_covered0", (7.4, 1.3, B), 10, (0.9, 0.85, 1.0))
    F.sheet_covered("storage_covered1", (8.4, 1.2, B), -20, (0.6, 0.6, 1.6))
    for k, x in enumerate((3.5, 10.5)):
        b = Part(f"storage_bulb{k}", "furniture", loc=(x, 2.5, LV["B"][1]))
        b.cyl((0, 0, -0.2), 0.006, 0.4, "black", segs=4)
        b.sphere((0, 0, -0.43), 0.035, "bulb")
        light(f"L_storage{k}", (x, 2.5, LV["B"][1] - 0.5), (1.0, 0.78, 0.5), 1.1, 6.5, True, 0.2)
    for k in range(3):
        decal(f"storage_web{k}", "decal_web", ((0.3, 13.7, 4.8)[k], (0.3, 0.3, 4.6)[k], LV["B"][1] - 0.01), (0.9, 0.9), "-z", rot=k * 90)

    # ---------------- workshop
    F.workbench("workshop_bench", (2.6, 10 - yi - 0.36, B), 0)
    peg = Part("workshop_pegboard", "furniture", loc=(2.6, 10 - yi - 0.012, B + 1.55))
    peg.box((0, 0, 0), (2.0, 0.02, 0.9), "pegboard")
    for (x, z, w, h) in ((-0.7, 0.1, 0.04, 0.35), (-0.5, 0.05, 0.25, 0.04), (-0.2, 0.15, 0.05, 0.3), (0.5, 0.0, 0.3, 0.25)):
        peg.box((x, -0.02, z), (w, 0.015, h), "iron")
    item("hammer", (2.85, 10 - yi - 0.05, B + 1.55), 90 - 90, extra=";hanging=1")
    F.shelf_unit("workshop_cabinet", (yi + 0.25, 7.2, B), 90, w=1.2, d=0.4, h=1.9)
    F.crate("workshop_crate0", (4.8, 6.0, B), 25, s=0.55)
    F.barrel("workshop_barrel", (5.3, 9.3, B), r=0.25)
    tube = Part("workshop_tube", "furniture", loc=(2.6, 8.4, LV["B"][1]))
    tube.box((0, 0, -0.06), (1.2, 0.12, 0.05), "steel")
    tube.cyl((0, 0, -0.1), 0.015, 1.15, "bulb_cold", segs=8, axis="X")
    light("L_workshop_tube", (2.6, 8.4, LV["B"][1] - 0.25), (0.75, 0.95, 0.85), 1.2, 6.0, True, 0.7, kind="tube")

    # ---------------- corridor & boiler room
    pip = Part("basement_pipes", "furniture")
    pip.placed = True                        # drawn at absolute places, spread with the plan here
    zc = LV["B"][1] - 0.15
    P_ = lambda x, y, z: (x * S, y * S, z)
    F.pipes(pip, P_(6.4, 5.2, zc), P_(6.4, 9.8, zc), 0.05)
    F.pipes(pip, P_(8.6, 5.2, zc - 0.05), P_(8.6, 9.8, zc - 0.05), 0.035)
    F.pipes(pip, P_(8.6, 6.6, zc - 0.05), P_(12.2, 6.6, zc - 0.05), 0.035)
    F.pipes(pip, P_(12.2, 6.6, zc - 0.05), P_(12.2, 6.6, LV["B"][0] + 2.0), 0.06)
    F.boiler("boiler", (12.2, 6.6, B))
    F.barrel("boiler_tank", (10.0, 5.7, B), r=0.35, h=1.1, mat="iron")
    F.mattress_floor("jw_lair_mattress", (11.6, 9.35, B), 90)
    for k in range(4):
        Part(f"jw_bone{k}", "furniture", loc=(11.0 + k * 0.3, 9.0 + (k % 2) * 0.25, B)).cyl(
            (0, 0, 0.02), 0.018, 0.25, "bone", segs=6, axis="X", rot=k * 47)
    marker("spawn_jw", "spawn;who=jw", (11.2, 9.25, B), 0)
    light("L_boiler", (12.2, 6.0, B + 0.6), (1.0, 0.42, 0.12), 1.1, 4.5, False, 0.45)
    marker("S_boiler", "sound;kind=boiler", (12.2, 6.6, B + 1.0))
    decal("boiler_slime", "decal_grime", (11.0, 7.5, B), (2.0, 1.6), "z", rot=20)
    marker("rat_area_0", "ratzone", (7.5, 2.5, B))
    marker("rat_area_1", "ratzone", (3.0, 7.5, B))

    # ---------------- shotgun shells all over the house (on real furniture tops, checked against the colliders)
    for (x, y, z, rot, n) in ((7.0, 9.63, G + 0.78, 15, 2),           # hall, the table by the stairs
                              (3.6, 9.52, G + 0.76, -20, 2),          # study desk
                              (13.55, 6.95, G + 0.9, 80, 3),          # kitchen counter, between the bottles
                              (1.65, 3.9, G + 0.42, 35, 2),           # living room coffee table
                              (9.3, 3.575, G + 0.9, 90, 2),           # dining sideboard, between the plates (the pig's room)
                              (0.48, 6.75, U + 0.76, 10, 2),          # start bedroom desk
                              (4.0, 0.48, U + 0.76, -15, 3),          # Yangmonster's desk
                              (10.4, 4.33, U + 0.95, 5, 3),           # master bedroom dresser (Jeongmonster's room)
                              (6.7, 9.55, U + 0.725, -30, 2),         # upstairs hall chest
                              (13.6, 3.2, U + 0.54, 60, 2),           # nursery toy box
                              (2.0, 9.49, B + 0.92, 25, 2),           # workshop bench, under the hammer
                              (10.0, 5.7, B + 1.1, -40, 3)):          # top of the boiler room tank (Jwmonster's lair)
        item("shells", (x, y, z + 0.003), rot, extra=f";count={n}")

    # ---------------- creaky floorboards (noise when stepped on)
    for k, (x, y, z) in enumerate(((7.0, 4.1, G), (3.4, 2.3, G), (11.9, 4.4, G), (6.3, 6.2, U), (4.3, 8.0, U),
                                     (10.6, 8.4, U), (6.6, 1.5, U))):
        marker(f"creak_{k}", "creak;size=0.7,0.7", (x, y, z))

    # ---------------- grime decals to break up repetition
    for k, (x, y, z, s) in enumerate(((6.2, 7.3, G, 1.8), (2.0, 1.0, G, 1.4), (12.5, 7.8, G, 1.6), (10.0, 0.8, G, 1.2),
                                      (6.2, 2.6, U, 1.5), (8.2, 9.3, U, 1.3), (2.2, 4.4, U, 1.2), (3.6, 9.2, G, 1.3))):
        decal(f"grime{k}", "decal_grime", (x, y, z + 0.002), (s, s * 0.8), "z", rot=k * 37)
    for k, (x, y, z) in enumerate(((5 + ii + 0.0, 9.85, LV["G"][1]), (0.15, 0.15, LV["U"][1]), (13.85, 9.85, LV["U"][1]),
                                   (0.15, 9.85, LV["G"][1]))):
        decal(f"web{k}", "decal_web", (x + (0.35 if x < 7 else -0.35), y + (0.35 if y < 5 else -0.35), z - 0.002), (0.8, 0.8), "-z",
              rot=(0, 90, 180, 270)[k % 4])


# ---------------- spreading the furnishing out with the plan

NEAR_WALL = 0.3     # a piece this close to a wall stays against it


def _points(p, m):
    """p's geometry (vertices and collider corners) and its children's, in world space (m: p's world matrix)."""
    out = [m @ Vector(v) for v in p.verts]
    for (c, sz, e) in p.colliders:
        r = Euler([math.radians(a) for a in e], "XYZ").to_matrix()
        for i in range(8):
            k = Vector((((i & 1) - 0.5) * sz[0], (((i >> 1) & 1) - 0.5) * sz[1], (((i >> 2) & 1) - 0.5) * sz[2]))
            out.append(m @ (Vector(c) + r @ k))
    for ch in p.children:
        out += _points(ch, m @ Matrix.Translation(ch.loc) @ Matrix.Rotation(math.radians(ch.rot), 4, "Z"))
    return out


def _storey(z):
    return "B" if z < LV["G"][0] - 0.1 else ("G" if z < LV["U"][0] - 0.05 else "U")


def spread_furniture(parts):
    """furnish() places everything on the plan as drawn (14 x 10 m). Move each piece into the spread-out house
    without changing its size: a piece against a wall stays against it, a piece on, in or tucked under another moves
    with that one, and the rest spread out with the plan."""
    walls = [(w.level, w.axis, w.coord / S, w.start / S, w.end / S, w.t / 2) for w in WALLS]
    ent = []
    for p in parts:
        if p.parent is not None or getattr(p, "placed", False):
            continue
        pts = _points(p, Matrix.Translation(p.loc) @ Matrix.Rotation(math.radians(p.rot), 4, "Z"))
        if pts:
            lo = Vector((min(v.x for v in pts), min(v.y for v in pts), min(v.z for v in pts)))
            hi = Vector((max(v.x for v in pts), max(v.y for v in pts), max(v.z for v in pts)))
        else:
            lo, hi = p.loc.copy(), p.loc.copy()
        kind = p.tags.split(";")[0]
        ent.append(dict(p=p, lo=lo, hi=hi, area=max(1e-6, (hi.x - lo.x) * (hi.y - lo.y)), point=not pts,
                        solid=bool(pts) and kind not in ("rug", "decal", "item") and hi.z - lo.z >= 0.08))

    def support(e):
        """The smallest piece e stands on or in, is tucked under (a chair under its table) or stuck in (an arrow in its
        target), if any."""
        lo, hi = e["lo"], e["hi"]
        cx, cy = (lo.x + hi.x) / 2, (lo.y + hi.y) / 2
        best = None
        for q in ent:
            if q is e or not q["solid"] or q["area"] <= e["area"]:
                continue
            ql, qh = q["lo"], q["hi"]
            if e["point"]:
                g = 0.15
                ok = ql.x - g <= cx <= qh.x + g and ql.y - g <= cy <= qh.y + g and ql.z - g <= lo.z <= qh.z + g
            else:
                on = ql.x <= cx <= qh.x and ql.y <= cy <= qh.y and ql.z + 0.02 <= lo.z <= qh.z + 0.04
                ox = min(hi.x, qh.x) - max(lo.x, ql.x)
                oy = min(hi.y, qh.y) - max(lo.y, ql.y)
                oz = min(hi.z, qh.z) - max(lo.z, ql.z)
                vol = max(1e-9, (hi.x - lo.x) * (hi.y - lo.y) * (hi.z - lo.z))
                stuck = e["p"].tags.startswith("item;") and ox * oy * oz >= 0.1 * vol
                ok = on or ox > 0 and oy > 0 and oz > 0.02 and (ox * oy >= 0.3 * e["area"] or stuck)
            if ok and (best is None or q["area"] < best["area"]):
                best = q
        return best

    def wall_or_spread(e, i):
        """Shift along axis i (0 x, 1 y) of a free-standing piece: with the wall it stands against, else with the plan."""
        lo, hi = e["lo"], e["hi"]
        j = 1 - i
        level = _storey(lo.z + 0.02)
        best, best_gap = None, NEAR_WALL
        for (wl, axis, coord, a, b, ht) in walls:
            if wl != level or (axis == "y") != (i == 0) or min(hi[j], b) - max(lo[j], a) < -0.05:
                continue
            gap = coord - ht - hi[i] if (lo[i] + hi[i]) / 2 < coord else lo[i] - coord - ht
            if -0.06 <= gap <= best_gap:
                best, best_gap = coord, gap
        return (S - 1.0) * (best if best is not None else (lo[i] + hi[i]) / 2)

    sup = {id(e): support(e) for e in ent}
    shift = {}

    def resolve(e):
        if id(e) not in shift:
            q = sup[id(e)]
            shift[id(e)] = resolve(q) if q is not None else Vector((wall_or_spread(e, 0), wall_or_spread(e, 1), 0.0))
        return shift[id(e)]

    for e in ent:
        resolve(e)
    for e in ent:
        e["p"].loc = e["p"].loc + shift[id(e)]
    print("spread:", len(ent), "pieces,", sum(1 for e in ent if sup[id(e)] is not None), "moved with what they stand on")
    if "--spread-log" in ARGS:
        for e in ent:
            q = sup[id(e)]
            d = shift[id(e)]
            print(f"  {e['p'].name:28s} {'on ' + q['p'].name if q else 'free':34s} shift {d.x:+.3f} {d.y:+.3f}")


_rr = __import__("random").Random(3)


def R_(a, b):
    return _rr.uniform(a, b)


def rooms_markers():
    for r in ROOMS:
        x0, y0, x1, y1 = r.rect
        fz, cz = LV[r.level]
        marker("room_" + r.name, f"room;name={r.name};level={r.level};surface={r.surface};size={x1 - x0:.3f},{y1 - y0:.3f},{cz - fz:.3f}",
               ((x0 + x1) / 2, (y0 + y1) / 2, fz))


# ====================================================================== export

SWAP = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))


def u_vec(v):
    return (v[0], v[2], v[1])


def u_quat_from_matrix(m3):
    q = (SWAP @ m3 @ SWAP).to_quaternion()
    return (q.x, q.y, q.z, q.w)


def write_level(objs, path):
    def w_i(f, v):
        f.write(struct.pack("<i", v))

    def w_f(f, *vs):
        f.write(struct.pack(f"<{len(vs)}f", *vs))

    def w_s(f, s):
        b = s.encode("utf-8")
        w_i(f, len(b))
        f.write(b)

    order = []
    seen = set()

    def visit(p):
        if id(p) in seen:
            return
        if p.parent is not None:
            visit(p.parent)
        seen.add(id(p))
        order.append(p)

    for p in H.PARTS:
        visit(p)
    index = {id(p): i for i, p in enumerate(order)}
    mats = sorted({f[1] for p in order for f in p.faces})
    stats = dict(objects=len(order), verts=0, tris=0, colliders=0)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"JHLV")
        w_i(f, 1)
        w_i(f, len(mats))
        for m in mats:
            w_s(f, m)
        w_s(f, json.dumps({k: {kk: vv for kk, vv in v.items() if vv is not None} for k, v in H.EXTRA_MATS.items()}))
        w_i(f, len(order))
        for p in order:
            ob = objs[p]
            w_s(f, p.name)
            w_s(f, p.tags)
            w_i(f, index[id(p.parent)] if p.parent is not None else -1)
            w_i(f, 1 if p.static else 0)
            w_f(f, *u_vec(p.loc))
            w_f(f, *u_quat_from_matrix(Matrix.Rotation(math.radians(p.rot), 3, "Z")))
            me = ob.data
            if me is None or len(me.polygons) == 0:
                w_i(f, 0)
            else:
                w_i(f, 1)
                me.calc_loop_triangles()
                cn = me.corner_normals
                uvd = me.uv_layers.active.data
                lookup, verts, subs = {}, [], {}
                for tri in me.loop_triangles:
                    ids = []
                    for li in tri.loops:
                        vi = me.loops[li].vertex_index
                        n = cn[li].vector
                        uv = uvd[li].uv
                        key = (vi, round(uv.x, 5), round(uv.y, 5), round(n.x, 3), round(n.y, 3), round(n.z, 3))
                        k = lookup.get(key)
                        if k is None:
                            k = len(verts)
                            lookup[key] = k
                            co = me.vertices[vi].co
                            verts.append((u_vec(co), u_vec(n), (uv.x, uv.y)))
                        ids.append(k)
                    subs.setdefault(tri.material_index, []).extend([ids[0], ids[2], ids[1]])
                w_i(f, len(verts))
                for (co, n, uv) in verts:
                    w_f(f, *co, *n, *uv)
                w_i(f, len(subs))
                for mi, idx in sorted(subs.items()):
                    w_i(f, mats.index(me.materials[mi].name.split(".")[0]) if me.materials[mi] else 0)
                    w_i(f, len(idx))
                    f.write(struct.pack(f"<{len(idx)}i", *idx))
                stats["verts"] += len(verts)
                stats["tris"] += sum(len(i) for i in subs.values()) // 3
            w_i(f, len(p.colliders))
            for (c, sz, e) in p.colliders:
                w_f(f, *u_vec(c))
                w_f(f, sz[0], sz[2], sz[1])
                w_f(f, *u_quat_from_matrix(Euler([math.radians(a) for a in e], "XYZ").to_matrix()))
                stats["colliders"] += 1
    print("level written:", path, stats)
    return stats


# ====================================================================== preview renders

VIEWS = {
    "hall": ((7.0, 0.7, 1.6), (7.6, 8.0, 1.4)),
    "living": ((4.6, 0.8, 1.6), (0.6, 4.4, 0.8)),
    "bedroom": ((3.8, 7.0, 3.05 + 1.6), (0.4, 9.6, 3.05 + 0.7)),
    "kitchen": ((9.7, 5.5, 1.6), (13.5, 8.3, 0.9)),
    "uphall": ((6.4, 0.7, 3.05 + 1.6), (6.9, 9.6, 3.05 + 1.1)),
    "basement": ((9.4, 5.6, -2.6 + 1.6), (12.6, 9.2, -2.6 + 0.7)),
    "outside": ((7.0, -13.0, 1.7), (7.0, 0.0, 3.2)),
    "master": ((9.6, 4.6, 3.05 + 1.6), (13.0, 8.0, 3.05 + 0.6)),
    "gunrack": ((3.75, 1.9, -2.6 + 1.5), (3.3, 0.16, -2.6 + 1.22)),
}


VIEWS = {k: ((a[0] * S, a[1] * S, a[2]), (b[0] * S, b[1] * S, b[2])) for k, (a, b) in VIEWS.items()}


def preview(objs, names):
    import bpy as b
    sc = b.context.scene
    b.context.view_layer.update()
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    sc.view_settings.view_transform = "AgX"
    sc.view_settings.look = "AgX - Punchy" if "AgX - Punchy" in [x for x in []] else "None"
    world = b.data.worlds.new("night")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.004, 0.005, 0.009, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    sc.world = world
    for p, ob in objs.items():
        if not p.tags.startswith("light;"):
            continue
        kv = dict(x.split("=", 1) for x in p.tags.split(";")[1:] if "=" in x)
        col = [float(c) for c in kv["color"].split(",")]
        ld = b.data.lights.new(p.name, "POINT")
        ld.color = col
        ld.energy = float(kv["intensity"]) * 90.0
        ld.shadow_soft_size = 0.05
        lo = b.data.objects.new(p.name + "_L", ld)
        lo.location = Vector(p.loc)
        sc.collection.objects.link(lo)
    sun = b.data.lights.new("moon", "SUN")
    sun.color = (0.55, 0.65, 1.0)
    sun.energy = 0.12
    so = b.data.objects.new("moon", sun)
    so.rotation_euler = (math.radians(55), 0, math.radians(-35))
    sc.collection.objects.link(so)
    cam_d = b.data.cameras.new("cam")
    cam_d.lens = 20
    cam = b.data.objects.new("cam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    out_dir = os.path.join(ROOT, "GameTools", "out")
    for name in names:
        eye, at = VIEWS[name]
        cam.location = eye
        d = Vector(at) - Vector(eye)
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = os.path.join(out_dir, f"preview_{name}.jpg")
        sc.render.image_settings.file_format = "JPEG"
        b.ops.render.render(write_still=True)
        print("rendered", name)


# ====================================================================== main

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    H.PARTS.clear()
    for r in ROOMS:
        room_faces(r)
    for w in WALLS:
        opening_reveals(w)
    coll = Part("shell_colliders", "colliders")
    for w in WALLS:
        wall_colliders(w, coll)
    slab_colliders(coll)
    exterior_faces()
    stairs()
    build_doors()
    front_door_locks()
    build_windows()
    outside()
    global _FURNISHING
    first = len(H.PARTS)
    _FURNISHING = True
    furnish()
    _FURNISHING = False
    spread_furniture(H.PARTS[first:])
    rooms_markers()
    objs = H.build_objects()
    if "--no-export" not in ARGS:
        write_level(objs, os.path.join(ROOT, "Game", "Assets", "Resources", "Level", "house.bytes"))
    if "--preview" in ARGS:
        names = [a.split("=", 1)[1] for a in ARGS if a.startswith("--views=")]
        preview(objs, names[0].split(",") if names else list(VIEWS))
    if "--save" in ARGS:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "GameTools", "out", "house.blend"))


main()
