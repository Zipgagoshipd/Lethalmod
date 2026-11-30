"""
Chichimonster / Jwmonster 자세 미리 보기 (개발용).

  blender -b -P Blender/tools/preview_chichi_jw.py

ChichimonsterAI.Animation.cs (손바닥을 뒷머리에 올린 게다리춤: 무릎 벌림/오므림, 옆 종종걸음, 승리의 춤)와
JwmonsterAI.Animation.cs (엎드린 포복의 여러 순간, 발목 잡기, 죽음)의 자세를 각 모델에 그대로 적용해
Blender/output/chichi_pose_*.jpg, jw_pose_*.jpg 로 렌더링한다. (각도는 C# 코드에서 복사한 값이므로, 코드를 바꾸면 여기도)
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from preview_poses import read_model, unity_euler, to_blender, make_mesh, tex_material  # noqa: E402
from preview_archer import Rig, solve_ik, PLAYER_EYE  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = os.path.dirname(ROOT)
OUT = os.path.join(ROOT, "output")
ASSETS = os.path.join(REPO, "Plugin", "Jeongmonster", "Assets")
E = unity_euler
FWD, UP, RIGHT = np.array([0, 0, 1.0]), np.array([0, 1.0, 0]), np.array([1.0, 0, 0])
PRONE_HIPS = np.array([0.0, 0.13, -0.3])        # JwmonsterAI.ProneHips


def head_rot(lr, x, y=0.0, z=0.0, neck=(0.35, 0.4, 0.3), head=(0.65, 0.6, 0.7)):
    lr["Neck"] = E(x * neck[0], y * neck[1], z * neck[2])
    lr["Head"] = E(x * head[0], y * head[1], z * head[2])


# ------------------------------------------------------------------ Chichimonster
def chichi_pose(rig, bounce, flap, sway, party=False, step=0.0, lead=1.0, moving=0.0):
    """ChichimonsterAI.Animate 의 다리/몸/팔 (박자 값을 직접 받음)"""
    lr = rig.local_rot
    for k in lr:
        lr[k] = np.eye(3)
    s = rig.s
    squat = 1.25 if party else 1.0
    rig.hips_offset = np.array([0, -(0.06 + 0.035 * bounce) * squat * s, 0])
    thigh_x = -(30 + 10 * bounce) * squat
    knee_x = (52 + 16 * bounce) * squat
    foot_x = -(20 + 6 * bounce) * squat
    open_ = 0.5 + 0.5 * flap
    twist = 6 + 22 * open_
    spread = 15
    lift_r, lift_l = max(0.0, step) * moving, max(0.0, -step) * moving
    out_r = lift_r * 10 if lead > 0 else -lift_r * 4
    out_l = lift_l * 10 if lead < 0 else -lift_l * 4
    lr["UpperLeg.L"] = E(thigh_x - 14 * lift_l, -twist, -spread - out_l)
    lr["UpperLeg.R"] = E(thigh_x - 14 * lift_r, twist, spread + out_r)
    lr["LowerLeg.L"] = E(knee_x + 22 * lift_l, 0, 0)
    lr["LowerLeg.R"] = E(knee_x + 22 * lift_r, 0, 0)
    lr["Foot.L"] = E(foot_x - 6 * lift_l, 0, 6)
    lr["Foot.R"] = E(foot_x - 6 * lift_r, 0, -6)
    lr["Hips"] = E(6 * squat, 12 if party else 0, sway)
    lr["Spine"] = E(-6 + 3 * bounce, 0, -sway * 0.6)
    lr["Chest"] = E(-4, 0, -sway * 0.3)
    lr["Jaw"] = E(6 + 5 * bounce if party else 1.5, 0, 0)
    hx = 6 * bounce - 2 + (8 * bounce if party else 0)
    head_rot(lr, hx, 0, sway * 0.8)
    rig.fk()
    # 손바닥을 뒷머리에 (ChichimonsterAI.HandOnHead)
    for side, up_, lo, hand in ((-1, "UpperArm.L", "LowerArm.L", "Hand.L"), (1, "UpperArm.R", "LowerArm.R", "Hand.R")):
        t = rig.pos("Head") + rig.rot("Head") @ (np.array([0.06 * side, 0.08, -0.095]) * s)
        pole = rig.pos(up_) + RIGHT * (0.5 * side * s) + UP * (0.15 * s) + FWD * (0.1 * s)
        solve_ik(rig, up_, lo, hand, t, pole)
        lr[hand] = E(0, 0, 20 * side)
    rig.fk()


# ------------------------------------------------------------------ Jwmonster (거미처럼 기어 옴)
SPIDER_HIPS = np.array([0.0, 0.16, -0.22])      # JwmonsterAI.SpiderHips
DEAD_HIPS = np.array([0.0, 0.13, 0.1])
STRIDE, STANCE = 0.5, 0.55
HAND_SIDE, HAND_FWD, FOOT_SIDE, FOOT_FWD = 0.24, 0.16, 0.34, -0.06
HAND_LIFT, FOOT_LIFT = 0.12, 0.1


def solve_ik_bend(rig, upper, lower, end, target, pole, rest_bend):
    """RigIK.Solve (restBend: 팔 = 뒤(0,0,-1), 다리 = 앞(0,0,1))"""
    from preview_archer import frame, norm
    s0 = rig.pos(upper)
    la = np.linalg.norm(rig.pos(lower) - s0)
    lb = np.linalg.norm(rig.pos(end) - rig.pos(lower))
    to_t = target - s0
    d = np.clip(np.linalg.norm(to_t), abs(la - lb) + 1e-3, (la + lb) * 0.999)
    dirv = norm(to_t)
    bend = norm((pole - s0) - np.dot(pole - s0, dirv) * dirv)
    cos_a = np.clip((la * la + d * d - lb * lb) / (2 * la * d), -1, 1)
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    elbow = s0 + la * (dirv * cos_a + bend * sin_a)
    hand = s0 + dirv * d
    rb = np.array(rest_bend, float)
    a0, b0 = rig.child_local_dir(lower), rig.child_local_dir(end)
    upper_w = frame(elbow - s0, bend) @ frame(a0, rb).T
    lower_w = frame(hand - elbow, bend) @ frame(b0, rb).T
    rig.local_rot[upper] = rig.parent_rot(upper).T @ upper_w
    rig.local_rot[lower] = upper_w.T @ lower_w


def jw_pose(rig, phase, moving=1.0, fast=0.0, grab=None, chomp=0.0, dead=False, twitch=None, twitch_limb=-1):
    """JwmonsterAI.Animate (거미 자세). grab = 붙잡은 플레이어 발 위치 (모델 원점 기준 m)"""
    lr = rig.local_rot
    for k in lr:
        lr[k] = np.eye(3)
    s = rig.s
    hips_rest = np.array(rig.bones[rig.idx["Hips"]][2])
    if dead:
        jerk = 0.0
        lr["Hips"], lr["Spine"], lr["Chest"] = E(-84, 0, 0), E(12, 0, 0), E(12, 0, 0)
        lr["Neck"], lr["Head"], lr["Jaw"] = E(20, 0, 10), E(14, 25, 10), E(16, 0, 0)
        lr["UpperArm.L"], lr["UpperArm.R"] = E(-140 + jerk, 0, -30), E(-140 - jerk, 0, 30)
        lr["LowerArm.L"], lr["LowerArm.R"] = E(-105, 0, 0), E(-105, 0, 0)
        lr["Hand.L"], lr["Hand.R"] = E(-40, 0, 0), E(-40, 0, 0)
        lr["UpperLeg.L"], lr["UpperLeg.R"] = E(-95, 0, -25), E(-95, 0, 25)
        lr["LowerLeg.L"], lr["LowerLeg.R"] = E(120, 0, 0), E(120, 0, 0)
        lr["Foot.L"], lr["Foot.R"] = E(40, 0, 0), E(40, 0, 0)
        rig.hips_offset = (DEAD_HIPS - hips_rest) * s
        rig.fk()
        return
    grabbing = grab is not None
    if grabbing:
        moving = 0.0
    sn = math.sin(phase)
    roll = sn * (5 + 5 * fast) * moving
    lr["Hips"] = E(88, sn * 5 * moving, roll)
    lr["Spine"] = E(-2, -sn * 4 * moving, -roll * 0.5)
    lr["Chest"] = E(-2, -sn * 5 * moving, -roll * 0.3)
    hips = SPIDER_HIPS + np.array([0, abs(math.cos(phase)) * 0.02 * moving, 0])
    head = np.array([-75.0, 0.0, -roll * 0.4])
    tw = twitch if twitch is not None else np.zeros(3)
    head = head + tw
    lr["Jaw"] = E(4 + (14 if twitch is not None else 0), 0, 0)
    if grabbing:
        lr["Spine"], lr["Chest"] = E(-16, 0, 0), E(-12 + 6 * chomp, 0, 0)
        hips = hips + np.array([0, 0.03, 0])
        head[0] = head[0] + (-25 - head[0]) * chomp
        lr["Jaw"] = E(10 + 22 * chomp, 0, 0)
    head_rot(lr, *head, neck=(0.55, 0.45, 0.4), head=(0.45, 0.55, 0.6))
    rig.hips_offset = (hips - hips_rest) * s
    rig.fk()
    travel = STRIDE * STANCE * s
    lift_k = 0.7 + 0.6 * fast

    def plant(joint, side, side_off, z0, lift, height, ph, limb):
        u = (ph / (2 * math.pi)) % 1.0
        ll = 0.0
        if moving < 0.05:
            z = z0 * s - travel * 0.5
        elif u < STANCE:
            z = z0 * s - travel * (u / STANCE)
        else:
            w = (u - STANCE) / (1 - STANCE)
            sm = w * w * (3 - 2 * w)
            z = z0 * s - travel + travel * sm
            ll = math.sin(w * math.pi) * lift * s * lift_k
        if limb == twitch_limb:
            ll += 0.15 * s
        b = rig.pos(joint)
        p = np.array([b[0], 0, b[2]]) + FWD * z + RIGHT * (side * side_off * s)
        p[1] = height * s + ll
        return p

    pa, pb = phase, phase + math.pi
    hl = plant("UpperArm.L", -1, HAND_SIDE, HAND_FWD, HAND_LIFT, 0.035, pa, 0)
    hr = plant("UpperArm.R", 1, HAND_SIDE, HAND_FWD, HAND_LIFT, 0.035, pb, 1)
    fl = plant("UpperLeg.L", -1, FOOT_SIDE, FOOT_FWD, FOOT_LIFT, 0.07, pb, 2)
    fr = plant("UpperLeg.R", 1, FOOT_SIDE, FOOT_FWD, FOOT_LIFT, 0.07, pa, 3)
    if grabbing:
        g = np.array(grab, float)
        to_me = -g.copy()
        to_me[1] = 0
        to_me = to_me / max(1e-6, np.linalg.norm(to_me))
        side_v = np.cross(UP, to_me)
        hr = g + UP * (0.1 * s) + to_me * (0.07 * s) + side_v * (0.04 * s)
        hl = g + UP * (0.32 * s) + to_me * (0.09 * s) - side_v * (0.05 * s)
    arm = [(-1, "UpperArm.L", "LowerArm.L", "Hand.L", hl), (1, "UpperArm.R", "LowerArm.R", "Hand.R", hr)]
    leg = [(-1, "UpperLeg.L", "LowerLeg.L", "Foot.L", fl), (1, "UpperLeg.R", "LowerLeg.R", "Foot.R", fr)]
    for side, up_, lo, end, t in arm:
        pole = rig.pos(up_) + RIGHT * (0.35 * side * s) + UP * (0.65 * s) - FWD * (0.05 * s)
        solve_ik_bend(rig, up_, lo, end, t, pole, (0, 0, -1))
        lr[end] = E(-65, 0, side * 15)
    for side, up_, lo, end, t in leg:
        pole = rig.pos(up_) + RIGHT * (0.45 * side * s) + UP * (0.55 * s) + FWD * (0.1 * s)
        solve_ik_bend(rig, up_, lo, end, t, pole, (0, 0, 1))
        lr[end] = E(50, 0, 0)
    rig.fk()


# ------------------------------------------------------------------ 렌더
def setup_scene():
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 560
    scene.render.resolution_y = 560
    scene.render.image_settings.file_format = "JPEG"
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.05, 0.06, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.5
    scene.world = world
    for nm, loc, e in (("K", (2.5, -4, 4), 900), ("F", (-3, -2, 2.5), 400), ("B", (0, 4, 3), 400)):
        li = bpy.data.lights.new(nm, "AREA")
        li.energy = e
        li.size = 3
        lo = bpy.data.objects.new(nm, li)
        lo.location = loc
        lo.rotation_euler = (Vector(loc) - Vector((0, 0, 1.0))).to_track_quat("Z", "Y").to_euler()
        scene.collection.objects.link(lo)
    # 바닥 (기어 다니는 자세 확인용)
    me = bpy.data.meshes.new("Floor")
    me.from_pydata([(-4, -4, 0), (4, -4, 0), (4, 4, 0), (-4, 4, 0)], [], [(0, 1, 2, 3)])
    fl = bpy.data.objects.new("Floor", me)
    m = bpy.data.materials.new("FloorMat")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.18, 0.18, 0.2, 1)
    me.materials.append(m)
    scene.collection.objects.link(fl)
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam


def load(model, files):
    bones, rec, subs = read_model(os.path.join(ASSETS, model))
    names = [b[0] for b in bones]
    head_y = bones[names.index("Head")][2][1]
    scale = PLAYER_EYE / (head_y + 0.033)
    mats = []
    for n, _ in subs:
        if n in files:
            mats.append(tex_material(n, os.path.join(ASSETS, files[n])))
        else:
            m = bpy.data.materials.new(n)
            m.use_nodes = True
            col = (0.62, 0.45, 0.2, 1) if n == "GlassesGold" else (0.02, 0.02, 0.02, 1)
            m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = col
            mats.append(m)
    return bones, rec, subs, scale, mats


def render(scene, cam, bones, rec, subs, mats, rig, path, cpos, tgt, lens=50, extra=None):
    mats_skin = []
    for bname, parent, pos in bones:
        bind = np.eye(4)
        bind[:3, 3] = -pos * rig.s
        mats_skin.append(rig.world[bname] @ bind)
    mats_skin = np.array(mats_skin)
    p = np.hstack([rec["p"] * rig.s, np.ones((len(rec), 1))])
    verts = np.zeros((len(rec), 3))
    for j in range(4):
        m = mats_skin[rec["bi"][:, j]]
        verts += rec["bw"][:, j:j + 1] * np.einsum("nij,nj->ni", m, p)[:, :3]
    ob = make_mesh("M", to_blender(verts), subs, mats)
    uvl = ob.data.uv_layers.new(name="UVMap")
    loop_v = np.empty(len(ob.data.loops), np.int32)
    ob.data.loops.foreach_get("vertex_index", loop_v)
    uvl.data.foreach_set("uv", rec["uv"][loop_v].astype(np.float32).ravel())
    cam.data.lens = lens
    cam.location = Vector(cpos)
    cam.rotation_euler = (Vector(cpos) - Vector(tgt)).to_track_quat("Z", "Y").to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(ob)
    if extra is not None:
        bpy.data.objects.remove(extra)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene, cam = setup_scene()

    bones, rec, subs, scale, mats = load("chichimonster_model.bin", {"Skin": "chichi_skin.jpg", "Clothes": "chichi_clothes.jpg",
                                                                      "Shoes": "shoes.jpg"})
    shots = {
        "open": dict(bounce=1.0, flap=1.0, sway=0.0),
        "closed": dict(bounce=0.0, flap=-1.0, sway=4.0),
        "step": dict(bounce=0.4, flap=0.3, sway=-2.0, step=1.0, lead=1.0, moving=1.0),
        "victory": dict(bounce=1.0, flap=1.0, sway=7.0, party=True),
    }
    for name, kw in shots.items():
        rig = Rig(bones, scale)
        chichi_pose(rig, **kw)
        render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, f"chichi_pose_{name}.jpg"),
               (2.2, -3.4, 1.6), (0, 0, 1.05), 45)
    rig = Rig(bones, scale)
    chichi_pose(rig, 1.0, 1.0, 0.0)
    render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, "chichi_pose_back.jpg"),
           (-1.6, 2.6, 2.1), (0, 0, 1.5), 50)
    for m in mats:
        bpy.data.materials.remove(m)

    bones, rec, subs, scale, mats = load("jwmonster_model.bin", {"Skin": "jw_skin.jpg", "Clothes": "jw_clothes.jpg",
                                                                  "Shoes": "shoes.jpg"})
    shots = (("stand", dict(phase=0.0, moving=0.0)), ("crawl_a", dict(phase=0.0)), ("crawl_b", dict(phase=math.pi * 0.5)),
             ("crawl_fast", dict(phase=math.pi * 0.6, fast=1.0)),
             ("twitch", dict(phase=0.0, moving=0.0, twitch=np.array([-8.0, 20.0, 50.0]), twitch_limb=1)),
             ("grab", dict(phase=0.0, grab=(0.25, 0.0, 1.25), chomp=1.0)), ("dead", dict(phase=0.0, dead=True)))
    for name, kw in shots:
        rig = Rig(bones, scale)
        jw_pose(rig, **kw)
        render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, f"jw_pose_{name}.jpg"),
               (2.9, -0.9, 1.5), (0, 0.1, 0.35), 36)
    rig = Rig(bones, scale)
    jw_pose(rig, math.pi * 0.25)
    render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, "jw_pose_front.jpg"), (0.5, -3.2, 0.9), (0, -0.3, 0.4), 40)
    rig = Rig(bones, scale)
    jw_pose(rig, math.pi * 0.25)
    render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, "jw_pose_top.jpg"), (0.01, 0.2, 4.2), (0, 0.2, 0.0), 40)


if __name__ == "__main__":
    main()
