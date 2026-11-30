"""
괴물 모델 빌드 (Blender 4.2+ / MPFB2 확장 필요, 헤드리스 실행)

  blender -b -P Blender/tools/build_monster.py -- --character jeong [--render]
  blender -b -P Blender/tools/build_monster.py -- --character yang  [--render]

  얼굴 투영만 빠르게 확인 (몇 초, 굽기/내보내기 없음):
  blender -b -P Blender/tools/build_monster.py -- --character yang --face-preview <폴더> [--shape-only]

캐릭터별 설정은 아래 CHARACTERS (체형, 표정, 생김새 변형(코 등), 얼굴 사진, 티셔츠 색/인쇄 사진, 출력 파일 이름).

준비물
  - MPFB2 확장 설치 + MakeHuman CC0 system assets (README 참고)
  - python3 Blender/tools/make_face_texture.py 를 먼저 실행 (캐릭터별 얼굴 투영 이미지/특징점)

하는 일
  1. MakeHuman 으로 사실적인 남성 인체 생성 (리그 + 검은 티셔츠/청바지/운동화)
  2. 팔을 내리고 턱을 벌린 자세를 기본 자세로 굳힘 (사진 속 웃는 입 모양에 맞춤).
     캐릭터에 "expression" 이 있으면 MakeHuman 표정(입꼬리 올림, 눈 가늘게 등)도 함께 굳힘
  3. 눈 구멍을 메우고, 정수리 쪽을 부풀려 머리숱 볼륨을 만듦
  4. 사진의 눈/코/입/턱 특징점을 3D 머리의 같은 위치에 맞춰(Thin Plate Spline) 얼굴을 투영,
     피부 텍스처에 구워 넣음 (Cycles bake)
  5. 모드가 읽는 스키닝 메쉬(jeongmonster_model.bin) + 텍스처(jpg)를 Plugin/Jeongmonster/Assets 로 내보냄
  6. 편집용 Jeongmonster.blend / Jeongmonster.fbx / Jeongmonster.glb, 미리보기 렌더(--render)

좌표: Blender Z-up, 캐릭터는 -Y 를 바라봄. 내보낼 때 Unity 좌표(Y-up, +Z 정면, 왼손)로 변환한다.
"""
import json
import math
import os
import struct
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService
from bl_ext.user_default.mpfb.services.locationservice import LocationService

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # .../Blender
REPO = os.path.dirname(ROOT)
OUT = os.path.join(ROOT, "output")
ASSETS = os.path.join(REPO, "Plugin", "Jeongmonster", "Assets")

FACE = None   # main() 에서 캐릭터의 face_info_<이름>.json 을 읽어 채움
C = None      # 현재 캐릭터 설정

# ------------------------------------------------------------------ 설정
TARGET_HEIGHT = 1.35          # 최종 키 (m). 플레이어보다 확실히 작게
HAIR_VOLUME = 0.028           # 정수리 부풀림 최대 두께 (m, 원래 키 기준)
SKIN_TEX_SIZE = 2048
CLOTHES = ["clothes/male_casualsuit06/male_casualsuit06.mhclo", "clothes/shoes05/shoes05.mhclo"]

CHARACTERS = {
    "jeong": {
        "title": "Jeongmonster",
        "face": "jeong",                     # 사용자가 다시 보내준 정면 사진 (입 다문 무표정): face_info_jeong.json
        "jaw_open": 0.0,
        "fit_to_photo": True,                # 머리 모양(눈 사이, 코/입 높이, 윤곽)을 사진 비율에 맞춤
        "macro": {"gender": 1.0, "age": 0.42, "muscle": 0.3, "weight": 0.32, "proportions": 0.55, "height": 0.45,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "hair_volume": 0.03, "hair_edge": 0.6,
        "front_falloff": (0.15, 0.5),        # 볼 옆면까지 사진이 늘어져 번지지 않게
        "shirt": "black",
        "print": "shirt_jeong.jpg",          # 티셔츠 앞/뒤 인쇄 (Jeongmonster.jpg)
        "model": "jeongmonster_model.bin",
        "tex": {"skin": "skin.jpg", "clothes": "clothes.jpg", "shoes": "shoes.jpg"},
        "preview": "preview_",
    },
    "yang": {
        "title": "Yangmonster",
        "face": "yang",                      # 사용자가 다시 보내준 정면 사진 (바가지 머리, 입 다문 무표정)
        # 콧대를 높임 (사용자 요청: 너무 낮음) - 미간부터 콧대를 세우고, 코를 앞으로 더 내밀고, 콧등을 살짝 올림
        "targets": {"nose/nose-greek-incr": 0.8, "nose/nose-scale-depth-incr": 1.0, "nose/nose-hump-incr": 0.3},
        "jaw_open": 0.0,
        "fit_to_photo": True,
        # 살짝 마른 체형
        "macro": {"gender": 1.0, "age": 0.45, "muscle": 0.22, "weight": 0.1, "proportions": 0.6, "height": 0.5,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "hair_volume": 0.034, "hair_edge": 0.65,   # 숱 많은 바가지 머리
        "front_falloff": (0.15, 0.5),
        "shirt": "white",
        "print": "shirt_yang.jpg",           # Yangmonster.jpg
        "model": "yangmonster_model.bin",
        "tex": {"skin": "yang_skin.jpg", "clothes": "yang_clothes.jpg", "shoes": None},  # 신발은 공용 shoes.jpg
        "preview": "preview_yang_",
    },
    "pig": {
        "title": "Pigmonster",
        "face": "pig",                       # 정면 사진 (안경은 사진에서 지우고 3D 로 씌움: face_info_pig.json 의 "glasses")
        # 이를 드러내고 눈웃음 짓는 얼굴
        "expression": {"mouth-corner-puller": 0.7, "eye-left-slit": 0.75, "eye-right-slit": 0.75},
        # 고도비만: 큰 배, 두꺼운 몸통/엉덩이, 굵은 팔다리와 목, 볼살, 둥근 머리
        "targets": {"stomach/stomach-pregnant-incr": 1.0, "torso/torso-scale-horiz-incr": 0.35,
                    "torso/torso-scale-depth-incr": 0.5, "hip/hip-scale-horiz-incr": 0.5, "hip/hip-scale-depth-incr": 0.4,
                    "buttocks/buttocks-volume-incr": 0.6, "neck/measure-neck-circ-incr": 0.9,
                    "arms/l-upperarm-fat-incr": 1.0, "arms/r-upperarm-fat-incr": 1.0,
                    "arms/l-lowerarm-fat-incr": 0.8, "arms/r-lowerarm-fat-incr": 0.8,
                    "legs/l-upperleg-fat-incr": 1.0, "legs/r-upperleg-fat-incr": 1.0,
                    "legs/l-lowerleg-fat-incr": 0.7, "legs/r-lowerleg-fat-incr": 0.7,
                    "head/head-fat-incr": 0.2, "head/head-round": 0.5,
                    # 사진처럼 옆으로 튀어나온 큰 귀
                    "ears/l-ear-flap-incr": 1.0, "ears/r-ear-flap-incr": 1.0,
                    "ears/l-ear-scale-incr": 0.35, "ears/r-ear-scale-incr": 0.35},
        "jaw_open": 3.0,
        "fill_mouth": True,                  # 살짝 벌린 입 안을 메워서 사진 속 이가 입술 바로 뒤에 보이게
        "fit_to_photo": True,                # 머리 모양(눈 사이, 코/입 높이, 윤곽)을 사진 비율에 맞춤
        "mouth_depth": 0.004,                # 메운 입 안(이)을 입술 바로 뒤에: 그늘에 덜 묻힘
        "macro": {"gender": 1.0, "age": 0.4, "muscle": 0.35, "weight": 1.0, "proportions": 0.45, "height": 0.45,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "arm_spread": 0.55,                  # 배/옆구리에 팔이 파묻히지 않게 팔을 벌림
        "hair_volume": 0.04, "hair_freq": 42.0, "hair_lump": 0.42,   # 숱 많은 곱슬머리
        "hair_edge": 0.78,                   # 옆머리도 귀 위까지 진하게 (사진처럼)
        "front_falloff": (0.2, 0.55),        # 넓은 볼 옆면까지 사진이 늘어져 번지지 않게 (옆면은 피부 텍스처)
        "shirt": "black",
        "print": None,                       # 그림 없는 검은 티셔츠 (사진과 같음)
        "model": "pigmonster_model.bin",
        "tex": {"skin": "pig_skin.jpg", "clothes": "pig_clothes.jpg", "shoes": None},  # 신발은 공용 shoes.jpg
        "preview": "preview_pig_",
    },
    "chichi": {
        "title": "Chichimonster",
        "face": "chichi",                    # 정면 사진 (안경은 사진에서 지우고 3D 로 씌움)
        "views": ["chichi_right", "chichi_left"],   # 오른쪽/왼쪽 얼굴 사진 -> 머리 옆쪽 (귀, 옆머리, 관자놀이)
        # 사진처럼 턱 밑 살이 목으로 부드럽게 이어지고 목이 굵게 (MakeHuman 기본은 턱선이 각지고 목이 가늘어 '기가채드' 같음)
        "targets": {"neck/neck-double-incr": 0.8, "neck/measure-neck-circ-incr": 0.5},
        "jaw_open": 0.0,
        "fit_to_photo": True,
        # 보통 체구 (사용자 요청)
        "macro": {"gender": 1.0, "age": 0.42, "muscle": 0.45, "weight": 0.55, "proportions": 0.55, "height": 0.5,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "hair_volume": 0.038, "hair_freq": 30.0, "hair_lump": 0.4, "hair_edge": 0.72,   # 숱 많은 웨이브 머리
        "glasses_metal": True,               # 가는 동그란 금속테: 검은 테 + 금색 코다리/다리
        "front_falloff": (0.3, 0.62),        # 볼 옆면/귀 쪽은 옆모습 사진이 맡음
        "clothes": ["clothes/male_casualsuit02/male_casualsuit02.mhclo", "clothes/shoes05/shoes05.mhclo"],
        "shirt": "black",                    # 검은 후드티 (사진)
        "print": None,
        # 사진 속 후드티 왼쪽 가슴의 "C'EST LA VIE" 글자 (앞면만)
        "prints": [{"src": "shirt_chichi.png", "x": 0.085, "drop": 0.135, "width": 0.105, "back": False}],
        "model": "chichimonster_model.bin",
        "tex": {"skin": "chichi_skin.jpg", "clothes": "chichi_clothes.jpg", "shoes": None},
        "preview": "preview_chichi_",
    },
    "jw": {
        "title": "Jwmonster",
        "face": "jw",
        "views": ["jw_right", "jw_left"],
        "targets": {"neck/neck-double-incr": 0.8, "neck/measure-neck-circ-incr": 0.5},   # 턱 밑 살, 굵은 목 (chichi 와 같음)
        "jaw_open": 0.0,
        "fit_to_photo": True,
        "macro": {"gender": 1.0, "age": 0.4, "muscle": 0.4, "weight": 0.6, "proportions": 0.5, "height": 0.48,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "hair_volume": 0.042, "hair_freq": 26.0, "hair_lump": 0.45, "hair_edge": 0.75,  # 덥수룩한 머리
        "glasses_metal": True,
        "front_falloff": (0.3, 0.62),
        "clothes": ["clothes/male_casualsuit02/male_casualsuit02.mhclo", "clothes/shoes05/shoes05.mhclo"],
        "shirt": "gray",                     # 회색 집업 후드티 (사진): 지퍼 + 남색 목 둘레
        "collar": (0.06, 0.08, 0.17),
        "print": None,
        "prints": [{"zipper": True}],
        "model": "jwmonster_model.bin",
        "tex": {"skin": "jw_skin.jpg", "clothes": "jw_clothes.jpg", "shoes": None},
        "preview": "preview_jw_",
    },
}
SKIN = "skins/young_asian_male/young_asian_male.mhmat"

# MakeHuman default 리그(137본) -> 모드에서 쓰는 단순 뼈대(20본)
# (이름, 부모, 기준이 되는 MakeHuman 뼈)
BONES = [
    ("Hips", None, "root"),
    ("Spine", "Hips", "spine05"),
    ("Chest", "Spine", "spine03"),
    ("Neck", "Chest", "neck01"),
    ("Head", "Neck", "head"),
    ("Jaw", "Head", "jaw"),
    ("Clavicle.L", "Chest", "clavicle.L"),
    ("UpperArm.L", "Clavicle.L", "upperarm01.L"),
    ("LowerArm.L", "UpperArm.L", "lowerarm01.L"),
    ("Hand.L", "LowerArm.L", "wrist.L"),
    ("Clavicle.R", "Chest", "clavicle.R"),
    ("UpperArm.R", "Clavicle.R", "upperarm01.R"),
    ("LowerArm.R", "UpperArm.R", "lowerarm01.R"),
    ("Hand.R", "LowerArm.R", "wrist.R"),
    ("UpperLeg.L", "Hips", "upperleg01.L"),
    ("LowerLeg.L", "UpperLeg.L", "lowerleg01.L"),
    ("Foot.L", "LowerLeg.L", "foot.L"),
    ("UpperLeg.R", "Hips", "upperleg01.R"),
    ("LowerLeg.R", "UpperLeg.R", "lowerleg01.R"),
    ("Foot.R", "LowerLeg.R", "foot.R"),
]


def log(*a):
    print("[build]", *a, flush=True)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def select_only(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


# ------------------------------------------------------------------ 1. 사람 생성
def create_human():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = HumanService.create_human(mask_helpers=True, detailed_helpers=True, extra_vertex_groups=True,
                                     feet_on_ground=True, scale=0.1, macro_detail_dict=C["macro"])
    # 사진 표정에 맞춘 얼굴 변형 (MakeHuman 표정 유닛). pose_and_freeze 에서 굳혀진다.
    for unit, w in C.get("expression", {}).items():
        path = LocationService.get_mpfb_data(f"targets/expression/units/asian/{unit}.target.gz")
        TargetService.load_target(body, path, weight=w, name="ex-" + unit)
    # 얼굴 생김새 조정 (MakeHuman 모양 변형, 예: 콧대 높이기)
    for rel, w in C.get("targets", {}).items():
        path = LocationService.get_mpfb_data(f"targets/{rel}.target.gz")
        TargetService.load_target(body, path, weight=w, name="tg-" + rel.split("/")[-1])
    if os.environ.get("JM_TARGETS"):     # (개발용) 명령줄에서 시험: JM_TARGETS="nose/nose-greek-incr=0.8,..."
        for item in os.environ["JM_TARGETS"].split(","):
            rel, w = item.split("=")
            path = LocationService.get_mpfb_data(f"targets/{rel}.target.gz")
            TargetService.load_target(body, path, weight=float(w), name="tg-" + rel.split("/")[-1])
    rig = HumanService.add_builtin_rig(body, "default_no_toes", import_weights=True)
    data = LocationService.get_user_data()
    clothes = []
    for rel in C.get("clothes", CLOTHES):
        clothes.append(HumanService.add_mhclo_asset(os.path.join(data, rel), body, asset_type="Clothes",
                                                    subdiv_levels=0, material_type="MAKESKIN"))
    HumanService.set_character_skin(os.path.join(data, SKIN), body, skin_type="MAKESKIN")
    body.name, rig.name = "Body", "Rig"
    clothes[0].name, clothes[1].name = "Clothes", "Shoes"
    return body, rig, clothes, data


# ------------------------------------------------------------------ 2. 자세 굳히기
def rotate_bone(rig, name, rot):
    """뼈를 (아마추어 공간 기준) 자기 머리 위치를 축으로 rot 만큼 돌린다."""
    pb = rig.pose.bones[name]
    head = pb.head.copy()
    pb.matrix = Matrix.Translation(head) @ rot.to_matrix().to_4x4() @ Matrix.Translation(-head) @ pb.matrix
    bpy.context.view_layer.update()


def aim_bone(rig, name, child_head_name, target_dir):
    pb = rig.pose.bones[name]
    cur = (rig.pose.bones[child_head_name].head - pb.head).normalized()
    rotate_bone(rig, name, cur.rotation_difference(Vector(target_dir).normalized()))


def pose_and_freeze(body, rig, meshes):
    bpy.ops.object.mode_set(mode="OBJECT") if bpy.context.object and bpy.context.object.mode != "OBJECT" else None
    select_only(rig)
    bpy.ops.object.mode_set(mode="POSE")
    for side, s in (("L", 1), ("R", -1)):
        spread = C.get("arm_spread", 0.16)
        aim_bone(rig, f"upperarm01.{side}", f"lowerarm01.{side}", (s * spread, 0.03, -1.0))
        aim_bone(rig, f"lowerarm01.{side}", f"wrist.{side}", (s * (spread * 0.62), -0.22, -1.0))
    rotate_bone(rig, "jaw", Quaternion((1, 0, 0), math.radians(C["jaw_open"])))
    bpy.ops.object.mode_set(mode="OBJECT")

    for m in meshes:
        select_only(m)
        if m.data.shape_keys:
            bpy.ops.object.shape_key_remove(all=True, apply_mix=True)
        for mod in list(m.modifiers):
            bpy.ops.object.modifier_apply(modifier=mod.name)

    select_only(rig)
    bpy.ops.object.mode_set(mode="POSE")
    bpy.ops.pose.armature_apply(selected=False)
    bpy.ops.object.mode_set(mode="OBJECT")


def bone_head(rig, name):
    return rig.matrix_world @ rig.data.bones[name].head_local


# ------------------------------------------------------------------ 3. 눈 구멍 메우기 / 머리숱
def boundary_loops(bm):
    edges = {e for e in bm.edges if e.is_boundary}
    loops = []
    while edges:
        e = edges.pop()
        comp = {e}
        stack = [e]
        while stack:
            cur = stack.pop()
            for v in cur.verts:
                for e2 in v.link_edges:
                    if e2 in edges:
                        edges.remove(e2)
                        comp.add(e2)
                        stack.append(e2)
        loops.append(comp)
    return loops


def order_loop(edges):
    """경계 엣지 집합 -> 순서대로 정렬된 정점 리스트"""
    adj = {}
    for e in edges:
        a, b = e.verts
        adj.setdefault(a, []).append(b)
        adj.setdefault(b, []).append(a)
    start = next(iter(adj))
    order = [start]
    prev, cur = None, start
    while True:
        nxt = [v for v in adj[cur] if v is not prev]
        if not nxt or nxt[0] is start:
            break
        prev, cur = cur, nxt[0]
        order.append(cur)
        if len(order) > len(adj):
            break
    return order


EYE_OPENINGS = []   # (중심, 테두리 정점들) - 얼굴 특징점(눈 꼬리)용


def rebuild_eye_surfaces(body, rig):
    """
    MakeHuman 머리에는 안구가 들어갈 오목한 홈이 있다. 안구를 안 쓰므로 홈 안쪽 면을 지우고
    눈꺼풀 높이에 평평한 면을 새로 만들어 사진 속 (웃느라 감긴) 눈이 그대로 보이게 한다.
    """
    eyes = [bone_head(rig, "eye.L"), bone_head(rig, "eye.R")]
    inv = body.matrix_world.inverted()
    eyes_local = [inv @ e for e in eyes]
    me = body.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uvl = bm.loops.layers.uv.active
    dl = bm.verts.layers.deform.active
    lining = []
    for f in bm.faces:
        fc = f.calc_center_median()
        for e in eyes_local:
            to_c = e - fc
            # 안구 중심을 향하고 있는 면 = 홈 안쪽
            if to_c.length < 0.0135 and f.normal.dot(to_c.normalized()) > 0.3:
                lining.append(f)
                break
    bmesh.ops.delete(bm, geom=lining, context="FACES")
    filled = 0
    for loop_edges in boundary_loops(bm):
        verts = order_loop(loop_edges)
        c = sum((v.co for v in verts), Vector()) / len(verts)
        if min((c - e).length for e in eyes_local) > 0.02 or len(verts) < 5:
            continue
        # 경계 엣지에 붙은 (눈꺼풀) 면의 UV 를 사용 - 다른 UV 섬의 값을 집지 않도록
        vuv = {}
        for e in loop_edges:
            if not e.link_faces:
                continue
            for l in e.link_faces[0].loops:
                if l.vert in e.verts:
                    vuv[l.vert] = l[uvl].uv.copy()
        cuv = sum((vuv.get(v, Vector((0, 0))) for v in verts), Vector((0, 0))) / len(verts)
        center = bm.verts.new(c + Vector((0, -0.001, 0)))
        EYE_OPENINGS.append((np.array(body.matrix_world @ center.co), np.array([body.matrix_world @ v.co for v in verts])))
        acc = {}
        for v in verts:
            for g, w in v[dl].items():
                acc[g] = acc.get(g, 0) + w / len(verts)
        for g, w in acc.items():
            center[dl][g] = w
        new_faces = []
        for i in range(len(verts)):
            a, b = verts[i], verts[(i + 1) % len(verts)]
            try:
                new_faces.append(bm.faces.new((a, b, center)))
            except ValueError:
                pass
        bm.normal_update()
        if new_faces and sum(f.normal.y for f in new_faces) > 0:
            for f in new_faces:
                f.normal_flip()
        for f in new_faces:
            f.smooth = True
            for l in f.loops:
                l[uvl].uv = cuv if l.vert is center else vuv.get(l.vert, cuv)
        filled += 1
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()
    log(f"eye sockets rebuilt: removed {len(lining)} lining faces, filled {filled} openings")


def free_uv_rect(bm, uvl, aspect, exclude=(), grid=256, pad=4):
    """UV 공간에서 아무 면도 안 쓰는 직사각형(가로/세로 = aspect)을 찾아 (u0, v0, u1, v1) 로 돌려준다."""
    occ = np.zeros((grid, grid), bool)
    for f in bm.faces:
        if f in exclude:
            continue
        uvs = [l[uvl].uv for l in f.loops]
        c = sum((Vector((u.x, u.y)) for u in uvs), Vector((0, 0))) / len(uvs)
        for u in uvs + [c] + [(uvs[i] + uvs[(i + 1) % len(uvs)]) / 2 for i in range(len(uvs))]:
            gx, gy = int(u.x * grid), int(u.y * grid)
            if 0 <= gx < grid and 0 <= gy < grid:
                occ[gy, gx] = True
    for _ in range(pad):                       # 굽기 여백만큼 넓힘
        o = occ.copy()
        o[1:, :] |= occ[:-1, :]
        o[:-1, :] |= occ[1:, :]
        o[:, 1:] |= occ[:, :-1]
        o[:, :-1] |= occ[:, 1:]
        occ = o
    sat = np.pad(occ.astype(np.int32).cumsum(0).cumsum(1), ((1, 0), (1, 0)))
    for size in range(48, 7, -4):              # 가능한 큰 것부터
        h = size
        w = max(4, int(round(size * aspect)))
        if w >= grid:
            continue
        for y in range(2, grid - h - 2, 2):
            for x in range(2, grid - w - 2, 2):
                if sat[y + h, x + w] - sat[y, x + w] - sat[y + h, x] + sat[y, x] == 0:
                    return x / grid, y / grid, (x + w) / grid, (y + h) / grid
    return None


def fill_mouth(body, rig):
    """
    벌린 입 안쪽(입속 면)을 지우고 입술 안쪽 테두리 사이에 평평한 면을 만든다 (눈과 같은 방식).
    그러면 정면 사진 속 이가 검은 입속 대신 이 면에 입혀진다.
    """
    me = body.data
    inv = body.matrix_world.inverted()
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uvl = bm.loops.layers.uv.active
    dl = bm.verts.layers.deform.active
    gi_lips = body.vertex_groups["lips"].index
    lip_verts = [v for v in bm.verts if v[dl].get(gi_lips, 0.0) > 0.5]
    if not lip_verts:
        bm.free()
        return
    xs = [v.co.x for v in lip_verts]
    half = (max(xs) - min(xs)) / 2
    front = [v for v in lip_verts if abs(v.co.x) < 0.004]
    y_front = min(v.co.y for v in front)
    zs = sorted(v.co.z for v in front if v.co.y < y_front + 0.012)
    gaps = [(zs[i + 1] - zs[i], i) for i in range(len(zs) - 1)]
    _, gi = max(gaps)
    z_mid = (zs[gi] + zs[gi + 1]) / 2
    centre = Vector((0.0, y_front + 0.016, z_mid))   # 입속 한가운데 (입술보다 1.6 cm 뒤)
    z_top = zs[gi + 1]
    lining = []
    for f in bm.faces:
        fc = f.calc_center_median()
        to_c = centre - fc
        # 입속 벽만: 입술 앞면보다 1 cm 이상 뒤, 콧구멍(윗입술보다 위)은 제외
        if to_c.length > half + 0.006 or fc.y < y_front + 0.010 or fc.z > z_top + 0.008:
            continue
        if f.normal.dot(to_c.normalized()) > 0.25:
            lining.append(f)
    # 서로 이어진 입속 면 중 가장 큰 덩어리만 지움 (입술 안쪽에 따로 떨어진 몇 개를 지우면 구멍이 생김)
    sel = set(lining)
    comps, seen = [], set()
    for f in lining:
        if f in seen:
            continue
        comp, stack = [], [f]
        seen.add(f)
        while stack:
            g = stack.pop()
            comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h in sel and h not in seen:
                        seen.add(h)
                        stack.append(h)
        comps.append(comp)
    lining = max(comps, key=len) if comps else []
    bmesh.ops.delete(bm, geom=lining, context="FACES")
    # 앞쪽(입술 쪽) 구멍 테두리를 찾아 메움
    def xz_dist(lv):
        c_ = sum((v.co for v in lv), Vector()) / len(lv)
        return math.hypot(c_.x, c_.z - z_mid)

    loops = [order_loop(le) for le in boundary_loops(bm)]
    loops = [lv for lv in loops if len(lv) >= 16 and xz_dist(lv) < half]
    if not loops:
        bm.free()
        log("mouth fill: no opening found")
        return
    verts = min(loops, key=xz_dist)
    loop_edges = [e for v in verts for e in v.link_edges if e.is_boundary]
    vuv = {}
    for e in loop_edges:
        if not e.link_faces:
            continue
        for l in e.link_faces[0].loops:
            if l.vert in e.verts:
                vuv[l.vert] = l[uvl].uv.copy()
    c = sum((v.co for v in verts), Vector()) / len(verts)
    cuv = sum((vuv.get(v, Vector((0, 0))) for v in verts), Vector((0, 0))) / len(verts)
    # 가운데 점은 입술 앞면 바로 뒤(7 mm)에 둔다: 벌어진 입 사이로 보이는 부분(이)이 깊은 그늘에 묻히지 않게
    center = bm.verts.new(Vector((0.0, y_front + C.get("mouth_depth", 0.007), z_mid)))
    acc = {}
    for v in verts:
        for g, w in v[dl].items():
            acc[g] = acc.get(g, 0) + w / len(verts)
    for g, w in acc.items():
        center[dl][g] = w
    new_faces = []
    for i in range(len(verts)):
        a, b = verts[i], verts[(i + 1) % len(verts)]
        try:
            new_faces.append(bm.faces.new((a, b, center)))
        except ValueError:
            pass
    bm.normal_update()
    if new_faces and sum(f.normal.y for f in new_faces) > 0:
        for f in new_faces:
            f.normal_flip()
    # 메운 면에는 텍스처의 빈 자리를 따로 줌 (입술 안쪽 면과 UV 가 겹치면 굽기 때 서로 덮어써서 금이 간 것처럼 보임)
    pts = [Vector((v.co.x, v.co.z)) for v in verts] + [Vector((center.co.x, center.co.z))]
    xmin, xmax = min(p.x for p in pts), max(p.x for p in pts)
    zmin, zmax = min(p.y for p in pts), max(p.y for p in pts)
    aspect = max(0.2, (xmax - xmin) / max(1e-4, zmax - zmin))
    rect = free_uv_rect(bm, uvl, aspect, exclude=set(new_faces))
    if rect is None:
        log("mouth fill: no free UV space, sharing the lip UVs")
    for f in new_faces:
        f.smooth = True
        for l in f.loops:
            if rect is not None:
                u0, v0, u1, v1 = rect
                l[uvl].uv = (u0 + (l.vert.co.x - xmin) / (xmax - xmin) * (u1 - u0),
                             v0 + (l.vert.co.z - zmin) / max(1e-4, zmax - zmin) * (v1 - v0))
            else:
                l[uvl].uv = cuv if l.vert is center else vuv.get(l.vert, cuv)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()
    log(f"mouth filled: removed {len(lining)} inner faces, opening of {len(verts)} verts, uv {rect}")


def geodesic_distance_from_boundary(bm, inside):
    """inside(정점 집합) 안에서 경계까지의 거리 (엣지 길이 기준 다익스트라)"""
    import heapq
    dist = {}
    heap = []
    for v in inside:
        if any(n not in inside for e in v.link_edges for n in e.verts):
            dist[v] = 0.0
            heapq.heappush(heap, (0.0, id(v), v))
    while heap:
        d, _, v = heapq.heappop(heap)
        if d > dist.get(v, 1e9):
            continue
        for e in v.link_edges:
            n = e.other_vert(v)
            if n not in inside:
                continue
            nd = d + e.calc_length()
            if nd < dist.get(n, 1e9):
                dist[n] = nd
                heapq.heappush(heap, (nd, id(n), n))
    return dist


def hash_noise(p, freq):
    """간단한 값 노이즈 (머리카락 뭉침 표현)"""
    x, y, z = p.x * freq, p.y * freq, p.z * freq
    return (math.sin(x * 1.7 + y * 3.1) * math.cos(y * 2.3 - z * 1.3) + math.sin(z * 2.9 + x * 0.7)) * 0.5


def inflate_scalp(body, rig):
    """
    머리카락 영역(정수리 + 귀 위 옆머리 + 뒤통수)을 바깥으로 부풀려 머리숱 볼륨을 만들고,
    텍스처 굽기용 HairW 가중치를 기록한다. 얼굴 앞쪽은 사진이 덮으므로 거의 부풀리지 않는다.
    """
    me = body.data
    inv = body.matrix_world.inverted()
    eye_z = (inv @ bone_head(rig, "eye.L")).z
    jaw_z = (inv @ bone_head(rig, "jaw")).z
    gi_scalp = body.vertex_groups["scalp"].index
    gi_ears = body.vertex_groups["ears"].index
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    dl = bm.verts.layers.deform.active
    hair = set()
    for v in bm.verts:
        d = v[dl]
        if d.get(gi_ears, 0.0) > 0.15:
            continue
        x, y, z = v.co
        if d.get(gi_scalp, 0.0) > 0.5:
            hair.add(v)
        elif z > eye_z + 0.012 and y > -0.075:
            hair.add(v)                       # 이마 위 / 옆머리
        elif z > eye_z - 0.022 and y > -0.052:
            hair.add(v)                       # 관자놀이 ~ 귀 윗부분 옆머리
        elif y > 0.015 and z > jaw_z - 0.035:
            hair.add(v)                       # 뒤통수 ~ 목덜미 위
    dist = geodesic_distance_from_boundary(bm, hair)
    hair_w = {}
    for v in hair:
        t = min(1.0, dist.get(v, 0.0) / 0.028)
        t = t * t * (3 - 2 * t)
        hair_w[v.index] = t
        n = v.normal
        front = min(1.0, max(0.0, (v.co.y + 0.105) / 0.05))   # 이마 앞쪽은 덜 부풀림
        top = 0.65 + 0.35 * max(0.0, n.z)
        lump = 0.75 + C.get("hair_lump", 0.35) * hash_noise(v.co, C.get("hair_freq", 40.0))
        v.co += n * (C.get("hair_volume", HAIR_VOLUME) * t * lump * top * (0.25 + 0.75 * front))
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()
    w = np.zeros(len(me.vertices), np.float32)
    edge = C.get("hair_edge", 0.4)          # 머리카락 가장자리의 머리색 비율 (나머지는 피부색과 섞임)
    for i, t in hair_w.items():
        w[i] = edge + (1 - edge) * t
    attr = me.attributes.new("HairW", "FLOAT", "POINT")
    attr.data.foreach_set("value", w)
    log("hair verts:", len(hair))


# ------------------------------------------------------------------ 3b. 머리를 사진 비율에 맞추기
VIEW_CAMS = {}  # 옆모습 사진마다 역산한 카메라 (name -> (위치, 회전, 초점 px, W, H)): 개발용 비교 렌더
EYE_POS = {}   # 머리를 사진에 맞춰 변형한 뒤의 눈 위치 ("L"/"R"). 비어 있으면 리그의 눈 뼈 위치
MP_TARGETS = {}  # fit_face_shape_to_photos: 사진으로 잰 얼굴 점 468개의 머리 좌표 ("pts") + 얼굴 윤곽 점 번호 ("outline")


def eye_world(rig, side):
    p = EYE_POS.get(side)
    return Vector(p) if p is not None else bone_head(rig, f"eye.{side}")


def tps3_fit(src, dst, reg=1e-8):
    """
    3D 박판 스플라인 (U(r) = r): src 점이 dst 로 가는 매끈한 변위장. reg > 0 이면 점을 정확히 지나지 않고 매끈하게 (평활화).
    3D 쌍조화 함수의 그린 함수는 -r 이므로, U = r 로 쓸 때 평활화 항은 빼야 한다 (더하면 행렬이 특이해져 폭주할 수 있음).
    """
    n = len(src)
    K = np.linalg.norm(src[:, None, :] - src[None, :, :], axis=2)
    Pm = np.hstack([np.ones((n, 1)), src])
    L = np.zeros((n + 4, n + 4))
    L[:n, :n] = K - reg * np.eye(n)
    L[:n, n:] = Pm
    L[n:, :n] = Pm.T
    Y = np.vstack([dst - src, np.zeros((4, 3))])
    return src, np.linalg.solve(L, Y)


def tps3_eval(model, X):
    """변위 (X 와 같은 모양)"""
    src, W = model
    n = len(src)
    X = np.atleast_2d(X)
    out = np.empty((len(X), 3))
    for i in range(0, len(X), 4096):
        x = X[i:i + 4096]
        U = np.linalg.norm(x[:, None, :] - src[None, :, :], axis=2)
        out[i:i + 4096] = U @ W[:n] + W[n] + x @ W[n + 1:]
    return out


# MediaPipe 얼굴 윤곽 (make_face_texture.py 의 OVAL_L / OVAL_R 와 같음): 이마 가운데 -> 턱 끝
MP_OVAL_L = [10, 338, 297, 332, 284, 251, 389, 356, 454, 323, 361, 288, 397, 365, 379, 378, 400, 377, 152]
MP_OVAL_R = [10, 109, 67, 103, 54, 21, 162, 127, 234, 93, 132, 58, 172, 136, 150, 149, 176, 148, 152]


def mp_chain_x(P2, chain, y):
    pts = P2[chain]
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        if min(y0, y1) <= y <= max(y0, y1) and y0 != y1:
            return float(x0 + (x1 - x0) * (y - y0) / (y1 - y0))
    return float(pts[np.argmin(np.abs(pts[:, 1] - y)), 0])


def fit_head_to_photo(body, rig):
    """
    머리 모양을 사진 비율에 맞춘다. (사진을 MakeHuman 머리에 억지로 늘려 붙이면 눈 사이 거리, 코/입 높이,
    얼굴 윤곽 같은 비율이 달라져서 사진과 닮지 않는다.)
    사진의 특징점과 머리 윤곽(머리카락 포함, 귀가 튀어나온 줄은 제외)을 머리 높이(정수리~턱)가 같도록 크기만 맞춰
    3D 로 옮기고, 메쉬의 같은 점들이 그 자리로 가도록 머리 전체를 매끈하게 변형한다 (3D TPS). 목 아래는 그대로.
    좌우는 대칭으로 맞춘다 (사진 속 고개가 살짝 돌아간 것까지 따라 하지 않게).
    """
    if not C.get("fit_to_photo"):
        return
    me = body.data
    n = len(me.vertices)
    mw = np.array(body.matrix_world)
    R, T = mw[:3, :3], mw[:3, 3]
    loc = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("co", loc)
    co = loc.reshape(-1, 3).astype(np.float64) @ R.T + T

    lm, _ = mesh_landmarks(body, rig)
    # 사진 속 고개가 숙여져/들려 있으면 바로 세운 위치의 특징점으로 모양을 맞춤 (make_face_texture.pitch_fixed)
    Pp = {k: np.array(v, np.float64) for k, v in FACE.get("shape_landmarks", FACE["landmarks"]).items()}
    if FACE.get("row_map"):
        raw_rows, fix_rows = np.array(FACE["row_map"][0]), np.array(FACE["row_map"][1])
        to_raw = lambda py: float(np.interp(py, fix_rows, raw_rows))   # noqa: E731  고친 줄 -> 사진(마스크) 줄
    else:
        to_raw = lambda py: float(py)   # noqa: E731
    img_h = FACE["size"][1]
    oval = np.array(FACE["mp"]) if FACE.get("mp") else None
    chin_z = lm["chin"][2]
    s = (lm["head_top"][2] - chin_z) / (Pp["chin"][1] - Pp["head_top"][1])   # 사진 px -> m
    cx = (Pp["eye_l"][0] + Pp["eye_r"][0]) / 2
    X = lambda px: (px - cx) * s
    Z = lambda py: chin_z + (Pp["chin"][1] - py) * s

    src, dst = [], []

    def add(a, b):
        src.append(np.asarray(a, np.float64))
        dst.append(np.asarray(b, np.float64))

    # 특징점 (좌우 쌍은 대칭으로)
    for k in ("nose_tip", "lip_top", "lip_bottom", "chin"):
        if k in lm and k in Pp:
            add(lm[k], (0.0, lm[k][1], Z(Pp[k][1])))
    if "head_top" in lm:
        add(lm["head_top"], (lm["head_top"][0], lm["head_top"][1], Z(Pp["head_top"][1])))
    for a, b in (("eye_r", "eye_l"), ("eye_r_out", "eye_l_out"), ("eye_r_in", "eye_l_in"), ("mouth_r", "mouth_l"),
                 ("cheek_r", "cheek_l"), ("jaw_r", "jaw_l"), ("temple_r", "temple_l")):
        if not all(k in lm and k in Pp for k in (a, b)):
            continue
        hx = (abs(X(Pp[a][0])) + abs(X(Pp[b][0]))) / 2
        z = (Z(Pp[a][1]) + Z(Pp[b][1])) / 2
        add(lm[a], (-hx, lm[a][1], z))
        add(lm[b], (hx, lm[b][1], z))

    # 사진 줄 높이 -> 지금 메쉬 높이 (가운데 특징점들로 잇는 꺾은선)
    pairs = sorted({(Pp[k][1], lm[k][2]) for k in ("head_top", "nose_tip", "lip_top", "lip_bottom", "chin") if k in lm})
    pairs.append(((Pp["eye_l"][1] + Pp["eye_r"][1]) / 2, (lm["eye_l"][2] + lm["eye_r"][2]) / 2))
    pairs.sort()
    py_k, mz_k = np.array([p[0] for p in pairs]), np.array([p[1] for p in pairs])
    z_src = lambda py: float(np.interp(py, py_k, mz_k))

    # 윤곽: 사진 머리 마스크의 줄별 폭 (귀가 튀어나온 줄은 건너뜀) <-> 메쉬의 그 높이 바깥 점 / 뒤통수 점
    mask = load_gray(os.path.join(OUT, f"face_head_mask_{C['face']}.png")) > 0.5
    ear0, ear1 = FACE.get("ear_rows", (1e9, -1e9))
    gi = body.vertex_groups["ears"].index
    ear_w = np.zeros(n, np.float32)
    for v in me.vertices:
        for g in v.groups:
            if g.group == gi:
                ear_w[v.index] = g.weight
    head = (ear_w < 0.05) & (co[:, 2] > chin_z - 0.01)
    used = set()
    top_py, chin_py = Pp["head_top"][1], Pp["chin"][1]
    step = (chin_py - top_py) / 24
    front_head = head & (co[:, 1] < -0.02)
    for py in np.arange(top_py + 2 * step, chin_py - 0.5 * step, step):
        pr = to_raw(py)
        if pr < 0 or pr >= img_h - 1:          # 사진 밖으로 잘린 줄 (머리 꼭대기가 잘린 사진)
            continue
        if ear0 <= pr <= ear1:
            # 귀가 튀어나온 줄: 마스크 대신 MediaPipe 얼굴 윤곽의 폭을 볼 앞쪽 바깥 점에 맞춤
            if oval is None:
                continue
            hw = (mp_chain_x(oval, MP_OVAL_L, pr) - mp_chain_x(oval, MP_OVAL_R, pr)) / 2 * s
            zs = z_src(py)
            band = front_head & (np.abs(co[:, 2] - zs) < 0.004)
            if not band.any():
                continue
            idx = np.where(band)[0]
            for side in (-1, 1):
                j = idx[np.argmax(side * co[idx, 0])]
                if j not in used:
                    used.add(j)
                    add(co[j], (side * hw, co[j, 1], Z(py)))
            continue
        xs = np.where(mask[int(round(pr))])[0]
        if len(xs) < 2:
            continue
        hw = (xs.max() - xs.min()) / 2 * s
        zs = z_src(py)
        band = head & (np.abs(co[:, 2] - zs) < 0.004)
        if not band.any():
            continue
        idx = np.where(band)[0]
        for side in (-1, 1):
            j = idx[np.argmax(side * co[idx, 0])]
            if j not in used:
                used.add(j)
                add(co[j], (side * hw, co[j, 1], Z(py)))
        j = idx[np.argmax(co[idx, 1])]          # 뒤통수
        if j not in used:
            used.add(j)
            add(co[j], (co[j, 0], co[j, 1], Z(py)))

    # 목: 움직이지 않음
    for dz in (0.045, 0.09):
        band = (np.abs(co[:, 2] - (chin_z - dz)) < 0.004) & (np.abs(co[:, 0]) < 0.12) & (np.abs(co[:, 1]) < 0.15)
        idx = np.where(band)[0]
        if not len(idx):
            continue
        for key in (co[idx, 0], -co[idx, 0], co[idx, 1], -co[idx, 1]):
            j = idx[np.argmax(key)]
            if j not in used:
                used.add(j)
                add(co[j], co[j])

    src, dst = np.array(src), np.array(dst)
    model = tps3_fit(src, dst)
    zone = co[:, 2] > chin_z - 0.09
    w = smoothstep(chin_z - 0.075, chin_z - 0.02, co[:, 2])
    d = np.zeros_like(co)
    d[zone] = tps3_eval(model, co[zone])
    new = co + d * w[:, None]
    me.vertices.foreach_set("co", ((new - T) @ np.linalg.inv(R).T).astype(np.float32).ravel())
    me.update()

    def moved(p):
        p = np.asarray(p, np.float64)
        ww = smoothstep(chin_z - 0.075, chin_z - 0.02, p[..., 2])
        return p + tps3_eval(model, p.reshape(-1, 3)).reshape(p.shape) * np.asarray(ww)[..., None]

    for side in ("L", "R"):
        EYE_POS[side] = moved(np.array(bone_head(rig, f"eye.{side}")))
    for i, (c, ring) in enumerate(EYE_OPENINGS):
        EYE_OPENINGS[i] = (moved(c), moved(ring))
    shift = np.linalg.norm(d * w[:, None], axis=1)
    moves = np.linalg.norm(dst - src, axis=1)
    for j in np.argsort(-moves)[:6]:
        log(f"   control {src[j].round(3)} -> {dst[j].round(3)} ({moves[j] * 1000:.1f} mm)")
    log(f"head fitted to photo: {len(src)} control points, {s * 1000:.2f} mm/px, "
        f"max move {shift.max() * 1000:.1f} mm, eyes now {np.linalg.norm(EYE_POS['L'] - EYE_POS['R']) * 1000:.1f} mm apart")


# MediaPipe 입술 안쪽 테두리 (입 다문 선): 정면에서 그 자리를 찍으면 입 안/이 쪽에 닿으므로 얼굴 모양 맞춤에서 뺌
MP_INNER_LIPS = [13, 14, 78, 308, 80, 310, 81, 311, 82, 312, 87, 317, 88, 318, 95, 324, 178, 402, 191, 415]
# 얼굴 모양 맞춤 보고용 묶음
MP_DEPTH_GROUPS = {"nose": [1, 4, 5, 6, 168, 197, 195], "lips": [0, 17, 37, 267, 84, 314], "chin": [18, 200, 199, 175],
                   "cheeks": [50, 280, 205, 425, 36, 266, 101, 330, 123, 352]}


def fit_face_shape_to_photos(body, rig):
    """
    (Chichimonster/Jwmonster) 얼굴의 입체 모양을, 여러 방향 사진으로 계산한 실제 얼굴 점들(FACE["mp3d"],
    make_face_texture.bundle_adjust: 정면/좌/우/위/아래 사진의 MediaPipe 점 468개)에 맞춘다.
    정면 맞춤(fit_head_to_photo)은 정면 윤곽만 맞추므로 깊이는 MakeHuman 남자 머리 그대로다. 사진으로 잰 실제 얼굴보다
    코/콧대가 12~20mm, 입술/턱 끝이 8~14mm 낮고 볼이 꺼져 있어서, 비스듬히 보면 볼이 홀쭉하고 턱만 각진 얼굴이
    된다 (사용자: "기가채드가 됐다, 싱크로율도 안 맞는다").
    사진으로 잰 3D 얼굴은 고개 기울기(roll/yaw, 정면 맞춤과 같은 만큼의 pitch)만 바로 세우고 크기/위치를 머리에 맞춘다
    (닮음 변환 하나: 모양은 그대로라 옆/위/아래 사진과 그대로 맞음). 기준 = 눈 꼬리/눈썹/미간 (얼굴 위쪽은 제자리).
    1) 얼굴 안쪽 점(코, 입술, 턱 끝, 볼, 눈썹): 정면 사진에서 그 점이 찍힌 머리 표면 점을 그 점의 3D 자리로 (같은 점끼리 짝).
       눈(눈꺼풀/안구)은 모양 그대로 두고 눈 점들의 평균만큼만 옆/위아래로 (최대 4mm).
    2) 얼굴 윤곽(턱선, 턱 밑, 귀 앞 볼): 정면에서 비껴 보이는 곳이라 가장 가까운 표면 점을 그 자리로 (비강체 ICP, 두 번).
    이마/머리카락, 뒤통수, 귀, 목은 그대로. 둘 다 매끈한 3D 변형(TPS).
    결과는 MP_TARGETS 에 남겨 정면 사진 투영(점 수백 개)과 옆모습 카메라 역산(윤곽 점)에 씀.
    """
    X3 = FACE.get("mp3d")
    if not X3 or os.environ.get("JM_NO_DEPTH"):
        return
    X3 = np.array(X3, np.float64)[:468]
    # 사진 px 단위의 머리 좌표: x(사람의 왼쪽 +), 깊이(뒤 +), 위
    B = np.stack([X3[:, 0], X3[:, 2], -X3[:, 1]], axis=1)
    # 정면 사진 속 고개의 기울기(roll)/돌아감(yaw)을 없애고 (좌우 짝 점이 같은 높이/깊이), 정면 맞춤과 같은 만큼 pitch 를 세움.
    # 회전만 하므로 모양(옆/위/아래 사진과 맞는 입체)은 그대로. (예전처럼 깊이만 돌리면 위아래가 어긋나 옆모습이 안 맞음)
    lr = [(33, 263), (133, 362), (61, 291), (50, 280), (205, 425), (98, 327), (58, 288), (172, 397)]
    dv = np.array([B[j] - B[i] for i, j in lr])
    roll = math.atan2(np.median(dv[:, 2]), np.median(dv[:, 0]))
    yaw = math.atan2(np.median(dv[:, 1]), np.median(dv[:, 0]))
    th = math.radians(FACE.get("shape_pitch", 0.0))
    cr, sr, cy, sy, ct, st = math.cos(roll), math.sin(roll), math.cos(yaw), math.sin(yaw), math.cos(th), math.sin(th)
    Mrot = (np.array([[1, 0, 0], [0, ct, st], [0, -st, ct]])            # pitch: 깊이' = 깊이 cos + 위 sin
            @ np.array([[cy, sy, 0], [-sy, cy, 0], [0, 0, 1]])          # yaw
            @ np.array([[cr, 0, sr], [0, 1, 0], [-sr, 0, cr]]))         # roll
    me = body.data
    n = len(me.vertices)
    mw = np.array(body.matrix_world)
    R, T = mw[:3, :3], mw[:3, 3]

    def read_co():
        loc = np.empty(n * 3, np.float32)
        me.vertices.foreach_get("co", loc)
        return loc.reshape(-1, 3).astype(np.float64) @ R.T + T

    co = read_co()
    nrm = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("normal", nrm)
    nrm = nrm.reshape(-1, 3).astype(np.float64) @ R.T
    lm, _ = mesh_landmarks(body, rig)
    chin_z = lm["chin"][2]
    keys = [k for k in FACE["landmarks"] if k in lm and k not in C.get("tps_exclude", [])]
    photo = np.array([FACE["landmarks"][k] for k in keys], np.float64)
    mesh_xz = np.array([[lm[k][0], lm[k][2]] for k in keys])
    pc = photo.mean(axis=0)
    inv = tps_fit((photo - pc) / 100.0, mesh_xz)                 # 사진 픽셀 -> 머리 정면 (x, z)
    xz = tps_eval(inv, (X3[:, :2] - pc) / 100.0)
    s = math.sqrt(((mesh_xz - mesh_xz.mean(0)) ** 2).sum() / ((photo - pc) ** 2).sum())   # 사진 px -> m

    gi = body.vertex_groups["ears"].index
    ear_w = np.zeros(n, np.float32)
    for v in me.vertices:
        for g in v.groups:
            if g.group == gi:
                ear_w[v.index] = g.weight

    P0 = np.array(FACE["mp"], np.float64)[:468]
    eye_y = (P0[33, 1] + P0[263, 1]) / 2
    span = np.linalg.norm(P0[33] - P0[263])                    # 눈 바깥 꼬리 사이
    er, el = (P0[33] + P0[133]) / 2, (P0[263] + P0[362]) / 2
    oval = set(MP_OVAL_L + MP_OVAL_R)
    near_eye = (np.linalg.norm(P0 - er, axis=1) < 0.28 * span) | (np.linalg.norm(P0 - el, axis=1) < 0.28 * span)

    # 정면에서 보이는 머리 표면 (입 안/눈구멍 안쪽, 귀, 턱 밑 제외): 사진 점이 찍힌 정면 자리 -> 그 표면 점
    facing0 = -nrm[:, 1]
    ci = np.where(front_visible(co) & (facing0 > 0.15) & (ear_w < 0.05) & (co[:, 2] > chin_z - 0.012))[0]
    cxz = co[ci][:, [0, 2]]
    hit_j, hit_w = np.zeros((468, 3), np.int64), np.zeros((468, 3))
    for i in range(468):
        d = np.hypot(cxz[:, 0] - xz[i, 0], cxz[:, 1] - xz[i, 1])
        j = np.argpartition(d, 3)[:3]
        hit_j[i], hit_w[i] = ci[j], 1.0 / (d[j] + 5e-4)
    hit_w /= hit_w.sum(1, keepdims=True)

    def hits(c):
        return (c[hit_j] * hit_w[..., None]).sum(1)

    H = hits(co)
    hf = (facing0[hit_j] * hit_w).sum(1)
    # 기준: 눈 꼬리/눈썹/미간 (얼굴 위쪽은 지금 머리 자리에 두고, 그 아래는 사진으로 잰 입체 그대로)
    ref = [33, 133, 263, 362, 70, 63, 105, 66, 107, 336, 296, 334, 293, 300, 9, 151, 108, 337]
    rb = (B - B[ref].mean(0)) @ Mrot.T * s
    target = rb + np.median(H[ref] - rb[ref], axis=0)
    target[:, 0] -= np.mean(target[[33, 263, 133, 362], 0])          # 좌우 가운데 = 머리 가운데 (x=0)
    log(f"   photo face 3D: roll {math.degrees(roll):+.1f}, yaw {math.degrees(yaw):+.1f}, pitch {math.degrees(th):+.1f} deg removed")

    def report(c, label):
        h = hits(c)
        parts = [f"{g} {np.mean(h[ids, 1] - target[ids, 1]) * 1000:+.1f}/{np.mean(h[ids, 2] - target[ids, 2]) * 1000:+.1f}"
                 for g, ids in MP_DEPTH_GROUPS.items()]
        log(f"   {label}: gap depth/height (mm, + = head behind/above photo) " + ", ".join(parts))

    report(co, "before")
    head = co[:, 2] > chin_z - 0.01
    anchors = []                                                   # 움직이지 않을 점들
    back = np.where(head & ((co[:, 1] > lm["ear_r"][1] + 0.02) | (co[:, 2] > lm["head_top"][2] - 0.05)))[0]
    anchors += [co[j] for j in back[:: max(1, len(back) // 80)]]
    ears_i = np.where(ear_w > 0.5)[0]
    anchors += [co[j] for j in ears_i[:: max(1, len(ears_i) // 16)]]
    for dz in (0.045, 0.09):
        band = np.where((np.abs(co[:, 2] - (chin_z - dz)) < 0.004) & (np.abs(co[:, 0]) < 0.12) & (np.abs(co[:, 1]) < 0.15))[0]
        anchors += [co[j] for j in band[:: max(1, len(band) // 12)]]
    eyes_src, eyes_dst = [], []                                     # 눈꺼풀/안구는 모양 그대로 (눈 점들 평균만큼 옆/위아래로)
    for c_, ring in EYE_OPENINGS:
        ids = [33, 133, 159, 145, 160, 144, 158, 153] if c_[0] < 0 else [263, 362, 386, 374, 387, 373, 385, 380]
        dm = np.mean(target[ids] - H[ids], axis=0)
        dm[1] = 0.0
        dm = dm * min(1.0, 0.004 / max(np.linalg.norm(dm), 1e-9))
        for p in [np.asarray(c_)] + [np.asarray(q) for q in ring[:: max(1, len(ring) // 8)]]:
            eyes_src.append(p)
            eyes_dst.append(p + dm)

    def dedupe(idx, gap=0.004):
        keep, taken = [], []
        for i in idx:
            if all(np.linalg.norm(H[i] - q) >= gap for q in taken):
                keep.append(i)
                taken.append(H[i])
        return keep

    models = []

    def apply(src, dst, reg):
        nonlocal co
        model = tps3_fit(np.array(src), np.array(dst), reg=reg)
        zone = co[:, 2] > chin_z - 0.09
        w = smoothstep(chin_z - 0.075, chin_z - 0.02, co[:, 2])
        d = np.zeros_like(co)
        d[zone] = tps3_eval(model, co[zone])
        d *= w[:, None]
        co = co + d
        models.append(model)
        return np.linalg.norm(d, axis=1).max()

    # 1) 얼굴 안쪽: 같은 점끼리 짝지어 사진으로 잰 3D 자리로
    inner = [i for i in range(468) if i not in oval and i not in MP_INNER_LIPS and not near_eye[i]
             and P0[i, 1] > eye_y - 0.42 * span and hf[i] > 0.45]
    inner = dedupe(inner)
    step = target[inner] - H[inner]
    ln = np.linalg.norm(step, axis=1, keepdims=True)
    step *= np.minimum(1.0, 0.025 / np.maximum(ln, 1e-9))
    src = [H[i] for i in inner] + anchors + eyes_src
    dst = [H[i] + step[k] for k, i in enumerate(inner)] + anchors + eyes_dst
    mv = apply(src, dst, 2e-3)
    log(f"   inner face: {len(inner)} points, moves up to {ln.max() * 1000:.1f} mm (median {np.median(ln) * 1000:.1f}), "
        f"max vertex move {mv * 1000:.1f} mm")
    report(co, "after inner")

    # 2) 윤곽 (턱선/턱 밑/귀 앞 볼): 가장 가까운 비스듬한 표면 점을 그 자리로 (두 번)
    H = hits(co)
    outline = [i for i in range(468) if P0[i, 1] > eye_y - 0.1 * span and not near_eye[i] and i not in MP_INNER_LIPS
               and (i in oval or (hf[i] <= 0.45 and abs(P0[i, 0] - P0[1, 0]) > 0.35 * span))]
    keep_inner = [H[i] for i in inner]
    for it in range(2):
        nrm_now = nrm                                              # 법선은 처음 것 (윤곽 판정용으로 충분)
        region = np.where((co[:, 2] > chin_z - 0.035) & (co[:, 1] < lm["ear_r"][1] + 0.01) & (ear_w < 0.05)
                          & (-nrm_now[:, 1] < 0.8))[0]
        rc = co[region]
        pairs = {}
        for i in outline:
            d = np.linalg.norm(rc - target[i], axis=1)
            j = int(np.argmin(d))
            if d[j] < 0.03:
                pairs.setdefault(int(region[j]), []).append(target[i] - rc[j])
        src, dst, taken = [], [], []
        for vi, ds in sorted(pairs.items(), key=lambda kv: -len(kv[1])):
            p = co[vi]
            if any(np.linalg.norm(p - q) < 0.006 for q in taken):
                continue
            step = np.mean(ds, axis=0)
            step *= min(1.0, 0.015 / max(np.linalg.norm(step), 1e-9))   # 한 번에 최대 15mm
            taken.append(p)
            src.append(p)
            dst.append(p + step)
        nout = len(src)
        src += keep_inner + anchors + eyes_dst
        dst += keep_inner + anchors + eyes_dst
        mv = apply(src, dst, 5e-3)
        keep_inner = list(hits(co)[inner])
        err = np.array([np.linalg.norm(co[region] - target[i], axis=1).min() for i in outline])
        log(f"   outline pass {it + 1}: {nout} points, max vertex move {mv * 1000:.1f} mm, "
            f"median gap {np.median(err) * 1000:.1f} mm (90% {np.percentile(err, 90) * 1000:.1f} mm)")
    report(co, "final")
    me.vertices.foreach_set("co", ((co - T) @ np.linalg.inv(R).T).astype(np.float32).ravel())
    me.update()
    # 옆모습 카메라 맞춤용: 윤곽 점은 정면에서 찍으면 볼 앞쪽에 잘못 닿으므로, 사진으로 잰 3D 자리(지금 머리 표면 위)를 씀
    MP_TARGETS["pts"] = target
    MP_TARGETS["outline"] = sorted(set(outline) | {i for i in oval if P0[i, 1] > eye_y - 0.1 * span})
    # 정면 사진도 이 점들로 입힘 (옮긴 머리 표면 점 <-> 정면 사진 속 그 점): 정면/옆 텍스처가 같은 자리에 맞게
    low_oval = [i for i in oval if P0[i, 1] > eye_y - 0.1 * span]
    Hf = hits(co)
    MP_TARGETS["front"] = {"xz": np.vstack([Hf[inner][:, [0, 2]], target[low_oval][:, [0, 2]]]),
                           "px": np.vstack([P0[inner], P0[low_oval]])}

    def moved(p):
        p = np.asarray(p, np.float64)
        for m in models:
            ww = smoothstep(chin_z - 0.075, chin_z - 0.02, p[..., 2])
            p = p + tps3_eval(m, p.reshape(-1, 3)).reshape(p.shape) * np.asarray(ww)[..., None]
        return p

    for side in ("L", "R"):
        EYE_POS[side] = moved(np.array(eye_world(rig, side)))
    for i, (c_, ring) in enumerate(EYE_OPENINGS):
        EYE_OPENINGS[i] = (moved(c_), moved(ring))
    log(f"face 3D shape fitted to photos ({s * 1000:.2f} mm/px)")


# ------------------------------------------------------------------ 4. 얼굴 투영
def tps_fit(src, dst, reg=1e-6):
    n = len(src)
    d = np.linalg.norm(src[:, None, :] - src[None, :, :], axis=2)
    K = np.where(d > 0, d * d * np.log(d + 1e-12), 0.0) + reg * np.eye(n)
    P = np.hstack([np.ones((n, 1)), src])
    L = np.zeros((n + 3, n + 3))
    L[:n, :n] = K
    L[:n, n:] = P
    L[n:, :n] = P.T
    Y = np.vstack([dst, np.zeros((3, 2))])
    W = np.linalg.solve(L, Y)
    return src, W


def tps_eval(model, X):
    src, W = model
    n = len(src)
    d = np.linalg.norm(X[:, None, :] - src[None, :, :], axis=2)
    U = np.where(d > 0, d * d * np.log(d + 1e-12), 0.0)
    return U @ W[:n] + W[n] + X @ W[n + 1:]


def mesh_landmarks(body, rig):
    me = body.data
    n = len(me.vertices)
    co = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    mw = np.array(body.matrix_world)
    co = co @ mw[:3, :3].T + mw[:3, 3]
    x, y, z = co[:, 0], co[:, 1], co[:, 2]

    def group_mask(name, th=0.5):
        gi = body.vertex_groups[name].index
        m = np.zeros(n, bool)
        for v in me.vertices:
            for g in v.groups:
                if g.group == gi and g.weight > th:
                    m[v.index] = True
        return m

    lips, ears = group_mask("lips"), group_mask("ears", 0.3)
    eye_l, eye_r = eye_world(rig, "L"), eye_world(rig, "R")
    eye_z = (eye_l.z + eye_r.z) / 2

    lip_idx = np.where(lips)[0]
    mouth_l = co[lip_idx[np.argmax(x[lip_idx])]]
    mouth_r = co[lip_idx[np.argmin(x[lip_idx])]]
    mid = lip_idx[np.abs(x[lip_idx]) < 0.006]
    lip_top = co[mid[np.argmax(z[mid])]]
    lip_bottom = co[mid[np.argmin(z[mid])]]
    mouth_z = (mouth_l[2] + mouth_r[2]) / 2

    cand = np.where((np.abs(x) < 0.006) & (z < eye_z - 0.01) & (z > mouth_z + 0.005))[0]
    nose = co[cand[np.argmin(y[cand])]]
    cand = np.where((np.abs(x) < 0.008) & (y < lip_bottom[1] + 0.03) & (z < lip_bottom[2]) & (z > lip_bottom[2] - 0.09))[0]
    chin = co[cand[np.argmin(z[cand])]]

    def side_extreme(zz, front_only=True, tol=0.004):
        m = (np.abs(z - zz) < tol) & ~ears
        if front_only:
            m &= y < -0.02
        idx = np.where(m)[0]
        return co[idx[np.argmax(x[idx])]], co[idx[np.argmin(x[idx])]]

    cheek_z = eye_z - 0.75 * (eye_z - nose[2])
    cheek_l, cheek_r = side_extreme(cheek_z)
    jaw_z = mouth_z - 0.38 * (mouth_z - chin[2])
    jaw_l, jaw_r = side_extreme(jaw_z)
    head_mask = z > eye_z - 0.05
    top = co[np.where(head_mask)[0][np.argmax(z[head_mask])]]
    temple_z = eye_z + 0.19 * (top[2] - eye_z)
    temple_l, temple_r = side_extreme(temple_z, front_only=False, tol=0.006)

    lm = {
        "eye_r": eye_r, "eye_l": eye_l, "nose_tip": nose, "mouth_r": mouth_r, "mouth_l": mouth_l,
        "lip_top": lip_top, "lip_bottom": lip_bottom, "chin": chin, "cheek_r": cheek_r, "cheek_l": cheek_l,
        "jaw_r": jaw_r, "jaw_l": jaw_l, "temple_r": temple_r, "temple_l": temple_l, "head_top": top,
    }
    # 귀 중심, 눈꺼풀 구멍(앞쪽 테두리)의 안쪽/바깥쪽 꼬리와 위/아래 (가운데)
    for side, sign in (("r", -1), ("l", 1)):
        m = ears & (np.sign(x) == sign)
        lm[f"ear_{side}"] = co[m].mean(axis=0)
        e = co[m]
        # 귀 바퀴의 위/아래/앞(이주 쪽)/뒤 끝 (옆모습 사진의 귀 모양을 맞출 때)
        lm[f"ear_{side}_top"] = e[np.argmax(e[:, 2])]
        lm[f"ear_{side}_bot"] = e[np.argmin(e[:, 2])]
        lm[f"ear_{side}_front"] = e[np.argmin(e[:, 1])]
        lm[f"ear_{side}_back"] = e[np.argmax(e[:, 1])]
        eye = eye_r if side == "r" else eye_l
        near = [(c, ring) for c, ring in EYE_OPENINGS if np.linalg.norm(c - np.array(eye)) < 0.025]
        if near:
            c, ring = min(near, key=lambda cr: cr[1][:, 1].mean())     # 가장 앞쪽 테두리 = 눈꺼풀 구멍
            lm[f"eye_{side}_in"] = ring[np.argmin(np.abs(ring[:, 0]))]
            lm[f"eye_{side}_out"] = ring[np.argmax(np.abs(ring[:, 0]))]
            mid = ring[np.abs(ring[:, 0] - c[0]) < 0.005]
            if len(mid):
                lm[f"eye_{side}_top"] = mid[np.argmax(mid[:, 2])]
                lm[f"eye_{side}_bot"] = mid[np.argmin(mid[:, 2])]

    return {k: np.array(v, np.float64) for k, v in lm.items()}, chin


def load_gray(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    a = px.reshape(h, w, 4)[::-1, :, 0].copy()  # 위쪽이 0행이 되도록
    bpy.data.images.remove(img)
    return a


def rodrigues(w):
    th = float(np.linalg.norm(w))
    if th < 1e-12:
        return np.eye(3)
    k = w / th
    K = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
    return np.eye(3) + math.sin(th) * K + (1 - math.cos(th)) * K @ K


def fit_camera(X3, x2, W, H, yaw0=0.0, pitch0=0.0, weights=None, focal=None):
    """
    사진을 찍은 카메라의 자세(회전 + 위치)를 특징점 짝으로 역산 (Levenberg-Marquardt, 초점거리 고정, 주점 = 사진 가운데).
    얼굴 특징점은 거의 한 평면이라 카메라 높이가 잘 안 정해지므로, MediaPipe 가 잰 고개 방향(yaw0, pitch0)에서
    너무 벗어나지 않게 붙잡는다 (높이 10px/도, 좌우 3px/도). 그 근처 여러 곳에서 출발해 가장 잘 맞는 것을 고른다.
    반환: (project(X) -> (픽셀, 깊이), 카메라 위치, 평균 오차 픽셀)
    """
    centre = X3.mean(axis=0)
    wts = np.ones(len(X3)) if weights is None else np.asarray(weights, np.float64)
    sw = np.sqrt(np.repeat(wts, 2))
    f = focal or 1.6 * max(W, H)

    def make(R0):
        def project(p, X):
            R = rodrigues(p[0:3]) @ R0
            Xc = (X - p[3:6]) @ R.T
            z = np.maximum(Xc[:, 2], 1e-4)
            return np.stack([f * Xc[:, 0] / z + W / 2, f * Xc[:, 1] / z + H / 2], axis=1), Xc[:, 2]
        return project

    def angles(p):
        c = p[3:6] - centre
        return math.degrees(math.atan2(c[0], -c[1])), math.degrees(math.asin(c[2] / np.linalg.norm(c)))

    best = None
    for dyaw in (-15, 0, 15):
        for el in (pitch0 - 8, pitch0 + 8):
            for dist in (0.5, 1.0):
                a, e = math.radians(-yaw0 + dyaw), math.radians(el)
                C0 = centre + dist * np.array([math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)])
                fwd = (centre - C0) / np.linalg.norm(centre - C0)
                right = np.cross(fwd, [0.0, 0.0, 1.0])
                right /= np.linalg.norm(right)
                R0 = np.stack([right, np.cross(fwd, right), fwd])   # 카메라 축: x=오른쪽, y=아래, z=앞
                project = make(R0)

                def resid(q, project=project):
                    r = (project(q, X3)[0] - x2).ravel() * sw
                    ay, ae = angles(q)
                    return np.concatenate([r, [3.0 * (ay + yaw0), 10.0 * (ae - pitch0)]])

                p = np.concatenate([np.zeros(3), C0])
                r = resid(p)
                lam = 1e-2
                for _ in range(200):
                    J = np.stack([(resid(p + np.eye(6)[i] * 1e-6) - r) / 1e-6 for i in range(6)], axis=1)
                    A = J.T @ J
                    dp = -np.linalg.solve(A + lam * np.diag(np.diag(A) + 1e-12), J.T @ r)
                    r_new = resid(p + dp)
                    if np.linalg.norm(r_new) < np.linalg.norm(r):
                        p, r, lam = p + dp, r_new, lam * 0.5
                    else:
                        lam *= 5
                    if np.linalg.norm(dp) < 1e-10 or lam > 1e8:
                        break
                rms = float(np.sqrt(((project(p, X3)[0] - x2) ** 2).sum(1).mean()))
                if project(p, X3)[1].min() > 0 and (best is None or rms < best[0]):
                    best = (rms, p.copy(), project, R0)
    rms, p, project, R0 = best
    fn = (lambda X: project(p, X))  # noqa: E731
    fn.R, fn.f, fn.W, fn.H = rodrigues(p[0:3]) @ R0, f, W, H      # 미리보기 렌더용 (카메라 축 x=오른쪽, y=아래, z=앞)
    return fn, p[3:6], rms


def front_visible(co, cell=0.003, tol=0.004):
    """정면(-y)에서 봤을 때 보이는 정점: 같은 (x, z) 근처에서 가장 앞(가장 작은 y)에 있는 면의 정점들 (입 안/눈구멍 안쪽 제외)"""
    gx = np.floor(co[:, 0] / cell).astype(np.int64)
    gz = np.floor(co[:, 2] / cell).astype(np.int64)
    miny = {}
    for x, z, y in zip(gx, gz, co[:, 1]):
        k = (x, z)
        if y < miny.get(k, 1e9):
            miny[k] = y
    vis = np.zeros(len(co), bool)
    for i, (x, z, y) in enumerate(zip(gx, gz, co[:, 1])):
        m = min(miny.get((x + dx, z + dz), 1e9) for dx in (-1, 0, 1) for dz in (-1, 0, 1))
        vis[i] = y <= m + tol
    return vis


def mp_on_mesh(co, nrm, pix, cand):
    """
    정면 사진의 MediaPipe 점 478개 -> 머리 메쉬 위 3D 점과 법선.
    정면 투영(pix)에서 그 픽셀에 가장 가까운 정점 3개의 거리 가중 평균.
    """
    mp = np.array(FACE["mp"], np.float64)
    P, X, N = pix[cand], co[cand], nrm[cand].astype(np.float64)
    pts, nrms = np.zeros((len(mp), 3)), np.zeros((len(mp), 3))
    for i, q in enumerate(mp):
        d = np.linalg.norm(P - q, axis=1)
        j = np.argpartition(d, 3)[:3]
        w = 1.0 / (d[j] + 0.5)
        pts[i] = (X[j] * w[:, None]).sum(0) / w.sum()
        n = (N[j] * w[:, None]).sum(0)
        nrms[i] = n / max(1e-9, np.linalg.norm(n))
    return pts, nrms


# 옆모습 사진의 첫 카메라 맞춤에 쓰는 얼굴 가운데 점들 (+ 보이는 쪽 눈/입/볼)
MP_CORE = [1, 4, 5, 6, 168, 197, 195, 0, 17, 13, 14, 152, 199]
MP_SIDE = {"right": [33, 133, 159, 145, 61, 50, 205, 93, 132, 58, 172, 234],
           "left": [263, 362, 386, 374, 291, 280, 425, 323, 361, 288, 397, 454]}


def project_view(body, co, nrm, mp3, mpn, lm_mesh, k, name):
    """
    옆모습 사진(오른쪽/왼쪽 얼굴)을 머리 옆쪽에 입힌다. 같은 MediaPipe 점들(정면 사진에서 메쉬 위로 옮긴 3D 점 <->
    옆모습 사진 속 점)과 손으로 찍은 귀 위치로 카메라를 역산해 원근 그대로 투영하고, 남는 오차는 TPS 로 메운다.
    사진 속에서 보이는 쪽(카메라를 향한 면)에만, 얼굴 앞쪽은 정면 사진이 덮으므로 그 뒤(귀, 옆머리, 관자놀이)가 주로.
    결과: UV "View<k>", 가중치 "ViewW<k>"
    """
    me = body.data
    with open(os.path.join(OUT, f"face_info_{name}.json")) as f:
        V = json.load(f)
    W, H = V["size"]
    side = V["view"]
    x2_all = np.array(V["mp"], np.float64)
    ears = V.get("ears", {})
    ear_keys = [e for e in ears if e in lm_mesh]

    def with_ears(idx, ear_w):
        X = np.vstack([mp3[idx]] + [lm_mesh[e][None, :] for e in ear_keys])
        x = np.vstack([x2_all[idx]] + [np.array(ears[e])[None, :] for e in ear_keys])
        w = np.concatenate([np.ones(len(idx)), np.full(len(ear_keys), ear_w)])
        return X, x, w

    idx0 = np.array(MP_CORE + MP_SIDE[side])
    X, x, w = with_ears(idx0, 3.0)
    cam, cam_pos, rms = fit_camera(X, x, W, H, V.get("yaw", 0.0), V.get("pitch", 0.0), w)
    # 카메라에서 보이는 MediaPipe 점만 골라 다시 맞춤
    to_cam = cam_pos[None, :] - mp3
    to_cam /= np.linalg.norm(to_cam, axis=1, keepdims=True)
    vis = np.where((mpn * to_cam).sum(1) > 0.3)[0]
    X, x, w = with_ears(vis, 6.0)
    cam, cam_pos, rms = fit_camera(X, x, W, H, V.get("yaw", 0.0), V.get("pitch", 0.0), w)
    log(f"view {name}: {len(vis)} visible face points + {len(ear_keys)} ear, camera {np.round(cam_pos, 3)}, rms {rms:.1f}px")
    if os.environ.get("JM_DEBUG"):           # (개발용) 카메라 맞춤 오차를 부위별로
        span = np.linalg.norm(x2_all[33] - x2_all[263])
        r_all = cam(mp3)[0] - x2_all[:len(mp3)]
        groups = {"eyes": [33, 133, 263, 362, 159, 145, 386, 374], "brows": [70, 105, 107, 336, 334, 300],
                  "nose": [1, 4, 5, 6, 168, 197, 195, 98, 327], "lips": [0, 17, 37, 267, 84, 314, 61, 291],
                  "chin": [18, 200, 199, 175, 152], "jaw": [148, 176, 149, 150, 136, 172, 58, 377, 400, 378, 379, 365, 397, 288],
                  "cheek": [50, 280, 205, 425, 123, 352, 116, 345], "oval_up": [234, 93, 132, 454, 323, 361, 127, 356]}
        for g, ids in groups.items():
            ids = [i for i in ids if i in set(vis.tolist())]
            if ids:
                rr = r_all[ids]
                log(f"      {g:7s} dx {rr[:, 0].mean():6.1f} dy {rr[:, 1].mean():6.1f} px  rms {np.sqrt((rr ** 2).sum(1).mean()):5.1f}"
                    f" ({np.sqrt((rr ** 2).sum(1).mean()) / span * 100:4.1f}% of eye span)")
        for e in ear_keys:
            pe = cam(lm_mesh[e][None, :])[0][0]
            log(f"      {e:12s} d {np.round(pe - np.array(ears[e]), 0)} px")
    VIEW_CAMS[name] = (cam_pos, cam.R, cam.f, W, H)

    uv, depth = cam(co)
    sub = vis[np.linspace(0, len(vis) - 1, min(len(vis), 70)).astype(int)]
    Xs, xs, _ = with_ears(sub, 1.0)
    corr = tps_fit(cam(Xs)[0] / 1000.0, xs / 1000.0, reg=2e-3)
    pix = tps_eval(corr, uv / 1000.0) * 1000.0
    for e in ear_keys:
        j = int(np.argmin(np.linalg.norm(co - lm_mesh[e], axis=1)))
        pe = tps_eval(corr, cam(lm_mesh[e][None, :])[0] / 1000.0)[0] * 1000.0
        log(f"   {e}: photo {np.round(ears[e], 0)}, mesh ear centre -> {np.round(pe, 0)} "
            f"(nearest vertex {np.round(pix[j], 0)}, cam only {np.round(cam(lm_mesh[e][None, :])[0][0], 0)})")
    to_cam = cam_pos[None, :] - co
    to_cam /= np.linalg.norm(to_cam, axis=1, keepdims=True)
    facing = np.where(depth > 0, (nrm.astype(np.float64) * to_cam).sum(axis=1), -1.0)

    alpha = load_gray(os.path.join(OUT, f"face_head_alpha_{name}.png"))
    px = np.clip(pix[:, 0].astype(int), 0, W - 1)
    py = np.clip(pix[:, 1].astype(int), 0, H - 1)
    inside = (pix[:, 0] >= 0) & (pix[:, 0] < W) & (pix[:, 1] >= 0) & (pix[:, 1] < H)
    f_mask = np.where(inside, alpha[py, px], 0.0)
    sgn = -1.0 if side == "right" else 1.0                 # 사람의 오른쪽 = -x
    f_side = smoothstep(-0.01, 0.03, sgn * co[:, 0])
    view_w = (smoothstep(0.15, 0.5, facing) * f_mask * f_side).astype(np.float32)

    uv_layer = me.uv_layers.new(name=f"View{k}")
    loop_v = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", loop_v)
    uvs = np.stack([pix[:, 0] / W, 1.0 - pix[:, 1] / H], axis=1)[loop_v]
    uv_layer.data.foreach_set("uv", uvs.astype(np.float32).ravel())
    attr = me.attributes.new(f"ViewW{k}", "FLOAT", "POINT")
    attr.data.foreach_set("value", view_w)
    log(f"view {name} projected on {int((view_w > 0.1).sum())} verts")


def project_face(body, rig):
    me = body.data
    lm_mesh, chin = mesh_landmarks(body, rig)
    W, H = FACE["size"]

    n = len(me.vertices)
    co = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3).astype(np.float64)
    nrm = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("normal", nrm)
    nrm = nrm.reshape(-1, 3)

    # 정면(X,Z) 투영 + TPS: 사진의 특징점이 머리의 같은 특징점에 오도록 사진을 휘어서 입힌다
    keys = [k for k in FACE["landmarks"] if k in lm_mesh and k not in C.get("tps_exclude", [])]
    dst = np.array([FACE["landmarks"][k] for k in keys])
    src = np.array([[lm_mesh[k][0], lm_mesh[k][2]] for k in keys])
    if MP_TARGETS.get("front"):
        # 얼굴 점들을 사진으로 잰 3D 자리로 옮겼으면 그 점들(수백 개)로 입힘. 겹치는 몇 개 특징점(코끝/입/턱/볼)은 뺌
        drop = {"nose_tip", "mouth_r", "mouth_l", "lip_top", "lip_bottom", "chin", "cheek_r", "cheek_l", "jaw_r", "jaw_l"}
        kk = [i for i, k in enumerate(keys) if k not in drop]
        src = np.vstack([src[kk], MP_TARGETS["front"]["xz"]])
        dst = np.vstack([dst[kk], MP_TARGETS["front"]["px"]])
    center = src.mean(axis=0)
    model = tps_fit((src - center) / 0.1, dst)
    pix = tps_eval(model, (co[:, [0, 2]] - center) / 0.1)
    facing = -nrm[:, 1]

    # 투영 UV
    uv_layer = me.uv_layers.new(name="FaceProj")
    loop_v = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", loop_v)
    uv = np.stack([pix[:, 0] / W, 1.0 - pix[:, 1] / H], axis=1)[loop_v]
    uv_layer.data.foreach_set("uv", uv.astype(np.float32).ravel())

    # 사진을 얼마나 섞을지 (정면을 향하는 면 + 사진 속 머리 영역 + 턱 위 + 귀 제외)
    alpha = load_gray(os.path.join(OUT, f"face_head_alpha_{C['face']}.png"))
    px = np.clip(pix[:, 0].astype(int), 0, W - 1)
    py = np.clip(pix[:, 1].astype(int), 0, H - 1)
    inside = (pix[:, 0] >= 0) & (pix[:, 0] < W) & (pix[:, 1] >= 0) & (pix[:, 1] < H)
    f_mask = np.where(inside, alpha[py, px], 0.0)
    f_front = smoothstep(*C.get("front_falloff", (0.05, 0.42)), facing)
    f_chin = smoothstep(chin[2] - 0.012, chin[2] + 0.004, co[:, 2])
    ears = np.zeros(n, np.float32)
    gi = body.vertex_groups["ears"].index
    for v in me.vertices:
        for g in v.groups:
            if g.group == gi:
                ears[v.index] = g.weight
    face_w = (f_mask * f_front * f_chin * (1.0 - 0.85 * ears)).astype(np.float32)
    attr = me.attributes.new("FaceW", "FLOAT", "POINT")
    attr.data.foreach_set("value", face_w)
    log("face projected; landmarks used:", len(src))
    if C.get("views") and FACE.get("mp"):
        cand = np.where((facing > 0.15) & (f_chin > 0.5) & (ears < 0.05) & (pix[:, 0] > 0) & (pix[:, 0] < W)
                        & (pix[:, 1] > 0) & (pix[:, 1] < H) & front_visible(co))[0]
        mp3, mpn = mp_on_mesh(co, nrm, pix, cand)
        if MP_TARGETS:                       # 얼굴 윤곽 점: 사진으로 잰 3D 자리에서 가장 가까운 머리 표면 점
            gi_e = body.vertex_groups["ears"].index
            skin = np.ones(n, bool)
            for v in me.vertices:
                for g in v.groups:
                    if g.group == gi_e and g.weight > 0.05:
                        skin[v.index] = False
            si = np.where(skin & (co[:, 2] > chin[2] - 0.04))[0]
            for i in MP_TARGETS["outline"]:
                j = si[int(np.argmin(np.linalg.norm(co[si] - MP_TARGETS["pts"][i], axis=1)))]
                mp3[i], mpn[i] = co[j], nrm[j] / max(1e-9, np.linalg.norm(nrm[j]))
        if os.environ.get("JM_DEBUG"):        # (개발용) 카메라 맞춤 분석용 덤프
            with open(os.path.join(OUT, f"debug_mp3_{C['face']}.json"), "w") as f:
                json.dump({"mp3": mp3.tolist(), "mpn": mpn.tolist(),
                           "targets": MP_TARGETS["pts"].tolist() if MP_TARGETS else None,
                           "ears": {k: lm_mesh[k].tolist() for k in ("ear_r", "ear_l")},
                           "lm": {k: v.tolist() for k, v in lm_mesh.items()},
                           "cand_co": co[cand].tolist(), "cand_pix": pix[cand].tolist()}, f)
        for k, name in enumerate(C["views"]):
            project_view(body, co, nrm, mp3, mpn, lm_mesh, k, name)
    return lm_mesh, keys, co, nrm


def head_profile(body, rig, co, z_levels, band=0.003):
    """정면에서 본 머리(귀 제외) 반폭: 높이별 max |x|"""
    gi = body.vertex_groups["ears"].index
    ear_w = np.zeros(len(co), np.float32)
    for v in body.data.vertices:
        for g in v.groups:
            if g.group == gi:
                ear_w[v.index] = g.weight
    neck_z = bone_head(rig, "neck01").z
    m = (ear_w < 0.05) & (co[:, 2] > neck_z - 0.05) & (np.abs(co[:, 1]) < 0.25)
    hc = co[m]
    out = []
    for z in z_levels:
        sel = np.abs(hc[:, 2] - z) < band
        out.append(float(np.abs(hc[sel, 0]).max()) if sel.any() else float("nan"))
    return np.array(out)


def render_silhouette(body, rig, lm_mesh, path):
    """사진(face_projection) 과 픽셀이 1:1 로 겹치는 정면 직교 실루엣 (흰 몸 / 검은 배경). 맞춤과 같은 축척."""
    Pp = {k: np.array(v, np.float64) for k, v in FACE["landmarks"].items()}
    W, H = FACE["size"]
    chin_z = lm_mesh["chin"][2]
    s = (lm_mesh["head_top"][2] - chin_z) / (Pp["chin"][1] - Pp["head_top"][1])
    cx = (Pp["eye_l"][0] + Pp["eye_r"][0]) / 2
    scene = bpy.context.scene
    for o in list(scene.objects):
        if o.type == "MESH" and o != body:
            o.hide_render = True
    mat = bpy.data.materials.new("SilWhite")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    body.data.materials.clear()
    body.data.materials.append(mat)
    world = bpy.data.worlds.new("Black")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
    scene.world = world
    cam = bpy.data.cameras.new("SilCam")
    cam.type = "ORTHO"
    cam.sensor_fit = "HORIZONTAL"           # ortho_scale = 사진 가로 폭 (세로가 긴 사진에서도)
    cam.ortho_scale = W * s
    co_ = bpy.data.objects.new("SilCam", cam)
    scene.collection.objects.link(co_)
    scene.camera = co_
    co_.location = ((W / 2 - cx) * s, -3.0, chin_z + (Pp["chin"][1] - H / 2) * s)
    co_.rotation_euler = (math.radians(90), 0, 0)
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "CYCLES"
    if scene.render.engine == "CYCLES":
        scene.cycles.samples = 1
    scene.render.resolution_x = W
    scene.render.resolution_y = H
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    log("silhouette:", path)


def use_view_camera(name):
    """(개발용) VIEW_CAMS 의 옆모습 사진 카메라를 장면 카메라로 (Blender 카메라 축: x=오른쪽, y=위, -z=앞)"""
    scene = bpy.context.scene
    pos, Rm, f, W, H = VIEW_CAMS[name]
    cam = bpy.data.cameras.new("VC_" + name)
    cam.sensor_fit = "HORIZONTAL"
    cam.sensor_width = 36.0
    cam.lens = f * 36.0 / W
    ob = bpy.data.objects.new("VC_" + name, cam)
    scene.collection.objects.link(ob)
    M = Matrix.Identity(4)
    right, down, fwd = Rm[0], Rm[1], Rm[2]
    for r_ in range(3):
        M[r_][0], M[r_][1], M[r_][2], M[r_][3] = right[r_], -down[r_], -fwd[r_], pos[r_]
    ob.matrix_world = M
    scene.camera = ob
    return W, H


def render_view_cams(out_dir):
    """(개발용) 지금 장면을 옆모습 사진의 카메라(역산)로 렌더: viewpv_<사진>.jpg"""
    scene = bpy.context.scene
    for name in VIEW_CAMS:
        W, H = use_view_camera(name)
        k = 640 / max(W, H)
        scene.render.resolution_x, scene.render.resolution_y = int(W * k), int(H * k)
        scene.render.image_settings.file_format = "JPEG"
        scene.render.filepath = os.path.join(out_dir, f"viewpv_{name}.jpg")
        bpy.ops.render.render(write_still=True)


def render_view_silhouettes(body, out_dir):
    """(개발용) 옆모습 사진을 찍은 카메라(역산) 그대로 머리 실루엣을 렌더 -> 사진 위 윤곽 비교용 PNG"""
    scene = bpy.context.scene
    for o in list(scene.objects):
        if o.type == "MESH" and o != body:
            o.hide_render = True
    mat = bpy.data.materials.new("SilWhite2")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    body.data.materials.clear()
    body.data.materials.append(mat)
    world = bpy.data.worlds.new("Black2")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
    scene.world = world
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 1
    scene.render.image_settings.file_format = "PNG"
    for name in VIEW_CAMS:
        W, H = use_view_camera(name)
        scene.render.resolution_x, scene.render.resolution_y = int(W), int(H)
        scene.render.filepath = os.path.join(out_dir, f"vsil_{name}.png")
        bpy.ops.render.render(write_still=True)
        log("view silhouette:", scene.render.filepath)


def measure_head(body, rig, lm_mesh, co):
    log("body matrix", [list(r) for r in body.matrix_world], "rig matrix", [list(r) for r in rig.matrix_world])
    el, er = np.array(eye_world(rig, "L")), np.array(eye_world(rig, "R"))
    ipd = float(np.linalg.norm(el - er))
    ez = (el[2] + er[2]) / 2
    top = float(co[:, 2].max())
    log(f"ipd {ipd:.4f} m; top {(top - ez) / ipd:.2f} ipd above eyes")
    for k in ("nose_tip", "mouth_l", "lip_top", "lip_bottom", "chin"):
        log(f"  {k}: z {(lm_mesh[k][2] - ez) / ipd:+.2f} ipd" + (f", x {lm_mesh[k][0] / ipd:+.2f}" if k == "mouth_l" else ""))
    zs = [ez + d * ipd for d in np.arange(-1.7, 2.0, 0.1)]
    hw = head_profile(body, rig, co, zs)
    for d, w in zip(np.arange(-1.7, 2.0, 0.1), hw):
        log(f"  {d:+.1f} ipd: width {2 * w / ipd:.2f}")


# ------------------------------------------------------------------ 4b. 3D 안경
GLASSES_RIM_R = 0.0023        # 테 굵기 (반지름, m)
GLASSES_TEMPLE_R = 0.0018
GLASSES_METAL_R = 0.0008      # 가는 금속테 (Chichimonster, Jwmonster)


def build_glasses(body, rig, lm_mesh, keys, co, nrm):
    """
    사진에서 지운 안경테를 3D 로 만든다. 사진 속 테의 가운데 선(face_info 의 "glasses")을 TPS 역변환으로 머리 앞면의
    (x, z) 에 옮기고, 깊이(y)는 눈썹/코/볼보다 앞에 오는 살짝 휜 면 위에 둔다. 다리는 머리 옆면을 따라 귀 위로.
    뼈대는 Head 에 100% 붙인다. 반환: 안경 오브젝트 (없으면 None)
    """
    G = FACE.get("glasses")
    if not G:
        return []
    # 몇 개 특징점(눈 꼬리/위아래, 코끝, 입, 관자놀이...)으로만: 테가 둥글게 매끈히 옮겨짐 (점이 많으면 눈 둘레에서 출렁임)
    photo = np.array([FACE["landmarks"][k] for k in keys])
    mesh_xz = np.array([[lm_mesh[k][0], lm_mesh[k][2]] for k in keys])
    pc = photo.mean(axis=0)
    inv = tps_fit((photo - pc) / 100.0, mesh_xz)

    def to_xz(pts):
        return tps_eval(inv, (np.array(pts, np.float64) - pc) / 100.0)

    eye_z = (eye_world(rig, "L").z + eye_world(rig, "R").z) / 2
    head = (co[:, 2] > eye_z - 0.09) & (co[:, 2] < eye_z + 0.12)
    front = head & (nrm[:, 1] < -0.05)
    gi = body.vertex_groups["ears"].index
    ear_w = np.zeros(len(co), np.float32)
    for v in body.data.vertices:
        for g in v.groups:
            if g.group == gi:
                ear_w[v.index] = g.weight
    hc, fc = co[head & (ear_w < 0.05)], co[front]

    def surface_y(x, z, r=0.004):
        """앞에서 봤을 때 (x, z) 에 있는 얼굴 표면의 y (가장 앞쪽)"""
        m = (np.abs(fc[:, 0] - x) < r) & (np.abs(fc[:, 2] - z) < r)
        if not m.any():
            return surface_y(x, z, r * 2) if r < 0.03 else None
        return float(fc[m, 1].min())

    def smooth_closed(pts, n=60, keep=11):
        """닫힌 선을 같은 간격으로 다시 찍고 고주파를 지워 매끈하게 (손으로 찍은 점의 떨림 제거)"""
        p = np.vstack([pts, pts[:1]])
        seg = np.linalg.norm(np.diff(p, axis=0), axis=1)
        t = np.concatenate([[0], np.cumsum(seg)]) / seg.sum()
        u = np.linspace(0, 1, n, endpoint=False)
        q = np.stack([np.interp(u, t, p[:, 0]), np.interp(u, t, p[:, 1])], axis=1)
        F = np.fft.rfft(q, axis=0)
        F[keep + 1:] = 0
        return np.fft.irfft(F, n, axis=0)

    rims = [smooth_closed(to_xz(r)) for r in G["rims"]]
    bridge = to_xz(G["bridge"])
    temples = [to_xz(t) for t in G["temples"]]

    # 테 앞면: y = a + b x² (살짝 휨). 테가 지나는 모든 곳에서 얼굴보다 4mm(렌즈 가운데는 9mm) 이상 앞
    b = 1.6
    need = []
    for line in rims + [bridge]:
        for x, z in line:
            sy = surface_y(x, z)
            if sy is not None:
                need.append(sy - 0.004 - b * x * x)
    for r in rims:   # 렌즈 가운데 (눈꺼풀/속눈썹)
        cx, cz = r.mean(axis=0)
        for dx in (-0.006, 0.0, 0.006):
            sy = surface_y(cx + dx, cz)
            if sy is not None:
                need.append(sy - 0.009 - b * (cx + dx) ** 2)
    a = min(need)

    def fy(x):
        return a + b * x * x

    def lift3(line):
        return [Vector((x, fy(x), z)) for x, z in line]

    metal = bool(C.get("glasses_metal"))
    rim_r = GLASSES_METAL_R if metal else GLASSES_RIM_R
    temple_r = GLASSES_METAL_R * 0.9 if metal else GLASSES_TEMPLE_R
    # (점들, 닫힘, 반지름, 금색 부품?) 금속테는 렌즈 테만 검정, 코다리/다리는 금색
    paths = [(lift3(r), True, rim_r, False) for r in rims]
    paths.append((lift3(bridge), False, rim_r * 1.15, metal))

    # 다리: 경첩(사진 속 다리 끝) -> 머리 옆면을 따라 귀 윗부분 -> 귀 뒤로 살짝 내려감
    for t_xz, side in zip(temples, (-1, 1)):
        ear = lm_mesh[f"ear_{'r' if side < 0 else 'l'}"]
        ear_pts = co[(ear_w > 0.3) & (np.sign(co[:, 0]) == side)]
        ear_top = float(ear_pts[:, 2].max()) if len(ear_pts) else ear[2] + 0.02
        hx, hz = t_xz[0]                      # 경첩 = 테 바깥 위 모서리 (사진 속 다리는 뒤로 가는 부분이 비스듬히 보인 것)
        hinge = Vector((hx, fy(hx), hz))
        z_end = ear_top - 0.006
        y_end = float(ear[1])

        def side_x(y, z):
            m = (np.abs(hc[:, 1] - y) < 0.006) & (np.abs(hc[:, 2] - z) < 0.006) & (np.sign(hc[:, 0]) == side)
            if not m.any():
                return None
            return float(np.abs(hc[m, 0]).max())

        pts = [hinge]
        n = 10
        last_x = abs(hinge.x)
        for i in range(1, n + 1):
            u = i / n
            y = hinge.y + (y_end - hinge.y) * u
            z = hinge.z + (z_end - hinge.z) * (u ** 1.3)
            sx = side_x(y, z)
            # 머리 옆면에서 3.5mm 바깥. 앞쪽은 경첩에서 부드럽게 벌어지도록 (뒤로 갈수록 좁아지지 않게)
            want = (sx + 0.0035) if sx is not None else last_x
            x = max(last_x, min(want, last_x + 0.012))
            last_x = x
            pts.append(Vector((side * x, y, z)))
        # 귀 뒤: 살짝 뒤로 가며 아래로 굽음
        for dy, dz in ((0.012, -0.004), (0.02, -0.013), (0.024, -0.022)):
            y, z = y_end + dy, z_end + dz
            sx = side_x(y, z)
            x = (sx + 0.003) if sx is not None else last_x
            pts.append(Vector((side * x, y, z)))
        paths.append((pts, False, temple_r, metal))

    result = []
    for gold in (False, True):
        part = [(pts, closed, radius) for pts, closed, radius, g in paths if g == gold]
        if not part:
            continue
        ob = glasses_object(part, "GlassesGold" if gold else "Glasses",
                            (0.62, 0.45, 0.2) if gold else (0.012, 0.011, 0.011), 0.3 if gold else 0.45, 1.0 if gold else 0.0)
        result.append(ob)
    log(f"glasses: {len(paths)} parts ({'metal' if metal else 'plastic'}), frame plane y={a:.3f}")
    return result


def glasses_object(paths, name, color, roughness, metallic):
    """선(점들)마다 둥근 관으로 만들어 하나의 메쉬로 합친다. 뼈대는 Head 에 100%."""
    objs = []
    for i, (pts, closed, radius) in enumerate(paths):
        cu = bpy.data.curves.new(f"GlassesPart{i}", "CURVE")
        cu.dimensions = "3D"
        cu.resolution_u = 3
        cu.bevel_depth = radius
        cu.bevel_resolution = 1
        cu.use_fill_caps = True
        if closed:                            # 렌즈 테: 촘촘하고 매끈한 점이라 그대로 잇기
            sp = cu.splines.new("POLY")
            sp.points.add(len(pts) - 1)
            for pt, p in zip(sp.points, pts):
                pt.co = (p.x, p.y, p.z, 1.0)
        else:
            sp = cu.splines.new("BEZIER")
            sp.bezier_points.add(len(pts) - 1)
            for bp, p in zip(sp.bezier_points, pts):
                bp.co = p
                bp.handle_left_type = bp.handle_right_type = "AUTO"
        sp.use_cyclic_u = closed
        ob = bpy.data.objects.new(f"GlassesPart{i}", cu)
        bpy.context.scene.collection.objects.link(ob)
        objs.append(ob)
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.join()
    glasses = bpy.context.view_layer.objects.active
    glasses.name = name
    me = glasses.data
    me.name = name
    for poly in me.polygons:
        poly.use_smooth = True
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    vg = glasses.vertex_groups.new(name="head")
    vg.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    mat = bpy.data.materials.new(name + "Mat")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    me.materials.clear()
    me.materials.append(mat)
    return glasses


# ------------------------------------------------------------------ 5. 텍스처
def image_to_np(img):
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4)


def np_to_image(name, arr):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(arr.astype(np.float32).ravel())
    return img


def srgb_to_lin(c):
    c = np.asarray(c, np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def make_skin_texture(data):
    """MakeHuman 피부 텍스처 색을 사진 속 피부색에 맞춘다."""
    src = bpy.data.images.load(os.path.join(data, "skins/young_asian_male/young_lightskinned_male_diffuse3.png"))
    a = image_to_np(src)[..., :3]  # (Blender 는 pixels 를 선형이 아닌 저장값 그대로 줌: sRGB)
    flat = a.reshape(-1, 3)
    # 섬 바깥 배경(단색)을 빼고 중앙값
    q = np.round(flat * 64).astype(np.int32)
    keys, counts = np.unique(q[:, 0] * 4096 + q[:, 1] * 64 + q[:, 2], return_counts=True)
    bg = keys[np.argmax(counts)]
    m = (q[:, 0] * 4096 + q[:, 1] * 64 + q[:, 2]) != bg
    med = np.median(flat[m], axis=0)
    target = np.array(FACE["skin_rgb"], np.float32) / 255.0
    gain = srgb_to_lin(target) / np.maximum(srgb_to_lin(med), 1e-4)
    lin = srgb_to_lin(a) * gain
    out = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * np.power(np.maximum(lin, 0), 1 / 2.4) - 0.055)
    img = np_to_image("SkinMatched", np.dstack([np.clip(out, 0, 1), np.ones(out.shape[:2])]))
    bpy.data.images.remove(src)
    return img


def blur(a, r, passes=3):
    """분리형 박스 블러 (가우시안 근사)"""
    for _ in range(passes):
        for axis in (0, 1):
            pad = [(0, 0)] * a.ndim
            pad[axis] = (r + 1, r)
            c = np.cumsum(np.pad(a, pad, mode="edge"), axis=axis)
            n = a.shape[axis]
            a = (np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis) -
                 np.take(c, np.arange(0, n), axis=axis)) / (2 * r + 1)
    return a


def make_clothes_texture(data, color="black"):
    """티셔츠(텍스처 위쪽)의 로고/글자를 지우고 검은색(black) 또는 흰색(white)으로. 청바지는 그대로."""
    src = bpy.data.images.load(os.path.join(data, "clothes/male_casualsuit06/male_casualsuit06_diffuse.png"))
    a = image_to_np(src)[..., :3].copy()
    h, w = a.shape[:2]
    lum = a @ np.array([0.299, 0.587, 0.114], np.float32)
    sat = a.max(axis=2) - a.min(axis=2)
    shirt = np.zeros((h, w), bool)
    shirt[int(h * 0.565):, :] = True        # Blender pixels 는 아래쪽이 0행 -> 텍스처 위쪽 = 셔츠
    # 로고/글자 = 채도가 있거나 주변보다 확 어두운 픽셀 -> 넓혀서 마스크
    local = blur(lum, 12, 2)
    logo = shirt & ((sat > 0.08) | (lum < local - 0.05))
    logo = blur(logo.astype(np.float32), 6, 2) > 0.02
    keep = (shirt & ~logo).astype(np.float32)
    # 로고 자리를 주변 주름 명암으로 채움 (normalized convolution)
    filled = blur(lum * keep, 10, 3) / np.maximum(blur(keep, 10, 3), 1e-4)
    shade = np.where(logo, filled, lum)
    base = np.median(shade[shirt])
    rng = np.random.default_rng(5)
    grain = blur(rng.normal(0, 1, (h, w)).astype(np.float32), 1, 1) * 0.006
    if color == "white":
        light = np.clip(0.86 + (shade - base) * 0.6 + grain, 0.55, 0.97)
        a[shirt] = np.stack([light, light, light * 0.985], axis=2)[shirt]
    else:
        dark = np.clip(0.05 + (shade - base) * 0.45 + grain, 0.008, 0.2)
        a[shirt] = np.stack([dark, dark, dark * 1.06], axis=2)[shirt]
    img = np_to_image("ClothesBase", np.dstack([a, np.ones((h, w))]))
    bpy.data.images.remove(src)
    return img


SHIRT_V_MIN = 0.565   # 옷 UV 에서 이 위쪽이 티셔츠 (아래는 청바지)


def shirt_faces(clothes, rig):
    """윗옷 면 번호들: 옷 메쉬는 윗옷/바지가 따로 떨어진 두 덩어리 -> 엉덩이보다 확실히 위까지 오는 덩어리 = 윗옷"""
    me = clothes.data
    mw = np.array(clothes.matrix_world)
    n = len(me.vertices)
    co = np.empty(n * 3, np.float32)
    me.vertices.foreach_get("co", co)
    z = (co.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3])[:, 2]
    parent = np.arange(n)

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    ev = np.empty(len(me.edges) * 2, np.int32)
    me.edges.foreach_get("vertices", ev)
    for a, b in ev.reshape(-1, 2):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[ra] = rb
    roots = np.array([find(i) for i in range(n)])
    hips = bone_head(rig, "root").z
    top = {r: z[roots == r].max() for r in np.unique(roots)}
    shirt_roots = {r for r, t in top.items() if t > hips + 0.25}
    return {f.index for f in me.polygons if roots[f.vertices[0]] in shirt_roots}


def shirt_uv_mask(clothes, faces, size):
    """윗옷 면들을 텍스처(UV) 위에 칠한 마스크. 행 0 = 텍스처 아래쪽 (Blender 픽셀 순서)"""
    me = clothes.data
    uvd = me.uv_layers[0].data
    mask = np.zeros((size, size), bool)
    for f in me.polygons:
        if f.index not in faces:
            continue
        pts = np.array([uvd[li].uv[:] for li in f.loop_indices]) * size
        for i in range(1, len(pts) - 1):
            tri = np.array([pts[0], pts[i], pts[i + 1]])
            x0, y0 = np.floor(tri.min(0)).astype(int) - 1
            x1, y1 = np.ceil(tri.max(0)).astype(int) + 1
            x0, y0, x1, y1 = max(0, x0), max(0, y0), min(size, x1), min(size, y1)
            if x1 <= x0 or y1 <= y0:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
            (ax, ay), (bx, by), (cx, cy) = tri
            d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
            if abs(d) < 1e-9:
                continue
            l1 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / d
            l2 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / d
            inside = (l1 >= -0.02) & (l2 >= -0.02) & (l1 + l2 <= 1.02)
            mask[y0:y1, x0:x1] |= inside
    return mask


def big_blobs(mask, min_px):
    """마스크에서 min_px 보다 큰 연결 덩어리만 남긴다 (4-이웃, 순수 numpy)"""
    h, w = mask.shape
    lab = np.zeros((h, w), np.int32)
    out = np.zeros((h, w), bool)
    ys, xs = np.nonzero(mask)
    nxt = 1
    for y0, x0 in zip(ys, xs):
        if lab[y0, x0]:
            continue
        stack = [(y0, x0)]
        lab[y0, x0] = nxt
        pix = []
        while stack:
            y, x = stack.pop()
            pix.append((y, x))
            for yy, xx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= yy < h and 0 <= xx < w and mask[yy, xx] and not lab[yy, xx]:
                    lab[yy, xx] = nxt
                    stack.append((yy, xx))
        if len(pix) >= min_px:
            py, px = zip(*pix)
            out[list(py), list(px)] = True
        nxt += 1
    return out


def make_suit_texture(data, clothes, rig, color):
    """
    (Chichimonster, Jwmonster) 긴팔 윗옷의 줄무늬/로고/깃을 지우고 단색(black/gray)으로. 남색 목둘레(C["collar"])는 따로 칠함.
    청바지는 그대로. 반환: (이미지, 윗옷 면 번호들)
    """
    rel = C.get("clothes", CLOTHES)[0]
    folder = os.path.dirname(rel)
    suit = os.path.basename(folder)
    src = bpy.data.images.load(os.path.join(data, folder, f"{suit}_diffuse.png"))
    a = image_to_np(src)[..., :3].copy()
    h, w = a.shape[:2]
    faces = shirt_faces(clothes, rig)
    shirt = shirt_uv_mask(clothes, faces, w)
    shirt = blur(shirt.astype(np.float32), 2, 1) > 0.01            # 이음매 쪽으로 살짝 넓힘 (bake 가장자리 번짐 방지)
    lum = a @ np.array([0.299, 0.587, 0.114], np.float32)
    med = np.median(a[shirt], axis=0)
    dev = np.linalg.norm(a - med, axis=2)
    local = blur(lum, 12, 2)
    odd = shirt & ((dev > 0.12) | (lum < local - 0.05))             # 줄무늬/로고/깃/글자
    collar = shirt & (dev > 0.12) & (lum < np.median(lum[shirt])) & (a[..., 2] > a[..., 0] + 0.15)
    # 목둘레(남색 깃)는 큰 덩어리 두 개뿐: 이음매의 작은 남색 점들은 깃이 아니라 지울 것
    collar = big_blobs(collar, 1500)
    odd = blur(odd.astype(np.float32), 6, 2) > 0.02
    keep = (shirt & ~odd).astype(np.float32)
    # 지운 자리를 주변 주름 명암으로 채움: 큰 로고 한가운데까지 닿도록 여러 크기로 (작은 것부터)
    filled = np.zeros_like(lum)
    done = np.zeros(lum.shape, bool)
    for r in (10, 30, 80):
        wsum = blur(keep, r, 3)
        est = blur(lum * keep, r, 3) / np.maximum(wsum, 1e-4)
        ok = (wsum > 0.05) & ~done
        filled[ok] = est[ok]
        done |= ok
    filled[~done] = np.median(lum[shirt & ~odd])
    shade = np.where(odd, filled, lum)
    base = np.median(shade[shirt])
    rng = np.random.default_rng(5)
    grain = blur(rng.normal(0, 1, (h, w)).astype(np.float32), 1, 1) * 0.006
    if color == "gray":
        heather = blur(rng.normal(0, 1, (h, w)).astype(np.float32), 0, 1) * 0.03    # 회색 면 티 특유의 섞인 결
        g = np.clip(0.4 + (shade - base) * 0.7 + grain + heather, 0.12, 0.62)
        a[shirt] = np.stack([g, g, g * 1.025], axis=2)[shirt]
    else:
        dark = np.clip(0.055 + (shade - base) * 0.45 + grain, 0.008, 0.2)
        a[shirt] = np.stack([dark, dark, dark * 1.06], axis=2)[shirt]
    if C.get("collar") and collar.any():
        cm = blur(collar.astype(np.float32), 1, 1) > 0.3
        col = np.array(C["collar"], np.float32)
        k = np.clip(1.0 + (shade - base) * 1.5, 0.6, 1.3)[..., None]
        a[cm] = (col[None, None, :] * k)[cm]
    img = np_to_image("ClothesBase", np.dstack([a, np.ones((h, w))]))
    bpy.data.images.remove(src)
    log(f"suit {suit}: shirt {int(shirt.sum())} px, logo/stripes {int((odd & shirt).sum())} px, collar {int(collar.sum())} px")
    return img, faces


def zipper_image():
    """회색 집업 후드티의 지퍼 (세로로 긴 RGBA): 짙은 회색 이빨 + 얇은 테이프 + 위쪽 손잡이"""
    W_, H_ = 40, 2000
    img = np.zeros((H_, W_, 4), np.float32)
    x = np.arange(W_)[None, :]
    y = np.arange(H_)[:, None]
    c = W_ / 2
    tape = np.abs(x - c) < 15
    teeth = np.abs(x - c) < 6
    tooth_row = ((y // 7) % 2 == 0)
    left = (x < c)
    t_on = np.where(left, tooth_row, ~tooth_row)
    col = np.zeros((H_, W_, 3), np.float32)
    col[:] = (0.22, 0.22, 0.23)                               # 테이프 (옷보다 조금 어두운 회색)
    tc = np.where(t_on[..., None], (0.1, 0.1, 0.11), (0.06, 0.06, 0.065))
    col = np.where(teeth[..., None], tc, col)
    img[..., :3] = col
    img[..., 3] = np.where(tape, 1.0, 0.0)
    # 손잡이 (위쪽): 금속 회색 탭
    pull = (np.abs(x - c) < 9) & (y > H_ - 120) & (y < H_ - 20)
    img[pull[..., 0] if pull.ndim == 3 else pull] = (0.55, 0.56, 0.58, 1.0)
    out = bpy.data.images.new("Zipper", W_, H_, alpha=True)
    out.pixels.foreach_set(img.ravel())
    return out


def bake_clothes_print(clothes, rig, base_img, print_path, out_size=2048, place=None, faces=None):
    """
    티셔츠 앞면/뒷면에 사진을 인쇄해서 옷 텍스처에 굽는다.
    기본: 가슴 위쪽(목 아래)에 사진 비율 그대로, 가슴 폭의 약 78% 크기. 뒷면은 뒤에서 봤을 때 바르게 보이도록 좌우 반전.
    place = {"x": 가운데 x(m, +는 사람의 왼쪽), "drop": 목 아래로 내려온 거리, "width": 폭(m), "height": 높이, "back": 뒷면도?}
    faces = 윗옷 면 번호들 (없으면 UV 높이로 판단)
    """
    me = clothes.data
    base_uv = me.uv_layers[0].name
    mw = clothes.matrix_world
    pimg = bpy.data.images.load(print_path) if isinstance(print_path, str) else print_path
    aspect = pimg.size[0] / max(1, pimg.size[1])

    neck = bone_head(rig, "neck01")
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uvl = bm.loops.layers.uv[base_uv]
    nmat = mw.to_3x3().inverted().transposed()

    def is_shirt(f):
        if faces is not None:
            return f.index in faces
        return sum(l[uvl].uv.y for l in f.loops) / len(f.loops) > SHIRT_V_MIN

    # 가슴 높이에서 앞면 폭 측정
    top = neck.z - 0.075
    probe_z = top - 0.12
    xs = [(mw @ v.co).x for f in bm.faces if is_shirt(f) for v in f.verts if abs((mw @ v.co).z - probe_z) < 0.03]
    width_avail = (max(xs) - min(xs)) if xs else 0.32
    box = min(0.27, 0.78 * width_avail)
    if aspect >= 1:
        w, h = box, box / aspect
    else:
        w, h = box * aspect, box
    back_too = True
    if place:
        top = neck.z - place.get("drop", 0.075)
        w = place.get("width", w)
        h = place.get("height", w / aspect)
        back_too = place.get("back", True)
    cx = place.get("x", 0.0) if place else 0.0
    x0, z0 = cx - w / 2, top - h

    puv = bm.loops.layers.uv.new("PrintUV")
    front_n = back_n = 0
    for f in bm.faces:
        n = (nmat @ f.normal).normalized()
        side = 0
        if is_shirt(f):
            if n.y < -0.3:
                side = 1
            elif n.y > 0.3 and back_too:
                side = -1
        for l in f.loops:
            if side == 0:
                l[puv].uv = (-5.0, -5.0)
                continue
            p = mw @ l.vert.co
            u = (p.x - x0) / w
            v = (p.z - z0) / h
            l[puv].uv = (u if side == 1 else 1.0 - u, v)
        front_n += side == 1
        back_n += side == -1
    bm.to_mesh(me)
    bm.free()
    me.update()
    log(f"shirt print {pimg.name}: {w:.3f} x {h:.3f} m at x {cx:+.3f}, faces front {front_n} back {back_n}")

    target = bpy.data.images.new("ClothesBaked", out_size, out_size, alpha=False)
    mat = bpy.data.materials.new("BakeClothes")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    N = nt.nodes.new
    uv1 = N("ShaderNodeUVMap"); uv1.uv_map = base_uv
    uv2 = N("ShaderNodeUVMap"); uv2.uv_map = "PrintUV"
    t_base = N("ShaderNodeTexImage"); t_base.image = base_img
    t_print = N("ShaderNodeTexImage"); t_print.image = pimg; t_print.extension = "CLIP"
    mix = N("ShaderNodeMixRGB")
    emit = N("ShaderNodeEmission")
    out = N("ShaderNodeOutputMaterial")
    t_target = N("ShaderNodeTexImage"); t_target.image = target
    L = nt.links.new
    L(uv1.outputs["UV"], t_base.inputs["Vector"])
    L(uv2.outputs["UV"], t_print.inputs["Vector"])
    L(t_print.outputs["Alpha"], mix.inputs[0])
    L(t_base.outputs["Color"], mix.inputs[1])
    L(t_print.outputs["Color"], mix.inputs[2])
    L(mix.outputs[0], emit.inputs["Color"])
    L(emit.outputs[0], out.inputs["Surface"])
    for n_ in nt.nodes:
        n_.select = False
    t_target.select = True
    nt.nodes.active = t_target
    me.materials.clear()
    me.materials.append(mat)
    select_only(clothes)
    bpy.ops.object.bake(type="EMIT", margin=8, use_clear=True, uv_layer=base_uv)
    log("clothes texture with print baked")
    return target


def bake_body(body, skin_img, out_size):
    me = body.data
    base_uv = me.uv_layers[0].name
    me.uv_layers.active = me.uv_layers[base_uv]
    photo = bpy.data.images.load(os.path.join(OUT, f"face_projection_{C['face']}.png"))
    target = bpy.data.images.new("BodyBaked", out_size, out_size, alpha=False)

    mat = bpy.data.materials.new("BakeBody")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    N = nt.nodes.new
    uv1 = N("ShaderNodeUVMap"); uv1.uv_map = base_uv
    uv2 = N("ShaderNodeUVMap"); uv2.uv_map = "FaceProj"
    t_skin = N("ShaderNodeTexImage"); t_skin.image = skin_img
    t_photo = N("ShaderNodeTexImage"); t_photo.image = photo; t_photo.extension = "EXTEND"
    views = []
    for k, vname in enumerate(C.get("views", [])):
        uvn = N("ShaderNodeUVMap"); uvn.uv_map = f"View{k}"
        tv = N("ShaderNodeTexImage"); tv.extension = "EXTEND"
        tv.image = bpy.data.images.load(os.path.join(OUT, f"face_projection_{vname}.png"))
        av = N("ShaderNodeAttribute"); av.attribute_name = f"ViewW{k}"
        views.append((uvn, tv, av, N("ShaderNodeMixRGB")))
    a_face = N("ShaderNodeAttribute"); a_face.attribute_name = "FaceW"
    a_hair = N("ShaderNodeAttribute"); a_hair.attribute_name = "HairW"
    noise = N("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 260.0; noise.inputs["Detail"].default_value = 3.0
    tc = N("ShaderNodeTexCoord")
    hair_rgb = srgb_to_lin(np.array(FACE["hair_rgb"]) / 255.0)
    hair_col = N("ShaderNodeRGB"); hair_col.outputs[0].default_value = (*hair_rgb, 1.0)
    hair_mul = N("ShaderNodeMixRGB"); hair_mul.blend_type = "MULTIPLY"; hair_mul.inputs[0].default_value = 0.6
    tile_path = os.path.join(OUT, f"face_hairtile_{C['face']}.png")
    hair_tile = None
    if os.path.exists(tile_path):
        # 사진의 곱슬머리 무늬를 정수리/옆/뒤에 상자 투영 (한 장이 약 7cm)
        hair_tile = N("ShaderNodeTexImage")
        hair_tile.image = bpy.data.images.load(tile_path)
        hair_tile.projection = "BOX"
        hair_tile.projection_blend = 0.35
        hair_map = N("ShaderNodeMapping")
        ts = FACE.get("hair_tile_m", 0.07)
        hair_map.inputs["Scale"].default_value = (1 / ts, 1 / ts, 1 / ts)
    mix_hair = N("ShaderNodeMixRGB")
    mix_face = N("ShaderNodeMixRGB")
    emit = N("ShaderNodeEmission")
    out = N("ShaderNodeOutputMaterial")
    t_target = N("ShaderNodeTexImage"); t_target.image = target
    L = nt.links.new
    L(uv1.outputs["UV"], t_skin.inputs["Vector"])
    L(uv2.outputs["UV"], t_photo.inputs["Vector"])
    L(tc.outputs["Object"], noise.inputs["Vector"])
    L(hair_col.outputs[0], hair_mul.inputs[1])
    L(noise.outputs["Color"], hair_mul.inputs[2])
    L(a_hair.outputs["Fac"], mix_hair.inputs[0])
    L(t_skin.outputs["Color"], mix_hair.inputs[1])
    if hair_tile is not None:
        L(tc.outputs["Object"], hair_map.inputs["Vector"])
        L(hair_map.outputs["Vector"], hair_tile.inputs["Vector"])
        L(hair_tile.outputs["Color"], mix_hair.inputs[2])
    else:
        L(hair_mul.outputs[0], mix_hair.inputs[2])
    L(a_face.outputs["Fac"], mix_face.inputs[0])
    # 피부/머리색 -> (옆모습 사진들) -> (정면 사진)
    prev = mix_hair.outputs[0]
    for uvn, tv, av, mx in views:
        L(uvn.outputs["UV"], tv.inputs["Vector"])
        L(av.outputs["Fac"], mx.inputs[0])
        L(prev, mx.inputs[1])
        L(tv.outputs["Color"], mx.inputs[2])
        prev = mx.outputs[0]
    L(prev, mix_face.inputs[1])
    L(t_photo.outputs["Color"], mix_face.inputs[2])
    L(mix_face.outputs[0], emit.inputs["Color"])
    L(emit.outputs[0], out.inputs["Surface"])
    for n_ in nt.nodes:
        n_.select = False
    t_target.select = True
    nt.nodes.active = t_target

    me.materials.clear()
    me.materials.append(mat)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 4
    scene.render.bake.margin = 16
    select_only(body)
    bpy.ops.object.bake(type="EMIT", margin=16, use_clear=True, uv_layer=base_uv)
    log("body texture baked")
    return target


def save_image(img, path, fmt="PNG", size=None, quality=92):
    """이미지를 저장. size 가 주어지면 numpy 로 평균 축소 (생성된 이미지의 copy/scale 은 결과가 깨질 수 있음)"""
    if size and img.size[0] != size:
        a = image_to_np(img)
        f = img.size[0] // size
        a = a.reshape(size, f, size, f, 4).mean(axis=(1, 3))
        tmp = bpy.data.images.new(img.name + "_scaled", size, size, alpha=False)
        tmp.pixels.foreach_set(a.astype(np.float32).ravel())
        img = tmp
    scene = bpy.context.scene
    scene.render.image_settings.file_format = fmt
    scene.render.image_settings.color_mode = "RGB"
    if fmt == "JPEG":
        scene.render.image_settings.quality = quality
    img.save_render(path, scene=scene)


def preview_material(name, img):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = img
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.7
    return mat


# ------------------------------------------------------------------ 6. 내보내기
def to_unity(v, s):
    return (-v[0] * s, v[2] * s, -v[1] * s)


def export_model(rig, parts, path, scale):
    """
    jeongmonster_model.bin (리틀엔디언)
      "JMON" int32 version=1
      int32 boneCount, [string name, int32 parent, float3 position]
      int32 vertexCount, [float3 pos, float3 normal, float2 uv, int32x4 bone, float32x4 weight]
      int32 submeshCount, [string material, int32 indexCount, int32[] indices]
    """
    mh_bones = rig.data.bones
    name_to_idx = {b[0]: i for i, b in enumerate(BONES)}
    anchor = {b[2]: b[0] for b in BONES}

    def reduced(mh_name):
        b = mh_bones.get(mh_name)
        while b is not None:
            if b.name in anchor:
                return name_to_idx[anchor[b.name]]
            b = b.parent
        return None

    verts, normals, uvs, bidx, bw = [], [], [], [], []
    submeshes = []
    deps = bpy.context.evaluated_depsgraph_get()
    for obj, mat_name in parts:
        ev = obj.evaluated_get(deps)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        uvd = me.uv_layers[0].data
        cn = me.corner_normals
        groups = {g.index: reduced(g.name) for g in obj.vertex_groups}
        vweights = []
        for v in me.vertices:
            acc = {}
            for g in v.groups:
                r = groups.get(g.group)
                if r is not None and g.weight > 0:
                    acc[r] = acc.get(r, 0.0) + g.weight
            top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]
            tot = sum(w for _, w in top)
            if tot <= 0:
                top, tot = [(name_to_idx["Hips"], 1.0)], 1.0
            top = [(i, w / tot) for i, w in top] + [(0, 0.0)] * (4 - len(top))
            vweights.append(top)
        mw = obj.matrix_world
        nmat = mw.to_3x3().inverted().transposed()
        lookup = {}
        idx = []
        for tri in me.loop_triangles:
            tri_idx = []
            for li in tri.loops:
                vi = me.loops[li].vertex_index
                uv = tuple(round(c, 5) for c in uvd[li].uv)
                nn = (nmat @ Vector(cn[li].vector)).normalized()
                nk = (round(nn.x, 3), round(nn.y, 3), round(nn.z, 3))
                key = (vi, uv, nk)
                k = lookup.get(key)
                if k is None:
                    k = len(verts)
                    lookup[key] = k
                    p = mw @ me.vertices[vi].co
                    verts.append(to_unity(p, scale))
                    normals.append(to_unity(nn, 1.0))
                    uvs.append(uv)
                    bidx.append([i for i, _ in vweights[vi]])
                    bw.append([w for _, w in vweights[vi]])
                tri_idx.append(k)
            idx += [tri_idx[0], tri_idx[2], tri_idx[1]]  # 좌표계 반전 -> 감기 순서 반전
        submeshes.append((mat_name, idx))
        ev.to_mesh_clear()

    def wstr(f, s):
        b = s.encode("utf-8")
        f.write(struct.pack("<i", len(b)))
        f.write(b)

    with open(path, "wb") as f:
        f.write(b"JMON")
        f.write(struct.pack("<i", 1))
        f.write(struct.pack("<i", len(BONES)))
        for name, parent, mh in BONES:
            wstr(f, name)
            f.write(struct.pack("<i", name_to_idx[parent] if parent else -1))
            f.write(struct.pack("<3f", *to_unity(bone_head(rig, mh), scale)))
        f.write(struct.pack("<i", len(verts)))
        for i in range(len(verts)):
            f.write(struct.pack("<3f", *verts[i]))
            f.write(struct.pack("<3f", *normals[i]))
            f.write(struct.pack("<2f", *uvs[i]))
            f.write(struct.pack("<4i", *bidx[i]))
            f.write(struct.pack("<4f", *bw[i]))
        f.write(struct.pack("<i", len(submeshes)))
        for mat_name, idx in submeshes:
            wstr(f, mat_name)
            f.write(struct.pack("<i", len(idx)))
            f.write(struct.pack(f"<{len(idx)}i", *idx))
    log(f"exported {len(verts)} verts, {sum(len(i) for _, i in submeshes) // 3} tris, {len(BONES)} bones")


# ------------------------------------------------------------------ 미리보기
def render_previews(objs, height):
    from mathutils import Euler  # noqa
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"   # 텍스처 색 그대로 (AgX 는 색이 바래 보임)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 720
    scene.render.resolution_y = 960
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.quality = 88
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.03, 0.032, 0.035, 1)
    scene.world = world
    made = []

    def light(name, loc, energy, size):
        l = bpy.data.lights.new(name, "AREA")
        l.energy = energy
        l.size = size
        o = bpy.data.objects.new(name, l)
        o.location = loc
        scene.collection.objects.link(o)
        o.rotation_euler = (Vector(loc) - Vector((0, 0, height * 0.6))).to_track_quat("Z", "Y").to_euler()
        made.append(o)

    light("Key", (1.4, -2.2, 2.0), 260, 1.2)
    light("Fill", (-2.0, -1.2, 1.2), 70, 2.0)
    light("Rim", (0.5, 2.0, 2.2), 160, 1.0)
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    made.append(co)
    head_z = height * 0.9
    for name, pos, tgt, lens in (("front", (0, -3.2, height * 0.55), height * 0.5, 50),
                                 ("three_quarter", (2.1, -2.4, height * 0.75), height * 0.5, 50),
                                 ("face", (0.25, -0.85, head_z + 0.02), head_z, 60),
                                 ("face_low", (-0.25, -0.55, head_z - 0.25), head_z, 40),
                                 ("face_front", (0.0, -2.2, head_z - 0.02), head_z - 0.03, 150)):   # 사진처럼 멀리서 정면
        cam.lens = lens
        co.location = pos
        co.rotation_euler = (co.location - Vector((0, 0, tgt))).to_track_quat("Z", "Y").to_euler()
        scene.render.filepath = os.path.join(OUT, f"{C['preview']}{name}.jpg")
        bpy.ops.render.render(write_still=True)
    for o in made:
        bpy.data.objects.remove(o)


def face_preview(out_dir, rig, shape_only=False):
    """투영 머티리얼(발광)로 얼굴만 빠르게 렌더: 정면 / 사진 카메라 쪽(아래) / 3/4."""
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    if shape_only:                          # 표정/형태만 보기: 회색 재질 + 조명
        body = bpy.data.objects["Body"]
        mat = bpy.data.materials.new("Gray")
        body.data.materials.clear()
        body.data.materials.append(mat)
        sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
        sun.data.energy = 4.0
        sun.rotation_euler = (math.radians(50), math.radians(-25), math.radians(15))
        scene.collection.objects.link(sun)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 8
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 480
    scene.render.resolution_y = 480
    scene.render.image_settings.file_format = "JPEG"
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.03, 0.032, 0.035, 1)
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    eye_z = (eye_world(rig, "L").z + eye_world(rig, "R").z) / 2
    tgt = Vector((0, -0.08, eye_z - 0.04))
    shots = [("front", (0, -0.6, 0.0), 60), ("low", (-0.12, -0.42, -0.2), 45),
             ("side", (0.42, -0.42, 0.04), 55), ("side_r", (-0.5, -0.3, 0.04), 55)]
    if os.environ.get("JM_EARS"):            # (개발용) 귀 쪽 가까이
        shots = [("ear_l", (0.55, -0.12, 0.02), 85), ("ear_r", (-0.55, -0.12, 0.02), 85)]
    for name, off, lens in shots:
        cam.lens = lens
        co.location = tgt + Vector(off)
        co.rotation_euler = (co.location - tgt).to_track_quat("Z", "Y").to_euler()
        scene.render.filepath = os.path.join(out_dir, f"facepv_{C['face']}_{name}.jpg")
        bpy.ops.render.render(write_still=True)


# ------------------------------------------------------------------ main
def main():
    global C, FACE
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    name = argv[argv.index("--character") + 1] if "--character" in argv else "jeong"
    C = dict(CHARACTERS[name])
    with open(os.path.join(OUT, f"face_info_{C['face']}.json")) as f:
        FACE = json.load(f)
    title = C["title"]
    log("building", title)

    os.makedirs(ASSETS, exist_ok=True)
    body, rig, clothes, data = create_human()
    meshes = [body] + clothes
    pose_and_freeze(body, rig, meshes)
    rebuild_eye_surfaces(body, rig)
    if C.get("fill_mouth"):
        fill_mouth(body, rig)
    inflate_scalp(body, rig)
    fit_head_to_photo(body, rig)
    fit_face_shape_to_photos(body, rig)
    lm_mesh, keys, co, nrm = project_face(body, rig)
    if "--measure" in argv:                 # (개발용) 머리 정면 윤곽을 눈 사이 거리 단위로 출력
        measure_head(body, rig, lm_mesh, co)
        return
    if "--view-silhouettes" in argv:        # (개발용) 옆모습 사진 카메라로 실루엣 렌더
        render_view_silhouettes(body, argv[argv.index("--view-silhouettes") + 1])
        return
    if "--silhouette" in argv:              # (개발용) 사진과 같은 틀로 정면 실루엣 렌더 (사진 위에 겹쳐 비교)
        render_silhouette(body, rig, lm_mesh, argv[argv.index("--silhouette") + 1])
        return
    glasses = build_glasses(body, rig, lm_mesh, keys, co, nrm)

    skin = make_skin_texture(data)
    if "--face-preview" in argv:            # 얼굴 투영 빠른 확인: 굽지 않고 투영 머티리얼 그대로 얼굴만 렌더
        bake_body(body, skin, 64)
        face_preview(argv[argv.index("--face-preview") + 1], rig, "--shape-only" in argv)
        if "--view-renders" in argv:        # (개발용) 옆모습 사진을 찍은 카메라 그대로 (사진과 나란히 비교)
            render_view_cams(argv[argv.index("--face-preview") + 1])
        return
    baked = bake_body(body, skin, SKIN_TEX_SIZE)
    faces = None
    if C.get("clothes"):                     # 긴팔 윗옷 (후드티 색)
        cloth_base, faces = make_suit_texture(data, clothes[0], rig, C["shirt"])
    else:
        cloth_base = make_clothes_texture(data, C["shirt"])
    if C.get("print"):
        cloth_img = bake_clothes_print(clothes[0], rig, cloth_base, os.path.join(ROOT, "source", C["print"]))
    else:
        cloth_img = cloth_base               # 그림 없는 티셔츠
    for pr in C.get("prints", []):           # 작은 인쇄/지퍼 (차례로 덧입힘)
        if pr.get("zipper"):
            cloth_img = bake_clothes_print(clothes[0], rig, cloth_img, zipper_image(),
                                           place={"x": 0.0, "drop": -0.03, "width": 0.012, "height": 0.6, "back": False},
                                           faces=faces)
        else:
            cloth_img = bake_clothes_print(clothes[0], rig, cloth_img, os.path.join(ROOT, "source", pr["src"]),
                                           place=pr, faces=faces)
    shoes_img = bpy.data.images.load(os.path.join(data, "clothes/shoes05/shoes05_diffuse.png"))

    low = title.lower()
    save_image(baked, os.path.join(OUT, f"{low}_skin.png"))
    save_image(cloth_img, os.path.join(OUT, f"{low}_clothes.png"))
    save_image(baked, os.path.join(ASSETS, C["tex"]["skin"]), "JPEG", 2048, 90)
    save_image(cloth_img, os.path.join(ASSETS, C["tex"]["clothes"]), "JPEG", 1024, 88)
    if C["tex"]["shoes"]:
        save_image(shoes_img, os.path.join(ASSETS, C["tex"]["shoes"]), "JPEG", 512, 88)

    # 미리보기/편집용 머티리얼
    for obj, img, mname in ((body, baked, "Skin"), (clothes[0], cloth_img, "Clothes"), (clothes[1], shoes_img, "Shoes")):
        obj.data.materials.clear()
        obj.data.materials.append(preview_material(mname, img))

    height = max((o.matrix_world @ Vector(c)).z for o in meshes for c in o.bound_box)
    scale = TARGET_HEIGHT / height
    log(f"original height {height:.3f} m -> scale {scale:.3f}")
    parts = [(body, "Skin"), (clothes[0], "Clothes"), (clothes[1], "Shoes")]
    for g in glasses:
        parts.append((g, g.name))
        meshes.append(g)
    export_model(rig, parts, os.path.join(ASSETS, C["model"]), scale)

    for m in meshes:
        mod = m.modifiers.new("Armature", "ARMATURE")
        mod.object = rig
        if m.parent is None:                 # (안경) 리그를 줄일 때 같이 줄도록
            mw = m.matrix_world.copy()
            m.parent = rig
            m.matrix_world = mw
    rig.scale = (scale, scale, scale)
    bpy.context.view_layer.update()

    if "--render" in argv:
        render_previews(meshes, TARGET_HEIGHT)

    # 구운(생성된) 이미지를 저장해 둔 PNG 파일로 바꿔 연결 -> .blend 패킹 / FBX 텍스처 포함이 되도록
    for img, fname in ((baked, f"{low}_skin.png"), (cloth_img, f"{low}_clothes.png")):
        img.filepath_raw = os.path.join(OUT, fname)
        img.file_format = "PNG"
        img.source = "FILE"
        img.reload()
    # 안 쓰는 데이터(원래 MakeHuman 머티리얼/텍스처) 정리 후 텍스처를 .blend 안에 넣어서 다른 PC 에서도 바로 열리게
    bpy.data.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    for img in bpy.data.images:
        if img.packed_file is None and img.type == "IMAGE" and img.name not in ("Render Result", "Viewer Node"):
            try:
                img.pack()
            except RuntimeError as e:
                log("could not pack", img.name, e)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"{title}.blend"), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f"{title}.glb"), export_format="GLB")
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"{title}.fbx"), path_mode="COPY", embed_textures=True,
                             add_leaf_bones=False)
    log("done")


main()
