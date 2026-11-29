"""
괴물 모델 빌드 (Blender 4.2+ / MPFB2 확장 필요, 헤드리스 실행)

  blender -b -P Blender/tools/build_monster.py -- --character jeong [--render]
  blender -b -P Blender/tools/build_monster.py -- --character yang  [--render]

  얼굴 투영만 빠르게 확인 (몇 초, 굽기/내보내기 없음):
  blender -b -P Blender/tools/build_monster.py -- --character yang --face-preview <폴더> [--shape-only]

캐릭터별 설정은 아래 CHARACTERS (체형, 표정, 얼굴 사진, 티셔츠 색, 티셔츠 앞뒤 인쇄 사진, 출력 파일 이름).

준비물
  - MPFB2 확장 설치 + MakeHuman CC0 system assets (README 참고)
  - python3 Blender/tools/make_face_texture.py 를 먼저 실행 (캐릭터별 얼굴 투영 이미지/특징점)

하는 일
  1. MakeHuman 으로 사실적인 남성 인체 생성 (리그 + 검은 티셔츠/청바지/운동화)
  2. 팔을 내리고 턱을 벌린 자세를 기본 자세로 굳힘 (사진 속 웃는 입 모양에 맞춤).
     캐릭터에 "expression" 이 있으면 MakeHuman 표정(입꼬리 올림, 눈 가늘게 등)도 함께 굳힘
  3. 눈 구멍을 메우고(캐릭터에 "fill_mouth" 가 있으면 벌린 입 안도 메워 사진 속 이가 보이게),
     정수리 쪽을 부풀려 머리숱 볼륨을 만듦
  4. 사진의 눈/코/입/턱 특징점을 3D 머리의 같은 위치에 맞춰(Thin Plate Spline) 얼굴을 투영,
     피부 텍스처에 구워 넣음 (Cycles bake). 각도가 심한 사진은 make_face_texture.py 가 미리 정면 얼굴로 펴 둔다.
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
        "face": "jeong",                     # face_info_jeong.json / face_projection_jeong.png
        "jaw_open": 13.0,                    # 사진처럼 웃으며 벌린 입
        "macro": {"gender": 1.0, "age": 0.42, "muscle": 0.3, "weight": 0.32, "proportions": 0.55, "height": 0.45,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "shirt": "black",
        "print": "shirt_jeong.jpg",          # 티셔츠 앞/뒤 인쇄 (Jeongmonster.jpg)
        "model": "jeongmonster_model.bin",
        "tex": {"skin": "skin.jpg", "clothes": "clothes.jpg", "shoes": "shoes.jpg"},
        "preview": "preview_",
    },
    "yang": {
        "title": "Yangmonster",
        "face": "yang",
        "jaw_open": 9.0,
        "expression": {"mouth-corner-puller": 1.0, "eye-left-slit": 0.6, "eye-right-slit": 0.6},
        "tps_exclude": ["head_top", "temple_r", "temple_l"],   # (정면화한 사진에는 관자놀이/정수리 점이 없음)
        "fill_mouth": True,                  # 입 안을 메워서 사진 속 이가 보이게
        "hair_from_eye": 0.025,              # 눈높이 + 2.5 cm 위로는 머리카락 (사진은 앞머리까지만 덮음)
        "front_range": (-0.2, 0.3),          # 정면화한 얼굴은 옆쪽까지 깨끗하므로 사진을 더 넓게 씀
        # 살짝 마른 체형
        "macro": {"gender": 1.0, "age": 0.45, "muscle": 0.22, "weight": 0.1, "proportions": 0.6, "height": 0.5,
                  "cupsize": 0.5, "firmness": 0.5, "race": {"asian": 1.0, "caucasian": 0.0, "african": 0.0}},
        "shirt": "white",
        "print": "shirt_yang.jpg",           # Yangmonster.jpg
        "model": "yangmonster_model.bin",
        "tex": {"skin": "yang_skin.jpg", "clothes": "yang_clothes.jpg", "shoes": None},  # 신발은 공용 shoes.jpg
        "preview": "preview_yang_",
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
    rig = HumanService.add_builtin_rig(body, "default_no_toes", import_weights=True)
    data = LocationService.get_user_data()
    clothes = []
    for rel in CLOTHES:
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
        aim_bone(rig, f"upperarm01.{side}", f"lowerarm01.{side}", (s * 0.16, 0.03, -1.0))
        aim_bone(rig, f"lowerarm01.{side}", f"wrist.{side}", (s * 0.10, -0.22, -1.0))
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
    center = bm.verts.new(Vector((0.0, y_front + 0.007, z_mid)))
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
        elif C.get("hair_from_eye") is not None and z > eye_z + C["hair_from_eye"]:
            hair.add(v)                       # 이마 위쪽 (정면화한 사진은 이마 위까지만 덮으므로)
    dist = geodesic_distance_from_boundary(bm, hair)
    hair_w = {}
    for v in hair:
        t = min(1.0, dist.get(v, 0.0) / 0.028)
        t = t * t * (3 - 2 * t)
        hair_w[v.index] = t
        n = v.normal
        front = min(1.0, max(0.0, (v.co.y + 0.105) / 0.05))   # 이마 앞쪽은 덜 부풀림
        top = 0.65 + 0.35 * max(0.0, n.z)
        lump = 0.75 + 0.35 * hash_noise(v.co, 40.0)
        v.co += n * (HAIR_VOLUME * t * lump * top * (0.25 + 0.75 * front))
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()
    w = np.zeros(len(me.vertices), np.float32)
    for i, t in hair_w.items():
        w[i] = 0.4 + 0.6 * t
    attr = me.attributes.new("HairW", "FLOAT", "POINT")
    attr.data.foreach_set("value", w)
    log("hair verts:", len(hair))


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
    eye_l, eye_r = bone_head(rig, "eye.L"), bone_head(rig, "eye.R")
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
    # 귀 중심, 눈꺼풀 구멍(앞쪽 테두리)의 중심/안쪽/바깥쪽 꼬리
    for side, sign in (("r", -1), ("l", 1)):
        m = ears & (np.sign(x) == sign)
        lm[f"ear_{side}"] = co[m].mean(axis=0)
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

    # 입술: 가운데 세로선에서 벌어진 틈(윗입술 아래 끝 / 아랫입술 위 끝), 입꼬리까지 1/3 지점의 입술 위/아래 윤곽
    front_lip = lips & (y < lip_top[1] + 0.012)
    cz = np.sort(z[front_lip & (np.abs(x) < 0.004)])
    if len(cz) > 2:
        gaps = np.diff(cz)
        g = int(np.argmax(gaps))
        lm["stomion_bot"] = np.array([0.0, lip_bottom[1], cz[g]])
        lm["stomion_top"] = np.array([0.0, lip_top[1], cz[g + 1]])
    # 이마 위 끝(앞머리 선): 눈높이에서 위로 얼굴 크기에 비례한 거리 (MediaPipe 표준 얼굴의 10번 점과 같은 비율)
    eye_w = abs(lm["eye_l_out"][0] - lm["eye_r_out"][0]) if "eye_l_out" in lm else 0.079
    lm["forehead_top"] = np.array([0.0, nose[1] + 0.04, eye_z + 5.6 / 8.9 * eye_w])
    return {k: np.array(v, np.float64) for k, v in lm.items()}, chin


def load_gray(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    a = px.reshape(h, w, 4)[::-1, :, 0].copy()  # 위쪽이 0행이 되도록
    bpy.data.images.remove(img)
    return a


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
    f0, f1 = C.get("front_range", (0.05, 0.42))
    f_front = smoothstep(f0, f1, facing)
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
    log("face projected; landmarks used:", len(keys))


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


def bake_clothes_print(clothes, rig, base_img, print_path, out_size=2048):
    """
    티셔츠 앞면/뒷면에 사진을 인쇄해서 옷 텍스처에 굽는다.
    가슴 위쪽(목 아래)에 사진 비율 그대로, 가슴 폭의 약 78% 크기. 뒷면은 뒤에서 봤을 때 바르게 보이도록 좌우 반전.
    """
    me = clothes.data
    base_uv = me.uv_layers[0].name
    mw = clothes.matrix_world
    pimg = bpy.data.images.load(print_path)
    aspect = pimg.size[0] / max(1, pimg.size[1])

    neck = bone_head(rig, "neck01")
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uvl = bm.loops.layers.uv[base_uv]
    nmat = mw.to_3x3().inverted().transposed()

    def is_shirt(f):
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
    cx, x0, z0 = 0.0, -w / 2, top - h

    puv = bm.loops.layers.uv.new("PrintUV")
    front_n = back_n = 0
    for f in bm.faces:
        n = (nmat @ f.normal).normalized()
        side = 0
        if is_shirt(f):
            if n.y < -0.3:
                side = 1
            elif n.y > 0.3:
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
    log(f"shirt print {os.path.basename(print_path)}: {w:.2f} x {h:.2f} m, faces front {front_n} back {back_n}")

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
    a_face = N("ShaderNodeAttribute"); a_face.attribute_name = "FaceW"
    a_hair = N("ShaderNodeAttribute"); a_hair.attribute_name = "HairW"
    noise = N("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 260.0; noise.inputs["Detail"].default_value = 3.0
    tc = N("ShaderNodeTexCoord")
    hair_rgb = srgb_to_lin(np.array(FACE["hair_rgb"]) / 255.0)
    hair_col = N("ShaderNodeRGB"); hair_col.outputs[0].default_value = (*hair_rgb, 1.0)
    hair_mul = N("ShaderNodeMixRGB"); hair_mul.blend_type = "MULTIPLY"; hair_mul.inputs[0].default_value = 0.6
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
    L(hair_mul.outputs[0], mix_hair.inputs[2])
    L(a_face.outputs["Fac"], mix_face.inputs[0])
    L(mix_hair.outputs[0], mix_face.inputs[1])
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
                                 ("face_low", (-0.25, -0.55, head_z - 0.25), head_z, 40)):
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
    eye_z = (bone_head(rig, "eye.L").z + bone_head(rig, "eye.R").z) / 2
    tgt = Vector((0, -0.08, eye_z - 0.04))
    for name, off, lens in (("front", (0, -0.6, 0.0), 60), ("low", (-0.12, -0.42, -0.2), 45),
                            ("side", (0.42, -0.42, 0.04), 55)):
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
    project_face(body, rig)

    skin = make_skin_texture(data)
    if "--face-preview" in argv:            # 얼굴 투영 빠른 확인: 굽지 않고 투영 머티리얼 그대로 얼굴만 렌더
        bake_body(body, skin, 64)
        face_preview(argv[argv.index("--face-preview") + 1], rig, "--shape-only" in argv)
        return
    baked = bake_body(body, skin, SKIN_TEX_SIZE)
    cloth_base = make_clothes_texture(data, C["shirt"])
    cloth_img = bake_clothes_print(clothes[0], rig, cloth_base, os.path.join(ROOT, "source", C["print"]))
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
    export_model(rig, [(body, "Skin"), (clothes[0], "Clothes"), (clothes[1], "Shoes")],
                 os.path.join(ASSETS, C["model"]), scale)

    for m in meshes:
        mod = m.modifiers.new("Armature", "ARMATURE")
        mod.object = rig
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
