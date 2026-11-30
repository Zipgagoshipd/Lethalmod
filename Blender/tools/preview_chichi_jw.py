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


# ------------------------------------------------------------------ Jwmonster
def jw_pose(rig, phase, moving=1.0, fast=0.0, grab=None, chomp=0.0, dead=False):
    """JwmonsterAI.Animate 의 엎드린 포복 (grab = 붙잡은 발목 위치, 모델 원점 기준 m)"""
    lr = rig.local_rot
    for k in lr:
        lr[k] = np.eye(3)
    s = rig.s
    hips_rest = np.array(rig.bones[rig.idx["Hips"]][2])
    if dead:
        lr["Hips"] = E(90, 0, 0)
        head_rot(lr, 0, 0, 0)
        lr["Neck"], lr["Head"], lr["Jaw"] = E(0, 25, 0), E(4, 30, 0), E(12, 0, 0)
        lr["UpperArm.L"], lr["UpperArm.R"] = E(-150, 0, -35), E(-60, 0, 70)
        lr["LowerArm.L"], lr["LowerArm.R"] = E(-20, 0, 0), E(-40, 0, 0)
        lr["UpperLeg.L"], lr["UpperLeg.R"] = E(-4, 0, -18), E(-4, 0, 12)
        lr["LowerLeg.L"], lr["LowerLeg.R"] = E(15, 0, 0), E(35, 0, 0)
        lr["Foot.L"], lr["Foot.R"] = E(30, 0, 0), E(30, 0, 0)
        rig.hips_offset = (PRONE_HIPS - np.array([0, 0.03, 0]) - hips_rest) * s
        rig.fk()
        return
    sn = math.sin(phase)
    roll = sn * (4 + 6 * fast) * moving
    lr["Hips"] = E(88, sn * 4 * moving, roll)
    lr["Spine"] = E(-7 - 3 * fast, -sn * 4 * moving, -roll * 0.5)
    lr["Chest"] = E(-9 - 4 * fast, -sn * 5 * moving, -roll * 0.3)
    rig.hips_offset = (PRONE_HIPS + np.array([0, abs(math.cos(phase)) * 0.015 * moving, 0]) - hips_rest) * s
    kick_l = 0.5 + 0.5 * math.sin(phase + math.pi) * moving
    kick_r = 0.5 + 0.5 * math.sin(phase) * moving
    lr["UpperLeg.L"] = E(-6, 0, -(10 + 26 * kick_l))
    lr["UpperLeg.R"] = E(-6, 0, 10 + 26 * kick_r)
    lr["LowerLeg.L"] = E(25 + 55 * kick_l, 0, 0)
    lr["LowerLeg.R"] = E(25 + 55 * kick_r, 0, 0)
    lr["Foot.L"], lr["Foot.R"] = E(20, 0, 0), E(20, 0, 0)
    hx = -62.0
    lr["Jaw"] = E(2, 0, 0)
    if grab is not None:
        hx = hx + (10 - hx) * chomp
        lr["Jaw"] = E(8 + 22 * chomp, 0, 0)
        lr["Spine"], lr["Chest"] = E(-12, 0, 0), E(-12 + 6 * chomp, 0, 0)
    head_rot(lr, hx, 0, -roll * 0.6, neck=(0.55, 0.45, 0.4), head=(0.45, 0.55, 0.6))
    rig.fk()
    floor = 0.035 * s

    def plant(shoulder, side, ph):
        u = (ph / (2 * math.pi)) % 1.0
        reach_f, reach_b = (0.3 + 0.1 * fast) * s, 0.02 * s
        lift = 0.0
        if moving < 0.05:
            z = 0.2 * s
        elif u < 0.6:
            z = reach_f + (reach_b - reach_f) * (u / 0.6)
        else:
            w = (u - 0.6) / 0.4
            z = reach_b + (reach_f - reach_b) * w
            lift = math.sin(w * math.pi) * 0.07 * s
        b = rig.pos(shoulder)
        p = np.array([b[0], 0, b[2]]) + FWD * z + RIGHT * (side * 0.1 * s)
        p[1] = floor + lift
        return p

    tl = plant("UpperArm.L", -1, phase)
    tr = plant("UpperArm.R", 1, phase + math.pi)
    if grab is not None:
        g = np.array(grab, float)
        to_me = -g.copy()
        to_me[1] = 0
        to_me = to_me / max(1e-6, np.linalg.norm(to_me))
        tr = g + UP * (0.1 * s) + to_me * (0.08 * s)
        tl = FWD * (0.25 * s) - RIGHT * (0.18 * s)
        tl[1] = floor
    for side, up_, lo, hand, t in ((-1, "UpperArm.L", "LowerArm.L", "Hand.L", tl), (1, "UpperArm.R", "LowerArm.R", "Hand.R", tr)):
        pole = rig.pos(up_) + RIGHT * (0.4 * side * s) + UP * (0.3 * s) - FWD * (0.1 * s)
        solve_ik(rig, up_, lo, hand, t, pole)
        lr[hand] = E(-20, 0, 0)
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
    for name, kw in (("crawl_a", dict(phase=0.0)), ("crawl_b", dict(phase=math.pi * 0.5)),
                     ("crawl_fast", dict(phase=math.pi, fast=1.0)), ("idle", dict(phase=0.0, moving=0.0)),
                     ("grab", dict(phase=0.0, moving=0.0, grab=(0.25, 0.0, 1.25), chomp=1.0)),
                     ("dead", dict(phase=0.0, dead=True))):
        rig = Rig(bones, scale)
        jw_pose(rig, **kw)
        render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, f"jw_pose_{name}.jpg"),
               (2.9, -0.6, 1.4), (0, 0.15, 0.3), 38)
    rig = Rig(bones, scale)
    jw_pose(rig, 0.0)
    render(scene, cam, bones, rec, subs, mats, rig, os.path.join(OUT, "jw_pose_front.jpg"), (0.4, -2.9, 0.7), (0, -0.4, 0.35), 45)


if __name__ == "__main__":
    main()
