"""
Geometry helpers for build_house.py (runs inside Blender).

A Part collects the geometry of one exported object in its local coordinates (Blender axes, metres):
beveled boxes, cylinders and quads, each face tagged with a material name. UVs are either given
explicitly (walls) or box-projected from local coordinates using the material's tile size.
Parts also carry collider boxes and free-form tags that the Unity loader turns into behaviour.
"""
import json
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
MATS = {m["name"]: m for m in json.load(open(os.path.join(ROOT, "GameTools", "out", "materials.json")))}
# materials that exist only as tints of others (no own texture set); resolved by the loader too
EXTRA_MATS = {}

PARTS = []


def mat_tile(name):
    m = MATS.get(name) or MATS.get(EXTRA_MATS.get(name, {}).get("base", ""), None)
    return m["tile"] if m else [1.0, 1.0]


def define_tint(name, base, color, smooth=None, emission=None, mode=None):
    """A material that reuses another texture set with a colour tint (and optional emission)."""
    EXTRA_MATS[name] = dict(name=name, base=base, color=list(color), smooth=smooth, emission=emission, mode=mode)


class Part:
    def __init__(self, name, tags="", parent=None, loc=(0, 0, 0), rot=0.0, static=True):
        self.name = name
        self.tags = tags
        self.parent = parent
        self.loc = Vector(loc)
        self.rot = rot            # degrees about Z
        self.static = static
        self.verts = []
        self.faces = []           # (vertex indices, material, uvs or None)
        self.colliders = []       # (center, size, rot_z degrees)
        self.children = []
        if parent is not None:
            parent.children.append(self)
        PARTS.append(self)

    # ------------------------------------------------------------------ primitives

    def add_bm(self, bm, mat, matrix=None):
        bm.verts.ensure_lookup_table()
        base = len(self.verts)
        m = matrix or Matrix.Identity(4)
        for v in bm.verts:
            self.verts.append(tuple(m @ v.co))
        for f in bm.faces:
            self.faces.append((tuple(base + v.index for v in f.verts), mat, None))
        bm.free()

    def box(self, center, size, mat, bevel=0.0, rot=0.0, segments=1, mats=None):
        """Axis-aligned (or Z-rotated) box. mats: optional dict {'top': m, 'bottom': m, 'side': m}."""
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
        if bevel > 0:
            b = min(bevel, min(size) * 0.45)
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=b, segments=segments, affect='EDGES', profile=0.5)
        m = Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(rot), 4, 'Z')
        if mats:
            bm.normal_update()
            bm.verts.ensure_lookup_table()
            base = len(self.verts)
            for v in bm.verts:
                self.verts.append(tuple(m @ v.co))
            for f in bm.faces:
                n = f.normal
                key = 'top' if n.z > 0.7 else ('bottom' if n.z < -0.7 else 'side')
                self.faces.append((tuple(base + v.index for v in f.verts), mats.get(key, mat), None))
            bm.free()
        else:
            self.add_bm(bm, mat, m)
        return self

    def cyl(self, center, radius, height, mat, segs=16, axis='Z', rot=0.0, cap=True, radius2=None, bevel=0.0):
        bm = bmesh.new()
        r2 = radius if radius2 is None else radius2
        bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=segs, radius1=radius, radius2=r2, depth=height)
        if bevel > 0 and cap:
            edges = [e for e in bm.edges if not e.is_manifold or abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
            bmesh.ops.bevel(bm, geom=edges, offset=min(bevel, radius * 0.4, height * 0.4), segments=1, affect='EDGES')
        r = Matrix.Identity(4)
        if axis == 'X':
            r = Matrix.Rotation(math.radians(90), 4, 'Y')
        elif axis == 'Y':
            r = Matrix.Rotation(math.radians(90), 4, 'X')
        m = Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(rot), 4, 'Z') @ r
        self.add_bm(bm, mat, m)
        return self

    def sphere(self, center, radius, mat, segs=12, rings=8, scale=(1, 1, 1)):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=radius)
        bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
        self.add_bm(bm, mat, Matrix.Translation(Vector(center)))
        return self

    def cyl_dir(self, p0, p1, r0, r1, mat, segs=10, cap=True):
        """Cylinder (cone) from point p0 to p1."""
        a, b = Vector(p0), Vector(p1)
        d = b - a
        L = d.length
        if L < 1e-6:
            return self
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=segs, radius1=r0, radius2=r1, depth=L)
        rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
        m = Matrix.Translation((a + b) * 0.5) @ rot
        self.add_bm(bm, mat, m)
        return self

    def box_rot(self, center, size, mat, euler_deg, bevel=0.0):
        """Box with full XYZ rotation (degrees)."""
        from mathutils import Euler
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
        if bevel > 0:
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, min(size) * 0.45), segments=1, affect='EDGES')
        e = Euler([math.radians(a) for a in euler_deg], 'XYZ')
        m = Matrix.Translation(Vector(center)) @ e.to_matrix().to_4x4()
        self.add_bm(bm, mat, m)
        return self

    def quad(self, p0, p1, p2, p3, mat, uvs=None, flip=False):
        base = len(self.verts)
        pts = [p0, p1, p2, p3]
        for p in pts:
            self.verts.append(tuple(p))
        idx = (base, base + 1, base + 2, base + 3)
        if flip:
            idx = idx[::-1]
            uvs = uvs[::-1] if uvs else None
        self.faces.append((idx, mat, uvs))
        return self

    def collider(self, center, size, rot=0.0, euler=None):
        """Box collider in local coordinates. rot = degrees about Z, or euler = (x, y, z) degrees."""
        e = tuple(euler) if euler is not None else (0.0, 0.0, float(rot))
        self.colliders.append((tuple(center), tuple(size), e))
        return self

    def box_c(self, center, size, mat, bevel=0.0, rot=0.0, mats=None):
        """Box plus a matching collider."""
        self.box(center, size, mat, bevel, rot, mats=mats)
        self.collider(center, size, rot)
        return self


# ---------------------------------------------------------------------- Blender objects

_mat_cache = {}


def _img(path):
    key = os.path.basename(path)
    im = bpy.data.images.get(key)
    if im is None and os.path.exists(path):
        im = bpy.data.images.load(path)
        im.name = key
    return im


def blender_material(name):
    """Preview material (Cycles) that mirrors the Unity Standard shader setup."""
    if name in _mat_cache:
        return _mat_cache[name]
    tex_dir = os.path.join(ROOT, "Game", "Assets", "Resources", "Tex")
    base = EXTRA_MATS.get(name, {}).get("base", name)
    info = dict(MATS.get(base, {}))
    info.update({k: v for k, v in EXTRA_MATS.get(name, {}).items() if v is not None})
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    col = info.get("color", [1, 1, 1])
    a = _img(os.path.join(tex_dir, base + "_a.bytes"))
    if a is not None:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = a
        mixn = nt.nodes.new("ShaderNodeMix")
        mixn.data_type = 'RGBA'
        mixn.blend_type = 'MULTIPLY'
        mixn.inputs[0].default_value = 1.0
        nt.links.new(t.outputs[0], mixn.inputs[6])
        mixn.inputs[7].default_value = (*col, 1)
        nt.links.new(mixn.outputs[2], bsdf.inputs["Base Color"])
        if info.get("mode") in ("fade", "cutout"):
            nt.links.new(t.outputs[1], bsdf.inputs["Alpha"])
    else:
        bsdf.inputs["Base Color"].default_value = (*col, 1)
    n = _img(os.path.join(tex_dir, base + "_n.bytes"))
    if n is not None:
        n.colorspace_settings.name = "Non-Color"
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = n
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs[0].default_value = info.get("normal", 1.0)
        nt.links.new(t.outputs[0], nm.inputs[1])
        nt.links.new(nm.outputs[0], bsdf.inputs["Normal"])
    s = _img(os.path.join(tex_dir, base + "_s.bytes"))
    if s is not None:
        s.colorspace_settings.name = "Non-Color"
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = s
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t.outputs[0], sep.inputs[0])
        inv = nt.nodes.new("ShaderNodeMath")
        inv.operation = 'SUBTRACT'
        inv.inputs[0].default_value = 1.0
        sm = nt.nodes.new("ShaderNodeMath")
        sm.operation = 'MULTIPLY'
        sm.inputs[1].default_value = info.get("smooth", 1.0) if isinstance(info.get("smooth"), (int, float)) else 1.0
        nt.links.new(sep.outputs[1], sm.inputs[0])
        nt.links.new(sm.outputs[0], inv.inputs[1])
        nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
        if info.get("metallic", 0) > 0:
            nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    em = info.get("emission")
    if em:
        e = _img(os.path.join(tex_dir, base + "_e.bytes"))
        if e is not None:
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = e
            nt.links.new(t.outputs[0], bsdf.inputs["Emission Color"])
        else:
            bsdf.inputs["Emission Color"].default_value = (1, 1, 1, 1)
        bsdf.inputs["Emission Strength"].default_value = max(em)
    if info.get("mode") in ("fade", "cutout"):
        try:
            mat.surface_render_method = 'BLENDED'
        except Exception:
            pass
    _mat_cache[name] = mat
    return mat


def build_objects():
    """Turn every Part into a Blender object (with UVs) and return {part: object}."""
    out = {}
    for p in PARTS:
        me = bpy.data.meshes.new(p.name)
        mats = []
        for f in p.faces:
            if f[1] not in mats:
                mats.append(f[1])
        if p.faces:
            me.from_pydata(p.verts, [], [f[0] for f in p.faces])
            me.update()
            uvl = me.uv_layers.new(name="UV")
            for poly, (idx, mname, uvs) in zip(me.polygons, p.faces):
                poly.material_index = mats.index(mname)
                if uvs is not None:
                    for li, uv in zip(poly.loop_indices, uvs):
                        uvl.data[li].uv = uv
                    continue
                n = poly.normal
                if getattr(p, "uvfn", None) is not None:
                    for li in poly.loop_indices:
                        uvl.data[li].uv = p.uvfn(me.vertices[me.loops[li].vertex_index].co, n)
                    continue
                tu, tv = mat_tile(mname)
                ax = max(range(3), key=lambda i: abs(n[i]))
                for li in poly.loop_indices:
                    co = me.vertices[me.loops[li].vertex_index].co
                    if ax == 2:
                        u, v = co.x, co.y
                    elif ax == 0:
                        u, v = co.y * (1 if n.x > 0 else -1), co.z
                    else:
                        u, v = co.x * (-1 if n.y > 0 else 1), co.z
                    uvl.data[li].uv = (u / tu, v / tv)
            for poly in me.polygons:
                poly.use_smooth = True
            me.set_sharp_from_angle(angle=math.radians(35))
            for mname in mats:
                me.materials.append(blender_material(mname))
        ob = bpy.data.objects.new(p.name, me if p.faces else None)
        ob["tags"] = p.tags
        ob["static"] = p.static
        ob["colliders"] = json.dumps(p.colliders)
        bpy.context.scene.collection.objects.link(ob)
        out[p] = ob
    for p, ob in out.items():
        ob.location = p.loc
        ob.rotation_euler = (0, 0, math.radians(p.rot))
    for p, ob in out.items():
        if p.parent is not None:
            ob.parent = out[p.parent]
    return out
