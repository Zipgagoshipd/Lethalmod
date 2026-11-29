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

정면이 아닌 사진 (profile 에 "frontalize"): 아래에서 올려 찍은 셀카처럼 각도가 심한 사진은 먼저 "정면 얼굴"로 편다.
  1. detect_face_mesh.py 로 뽑아 둔 MediaPipe 얼굴 그물(478점)을, 손으로 찍은 확실한 점(ctrl)에 맞게 보정
  2. MediaPipe 표준 얼굴(Blender/source/mediapipe_canonical_face_model.obj)의 정면 배치로 삼각형마다 옮김
     (입은 사진처럼 벌리고, 눈/입 구멍도 채움)
  3. 사진에서 안 보이는(돌아간) 쪽 얼굴은 잘 보이는 반대쪽을 좌우 반전해서 채움
  -> face_projection_<이름>.png 가 정면 얼굴이 되고, 특징점도 정면 이미지 좌표로 저장된다.

필요 패키지: pip install opencv-python-headless numpy pillow scipy  (정면화는 mediapipe 불필요: 결과 JSON 사용)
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
        # 아래에서 올려 찍은 활짝 웃는 사진 (천장 배경)
        "src": "yang_face.jpg",
        # 정면화: MediaPipe 점 번호 -> 사진에서 확실하게 찍은 위치 (얼굴 그물 보정용)
        "frontalize": {
            "mesh": "yang_face_mediapipe.json",
            "ctrl": {
                468: (1027, 418), 473: (1608, 566),                       # 눈동자
                33: (790, 395), 133: (1128, 489), 362: (1463, 553), 263: (1685, 608),   # 눈 양 끝
                159: (1000, 392), 145: (1005, 437), 386: (1608, 546), 374: (1608, 594),  # 눈꺼풀 가운데
                1: (1405, 700),                                            # 코끝
                61: (902, 1103), 291: (1660, 1120),                        # 입꼬리
                0: (1290, 987), 17: (1300, 1350),                          # 윗입술 위 / 아랫입술 아래
                13: (1300, 1078), 14: (1300, 1232),                        # 벌어진 입: 윗입술 아래 끝 / 아랫입술 위 끝
                234: (460, 800), 454: (1810, 840),                         # 얼굴 옆 윤곽
            },
        },
        "pr_fg": ((1100, 760), (840, 790)),
        "fg": [((1220, 880), (520, 470))],
        "core": ((1250, 950), (560, 520)),
        "bg_rects": [(0, 0, 230, 1500), (1900, 0, 2000, 1500)],   # x0, y0, x1, y1
        "fill_holes": 40000,         # 얼굴 안의 밝은 반사광 구멍은 메움
        "alpha_erode": 61, "alpha_blur": 34,   # 사진 가장자리(그늘진 볼 윤곽)를 넓게 섞어 경계선이 안 보이게
        "bright_rows": 1500,
        "hair_box": (20, 230, 700, 1500),
        "skin_boxes": [(620, 760, 620, 900)],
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


# ====================================================================== 정면화 (각도가 심한 사진)

SRC_DIR = os.path.join(ROOT, "source")
CANONICAL = os.path.join(SRC_DIR, "mediapipe_canonical_face_model.obj")
# 정면 이미지에서 build_monster.py 로 넘길 특징점 = MediaPipe 점 번호 (eyeR/eyeL = 눈 구멍 가운데)
FRONT_KEYS = {
    "eye_r": "eyeR", "eye_l": "eyeL",
    "eye_r_out": 33, "eye_r_in": 133, "eye_l_in": 362, "eye_l_out": 263,
    "eye_r_top": 159, "eye_r_bot": 145, "eye_l_top": 386, "eye_l_bot": 374,
    "nose_tip": 1, "mouth_r": 61, "mouth_l": 291, "lip_top": 0, "lip_bottom": 17,
    "stomion_top": 13, "stomion_bot": 14, "chin": 152,
    "cheek_r": 234, "cheek_l": 454, "jaw_r": 172, "jaw_l": 397, "forehead_top": 10,
}
# 표준 얼굴 그물에서 비어 있는 곳 (눈, 입) 테두리. 가운데 점과 이어서 채운다. 두 번째 값 = 사진 쪽 가운데 점 번호
HOLES = {
    "eyeR": ([33, 246, 161, 160, 159, 158, 157, 173, 133, 155, 154, 153, 145, 144, 163, 7], 468),
    "eyeL": ([263, 466, 388, 387, 386, 385, 384, 398, 362, 382, 381, 380, 374, 373, 390, 249], 473),
    "mouth": ([78, 191, 80, 81, 82, 13, 312, 311, 310, 415, 308, 324, 318, 402, 317, 14, 87, 178, 88, 95], None),
}
FRONT_SCALE = 60.0   # 정면 이미지 픽셀 / 표준 얼굴 cm


def _cross2(a, b):
    return float(a[0] * b[1] - a[1] * b[0])


def _smooth(e0, e1, x):
    k = np.clip((x - e0) / (e1 - e0), 0, 1)
    return k * k * (3 - 2 * k)


def pull_push(img, w):
    """가중치 w 인 픽셀만 믿고, 나머지는 거친 단계에서 부드럽게 채움 (줄무늬 없는 구멍 메우기)"""
    imgs, ws = [img * w[..., None]], [w]
    while min(ws[-1].shape) > 8:
        imgs.append(cv2.pyrDown(imgs[-1]))
        ws.append(cv2.pyrDown(ws[-1]))
    cur = imgs[-1] / np.maximum(ws[-1], 1e-6)[..., None]
    for k in range(len(imgs) - 2, -1, -1):
        up = cv2.pyrUp(cur, dstsize=(imgs[k].shape[1], imgs[k].shape[0]))
        conf = np.clip(ws[k] * 4, 0, 1)[..., None]
        cur = imgs[k] / np.maximum(ws[k], 1e-6)[..., None] * conf + up * (1 - conf)
    return cur


def load_canonical():
    V, T = [], []
    with open(CANONICAL) as f:
        for line in f:
            if line.startswith("v "):
                V.append([float(a) for a in line.split()[1:4]])
            elif line.startswith("f "):
                T.append([int(p.split("/")[0]) - 1 for p in line.split()[1:4]])
    return np.array(V), [tuple(t) for t in T]


def frontalize(img, head_mask, P):
    """
    각도가 심한 얼굴 사진 -> 정면 얼굴 이미지.
    반환: (정면 이미지 BGR, 덮인 영역 0/1, {특징점 이름: (x, y) 정면 픽셀})
    """
    from scipy.interpolate import RBFInterpolator

    F_ = P["frontalize"]
    with open(os.path.join(SRC_DIR, F_["mesh"])) as f:
        det = json.load(f)
    W, H = det["size"]
    pts = np.array(det["pts"])
    pose = np.array(det["pose"])
    V, T = load_canonical()

    # 1) 그물 보정: 손으로 찍은 점에 맞게 전체 그물을 부드럽게 이동 (TPS)
    ctrl = F_["ctrl"]
    ids = list(ctrl)
    src = pts[ids, :2]
    dst = np.array([ctrl[i] for i in ids], float)
    rbf = RBFInterpolator(src, dst - src, kernel="thin_plate_spline", smoothing=1.0)
    P2 = pts[:, :2] + rbf(pts[:, :2])

    # 2) 점마다 사진에서 보이는 정도 (자세로 돌린 표준 얼굴의 법선 vs 카메라 방향) x 사진 안 x 머리 영역 안
    Vc = V @ pose[:3, :3].T + pose[:3, 3]
    Vn = np.zeros_like(Vc)
    for a, b, c in T:
        n = np.cross(Vc[b] - Vc[a], Vc[c] - Vc[a])
        Vn[a] += n
        Vn[b] += n
        Vn[c] += n
    Vn /= np.linalg.norm(Vn, axis=1, keepdims=True)
    vis = (Vn * (-Vc / np.linalg.norm(Vc, axis=1, keepdims=True))).sum(1)
    n0 = len(V)
    inside = (P2[:n0, 0] >= 0) & (P2[:n0, 0] < W) & (P2[:n0, 1] >= 0) & (P2[:n0, 1] < H)
    eroded = cv2.erode(head_mask * 255, np.ones((21, 21), np.uint8))
    in_head = np.zeros(n0)
    for i in np.where(inside)[0]:
        in_head[i] = eroded[int(P2[i, 1]), int(P2[i, 0])] / 255.0
    wv = _smooth(0.0, 0.5, vis) * inside * in_head

    # 3) 정면 배치 = 표준 얼굴 (x, y). 입은 사진만큼 벌림 (아랫입술/턱을 아래로)
    Fl = V[:, :2].copy()
    ym = (Fl[13, 1] + Fl[14, 1]) / 2
    half = abs(Fl[61, 0] - Fl[291, 0]) / 2
    open_cm = np.linalg.norm(P2[14] - P2[13]) / np.linalg.norm(P2[291] - P2[61]) * 2 * half
    below = Fl[:, 1] < ym - 1e-3
    wx = np.clip(1 - (Fl[:, 0] / (1.15 * half)) ** 2, 0, 1) ** 0.6
    Fl[below, 1] -= open_cm * wx[below]

    # 4) 눈/입 구멍 채우기
    Fx, Px, Wx, extra = list(Fl), list(P2[:n0]), list(wv), {}
    T = list(T)
    for name, (loop, centre) in HOLES.items():
        k = len(Fx)
        extra[name] = k
        Fx.append(Fl[loop].mean(0))
        Px.append(P2[centre] if centre is not None else P2[loop].mean(0))
        Wx.append(wv[loop].mean())
        for i in range(len(loop)):
            T.append((loop[i], loop[(i + 1) % len(loop)], k))
    Fx, Px, Wx = np.array(Fx), np.array(Px), np.array(Wx)
    mirror = [int(np.argmin(np.linalg.norm(V - np.array([-v[0], v[1], v[2]]), axis=1))) for v in V]
    mirror += [extra["eyeL"], extra["eyeR"], extra["mouth"]]

    # 사진에서 많이 눌려 찍힌(정면으로 펴면 크게 늘어나는) 부분은 흐리게 늘어나므로 덜 믿는다.
    # 삼각형마다 (정면 넓이 / 사진 넓이) 를 전체 중앙값과 비교 -> 꼭짓점에 평균 -> 가중치에 곱함
    ratios = np.zeros(len(T))
    for k, (a_, b_, c_) in enumerate(T):
        sa = abs(_cross2(Px[b_] - Px[a_], Px[c_] - Px[a_])) + 1e-6
        fa = abs(_cross2(Fx[b_] - Fx[a_], Fx[c_] - Fx[a_])) + 1e-9
        ratios[k] = fa / sa
    ratios /= np.median(ratios)
    acc, cnt = np.zeros(len(Fx)), np.zeros(len(Fx))
    for k, tri in enumerate(T):
        for v in tri:
            acc[v] += ratios[k]
            cnt[v] += 1
    stretch = acc / np.maximum(cnt, 1)
    Wx = Wx * _smooth(5.0, 2.0, stretch)

    # 5) 정면 이미지로 삼각형마다 옮김: 그대로(A) / 좌우 반대쪽에서(B)
    x0, x1 = Fl[:, 0].min() - 1, Fl[:, 0].max() + 1
    y0, y1 = Fl[:, 1].min() - 1, Fl[:, 1].max() + 1
    OW, OH = int((x1 - x0) * FRONT_SCALE), int((y1 - y0) * FRONT_SCALE)
    Fp = np.stack([(Fx[:, 0] - x0) * FRONT_SCALE, (y1 - Fx[:, 1]) * FRONT_SCALE], 1)

    def render(src_of, flip):
        out = np.zeros((OH, OW, 3), np.float32)
        wmap = np.zeros((OH, OW), np.float32)
        cov = np.zeros((OH, OW), np.float32)
        for tri in T:
            s_ = np.float32([Px[src_of(v)] for v in tri])
            dd = np.float32([Fp[v] for v in tri])
            area_d = _cross2(dd[1] - dd[0], dd[2] - dd[0])
            if abs(area_d) < 1e-3:
                continue
            area_s = _cross2(s_[1] - s_[0], s_[2] - s_[0])
            w3 = np.array([Wx[src_of(v)] for v in tri], np.float32)
            if abs(area_s) < 1e-3 or area_s * area_d * flip < 0:   # 사진에서 접힘 = 안 보임
                w3[:] = 0.0
            w = float(w3.max())
            x, y, ww, hh = cv2.boundingRect(np.round(dd).astype(np.int32).reshape(-1, 1, 2))
            ww, hh = ww + 2, hh + 2
            m = np.zeros((hh, ww), np.uint8)
            cv2.fillConvexPoly(m, np.int32(np.round(dd - [x, y])), 1)
            y2, x2, ys, xs = min(OH, y + hh), min(OW, x + ww), max(0, y), max(0, x)
            mm = m[ys - y:y2 - y, xs - x:x2 - x].astype(bool)
            if w > 0:
                A = cv2.getAffineTransform(s_, (dd - [x, y]).astype(np.float32))
                patch = cv2.warpAffine(img, A, (ww, hh), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)
                out[ys:y2, xs:x2][mm] = patch[ys - y:y2 - y, xs - x:x2 - x][mm]
                # 꼭짓점 가중치를 삼각형 안에서 부드럽게 보간 (삼각형 경계에서 끊기지 않게)
                yy, xx = np.nonzero(mm)
                q = np.stack([xx + xs, yy + ys], 1).astype(np.float32) - dd[0]
                M2 = np.array([[dd[1][0] - dd[0][0], dd[2][0] - dd[0][0]], [dd[1][1] - dd[0][1], dd[2][1] - dd[0][1]]])
                uv = np.linalg.solve(M2, q.T).T
                bc = np.clip(np.stack([1 - uv[:, 0] - uv[:, 1], uv[:, 0], uv[:, 1]], 1), 0, 1)
                wmap[ys + yy, xs + xx] = bc @ w3
            cov[ys:y2, xs:x2][mm] = 1
        return out, wmap, cov

    A, wA, cov = render(lambda v: v, 1)
    B, wB, _ = render(lambda v: mirror[v], -1)
    a = np.clip(wA * 1.3, 0, 1)                     # 원래 쪽이 어느 정도 보이면 원래 쪽 우선
    b = np.clip(wB * 1.3, 0, 1) * (1 - a)
    a = cv2.GaussianBlur(a, (0, 0), 6) * (wA > 0)
    b = cv2.GaussianBlur(b, (0, 0), 6) * (wB > 0)
    tot = a + b
    mixed = (A * a[..., None] + B * b[..., None]) / np.maximum(tot, 1e-4)[..., None]
    # 아무 데서도 못 가져온 곳(잘린 턱, 접힌 콧등 등)과 얼굴 바깥 가장자리는 주변 색으로 부드럽게 메움
    conf = np.clip(tot * 3, 0, 1).astype(np.float32)
    final = pull_push(mixed.astype(np.float32), conf)
    final = (mixed * conf[..., None] + final * (1 - conf[..., None])).clip(0, 255).astype(np.uint8)
    cov8 = cov.astype(np.uint8)

    marks = {}
    for key, ref in FRONT_KEYS.items():
        i = extra[ref] if isinstance(ref, str) else ref
        marks[key] = (int(round(Fp[i, 0])), int(round(Fp[i, 1])))
    return final, cov8, marks


def build_frontal(name, P):
    src = os.path.join(SRC_DIR, P["src"])
    img = cv2.imread(src, cv2.IMREAD_COLOR)
    if img is None:
        raise SystemExit(f"cannot read {src}")
    mask = segment_head(img, P)

    y0, y1, x0, x1 = P["hair_box"]
    sel = np.zeros_like(mask)
    sel[y0:y1, x0:x1] = 1
    hair_px = img[(sel & mask).astype(bool)]
    hair_px = hair_px[hair_px.sum(axis=1) < 150]
    hair_bgr = tuple(int(c) for c in np.median(hair_px, axis=0)) if len(hair_px) else (20, 18, 18)
    sel = np.zeros_like(mask)
    for y0, y1, x0, x1 in P["skin_boxes"]:
        sel[y0:y1, x0:x1] = 1
    skin_bgr = tuple(int(c) for c in np.median(img[(sel & mask).astype(bool)], axis=0))

    front, cov, marks = frontalize(img, mask, P)
    h, w = front.shape[:2]
    cv2.imwrite(os.path.join(OUT_DIR, f"face_projection_{name}.png"), front)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_mask_{name}.png"), cov * 255)
    soft = cv2.GaussianBlur(cv2.erode(cov * 255, np.ones((13, 13), np.uint8)), (0, 0), 9)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_alpha_{name}.png"), soft)
    dbg = front.copy()
    for lm, (x, y) in marks.items():
        cv2.circle(dbg, (x, y), 5, (0, 255, 255), -1)
        cv2.putText(dbg, lm, (x + 7, y + 4), cv2.FONT_HERSHEY_SIMPLEX, 0.45, (0, 255, 255), 1)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_mask_debug_{name}.png"), dbg)
    info = {
        "size": [w, h],
        "hair_rgb": [hair_bgr[2], hair_bgr[1], hair_bgr[0]],
        "skin_rgb": [skin_bgr[2], skin_bgr[1], skin_bgr[0]],
        "landmarks": {k: [float(x), float(y)] for k, (x, y) in marks.items()},
        "frontalized": True,
    }
    with open(os.path.join(OUT_DIR, f"face_info_{name}.json"), "w") as f:
        json.dump(info, f, indent=2)
    print(name, "frontalized", (w, h), "hair", info["hair_rgb"], "skin", info["skin_rgb"])


def build(name, P):
    if "frontalize" in P:
        build_frontal(name, P)
        return
    src = os.path.join(SRC_DIR, P["src"])
    img = cv2.imread(src, cv2.IMREAD_COLOR)
    if img is None:
        raise SystemExit(f"cannot read {src}")
    h, w = img.shape[:2]
    L = P["landmarks"]

    mask = segment_head(img, P)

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
