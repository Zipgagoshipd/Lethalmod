"""
얼굴 사진 -> 3D 머리에 투영할 이미지 준비 (캐릭터별)

  python3 Blender/tools/make_face_texture.py            # 모든 캐릭터
  python3 Blender/tools/make_face_texture.py yang       # 한 캐릭터만

캐릭터마다 (PROFILES)
  입력 : Blender/source/<src>                    (얼굴 사진)
  출력 : Blender/output/face_projection_<이름>.png  (배경을 머리카락 색으로 채운 사진, 머리 정면 투영용)
         Blender/output/face_head_alpha_<이름>.png  (사진<->피부 텍스처 섞는 비율. 턱 아래는 제외)
         Blender/output/face_info_<이름>.json       (머리카락/피부 대표색 + 얼굴 특징점 좌표)
         Blender/output/face_mask_debug_<이름>.png  (배경 제거 결과 + 특징점 확인용)

얼굴 특징점(landmarks)은 사진 픽셀 좌표이고, build_monster.py 가 MakeHuman 머리의 같은 특징점과
짝지어 사진을 휘어서(Thin Plate Spline) 정확히 입힌다. 사진을 바꾸면 이 좌표들을 다시 찍어주면 된다.
_r = 사진 속 사람의 오른쪽(= 보는 사람 기준 왼쪽), _l = 사람의 왼쪽

필요 패키지: pip install opencv-python-headless numpy pillow scipy
"""
import json
import os
import sys

import cv2
import numpy as np
from scipy import ndimage

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "output")

PROFILES = {
    "jeong": {
        "src": "face_crop.jpg",
        "landmarks": {
            "eye_r": (544, 772), "eye_l": (958, 750), "nose_tip": (790, 905),
            "mouth_r": (644, 1137), "mouth_l": (944, 1119), "lip_top": (787, 1037), "lip_bottom": (800, 1287),
            "chin": (806, 1444), "cheek_r": (330, 880), "cheek_l": (1112, 880), "jaw_r": (420, 1250),
            "jaw_l": (1050, 1250), "temple_r": (130, 640), "temple_l": (1235, 630), "head_top": (660, 95),
        },
        # GrabCut 씨앗: (중심, 반지름) 타원. pr_fg = 아마도 머리, fg = 확실히 머리, core = 배경색 규칙 무시 영역
        "pr_fg": ((715, 760), (605, 720)),
        "fg": [((700, 860), (330, 500))],
        "core": ((700, 900), (300, 460)),
        "bg_rects": [],
        "bright_rows": 500,          # 이 줄보다 위의 아주 밝은 픽셀 = 하늘/구름
        "hair_box": (120, 420, 300, 1000),   # y0, y1, x0, x1
        "skin_boxes": [(980, 1080, 380, 560), (1320, 1400, 700, 900)],
    },
    "yang": {
        # 사용자가 다시 보내준 젊을 때 정면 사진: 바가지 머리, 입 다문 무표정 (천장/사무실 배경)
        "src": "yang_face_young.jpg",
        "landmarks": {
            "eye_r": (351, 899), "eye_l": (705, 934), "nose_tip": (517, 1142),
            "mouth_r": (342, 1287), "mouth_l": (651, 1300), "lip_top": (509, 1271), "lip_bottom": (522, 1354),
            "chin": (522, 1465), "cheek_r": (142, 1080), "cheek_l": (900, 1080), "jaw_r": (217, 1358),
            "jaw_l": (817, 1358), "temple_r": (15, 773), "temple_l": (1045, 773), "head_top": (550, 103),
            # 눈 양 끝과 눈꺼풀 가운데 (눈을 정확히 맞추려고)
            "eye_r_out": (284, 895), "eye_r_in": (433, 934), "eye_l_in": (634, 949), "eye_l_out": (773, 934),
            "eye_r_top": (351, 874), "eye_r_bot": (351, 920), "eye_l_top": (705, 920), "eye_l_bot": (705, 952),
        },
        "pr_fg": ((540, 800), (540, 800)),
        "fg": [((520, 1050), (300, 380)), ((540, 450), (380, 280))],
        "core": ((520, 980), (330, 420)),
        # x0, y0, x1, y1: 위 양쪽 구석 = 천장, 오른쪽 턱 옆 = 흰 벽/문틀, 아래 = 옷깃
        "bg_rects": [(0, 0, 130, 190), (950, 0, 1080, 190), (870, 1150, 1080, 1600), (0, 1480, 1080, 1600)],
        "bright_rows": 600,          # 이 줄보다 위의 아주 밝은 픽셀 = 천장
        "alpha_erode": 41, "alpha_blur": 26,   # 볼 옆 경계(사진 <-> 피부 텍스처)를 넓게 섞음
        "hair_box": (150, 600, 250, 850),
        "skin_boxes": [(1040, 1120, 230, 380), (1040, 1120, 660, 790)],
    },
    "yang_side": {
        # 같은 사람의 3/4 옆모습 (실외, 오른쪽 얼굴/귀/옆머리). 머리 옆쪽에 입힌다 (build_monster.py 의 "side").
        "src": "yang_face_side.jpg",
        "landmarks": {
            "ear_r": (190, 730), "eye_r": (535, 735), "eye_r_out": (470, 712), "eye_r_in": (605, 750),
            "eye_l": (800, 765), "nose_tip": (720, 910), "mouth_r": (540, 1030), "mouth_l": (745, 1015),
            "lip_top": (650, 1015), "lip_bottom": (660, 1085), "chin": (640, 1165), "cheek_r": (270, 750),
            # 아래 셋은 잘라내는 선에만 씀 (build_monster 의 카메라 맞춤에는 안 씀)
            "jaw_r": (400, 1080), "jaw_l": (770, 1030), "cheek_l": (840, 860),
        },
        # 그늘진 턱/목은 빼고 귀/옆머리/윗볼만 쓴다: 귓불 아래 -> 입꼬리 높이 선 아래를 잘라냄
        "cut": [(0, 900), (330, 900), (560, 1000), (780, 960), (1080, 900)],
        "pr_fg": ((560, 620), (520, 620)),
        "fg": [((560, 420), (380, 260)), ((560, 880), (230, 240))],
        "core": ((560, 750), (300, 420)),
        "bg_rects": [(0, 0, 1080, 40), (0, 0, 60, 1300), (990, 0, 1080, 1300), (0, 1050, 300, 1300),
                     (880, 760, 1080, 1300)],
        "sky": True,                 # 파란 하늘/흰 구름 배경
        "bright_rows": 1300,
        "hair_box": (150, 500, 250, 850),
        "skin_boxes": [(800, 900, 330, 430), (950, 1000, 420, 520)],
        "match_colors_to": "yang",   # 정면 사진(실내)과 색이 맞도록 피부/머리색을 맞춤
    },
}


def segment_head(img, P):
    """GrabCut + 색상 규칙으로 머리(머리카락+얼굴+귀) 영역 마스크를 구한다."""
    h, w = img.shape[:2]
    mask = np.full((h, w), cv2.GC_PR_BGD, np.uint8)
    cv2.ellipse(mask, P["pr_fg"][0], P["pr_fg"][1], 0, 0, 360, cv2.GC_PR_FGD, -1)
    for c, r in P["fg"]:
        cv2.ellipse(mask, c, r, 0, 0, 360, cv2.GC_FGD, -1)
    for x0, y0, x1, y1 in P["bg_rects"]:
        mask[y0:y1, x0:x1] = cv2.GC_BGD
    b = 12
    mask[:b, :] = np.where(mask[:b, :] == cv2.GC_FGD, cv2.GC_FGD, cv2.GC_BGD)
    mask[:, :b] = cv2.GC_BGD
    mask[:, -b:] = cv2.GC_BGD

    bgd = np.zeros((1, 65), np.float64)
    fgd = np.zeros((1, 65), np.float64)
    cv2.grabCut(img, mask, None, bgd, fgd, 8, cv2.GC_INIT_WITH_MASK)
    fg = (mask == cv2.GC_FGD) | (mask == cv2.GC_PR_FGD)

    # 배경색(하늘/나무/펜스/천장) 픽셀 제거. 머리카락은 거의 검정, 피부는 R>G>B.
    f = img.astype(np.int16)
    B, G, R = f[..., 0], f[..., 1], f[..., 2]
    blue = (B > R + 30) & (B > 60)
    green = (G > R + 5) & (G > B + 12)
    gray = (np.abs(R - B) < 18) & (np.abs(R - G) < 18) & (np.minimum(np.minimum(R, G), B) > 150)  # 흰/회색 천장
    bright = gray & (np.arange(h)[:, None] < P["bright_rows"])
    if P.get("sky"):
        bright |= (B > 175) & (B > R + 35) & (G > 120)   # 밝은 파란 하늘 (하늘이 비친 어두운 머리카락은 남김)
    core = np.zeros((h, w), np.uint8)
    cv2.ellipse(core, P["core"][0], P["core"][1], 0, 0, 360, 1, -1)
    fg = (fg & ~(blue | green | bright)) | core.astype(bool)
    fg = fg.astype(np.uint8)

    fg = cv2.morphologyEx(fg, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
    n, labels, stats, _ = cv2.connectedComponentsWithStats(fg)
    if n > 1:
        biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        fg = (labels == biggest).astype(np.uint8)
    inv = (1 - fg).astype(np.uint8)
    n, labels, stats, _ = cv2.connectedComponentsWithStats(inv)
    for i in range(1, n):
        x, y, bw, bh, area = stats[i]
        touches_edge = x == 0 or y == 0 or x + bw >= w or y + bh >= h
        if area < P.get("fill_holes", 1500) and not touches_edge:
            fg[labels == i] = 1
    return fg


def match_colors(img, mask, P, ref_name):
    """
    이 사진의 색을 다른 프로필(ref_name) 사진에 맞춘다. 실외(햇빛)와 실내 사진을 한 머리에 같이 입힐 때 경계가 덜 보이게.
    밝기(Lab L)는 머리카락/피부 두 점으로 선형 대응, 색감(a, b)은 피부 평균 차이만큼 옮김.
    """
    R = PROFILES[ref_name]
    ref = cv2.imread(os.path.join(ROOT, "source", R["src"]), cv2.IMREAD_COLOR)

    def lab_px(im, boxes, dark=False):
        px = np.concatenate([im[y0:y1, x0:x1].reshape(-1, 3) for y0, y1, x0, x1 in boxes])
        if dark:
            px = px[px.astype(int).sum(1) < 150]
        return cv2.cvtColor(px.reshape(-1, 1, 3), cv2.COLOR_BGR2LAB).reshape(-1, 3).astype(np.float32)

    sk_s, sk_r = np.median(lab_px(img, P["skin_boxes"]), 0), np.median(lab_px(ref, R["skin_boxes"]), 0)
    hr_s, hr_r = np.median(lab_px(img, [P["hair_box"]], True), 0), np.median(lab_px(ref, [R["hair_box"]], True), 0)
    lab = cv2.cvtColor(img, cv2.COLOR_BGR2LAB).astype(np.float32)
    dark = np.clip((sk_s[0] - lab[..., 0]) / max(1.0, sk_s[0] - hr_s[0]), 0, 1)[..., None]   # 1 = 머리카락 쪽
    lab[..., 0] = (lab[..., 0] - hr_s[0]) / max(1.0, sk_s[0] - hr_s[0]) * (sk_r[0] - hr_r[0]) + hr_r[0]
    lab[..., 1:] += (sk_r[1:] - sk_s[1:]) * (1 - dark) + (hr_r[1:] - hr_s[1:]) * dark
    return cv2.cvtColor(lab.clip(0, 255).astype(np.uint8), cv2.COLOR_LAB2BGR)


def fill_outside(img, mask, hair_bgr):
    """마스크 바깥(배경)을 머리카락 색으로 채우고 경계를 부드럽게 섞는다."""
    h, w = img.shape[:2]
    fill = np.empty((h, w, 3), np.float32)
    fill[:] = hair_bgr
    rng = np.random.default_rng(3)
    streak = cv2.GaussianBlur(rng.normal(0, 1, (h, w)).astype(np.float32), (0, 0), sigmaX=1.2, sigmaY=9)
    fill += (streak * 12)[..., None]
    eroded = cv2.erode(mask, np.ones((7, 7), np.uint8))
    alpha = cv2.GaussianBlur(eroded.astype(np.float32), (0, 0), 4)[..., None]
    out = img.astype(np.float32) * alpha + fill * (1 - alpha)
    return out.clip(0, 255).astype(np.uint8)


def build(name, P):
    src = os.path.join(ROOT, "source", P["src"])
    img = cv2.imread(src, cv2.IMREAD_COLOR)
    if img is None:
        raise SystemExit(f"cannot read {src}")
    h, w = img.shape[:2]
    L = P["landmarks"]

    mask = segment_head(img, P)
    if P.get("match_colors_to"):
        img = match_colors(img, mask, P, P["match_colors_to"])

    y0, y1, x0, x1 = P["hair_box"]
    hair_region = np.zeros_like(mask)
    hair_region[y0:y1, x0:x1] = 1
    hair_px = img[(hair_region & mask).astype(bool)]
    hair_px = hair_px[hair_px.sum(axis=1) < 150]
    hair_bgr = tuple(int(c) for c in np.median(hair_px, axis=0)) if len(hair_px) else (20, 18, 18)
    skin_region = np.zeros_like(mask)
    for y0, y1, x0, x1 in P["skin_boxes"]:
        skin_region[y0:y1, x0:x1] = 1
    skin_bgr = tuple(int(c) for c in np.median(img[(skin_region & mask).astype(bool)], axis=0))

    filled = fill_outside(img, mask, hair_bgr)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_projection_{name}.png"), filled)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_mask_{name}.png"), mask * 255)
    # 사진 <-> 피부 텍스처 섞는 비율. 턱선 아래(목)는 그늘이 지므로 피부 텍스처를 쓰도록 잘라낸다.
    jaw_poly = np.array([(0, L["cheek_r"][1] + 60), (L["cheek_r"][0], L["cheek_r"][1] + 60), L["jaw_r"],
                         (int((L["jaw_r"][0] + L["chin"][0]) / 2), int((L["jaw_r"][1] + L["chin"][1]) / 2) + 40),
                         (L["chin"][0], L["chin"][1] + 10),
                         (int((L["jaw_l"][0] + L["chin"][0]) / 2), int((L["jaw_l"][1] + L["chin"][1]) / 2) + 40),
                         L["jaw_l"], (L["cheek_l"][0], L["cheek_l"][1] + 60), (w, L["cheek_l"][1] + 60),
                         (w, 0), (0, 0)], np.int32)
    if P.get("cut"):   # 직접 지정한 자르는 선 (그 위만 사용)
        jaw_poly = np.array(list(P["cut"]) + [(w, 0), (0, 0)], np.int32)
    above_jaw = np.zeros_like(mask)
    cv2.fillPoly(above_jaw, [jaw_poly], 1)
    er, bl = P.get("alpha_erode", 25), P.get("alpha_blur", 14)
    soft = cv2.GaussianBlur(cv2.erode(mask * above_jaw * 255, np.ones((er, er), np.uint8)), (0, 0), bl)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_alpha_{name}.png"), soft)

    dbg = filled.copy()
    dbg[mask == 0] = (dbg[mask == 0] * 0.35).astype(np.uint8)
    for lm, (x, y) in L.items():
        cv2.circle(dbg, (x, y), 9, (0, 255, 255), -1)
        cv2.putText(dbg, lm, (x + 12, y + 6), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (0, 255, 255), 2)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_mask_debug_{name}.png"), dbg)

    info = {
        "size": [w, h],
        "hair_rgb": [hair_bgr[2], hair_bgr[1], hair_bgr[0]],
        "skin_rgb": [skin_bgr[2], skin_bgr[1], skin_bgr[0]],
        "landmarks": {k: [float(x), float(y)] for k, (x, y) in L.items()},
    }
    with open(os.path.join(OUT_DIR, f"face_info_{name}.json"), "w") as f:
        json.dump(info, f, indent=2)
    print(name, "hair", info["hair_rgb"], "skin", info["skin_rgb"])


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    names = sys.argv[1:] or list(PROFILES)
    for name in names:
        build(name, PROFILES[name])


if __name__ == "__main__":
    main()
