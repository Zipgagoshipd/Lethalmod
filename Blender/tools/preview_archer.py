"""
Yangmonster 활 쏘는 자세 미리 보기 (개발용).

  blender -b -P Blender/tools/preview_archer.py

YangmonsterAI.Animation.cs 의 계산(몸통 비틀기 + RigIK 두 뼈 IK + 손의 활/시위/화살 위치)을 그대로 옮겨
yangmonster_model.bin 을 스키닝해서 Blender/output/archer_*.jpg 로 렌더링한다.
게임 단위(플레이어 눈높이 2.05)로 계산한다. C# 코드를 바꾸면 여기도 맞춰줄 것.
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from preview_poses import read_model, unity_euler, to_blender, make_mesh, tex_material  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = os.path.dirname(ROOT)
OUT = os.path.join(ROOT, "output")
ASSETS = os.path.join(REPO, "Plugin", "Jeongmonster", "Assets")

PLAYER_EYE = 2.05            # JeongmonsterAI.DefaultPlayerEyeHeight
BOW_SCALE = 1.15             # YangmonsterPrefab: bow.localScale
HALF, DEPTH, RECURVE, ARROW_HALF = 0.62, 0.16, 0.05, 0.45   # BowMeshes


def norm(v):
    n = np.linalg.norm(v)
    return v / n if n > 1e-9 else v


def frame(f, u):
    """Unity Quaternion.LookRotation(f, u) 의 회전행렬 (열 = x, y, z 축)"""
    f = norm(f)
    u = u - np.dot(u, f) * f
    if np.linalg.norm(u) < 1e-9:
        u = np.array([0, 1.0, 0]) - f[1] * f
    u = norm(u)
    x = np.cross(u, f)
    return np.stack([x, u, f], axis=1)


def axis_angle(axis, deg):
    a = norm(np.array(axis, float))
    t = math.radians(deg)
    K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + math.sin(t) * K + (1 - math.cos(t)) * K @ K


class Rig:
    def __init__(self, bones, scale):
        self.bones = bones
        self.idx = {b[0]: i for i, b in enumerate(bones)}
        self.s = scale
        self.local_rot = {b[0]: np.eye(3) for b in bones}
        self.hips_offset = np.zeros(3)

    def fk(self):
        self.world = {}
        for name, parent, pos in self.bones:
            local = np.eye(4)
            local[:3, :3] = self.local_rot[name]
            t = (pos - (self.bones[parent][2] if parent >= 0 else 0)) * self.s
            if name == "Hips":
                t = t + self.hips_offset
            local[:3, 3] = t
            self.world[name] = (self.world[self.bones[parent][0]] @ local) if parent >= 0 else local

    def pos(self, n):
        return self.world[n][:3, 3]

    def rot(self, n):
        return self.world[n][:3, :3]

    def parent_rot(self, n):
        p = self.bones[self.idx[n]][1]
        return self.rot(self.bones[p][0])

    def child_local_dir(self, child):
        _, p, pos = self.bones[self.idx[child]]
        return norm(pos - self.bones[p][2])


def solve_ik(rig, upper, lower, end, target, pole):
    """RigIK.Solve"""
    s = rig.pos(upper)
    la = np.linalg.norm(rig.pos(lower) - s)
    lb = np.linalg.norm(rig.pos(end) - rig.pos(lower))
    to_t = target - s
    d = np.clip(np.linalg.norm(to_t), abs(la - lb) + 1e-3, (la + lb) * 0.999)
    dirv = norm(to_t)
    bend = (pole - s) - np.dot(pole - s, dirv) * dirv
    bend = norm(bend)
    cos_a = np.clip((la * la + d * d - lb * lb) / (2 * la * d), -1, 1)
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    elbow = s + la * (dirv * cos_a + bend * sin_a)
    hand = s + dirv * d
    back = np.array([0, 0, -1.0])
    a0, b0 = rig.child_local_dir(lower), rig.child_local_dir(end)
    upper_w = frame(elbow - s, bend) @ frame(a0, back).T
    lower_w = frame(hand - elbow, bend) @ frame(b0, back).T
    rig.local_rot[upper] = rig.parent_rot(upper).T @ upper_w
    rig.local_rot[lower] = upper_w.T @ lower_w


def archer_pose(rig, target, draw_k, aim=1.0, walk=0.0, twist_deg=34.0):
    """YangmonsterAI.Animate (쏘는 자세, 멈춰 선 상태) 와 같은 계산. target = 대상 플레이어 가슴 (월드)"""
    st = aim * (1 - walk)
    E = lambda x, y=0, z=0: unity_euler(x, y, z)  # noqa: E731
    lr = rig.local_rot
    lr["UpperLeg.L"] = E(-4 * st, 0, -7 * st)
    lr["UpperLeg.R"] = E(-4 * st, 0, 7 * st)
    lr["LowerLeg.L"] = E(8 * st)
    lr["LowerLeg.R"] = E(8 * st)
    lr["Foot.L"] = E(-4 * st)
    lr["Foot.R"] = E(-4 * st)
    rig.hips_offset = np.array([0, -0.02 * st, 0])
    twist = twist_deg * aim
    lr["Spine"] = E(2, twist * 0.45)
    lr["Chest"] = E(1, twist * 0.55)
    lr["Jaw"] = E(3)
    rig.fk()

    # 고개 (LookAngles)
    head = rig.pos("Head")
    frm = head + rig.rot("Head") @ np.array([0, 0.08 * rig.s, 0])
    dv = target + np.array([0, 0.5, 0]) - frm  # 눈(카메라) = 가슴 + 0.5
    yaw = math.degrees(math.atan2(dv[0], dv[2]))
    pitch = -math.degrees(math.atan2(dv[1], math.hypot(dv[0], dv[2])))
    hx, hy, hz = 0.85 * pitch + 0.15 * 2, yaw - twist, 12 * aim + 4 * (1 - aim)
    lr["Neck"] = E(hx * 0.35, hy * 0.4, hz * 0.3)
    lr["Head"] = E(hx * 0.65, hy * 0.6, hz * 0.7)
    rig.fk()

    # 팔 IK
    s = rig.s
    up = np.array([0, 1.0, 0])
    chest = (rig.pos("UpperArm.L") + rig.pos("UpperArm.R")) / 2
    aim_dir = norm(target - chest)
    right = norm(np.cross(up, aim_dir))
    anchor = rig.pos("Head") - up * 0.075 * s + aim_dir * 0.05 * s + right * 0.03 * s
    sh_l = rig.pos("UpperArm.L")
    reach = (np.linalg.norm(rig.pos("LowerArm.L") - sh_l) + np.linalg.norm(rig.pos("Hand.L") - rig.pos("LowerArm.L"))) * 0.96
    a = anchor - sh_l
    ad = np.dot(a, aim_dir)
    disc = ad * ad - np.dot(a, a) + reach * reach
    L = -ad + math.sqrt(disc) if disc > 0 else reach * 0.9
    bow_hand = anchor + aim_dir * max(0.3 * s, L)
    string_hand = bow_hand - aim_dir * (DEPTH - RECURVE) * BOW_SCALE
    k = draw_k * draw_k * (3 - 2 * draw_k)
    draw_hand = string_hand + (anchor - string_hand) * k
    pole_l = sh_l - right * 0.4 * s - up * 0.5 * s
    pole_r = rig.pos("UpperArm.R") + right * 0.5 * s - aim_dir * 0.45 * s + up * 0.12 * s
    solve_ik(rig, "UpperArm.L", "LowerArm.L", "Hand.L", bow_hand, pole_l)
    solve_ik(rig, "UpperArm.R", "LowerArm.R", "Hand.R", draw_hand, pole_r)
    rig.fk()
    return aim_dir, anchor, bow_hand


def bow_world(rig, aim_dir):
    """UpdateBowVisual (쏘는 자세): 활 회전/위치 + 시위 끝/화살"""
    rot = frame(aim_dir, axis_angle(aim_dir, -8) @ np.array([0, 1.0, 0]))
    s = rig.s
    pos = rig.pos("Hand.L") + rot @ np.array([0, 0.02 * s, 0.01 * s])
    return rot, pos


def centerline(t):
    a = abs(t)
    z = -DEPTH * t * t
    if a > 0.8:
        k = (a - 0.8) / 0.2
        z += RECURVE * k * k
    return np.array([0, t * HALF, z])


def add_tube(name, pts_u, radius, color):
    pts = to_blender(np.array(pts_u))
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = radius
    cu.bevel_resolution = 2
    sp = cu.splines.new("POLY")
    sp.points.add(len(pts) - 1)
    for i, p in enumerate(pts):
        sp.points[i].co = (*p, 1)
    ob = bpy.data.objects.new(name, cu)
    m = bpy.data.materials.new(name + "M")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*color, 1)
    ob.data.materials.append(m)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bones, rec, subs = read_model(os.path.join(ASSETS, "yangmonster_model.bin"))
    names = [b[0] for b in bones]
    head_y = bones[names.index("Head")][2][1]
    scale = PLAYER_EYE / (head_y + 0.033)
    mats = [tex_material(n, os.path.join(ASSETS, f)) for n, f in
            (("Skin", "yang_skin.jpg"), ("Clothes", "yang_clothes.jpg"), ("Shoes", "shoes.jpg"))]

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 800
    scene.render.resolution_y = 800
    scene.render.image_settings.file_format = "JPEG"
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.05, 0.06, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.5
    scene.world = world
    for nm, loc, e in (("K", (2.5, -4, 4), 900), ("F", (-3, -2, 2.5), 400)):
        l = bpy.data.lights.new(nm, "AREA")
        l.energy = e
        l.size = 3
        lo = bpy.data.objects.new(nm, l)
        lo.location = loc
        lo.rotation_euler = (Vector(loc) - Vector((0, 0, 1.3))).to_track_quat("Z", "Y").to_euler()
        scene.collection.objects.link(lo)
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    # 대상: 정면 12 m, 서 있는 플레이어 가슴 높이
    target = np.array([0.0, PLAYER_EYE - 0.5, 12.0])
    for tag, k in (("full", 1.0), ("start", 0.0)):
        rig = Rig(bones, scale)
        aim_dir, anchor, bow_hand = archer_pose(rig, target, k)
        mats_skin = []
        for name, parent, pos in bones:
            bind = np.eye(4)
            bind[:3, 3] = -pos
            mats_skin.append(rig.world[name] @ bind)
        mats_skin = np.array(mats_skin)
        p = np.hstack([rec["p"], np.ones((len(rec), 1))])
        verts = np.zeros((len(rec), 3))
        for j in range(4):
            m = mats_skin[rec["bi"][:, j]]
            verts += rec["bw"][:, j:j + 1] * np.einsum("nij,nj->ni", m, p)[:, :3]
        ob = make_mesh("Yang_" + tag, to_blender(verts), subs, mats)
        uvl = ob.data.uv_layers.new(name="UVMap")
        loop_v = np.empty(len(ob.data.loops), np.int32)
        ob.data.loops.foreach_get("vertex_index", loop_v)
        uvl.data.foreach_set("uv", rec["uv"][loop_v].astype(np.float32).ravel())

        rot, pos = bow_world(rig, aim_dir)
        pts = [pos + rot @ (centerline(t) * BOW_SCALE) for t in np.linspace(-1, 1, 40)]
        extra = [add_tube("Bow", pts, 0.022, (0.3, 0.17, 0.08))]
        top, bottom = pts[-1], pts[0]
        rest = pos + rot @ (np.array([0, 0, centerline(1)[2]]) * BOW_SCALE)
        hand_r, lo_r = rig.pos("Hand.R"), rig.pos("LowerArm.R")
        fingers = hand_r + norm(hand_r - lo_r) * 0.05 * scale
        nock = rest + (fingers - rest) * min(1.0, k * 4) if k > 0.02 else rest
        extra.append(add_tube("String", [top, nock, bottom], 0.006, (0.9, 0.88, 0.8)))
        if k > 0:
            dirv = norm(pos - nock)
            extra.append(add_tube("Arrow", [nock, nock + dirv * ARROW_HALF * 2], 0.012, (0.75, 0.1, 0.05)))
        # 조준선 (화살 방향)
        extra.append(add_tube("AimLine", [bow_hand, bow_hand + aim_dir * 3], 0.004, (0.1, 1, 0.1)))

        for view, cpos, tgt, lens in (("front", (1.2, -5.0, 1.9), (0, 0, 1.4), 40),
                                      ("side", (5.0, 0.6, 1.8), (0, 0, 1.4), 40),
                                      ("top", (2.0, -1.0, 5.5), (0, 0.4, 1.5), 35)):
            cam.data.lens = lens
            cam.location = cpos
            cam.rotation_euler = (Vector(cpos) - Vector(tgt)).to_track_quat("Z", "Y").to_euler()
            scene.render.filepath = os.path.join(OUT, f"archer_{tag}_{view}.jpg")
            bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(ob)
        for c in extra:
            bpy.data.objects.remove(c)


if __name__ == "__main__":
    main()
