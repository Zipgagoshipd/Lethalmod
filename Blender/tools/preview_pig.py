"""
Pigmonster 자세 미리 보기 (개발용).

  blender -b -P Blender/tools/preview_pig.py

PigmonsterAI.Animation.cs 의 주요 자세(뒤뚱 걸음, 돌진 예고, 돌진, 헐떡임(무릎 짚기 IK), 폐품 줍기(손 IK),
입에 넣기(손 IK))를 pigmonster_model.bin 에 그대로 적용해 Blender/output/pig_pose_*.jpg 로 렌더링한다.
(각도는 C# 코드에서 복사한 값이므로, 코드를 바꾸면 여기도 맞춰줄 것)
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from preview_poses import read_model, unity_euler, to_blender, make_mesh, tex_material  # noqa: E402
from preview_archer import Rig, solve_ik, norm, PLAYER_EYE  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = os.path.dirname(ROOT)
OUT = os.path.join(ROOT, "output")
ASSETS = os.path.join(REPO, "Plugin", "Jeongmonster", "Assets")
E = unity_euler


def base_walk(lr, rig, phase, walk, rushing=False):
    """Animate() 의 걷기 부분"""
    sn, cs = math.sin(phase), math.cos(phase)
    leg, knee = (42 if rushing else 20) * walk, (62 if rushing else 28) * walk
    lr["UpperLeg.L"] = E(-sn * leg, 0, -3)
    lr["UpperLeg.R"] = E(sn * leg, 0, 3)
    lr["LowerLeg.L"] = E(knee * max(0, math.sin(phase + 1.25)), 0, 0)
    lr["LowerLeg.R"] = E(knee * max(0, math.sin(phase + math.pi + 1.25)), 0, 0)
    lr["Foot.L"] = E(sn * 8 * walk, 0, 0)
    lr["Foot.R"] = E(-sn * 8 * walk, 0, 0)
    sway = sn * (4 if rushing else 8) * walk
    lr["Hips"] = E(0, sn * 4 * walk, sway)
    rig.hips_offset = np.array([0, -abs(cs) * (0.05 if rushing else 0.03) * walk * rig.s, 0])
    lean = 22 if rushing else 2 + 2 * walk
    lr["Spine"] = E(lean * 0.5, -sn * 3 * walk, -sway * 0.6)
    lr["Chest"] = E(lean * 0.5, -sn * 4 * walk, -sway * 0.3)
    arm = (40 if rushing else 18) * walk
    back = 28 if rushing else 0
    lr["UpperArm.L"] = E(sn * arm + back, 0, -6 - 4 * walk)
    lr["UpperArm.R"] = E(-sn * arm + back, 0, 6 + 4 * walk)
    lr["LowerArm.L"] = E(-(50 if rushing else 16) - 8 * walk, 0, 0)
    lr["LowerArm.R"] = E(-(50 if rushing else 16) - 8 * walk, 0, 0)
    return sway


def head(lr, x, y=0.0, z=0.0, jaw=3.0):
    lr["Neck"] = E(x * 0.35, y * 0.4, z * 0.3)
    lr["Head"] = E(x * 0.65, y * 0.6, z * 0.7)
    lr["Jaw"] = E(jaw, 0, 0)


def pose(rig, name):
    lr = rig.local_rot
    for k in lr:
        lr[k] = np.eye(3)
    rig.hips_offset = np.zeros(3)
    s = rig.s
    fwd, up, right = np.array([0, 0, 1.0]), np.array([0, 1.0, 0]), np.array([1.0, 0, 0])
    if name == "walk":
        sway = base_walk(lr, rig, math.pi / 2, 1.0)
        head(lr, 3, 0, sway * 0.4)
    elif name == "windup":
        base_walk(lr, rig, 0, 0)
        paw = 1.0
        lr["Spine"], lr["Chest"] = E(-14, 0, 0), E(-10, 0, 0)
        lr["UpperArm.L"], lr["UpperArm.R"] = E(-25, 0, -55), E(-25, 0, 55)
        lr["LowerArm.L"], lr["LowerArm.R"] = E(-35, 0, 0), E(-35, 0, 0)
        lr["UpperLeg.L"], lr["LowerLeg.L"], lr["Foot.L"] = E(-5, 0, -6), E(14, 0, 0), E(-8, 0, 0)
        lr["UpperLeg.R"], lr["LowerLeg.R"] = E(15 + paw * 18, 0, 6), E(20 + paw * 25, 0, 0)
        rig.hips_offset = np.array([0, -0.04 * s, 0])
        head(lr, 15, 0, 0, 16)
    elif name == "rush":
        base_walk(lr, rig, math.pi / 2, 1.0, rushing=True)
        head(lr, -8, 0, 0, 18)
    elif name in ("recover", "pickup", "mouth"):
        base_walk(lr, rig, 0, 0)
        if name == "recover":
            lr["Spine"], lr["Chest"] = E(32, 0, 0), E(14, 0, 0)
            lr["UpperLeg.L"], lr["UpperLeg.R"] = E(-24, 0, -8), E(-24, 0, 8)
            lr["LowerLeg.L"], lr["LowerLeg.R"] = E(38, 0, 0), E(38, 0, 0)
            lr["Foot.L"], lr["Foot.R"] = E(-14, 0, 0), E(-14, 0, 0)
            rig.hips_offset = np.array([0, -0.06 * s, 0])
            head(lr, -30, 0, 0, 16)
        elif name == "pickup":
            lr["Spine"], lr["Chest"] = E(42, 0, 0), E(22, 0, 0)
            lr["UpperLeg.L"], lr["UpperLeg.R"] = E(-30, 0, -6), E(-30, 0, 6)
            lr["LowerLeg.L"], lr["LowerLeg.R"] = E(48, 0, 0), E(48, 0, 0)
            lr["Foot.L"], lr["Foot.R"] = E(-18, 0, 0), E(-18, 0, 0)
            rig.hips_offset = np.array([0, -0.09 * s, 0])
            head(lr, 28)
        else:
            lr["Spine"], lr["Chest"] = E(4, 0, 0), E(2, 0, 0)
            head(lr, 6, 0, 6, 20)
        rig.fk()
        back, down = -fwd * 0.35 * s, -up * 0.2 * s
        pole_l = rig.pos("UpperArm.L") - right * 0.45 * s + back + down
        pole_r = rig.pos("UpperArm.R") + right * 0.45 * s + back + down
        if name == "recover":
            tl = rig.pos("LowerLeg.L") + fwd * 0.07 * s + up * 0.04 * s
            tr = rig.pos("LowerLeg.R") + fwd * 0.07 * s + up * 0.04 * s
            solve_ik(rig, "UpperArm.L", "LowerArm.L", "Hand.L", tl, pole_l)
            solve_ik(rig, "UpperArm.R", "LowerArm.R", "Hand.R", tr, pole_r)
        elif name == "pickup":
            item = fwd * 0.45 * s + up * 0.06 * s          # 발 앞 바닥 (모델 원점 = 발 사이 바닥)
            solve_ik(rig, "UpperArm.R", "LowerArm.R", "Hand.R", item, pole_r)
        else:
            mouth = rig.pos("Head") + rig.rot("Head") @ np.array([0, -0.045, 0.11]) * s
            tr = mouth + fwd * 0.06 * s - up * 0.05 * s
            tl = rig.pos("Spine") + fwd * 0.26 * s + up * 0.05 * s - right * 0.06 * s
            solve_ik(rig, "UpperArm.R", "LowerArm.R", "Hand.R", tr, pole_r)
            solve_ik(rig, "UpperArm.L", "LowerArm.L", "Hand.L", tl, pole_l)
    rig.fk()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bones, rec, subs = read_model(os.path.join(ASSETS, "pigmonster_model.bin"))
    names = [b[0] for b in bones]
    head_y = bones[names.index("Head")][2][1]
    scale = PLAYER_EYE / (head_y + 0.033)
    files = {"Skin": "pig_skin.jpg", "Clothes": "pig_clothes.jpg", "Shoes": "shoes.jpg"}
    mats = []
    for n, _ in subs:
        if n in files:
            mats.append(tex_material(n, os.path.join(ASSETS, files[n])))
        else:
            m = bpy.data.materials.new(n)
            m.use_nodes = True
            m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1)
            mats.append(m)
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 520
    scene.render.resolution_y = 640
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
    cam.data.lens = 50
    cpos, tgt = Vector((2.6, -3.6, 1.7)), Vector((0, 0, 1.15))
    cam.location = cpos
    cam.rotation_euler = (cpos - tgt).to_track_quat("Z", "Y").to_euler()
    for name in ("walk", "windup", "rush", "recover", "pickup", "mouth"):
        rig = Rig(bones, scale)
        pose(rig, name)
        mats_skin = []
        for bname, parent, pos in bones:
            bind = np.eye(4)
            bind[:3, 3] = -pos * scale          # 뼈대와 살을 같은 배율로 (게임에서 ModelRoot 크기를 키우는 것과 같음)
            mats_skin.append(rig.world[bname] @ bind)
        mats_skin = np.array(mats_skin)
        p = np.hstack([rec["p"] * scale, np.ones((len(rec), 1))])
        verts = np.zeros((len(rec), 3))
        for j in range(4):
            m = mats_skin[rec["bi"][:, j]]
            verts += rec["bw"][:, j:j + 1] * np.einsum("nij,nj->ni", m, p)[:, :3]
        ob = make_mesh("Pig_" + name, to_blender(verts), subs, mats)
        uvl = ob.data.uv_layers.new(name="UVMap")
        loop_v = np.empty(len(ob.data.loops), np.int32)
        ob.data.loops.foreach_get("vertex_index", loop_v)
        uvl.data.foreach_set("uv", rec["uv"][loop_v].astype(np.float32).ravel())
        scene.render.filepath = os.path.join(OUT, f"pig_pose_{name}.jpg")
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(ob)


if __name__ == "__main__":
    main()
