"""
모드(C#)의 코드 애니메이션 자세를 Blender 에서 미리 보기 위한 개발용 스크립트.

  blender -b -P Blender/tools/preview_poses.py

jeongmonster_model.bin 을 읽어서 JeongmonsterAI.Animation.cs 와 같은 뼈 각도(Unity 오일러, 도)로
선형 블렌드 스키닝을 직접 계산하고, 결과를 Blender/output/pose_*.jpg 로 렌더링한다.
공주님 안기 자세에는 플레이어 크기의 막대 인형을 같이 그려서 구도를 확인한다.
(각도는 C# 코드에서 복사한 값이므로, 코드를 바꾸면 여기도 맞춰줄 것)
"""
import math
import os
import struct

import bpy
import numpy as np
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = os.path.dirname(ROOT)
OUT = os.path.join(ROOT, "output")
ASSETS = os.path.join(REPO, "Plugin", "Jeongmonster", "Assets")

# JeongmonsterAI.Animation.cs 의 자세들 (Unity Euler x, y, z)
POSES = {
    "carry_stare": {
        "UpperArm.L": (-53, -1.2, -2.5), "UpperArm.R": (-50.2, 1.5, 2.3), "LowerArm.L": (-16.5, -5.5, 0), "LowerArm.R": (-18.2, 5.3, 0),
        "Hand.L": (-20, 0, 0), "Hand.R": (-20, 0, 0), "UpperLeg.L": (-6, 0, 0), "UpperLeg.R": (4, 0, 0),
        "LowerLeg.L": (12, 0, 0), "LowerLeg.R": (8, 0, 0), "Spine": (0.9, 0, 0), "Chest": (1.1, 0, 0),
        "Neck": (0.35 * 32, 0.4 * -42, 0.3 * 30), "Head": (0.65 * 32, 0.6 * -42, 0.7 * 30), "Jaw": (12, 0, 0),
    },
    "carry_bite": {
        "UpperArm.L": (-87, -1.2, -2.5), "UpperArm.R": (-84.2, 1.5, 2.3), "LowerArm.L": (-16.5, -5.5, 0), "LowerArm.R": (-18.2, 5.3, 0),
        "Hand.L": (-20, 0, 0), "Hand.R": (-20, 0, 0), "Spine": (16.2, 0, 0), "Chest": (19.8, 0, 0),
        "Neck": (0.35 * 10, 0.4 * -35, 0.3 * 12), "Head": (0.65 * 10, 0.6 * -35, 0.7 * 12), "Jaw": (38, 0, 0),
    },
    "eat_scrap": {
        "UpperArm.L": (-50.7, 19.2, -15.5), "UpperArm.R": (-55.1, -17.8, 15.3), "LowerArm.L": (-108.8, 39.4, 0),
        "LowerArm.R": (-108.1, -40.9, 0), "Hand.L": (-10, 0, 0), "Hand.R": (-10, 0, 0), "Spine": (6, 0, 0), "Chest": (4, 0, 0),
        "Neck": (0.35 * 10, 0, 0.3 * 10), "Head": (0.65 * 10, 0, 0.7 * 10), "Jaw": (20, 0, 0),
    },
    "stalking": {
        "UpperArm.L": (-62, 0, 8), "UpperArm.R": (-62, 0, -8), "LowerArm.L": (-12, 0, 0), "LowerArm.R": (-12, 0, 0),
        "Hand.L": (10, 0, 0), "Hand.R": (10, 0, 0), "UpperLeg.L": (-22, 0, 0), "UpperLeg.R": (22, 0, 0),
        "LowerLeg.L": (10, 0, 0), "LowerLeg.R": (35, 0, 0), "Spine": (3, 0, 0), "Chest": (3, 0, 0),
        "Neck": (0, 0, 0.3 * 18), "Head": (0, 0, 0.7 * 18), "Jaw": (4, 0, 0),
    },
    # 출산(똥 싸는 자세) - AnimateBirth 의 sq=1 일 때. "_hips" = 골반 이동량
    "birth_squat": {
        "UpperLeg.L": (-80, 0, -12), "UpperLeg.R": (-80, 0, 12), "LowerLeg.L": (133.6, 0, 0), "LowerLeg.R": (133.6, 0, 0),
        "Foot.L": (-53.6, 0, 0), "Foot.R": (-53.6, 0, 0), "Spine": (26, 0, 0), "Chest": (12, 0, 0),
        "UpperArm.L": (-28, 0, 14), "UpperArm.R": (-28, 0, -14), "LowerArm.L": (-25, 0, 0), "LowerArm.R": (-25, 0, 0),
        "Neck": (0.35 * -14, 0, 0.3 * 10), "Head": (0.65 * -14, 0, 0.7 * 10), "Jaw": (0, 0, 0),
        "_hips": (0, -0.437, 0),
    },
    "rushing": {
        "UpperArm.L": (50, 0, -5), "UpperArm.R": (-50, 0, 5), "LowerArm.L": (-80, 0, 0), "LowerArm.R": (-80, 0, 0),
        "UpperLeg.L": (-45, 0, 0), "UpperLeg.R": (45, 0, 0), "LowerLeg.L": (20, 0, 0), "LowerLeg.R": (75, 0, 0),
        "Spine": (10, 0, 0), "Chest": (10, 0, 0), "Neck": (0, 0, 5), "Head": (0, 5, 12), "Jaw": (24, 0, 0),
    },
}

# JeongmonsterAI.CarryHeadStare / CarryHeadBite (안긴 플레이어 눈 위치)
CARRY_HEAD = {"carry_stare": (np.array([-0.30, 0.98, 0.34]), 0.0), "carry_bite": (np.array([-0.13, 1.07, 0.27]), 1.0)}
# 괴물은 게임에서 플레이어와 같은 키로 늘어나므로, 모델 단위로는 플레이어 눈높이 = 괴물 눈높이(약 1.235)
VICTIM_EYE = 1.235


def read_model(path):
    d = open(path, "rb").read()
    o = 4

    def r(fmt):
        nonlocal o
        v = struct.unpack_from(fmt, d, o)
        o += struct.calcsize(fmt)
        return v

    def rs():
        nonlocal o
        n = r("<i")[0]
        s = d[o:o + n].decode()
        o += n
        return s

    r("<i")
    nb = r("<i")[0]
    bones = []
    for _ in range(nb):
        name = rs()
        parent = r("<i")[0]
        pos = np.array(r("<3f"))
        bones.append((name, parent, pos))
    nv = r("<i")[0]
    dt = np.dtype([("p", "<f4", 3), ("n", "<f4", 3), ("uv", "<f4", 2), ("bi", "<i4", 4), ("bw", "<f4", 4)])
    rec = np.frombuffer(d, dtype=dt, count=nv, offset=o)
    o += rec.nbytes
    subs = []
    for _ in range(r("<i")[0]):
        name = rs()
        n = r("<i")[0]
        subs.append((name, np.frombuffer(d, dtype="<i4", count=n, offset=o).reshape(-1, 3)))
        o += 4 * n
    return bones, rec, subs


def unity_euler(x, y, z):
    """Unity Quaternion.Euler 와 같은 회전행렬 (Z, X, Y 순서로 적용)"""
    x, y, z = map(math.radians, (x, y, z))
    rx = np.array([[1, 0, 0], [0, math.cos(x), -math.sin(x)], [0, math.sin(x), math.cos(x)]])
    ry = np.array([[math.cos(y), 0, math.sin(y)], [0, 1, 0], [-math.sin(y), 0, math.cos(y)]])
    rz = np.array([[math.cos(z), -math.sin(z), 0], [math.sin(z), math.cos(z), 0], [0, 0, 1]])
    return ry @ rx @ rz


def skin(bones, rec, pose):
    n = len(bones)
    world = [None] * n
    for i, (name, parent, pos) in enumerate(bones):
        local = np.eye(4)
        local[:3, :3] = unity_euler(*pose.get(name, (0, 0, 0)))
        local[:3, 3] = pos - (bones[parent][2] if parent >= 0 else 0)
        if name == "Hips" and "_hips" in pose:
            local[:3, 3] += np.array(pose["_hips"])
        world[i] = (world[parent] @ local) if parent >= 0 else local
    mats = []
    for i, (_, _, pos) in enumerate(bones):
        bind = np.eye(4)
        bind[:3, 3] = -pos
        mats.append(world[i] @ bind)
    mats = np.array(mats)
    p = np.hstack([rec["p"], np.ones((len(rec), 1))])
    out = np.zeros((len(rec), 3))
    for k in range(4):
        m = mats[rec["bi"][:, k]]
        out += rec["bw"][:, k:k + 1] * np.einsum("nij,nj->ni", m, p)[:, :3]
    return out, world


def to_blender(u):
    return np.stack([-u[:, 0], -u[:, 2], u[:, 1]], axis=1)


def make_mesh(name, verts_b, subs, mats):
    faces = []
    mat_idx = []
    for si, (_, tris) in enumerate(subs):
        faces += [(t[0], t[2], t[1]) for t in tris]
        mat_idx += [si] * len(tris)
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts_b.tolist(), [], faces)
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", mat_idx)
    me.polygons.foreach_set("use_smooth", [True] * len(faces))
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def tex_material(name, path):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(path)
    m.node_tree.links.new(t.outputs["Color"], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    return m


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bones, rec, subs = read_model(os.path.join(ASSETS, "jeongmonster_model.bin"))
    mats = [tex_material(n, os.path.join(ASSETS, f)) for n, f in
            (("Skin", "skin.jpg"), ("Clothes", "clothes.jpg"), ("Shoes", "shoes.jpg"))]
    # UV 적용을 위해 루프 UV 설정
    uv_all = rec["uv"]

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 800
    scene.render.resolution_y = 800
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = 85
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.05, 0.06, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.5
    scene.world = world
    for nm, loc, e in (("K", (1.5, -2.5, 2.5), 300), ("F", (-2, -1, 1.5), 120)):
        l = bpy.data.lights.new(nm, "AREA")
        l.energy = e
        l.size = 2
        lo = bpy.data.objects.new(nm, l)
        lo.location = loc
        lo.rotation_euler = (Vector(loc) - Vector((0, 0, 0.8))).to_track_quat("Z", "Y").to_euler()
        scene.collection.objects.link(lo)
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    for pose_name, pose in POSES.items():
        verts, world_m = skin(bones, rec, pose)
        ob = make_mesh("Jeongmonster_" + pose_name, to_blender(verts), subs, mats)
        uvl = ob.data.uv_layers.new(name="UVMap")
        loop_v = np.empty(len(ob.data.loops), np.int32)
        ob.data.loops.foreach_get("vertex_index", loop_v)
        uvl.data.foreach_set("uv", uv_all[loop_v].astype(np.float32).ravel())
        extra = []
        if pose_name.startswith("carry"):
            # 플레이어 크기 막대 인형: JeongmonsterAI.PoseCarriedPlayer 와 같은 계산 (눈 위치 기준)
            eye, bite = CARRY_HEAD[pose_name]
            right, up = np.array([1, 0, 0.]), np.array([0, 1, 0.])
            body_up = -right + up * (0.12 + 0.25 * bite)
            body_up /= np.linalg.norm(body_up)
            feet = eye - body_up * VICTIM_EYE
            for nm, a, b, rad in (("VictimBody", feet + body_up * 0.08, feet + body_up * 1.05, 0.13),
                                  ("VictimHead", eye - body_up * 0.12, eye + body_up * 0.08, 0.1)):
                a_b, b_b = to_blender(a[None])[0], to_blender(b[None])[0]
                bpy.ops.mesh.primitive_cylinder_add(radius=rad, depth=float(np.linalg.norm(b_b - a_b)),
                                                    location=tuple((a_b + b_b) / 2))
                c = bpy.context.object
                c.name = nm
                c.rotation_euler = Vector((0, 0, 1)).rotation_difference(Vector(b_b - a_b)).to_euler()
                extra.append(c)
            bpy.ops.mesh.primitive_uv_sphere_add(radius=0.03, location=tuple(to_blender(eye[None])[0]))
            dot = bpy.context.object
            dm = bpy.data.materials.new("EyeDot")
            dm.diffuse_color = (1, 0, 0, 1)
            dm.use_nodes = True
            dm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (1, 0, 0, 1)
            dot.data.materials.append(dm)
            extra.append(dot)
        views = [("front", (0.4, -2.6, 1.0), (0, 0, 0.75), 45), ("side", (2.6, -0.6, 1.1), (0, 0, 0.75), 45)]
        if pose_name.startswith("carry"):
            # 안긴 플레이어 시점 (눈 위치에서 괴물 얼굴을 봄)
            e = to_blender(CARRY_HEAD[pose_name][0][None])[0]
            views.append(("victim_view", tuple(e), (0, -0.1, 1.215), 30))
        for name, pos, target, lens in views:
            for c in extra:
                c.hide_render = name == "victim_view"
            cam.data.lens = lens
            cam.data.clip_start = 0.02
            cam.location = pos
            cam.rotation_euler = (Vector(pos) - Vector(target)).to_track_quat("Z", "Y").to_euler()
            scene.render.filepath = os.path.join(OUT, f"pose_{pose_name}_{name}.jpg")
            bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(ob)
        for c in extra:
            bpy.data.objects.remove(c)


if __name__ == "__main__":
    main()
