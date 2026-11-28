"""
얼굴 사진 -> 3D 머리에 투영할 이미지 준비

입력 : Blender/source/face_crop.jpg      (사진에서 머리 부분만 잘라낸 이미지)
출력 : Blender/output/face_projection.png (배경을 머리카락 색으로 채운 사진, 머리 정면 투영용)
       Blender/output/face_head_mask.png  (사람 머리 영역 마스크, 255 = 머리)
       Blender/output/face_head_alpha.png (위 마스크를 부드럽게 만든 것, 투영 블렌딩용)
       Blender/output/face_info.json      (머리카락/피부 대표색 + 얼굴 특징점 좌표)
       Blender/output/face_mask_debug.png (배경 제거 결과 + 특징점 확인용)

얼굴 특징점(PHOTO_LANDMARKS)은 face_crop.jpg 픽셀 좌표이고, build_monster.py 가
MakeHuman 머리의 같은 특징점과 짝지어 사진을 휘어서(Thin Plate Spline) 정확히 입힌다.
다른 사진을 쓰려면 face_crop.jpg 를 바꾸고 이 좌표들을 다시 찍어주면 된다.

사용법: python3 Blender/tools/make_face_texture.py
필요 패키지: pip install opencv-python-headless numpy pillow scipy
"""
import json
import os

import cv2
import numpy as np
from scipy import ndimage

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "source", "face_crop.jpg")
OUT_DIR = os.path.join(ROOT, "output")

# 사진 속 얼굴 특징점 (face_crop.jpg 픽셀 좌표, 왼쪽 위 원점).
# _r = 사진 속 사람의 오른쪽(= 보는 사람 기준 왼쪽), _l = 사람의 왼쪽
PHOTO_LANDMARKS = {
    "eye_r": (544, 772),
    "eye_l": (958, 750),
    "nose_tip": (790, 905),
    "mouth_r": (644, 1137),
    "mouth_l": (944, 1119),
    "lip_top": (787, 1037),
    "lip_bottom": (800, 1287),
    "chin": (806, 1444),
    "cheek_r": (330, 880),
    "cheek_l": (1112, 880),
    "jaw_r": (420, 1250),
    "jaw_l": (1050, 1250),
    "temple_r": (130, 640),
    "temple_l": (1235, 630),
    "head_top": (660, 95),
}


def segment_head(img):
    """GrabCut + 색상 규칙으로 머리(머리카락+얼굴+귀) 영역 마스크를 구한다."""
    h, w = img.shape[:2]
    mask = np.full((h, w), cv2.GC_PR_BGD, np.uint8)
    cv2.ellipse(mask, (715, 760), (605, 720), 0, 0, 360, cv2.GC_PR_FGD, -1)
    cv2.ellipse(mask, (700, 860), (330, 500), 0, 0, 360, cv2.GC_FGD, -1)
    b = 12
    mask[:b, :] = cv2.GC_BGD
    mask[:, :b] = cv2.GC_BGD
    mask[:, -b:] = cv2.GC_BGD

    bgd = np.zeros((1, 65), np.float64)
    fgd = np.zeros((1, 65), np.float64)
    cv2.grabCut(img, mask, None, bgd, fgd, 8, cv2.GC_INIT_WITH_MASK)
    fg = (mask == cv2.GC_FGD) | (mask == cv2.GC_PR_FGD)

    # 배경색(하늘/나무/펜스) 픽셀 제거. 머리카락은 거의 검정, 피부는 R>G>B.
    f = img.astype(np.int16)
    B, G, R = f[..., 0], f[..., 1], f[..., 2]
    blue = (B > R + 30) & (B > 60)
    green = (G > R + 5) & (G > B + 12)
    cloud = (np.minimum(np.minimum(R, G), B) > 170) & (np.arange(h)[:, None] < 500)
    face_core = np.zeros((h, w), np.uint8)
    cv2.ellipse(face_core, (700, 900), (300, 460), 0, 0, 360, 1, -1)
    fg = (fg & ~(blue | green | cloud)) | face_core.astype(bool)
    fg = fg.astype(np.uint8)

    fg = cv2.morphologyEx(fg, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
    n, labels, stats, _ = cv2.connectedComponentsWithStats(fg)
    if n > 1:
        biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        fg = (labels == biggest).astype(np.uint8)
    inv = (1 - fg).astype(np.uint8)
    n, labels, stats, _ = cv2.connectedComponentsWithStats(inv)
    for i in range(1, n):
        if stats[i, cv2.CC_STAT_AREA] < 1500:
            fg[labels == i] = 1
    return fg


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


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    img = cv2.imread(SRC, cv2.IMREAD_COLOR)
    if img is None:
        raise SystemExit(f"cannot read {SRC}")
    h, w = img.shape[:2]

    mask = segment_head(img)

    hair_region = np.zeros_like(mask)
    hair_region[120:420, 300:1000] = 1
    hair_px = img[(hair_region & mask).astype(bool)]
    hair_px = hair_px[hair_px.sum(axis=1) < 150]
    hair_bgr = tuple(int(c) for c in np.median(hair_px, axis=0)) if len(hair_px) else (20, 18, 18)
    skin_region = np.zeros_like(mask)
    skin_region[980:1080, 380:560] = 1   # 왼쪽 볼
    skin_region[1320:1400, 700:900] = 1  # 턱
    skin_bgr = tuple(int(c) for c in np.median(img[(skin_region & mask).astype(bool)], axis=0))

    filled = fill_outside(img, mask, hair_bgr)
    cv2.imwrite(os.path.join(OUT_DIR, "face_projection.png"), filled)
    cv2.imwrite(os.path.join(OUT_DIR, "face_head_mask.png"), mask * 255)
    # 가장자리를 부드럽게 한 버전 (얼굴 사진 <-> 피부 텍스처 섞는 비율로 사용)
    # 턱선 아래(목)는 그늘이 져 있어서 사진 대신 피부 텍스처를 쓰도록 잘라낸다
    L = PHOTO_LANDMARKS
    jaw_poly = np.array([(0, L["cheek_r"][1] + 60), (L["cheek_r"][0], L["cheek_r"][1] + 60), L["jaw_r"],
                         (int((L["jaw_r"][0] + L["chin"][0]) / 2), int((L["jaw_r"][1] + L["chin"][1]) / 2) + 40),
                         (L["chin"][0], L["chin"][1] + 10),
                         (int((L["jaw_l"][0] + L["chin"][0]) / 2), int((L["jaw_l"][1] + L["chin"][1]) / 2) + 40),
                         L["jaw_l"], (L["cheek_l"][0], L["cheek_l"][1] + 60), (w, L["cheek_l"][1] + 60),
                         (w, 0), (0, 0)], np.int32)
    above_jaw = np.zeros_like(mask)
    cv2.fillPoly(above_jaw, [jaw_poly], 1)
    soft = cv2.GaussianBlur(cv2.erode(mask * above_jaw * 255, np.ones((25, 25), np.uint8)), (0, 0), 14)
    cv2.imwrite(os.path.join(OUT_DIR, "face_head_alpha.png"), soft)

    dbg = filled.copy()
    dbg[mask == 0] = (dbg[mask == 0] * 0.35).astype(np.uint8)
    for name, (x, y) in PHOTO_LANDMARKS.items():
        cv2.circle(dbg, (x, y), 9, (0, 255, 255), -1)
        cv2.putText(dbg, name, (x + 12, y + 6), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (0, 255, 255), 2)
    cv2.imwrite(os.path.join(OUT_DIR, "face_mask_debug.png"), dbg)

    info = {
        "size": [w, h],
        "hair_rgb": [hair_bgr[2], hair_bgr[1], hair_bgr[0]],
        "skin_rgb": [skin_bgr[2], skin_bgr[1], skin_bgr[0]],
        "landmarks": {k: [float(x), float(y)] for k, (x, y) in PHOTO_LANDMARKS.items()},
    }
    with open(os.path.join(OUT_DIR, "face_info.json"), "w") as f:
        json.dump(info, f, indent=2)
    print("hair", info["hair_rgb"], "skin", info["skin_rgb"])


if __name__ == "__main__":
    main()
