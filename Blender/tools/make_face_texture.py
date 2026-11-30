"""
얼굴 사진 -> 3D 머리에 투영할 이미지 준비 (캐릭터별)

  python3 Blender/tools/make_face_texture.py            # 모든 프로필
  python3 Blender/tools/make_face_texture.py chichi     # 한 프로필만 (옆/위 사진 프로필은 정면 프로필 다음에)

프로필마다 (PROFILES)
  입력 : Blender/source/<src>                      (얼굴 사진. PNG 는 투명 배경을 그대로 마스크로 씀)
         Blender/source/landmarks/<src 이름>.json   (MediaPipe 얼굴 특징점 478개, tools/detect_landmarks.py 로 만듦)
  출력 : Blender/output/face_projection_<이름>.png  (배경을 머리카락 색으로 채운 사진, 투영용)
         Blender/output/face_head_alpha_<이름>.png  (사진<->피부 텍스처 섞는 비율. 턱 아래는 제외)
         Blender/output/face_head_mask_<이름>.png   (머리 영역: 머리카락+얼굴+귀, 턱 아래 제외)
         Blender/output/face_info_<이름>.json       (머리카락/피부 대표색 + 얼굴 특징점 좌표 + 안경테 등)
         Blender/output/face_mask_debug_<이름>.png  (배경 제거 결과 + 특징점 확인용)

정면 사진("view": "front")의 특징점(눈/코/입/턱/볼/관자놀이/정수리)은 MediaPipe 점과 머리 마스크로 자동 계산한다.
build_monster.py 가 이 점들을 MakeHuman 머리의 같은 점과 짝지어 머리 모양을 사진에 맞추고(fit_to_photo) 사진을 휘어 입힌다.
사진 속 고개가 숙여져/들려 있으면(pitch) 머리 모양을 맞출 때 쓰는 점("shape_landmarks")은 고개를 바로 세운 위치로 고친다.
옆/위 사진("view": "right"/"left")은 build_monster.py 가 MediaPipe 점으로 카메라 위치를 역산해서 머리 옆쪽에 입힌다.
_r = 사진 속 사람의 오른쪽(= 보는 사람 기준 왼쪽), _l = 사람의 왼쪽

필요 패키지: pip install opencv-python-headless numpy pillow scipy
"""
import json
import os
import sys

import cv2
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "output")

SRC_DIR = os.path.join(ROOT, "source")
LM_DIR = os.path.join(SRC_DIR, "landmarks")

# MediaPipe 얼굴 특징점 번호 -> 이름 (build_monster.py 의 mesh_landmarks 와 같은 뜻)
MP_NAMED = {"eye_r": 468, "eye_l": 473, "eye_r_out": 33, "eye_r_in": 133, "eye_l_in": 362, "eye_l_out": 263,
            "eye_r_top": 159, "eye_r_bot": 145, "eye_l_top": 386, "eye_l_bot": 374,
            "nose_tip": 1, "mouth_r": 61, "mouth_l": 291, "lip_top": 0, "lip_bottom": 17, "chin": 152}
# 얼굴 윤곽: 이마 가운데(10) -> 사람의 왼쪽/오른쪽 -> 턱 끝(152)
OVAL_L = [10, 338, 297, 332, 284, 251, 389, 356, 454, 323, 361, 288, 397, 365, 379, 378, 400, 377, 152]
OVAL_R = [10, 109, 67, 103, 54, 21, 162, 127, 234, 93, 132, 58, 172, 136, 150, 149, 176, 148, 152]
JAW_R = [58, 172, 136, 150, 149, 176, 148, 152]          # 오른쪽 귀 아래 -> 턱 끝
JAW_L = [152, 377, 400, 378, 379, 365, 397, 288]         # 턱 끝 -> 왼쪽 귀 아래
CHEEK_MP = {"r": 50, "l": 280}                           # 볼 (피부색 표본)

PROFILES = {
    "jeong": {
        # 사용자가 다시 보내준 정면 사진 (배경 투명 PNG): 앞머리, 입 다문 무표정, 검은 패딩
        "src": "jeong_face_front.png",
        "hair_tile": (50, 270, 430, 650),       # 앞머리 윗부분 -> 정수리/옆/뒤 머리카락 무늬
        "alpha_erode": 21, "alpha_blur": 12,
    },
    "yang": {
        # 사용자가 다시 보내준 정면 사진 (배경 투명 PNG): 바가지 머리, 입 다문 무표정. 고개를 약 15도 숙임 -> pitch 보정
        "src": "yang_face_front.png",
        "hair_tile": (60, 340, 470, 750),
        "alpha_erode": 21, "alpha_blur": 12,
    },
    # -------------------------------------------------------------- Chichimonster (흰 벽 배경 사진 5장 중 4장)
    "chichi": {
        "src": "chichi_front.jpg",
        "bg": "wall",
        # 얼굴의 입체 모양(볼/턱선/턱 깊이)을 이 사진들과 함께 계산 (아래에서 찍은 사진도 여기서만 씀)
        "ba_views": ["chichi_right.jpg", "chichi_left.jpg", "chichi_top.jpg", "chichi_bottom.jpg"],
        "hair_tile": {"src": "chichi_top.jpg", "box": (380, 1000, 400, 1020)},   # 위에서 찍은 사진의 곱슬머리
        "alpha_erode": 21, "alpha_blur": 12,
        # 동그란 금속테 안경: 렌즈 테(검은 선, 자동으로 따낸 가운데 선), 코 위 다리, 경첩(다리 시작)
        "glasses": {
            "rims": [
                [(683.5, 925), (677.5, 949.5), (667.5, 972.5), (653.5, 992), (636, 1008), (616, 1020), (594, 1027),
                 (572, 1029.5), (550, 1028), (529, 1023.5), (509, 1015), (491, 1002.5), (475.5, 987.5), (462.5, 969),
                 (453.5, 948), (447.5, 925), (444, 900), (447, 874), (457, 849.5), (475.5, 830), (500, 819),
                 (525.5, 815.5), (549.5, 814), (573, 813), (596.5, 815.5), (620, 822.5), (642.5, 834.5), (661.5, 852),
                 (675.5, 874), (683, 899)],
                [(1012, 932), (1005.5, 955), (995.5, 976), (983, 994.5), (967.5, 1010), (949.5, 1022.5), (929, 1031),
                 (908, 1036), (886, 1037), (863.5, 1034.5), (842, 1027), (822.5, 1014.5), (805.5, 998.5), (792, 978.5),
                 (785, 956), (781, 932), (778.5, 907), (781.5, 880.5), (795, 858), (814.5, 840), (836, 826.5),
                 (861, 821), (885.5, 824), (908, 827), (931.5, 825.5), (957, 828), (980, 839.5), (998, 858.5),
                 (1009.5, 882), (1014.5, 907)],
            ],
            "bridge": [(682, 882), (707, 872), (731, 868), (755, 872), (778, 881)],
            "temples": [[(448, 877), (425, 870), (402, 863)], [(1015, 893), (1035, 889), (1056, 885)]],
            "pads": [(690, 928, 22), (775, 930, 22)],   # 코받침 (지우기만)
            "rim_width": 15, "bridge_width": 10, "temple_width": 18,
        },
    },
    "chichi_right": {
        # 사람의 오른쪽 얼굴이 보이는 사진 -> 머리 오른쪽 (귀, 옆머리, 관자놀이)
        "src": "chichi_right.jpg", "bg": "wall", "view": "right", "match_colors_to": "chichi",
        "ears": {"ear_r": (490, 1070), "ear_r_top": (438, 896), "ear_r_bot": (510, 1244),
                 "ear_r_front": (558, 1112), "ear_r_back": (402, 1040)},   # 귀 가운데 + 위/아래/앞(이주)/뒤 끝
        # 머리 옆면에 그려지면 안 되는 안경 다리/경첩/앞쪽 테만 지움 (얼굴 앞은 정면 사진이 덮음)
        "glasses": {
            "rims": [[(1327, 917), (1305.5, 946.5), (1296.5, 974.5), (1297, 1011.5), (1283, 1045.5), (1254.5, 1069),
                      (1223, 1089.5), (1186.5, 1102.5), (1147.5, 1101), (1110.5, 1090.5), (1077, 1073), (1051.5, 1045),
                      (1034, 1014), (1020.5, 982), (1014, 949.5), (1012, 917), (1008.5, 883.5), (1010, 847), (1021, 811),
                      (1041.5, 777.5), (1071.5, 752), (1108.5, 736.5), (1147.5, 729.5), (1186.5, 733.5), (1222, 748),
                      (1255.5, 764), (1286, 784.5), (1307, 815.5), (1321, 848.5), (1333, 882)]],
            "bridge": [(1330, 875), (1400, 860), (1435, 890)],
            "temples": [[(1030, 826), (1000, 822), (950, 818), (850, 812), (750, 808), (670, 805)]],
            "rim_width": 9, "bridge_width": 10, "temple_width": 16,
        },
    },
    "chichi_left": {
        "src": "chichi_left.jpg", "bg": "wall", "view": "left", "match_colors_to": "chichi",
        "ears": {"ear_l": (1675, 1000), "ear_l_top": (1688, 825), "ear_l_bot": (1640, 1170),
                 "ear_l_front": (1565, 1062), "ear_l_back": (1778, 960)},
        "glasses": {
            "rims": [[(996, 872), (995, 895.5), (996.5, 921.5), (996, 952.5), (986, 984), (966, 1012), (937.5, 1034),
                      (903, 1044), (867.5, 1041), (834.5, 1027.5), (808.5, 1004.5), (793, 974.5), (784, 945),
                      (778, 919.5), (774.5, 895.5), (771.5, 872), (766.5, 847), (763, 817.5), (766.5, 786),
                      (779.5, 755), (803.5, 731), (834.5, 716.5), (867.5, 707), (902.5, 703.5), (937.5, 710),
                      (967.5, 729), (988.5, 757), (999, 789.5), (1000.5, 820.5), (999, 848)]],
            "bridge": [(705, 845), (735, 820), (770, 830)],
            "temples": [[(985, 795), (1050, 790), (1150, 786), (1300, 780), (1425, 775)]],
            "rim_width": 9, "bridge_width": 10, "temple_width": 16,
        },
    },
    # -------------------------------------------------------------- Jwmonster (배경 투명 PNG 5장 중 4장)
    "jw": {
        "src": "jw_front.png",
        "ba_views": ["jw_right.png", "jw_left.png", "jw_top.png", "jw_bottom.png"],
        # 머리카락 윗부분이 사진 위로 잘림: 정수리 높이는 옆모습 사진의 비율(눈~정수리 = 눈~턱 x 1.26)로 정함
        "head_top_ratio": 1.26,
        "hair_tile": {"src": "jw_top.png", "box": (140, 500, 330, 690)},
        "alpha_erode": 15, "alpha_blur": 9,
        "glasses": {
            "rims": [
                [(591.5, 346), (588.5, 359.5), (583.5, 372), (576.5, 383.5), (567.5, 393.5), (557, 401), (545, 407),
                 (531.5, 409.5), (518.5, 410), (505, 408), (492.5, 402.5), (481, 394.5), (471.5, 385), (463.5, 373.5),
                 (458, 360), (455, 346), (455.5, 331.5), (460, 317), (467.5, 304), (478.5, 294), (491, 287),
                 (504, 281.5), (518, 277.5), (532, 278.5), (545.5, 283), (558.5, 288), (571, 295), (581, 305),
                 (588, 318), (591.5, 332)],
                [(782.5, 333), (780, 347), (774.5, 359.5), (767.5, 371), (758.5, 381), (747.5, 389), (735, 394.5),
                 (722, 397.5), (708, 397.5), (695, 394.5), (682.5, 389.5), (671, 381.5), (661, 372), (652.5, 361),
                 (647, 347.5), (645, 333), (645.5, 318.5), (650, 304), (658, 291.5), (669, 282), (681.5, 275),
                 (695, 271), (708, 268.5), (722, 268.5), (735.5, 270), (749, 274), (761.5, 281), (772, 291.5),
                 (778.5, 304.5), (782.5, 318.5)],
            ],
            "bridge": [(591, 320), (604, 314), (616, 311), (629, 313), (643, 318)],
            "temples": [[(455, 331), (444, 330), (433, 329)], [(783, 311), (795, 310), (806, 309)]],
            "pads": [(590, 356, 11), (638, 349, 14)],
            "rim_width": 9, "bridge_width": 7, "temple_width": 16,
        },
    },
    "jw_right": {
        "src": "jw_right.png", "view": "right", "match_colors_to": "jw",
        "ears": {"ear_r": (210, 640), "ear_r_top": (180, 538), "ear_r_bot": (240, 750),
                 "ear_r_front": (262, 675), "ear_r_back": (160, 620)},
        "glasses": {
            "rims": [[(770.5, 556), (762, 573.5), (749.5, 587.5), (745.5, 604.5), (740.5, 624), (726.5, 638.5),
                      (709.5, 649.5), (689.5, 658), (668.5, 657.5), (648.5, 649.5), (631.5, 638), (619.5, 622),
                      (613.5, 603.5), (609, 587.5), (605.5, 571.5), (607, 556), (608.5, 541), (606.5, 524), (606.5, 503),
                      (613, 482.5), (627.5, 467), (647, 457), (668, 451), (690, 451), (710.5, 459), (728.5, 470.5),
                      (743, 485), (749, 505), (751.5, 523.5), (762, 538.5)]],
            "bridge": [(752, 520), (775, 515), (790, 530)],
            "temples": [[(612, 522), (590, 520), (560, 518), (450, 516), (380, 515), (323, 514)]],
            "rim_width": 6, "bridge_width": 8, "temple_width": 11,
        },
    },
    "jw_left": {
        "src": "jw_left.png", "view": "left", "match_colors_to": "jw",
        "ears": {"ear_l": (948, 570), "ear_l_top": (950, 481), "ear_l_bot": (927, 660),
                 "ear_l_front": (910, 591), "ear_l_back": (984, 548)},
        "glasses": {
            "rims": [[(725.5, 416), (720.5, 434), (714, 450.5), (705, 466), (694, 480), (680.5, 493), (664.5, 503.5),
                      (646, 511), (625.5, 514), (605, 511), (585.5, 503.5), (568.5, 491), (555.5, 474.5), (547, 455.5),
                      (542.5, 436), (540.5, 416), (544, 396.5), (551.5, 378.5), (562, 362), (575, 348), (590, 336.5),
                      (607, 327.5), (626, 320.5), (646.5, 317), (668, 317.5), (689.5, 323), (708.5, 335.5),
                      (721.5, 354), (727.5, 375), (728.5, 396.5)]],
            "bridge": [(480, 400), (510, 385), (540, 400)],
            "temples": [[(725, 368), (760, 372), (800, 389), (850, 412), (890, 433)]],
            "rim_width": 6, "bridge_width": 8, "temple_width": 10,
        },
    },
    "pig": {
        # Pigmonster: 정면, 흰 배경, 곱슬머리, 검은 뿔테 안경, 이를 보이며 웃는 얼굴. 470px 로 작아서 3배로 키워서 처리.
        # 아래 좌표는 모두 원본(470px) 사진 기준 (upscale 배율은 build 에서 곱함)
        "src": "pig_face.png",
        "upscale": 3,
        "landmarks": {
            "eye_r": (204.5, 216.5), "eye_l": (255, 217), "nose_tip": (228, 240),
            "mouth_r": (208.5, 259.5), "mouth_l": (245, 261), "lip_top": (227, 250), "lip_bottom": (228, 270),
            "chin": (229, 290), "cheek_r": (176, 234), "cheek_l": (285, 234), "jaw_r": (181, 272),
            "jaw_l": (277, 272), "temple_r": (171, 198), "temple_l": (295, 198), "head_top": (236, 121),
            "eye_r_out": (194.5, 216.5), "eye_r_in": (215, 217.5), "eye_l_in": (245, 217.5), "eye_l_out": (265, 216.5),
        },
        # 안경테 (원본 좌표, 밝기 단면으로 잰 테의 가운데 선): 렌즈 테 2개(닫힌 선), 코 위 다리, 귀 쪽 다리(경첩).
        # 사진에서는 지우고 build_monster.py 가 같은 자리에 3D 안경을 만든다 (face_info 의 "glasses").
        "glasses": {
            "rims": [
                [(191.0, 208.5), (196.0, 207.2), (205.0, 207.0), (212.0, 207.3), (217.0, 208.4), (220.5, 209.8),
                 (223.2, 211.8), (223.8, 216.0), (223.0, 221.5), (221.8, 226.0), (219.5, 229.3), (216.5, 232.3),
                 (212.0, 233.6), (204.0, 233.8), (197.0, 233.3), (194.0, 231.5), (192.6, 229.5), (190.3, 225.0),
                 (189.6, 220.0), (188.6, 214.0), (189.0, 210.5)],
                [(236.0, 211.5), (238.5, 209.6), (242.0, 208.8), (250.0, 208.1), (258.0, 208.3), (264.0, 208.8),
                 (268.5, 209.8), (270.8, 212.0), (270.2, 216.0), (268.6, 221.0), (267.3, 226.0), (265.8, 230.0),
                 (263.5, 232.6), (258.0, 233.9), (250.0, 235.0), (244.0, 234.6), (240.5, 233.2), (238.5, 231.0),
                 (236.8, 228.5), (235.6, 225.0), (234.8, 220.0), (233.8, 215.5)],
            ],
            "bridge": [(223.0, 213.0), (229.0, 212.8), (234.5, 213.2)],
            "temples": [[(189.0, 209.5), (183.0, 209.2), (176.0, 209.0)], [(270.5, 211.0), (279.0, 211.8), (288.0, 212.4)]],
            "rim_width": 2.4, "bridge_width": 4.5, "temple_width": 3.0,
        },
        "ear_rows": (207, 252),      # 귀가 머리 옆으로 튀어나온 줄 (머리 윤곽 맞출 때 건너뜀)
        "hair_tile": (142, 186, 202, 266),   # 곱슬머리만 있는 부분 (y0, y1, x0, x1) -> 정수리/뒤통수 머리카락 무늬
        "teeth_box": (252, 268, 212, 246),   # 이 (조금 밝게: 3D 입 안 그늘에서도 하얗게 보이게)
        "pr_fg": ((233, 205), (78, 100)),
        "fg": [((230, 238), (42, 50)), ((233, 160), (48, 28))],
        "core": ((230, 240), (46, 54)),
        "bg_rects": [(0, 0, 470, 105), (0, 305, 470, 470)],   # 위쪽 흰 배경, 아래 = 검은 티셔츠
        "bright_rows": 470,          # 흰/밝은 회색 배경 (어디든)
        "alpha_erode": 9, "alpha_blur": 5,
        "hair_box": (128, 185, 190, 280),
        "skin_boxes": [(240, 254, 184, 198), (240, 254, 259, 273)],
    },
}


def scaled_profile(P, k):
    """원본 사진 좌표로 적은 프로필을 k 배 키운 사진 좌표로 바꾼다."""
    if k == 1:
        return P
    Q = dict(P)
    Q["landmarks"] = {n: (int(round(x * k)), int(round(y * k))) for n, (x, y) in P["landmarks"].items()}
    ell = lambda e: ((int(e[0][0] * k), int(e[0][1] * k)), (int(e[1][0] * k), int(e[1][1] * k)))
    Q["pr_fg"] = ell(P["pr_fg"])
    Q["fg"] = [ell(e) for e in P["fg"]]
    Q["core"] = ell(P["core"])
    Q["bg_rects"] = [tuple(int(v * k) for v in r) for r in P["bg_rects"]]
    Q["bright_rows"] = int(P["bright_rows"] * k)
    Q["hair_box"] = tuple(int(v * k) for v in P["hair_box"])
    if P.get("hair_tile"):
        Q["hair_tile"] = tuple(int(v * k) for v in P["hair_tile"])
    Q["skin_boxes"] = [tuple(int(v * k) for v in b) for b in P["skin_boxes"]]
    if P.get("cut"):
        Q["cut"] = [(int(x * k), int(y * k)) for x, y in P["cut"]]
    Q["fill_holes"] = int(P.get("fill_holes", 1500) * k * k)
    return Q


def glasses_mask(shape, G, k):
    """안경테 영역 마스크 (k 배 키운 사진 좌표). 테의 가운데 선을 정해진 굵기로 그린다."""
    h, w = shape[:2]
    m = np.zeros((h, w), np.uint8)
    S = 8   # 소수점 좌표를 그리기 위한 정밀도 (cv2 shift)

    def draw(pts, closed, width):
        p = np.round(np.array(pts) * k * S).astype(np.int32)
        cv2.polylines(m, [p], closed, 1, max(1, int(round(width * k))), cv2.LINE_8, 3)

    for rim in G["rims"]:
        draw(rim, True, G["rim_width"])
    draw(G["bridge"], False, G["bridge_width"])
    for t in G["temples"]:
        draw(t, False, G["temple_width"])
    return m


def remove_glasses(img, G):
    """
    안경테 지우기: 지정한 테 모양 + 그 근처의 어두운 픽셀/가는 어두운 선(블랙햇)을 마스크로 잡고,
    주변 피부색을 부드럽게 끌어와 채운다 (정규화 블러를 여러 크기로 = pull-push). 경계는 살짝 섞음.
    """
    base = glasses_mask(img.shape, G, 1)
    m = base.copy()
    near = cv2.dilate(base, np.ones((5, 5), np.uint8))
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)
    lum = gray.astype(np.float32)
    # 주변 피부 밝기보다 확실히 어두운 곳 = 테 (테 가장자리의 반쯤 섞인 픽셀 포함)
    local = cv2.GaussianBlur(lum, (0, 0), 6)
    dark = (lum < local - 18) | (lum < 110)
    m |= near & dark
    if G.get("ridge"):
        # 가는 금속테: 그려 넣은 선에서 조금 떨어져 있어도 가는 어두운 선(블랙햇이 큼)이면 테로 봄
        k = int(G["ridge"])
        bh = cv2.morphologyEx(gray, cv2.MORPH_BLACKHAT, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (k, k)))
        wide = cv2.dilate(base, np.ones((k | 1, k | 1), np.uint8))
        m |= wide & (bh > 22).astype(np.uint8)
        # 검은 선 옆의 금색 테두리/금속 광택 (주변보다 밝은 가는 선)
        th_ = cv2.morphologyEx(gray, cv2.MORPH_TOPHAT, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (k, k)))
        m |= wide & (th_ > 14).astype(np.uint8)
    for x, y, r in G.get("pads", []):          # 코받침 (투명 플라스틱 + 금속 팔)
        cv2.circle(m, (int(x), int(y)), int(r), 1, -1)
    m = cv2.dilate(m.astype(np.uint8), np.ones((3, 3), np.uint8))
    valid = (1 - m).astype(np.float32)
    src = img.astype(np.float32)
    fill = np.zeros_like(src)
    got = np.zeros(m.shape, np.float32)
    for sigma in (1.5, 3, 6, 12, 24):
        wsum = cv2.GaussianBlur(valid, (0, 0), sigma)
        csum = cv2.GaussianBlur(src * valid[..., None], (0, 0), sigma)
        est = csum / np.maximum(wsum, 1e-4)[..., None]
        ok = (wsum > 0.08) & (got == 0)
        fill[ok] = est[ok]
        got[ok] = 1
    rng = np.random.default_rng(11)
    fill += rng.normal(0, 2.0, fill.shape).astype(np.float32)     # 피부 결 (너무 매끈하지 않게)
    a = cv2.GaussianBlur(m.astype(np.float32), (0, 0), 0.8)[..., None]
    out = src * (1 - a) + fill * a
    return out.clip(0, 255).astype(np.uint8), m


EYE_R_MP = [33, 7, 163, 144, 145, 153, 154, 155, 133, 173, 157, 158, 159, 160, 161, 246]
EYE_L_MP = [263, 249, 390, 373, 374, 380, 381, 382, 362, 398, 384, 385, 386, 387, 388, 466]


def pull_push(vals, valid, sigmas):
    """valid 인 곳의 값(vals)을 나머지로 부드럽게 퍼뜨린다 (여러 크기 정규화 블러). 반환: 채운 값, 채워진 곳"""
    fill = np.zeros_like(vals)
    got = np.zeros(valid.shape, bool)
    v = valid.astype(np.float32)
    vv = vals * (v[..., None] if vals.ndim == 3 else v)
    for sigma in sigmas:
        ws = cv2.GaussianBlur(v, (0, 0), sigma)
        cs = cv2.GaussianBlur(vv, (0, 0), sigma)
        est = cs / np.maximum(ws, 1e-5)[..., None] if vals.ndim == 3 else cs / np.maximum(ws, 1e-5)
        ok = (ws > 0.05) & ~got
        fill[ok] = est[ok]
        got |= ok
    return fill, got


def clean_lenses(img, G, P2):
    """
    렌즈 안쪽 정리 (정면 사진): 렌즈에 비친 반사광을 지우고(주변 피부로 채움, 눈은 건드리지 않음),
    렌즈 때문에 뿌옇거나 어두워진 안쪽 색을 테 바로 바깥 피부색에 맞춘다. 테를 따라 자리마다 다르게 맞추고
    그 차이를 렌즈 안쪽으로 부드럽게 퍼뜨림 (안경을 벗긴 얼굴에 렌즈 자국이 동그랗게 남지 않게).
    """
    h, w = img.shape[:2]
    ipd = float(np.linalg.norm(P2[468] - P2[473]))
    eyes = np.zeros((h, w), np.uint8)
    for idx in (EYE_R_MP, EYE_L_MP):
        cv2.fillPoly(eyes, [np.round(P2[idx]).astype(np.int32)], 1)
    k = max(3, int(0.07 * ipd)) | 1
    eyes = cv2.dilate(eyes, np.ones((k, k), np.uint8)).astype(bool)
    src = img.astype(np.float32)
    out = src.copy()
    for rim in G["rims"]:
        inside = np.zeros((h, w), np.uint8)
        cv2.fillPoly(inside, [np.round(np.array(rim)).astype(np.int32)], 1)
        r = float(np.sqrt(inside.sum() / np.pi))
        ins = inside.astype(bool)
        # 1) 반사광: 피부는 G > B 가 뚜렷한데 반사광은 B 가 G 만큼 밝음
        B, Gc, Rc = src[..., 0], src[..., 1], src[..., 2]
        refl = ins & ~eyes & (B > Gc - 1) & (Rc - B < 34) & (B > 70)
        refl = cv2.dilate(refl.astype(np.uint8), np.ones((9, 9), np.uint8)).astype(bool) & ~eyes
        if refl.any():
            fill, _ = pull_push(out, ~refl, (2, 4, 8, 16, 32))
            a = cv2.GaussianBlur(refl.astype(np.float32), (0, 0), 1.0)[..., None]
            out = out * (1 - a) + fill * a
        # 2) 테를 따라 안/밖 피부색 차이 -> 안쪽으로 퍼뜨려 보정
        lab = cv2.cvtColor(out.clip(0, 255).astype(np.uint8), cv2.COLOR_BGR2LAB).astype(np.float32)
        L = lab[..., 0]
        band = max(5, int(r * 0.14)) | 1
        inner = ins & ~cv2.erode(inside, np.ones((band, band), np.uint8)).astype(bool)
        inner &= cv2.erode(inside, np.ones((5, 5), np.uint8)).astype(bool)
        outer = cv2.dilate(inside, np.ones((band + 10, band + 10), np.uint8)).astype(bool) & \
            ~cv2.dilate(inside, np.ones((11, 11), np.uint8)).astype(bool)
        skin_l = np.median(L[outer])
        sk = (L > skin_l - 22) & ~eyes                       # 눈썹/머리카락/속눈썹 제외
        sig = max(3.0, r * 0.12)
        wo = cv2.GaussianBlur((outer & sk).astype(np.float32), (0, 0), sig)
        wi = cv2.GaussianBlur((inner & sk).astype(np.float32), (0, 0), sig)
        mo = cv2.GaussianBlur(lab * (outer & sk)[..., None], (0, 0), sig) / np.maximum(wo, 1e-5)[..., None]
        mi = cv2.GaussianBlur(lab * (inner & sk)[..., None], (0, 0), sig) / np.maximum(wi, 1e-5)[..., None]
        ok = inner & (wo > 0.02) & (wi > 0.02)
        d = np.zeros_like(lab)
        d[ok] = (mo - mi)[ok]
        # 한 가지 크기의 정규화 블러: 테 둘레의 차이를 이어지게 섞어 렌즈 안을 채움 (이음매 없이 매끈)
        sg = r * 0.35
        wsum = cv2.GaussianBlur(ok.astype(np.float32), (0, 0), sg)
        D = cv2.GaussianBlur(d * ok[..., None], (0, 0), sg) / np.maximum(wsum, 1e-6)[..., None]
        soft = cv2.GaussianBlur(inside.astype(np.float32), (0, 0), max(1.0, r * 0.03))[..., None]
        lab = lab + D * soft
        out = cv2.cvtColor(lab.clip(0, 255).astype(np.uint8), cv2.COLOR_LAB2BGR).astype(np.float32)
    return out.clip(0, 255).astype(np.uint8)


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
    return keep_main(fg, P.get("fill_holes", 1500))


def keep_main(fg, fill_holes):
    """가장 큰 덩어리만 남기고 그 안의 작은 구멍은 메운다."""
    h, w = fg.shape
    fg = cv2.morphologyEx(fg.astype(np.uint8), cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
    n, labels, stats, _ = cv2.connectedComponentsWithStats(fg)
    if n > 1:
        biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        fg = (labels == biggest).astype(np.uint8)
    inv = (1 - fg).astype(np.uint8)
    n, labels, stats, _ = cv2.connectedComponentsWithStats(inv)
    for i in range(1, n):
        x, y, bw, bh, area = stats[i]
        touches_edge = x == 0 or y == 0 or x + bw >= w or y + bh >= h
        if area < fill_holes and not touches_edge:
            fg[labels == i] = 1
    return fg


def wall_mask(img):
    """흰/밝은 회색 벽 배경 사진: 테두리에 닿은 밝고 채도 낮은 영역 = 배경. 나머지 = 사람."""
    h, w = img.shape[:2]
    hsv = cv2.cvtColor(img, cv2.COLOR_BGR2HSV)
    wall = ((hsv[..., 2] > 140) & (hsv[..., 1] < 50)).astype(np.uint8)
    wall = cv2.morphologyEx(wall, cv2.MORPH_OPEN, np.ones((3, 3), np.uint8))
    n, lab, st, _ = cv2.connectedComponentsWithStats(wall)
    bg = np.zeros((h, w), bool)
    for i in range(1, n):
        x, y, bw, bh, area = st[i]
        if x == 0 or y == 0 or x + bw >= w or y + bh >= h:
            bg |= lab == i
    # 가는 머리카락 사이로 보이는 벽은 머리로 침 (마스크 경계가 덜 들쭉날쭉하게)
    fg = cv2.morphologyEx((~bg).astype(np.uint8), cv2.MORPH_CLOSE, np.ones((9, 9), np.uint8))
    return fg


# ------------------------------------------------------------------ MediaPipe 특징점
def load_mp(src):
    path = os.path.join(LM_DIR, os.path.splitext(src)[0] + ".json")
    if not os.path.exists(path):
        return None
    with open(path) as f:
        return json.load(f)


def chain_x(P2, chain, y):
    """윤곽 꺾은선(chain)에서 높이 y 에 있는 점의 x (위에서부터 처음 만나는 구간)"""
    pts = P2[chain]
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        if min(y0, y1) <= y <= max(y0, y1) and y0 != y1:
            return float(x0 + (x1 - x0) * (y - y0) / (y1 - y0))
    return float(pts[np.argmin(np.abs(pts[:, 1] - y)), 0])


def jaw_cut_polygon(P2, w, h, view, drop, ears=None):
    """
    턱선(+drop px 아래) 위쪽 다각형. 얼굴 밖은 귀 아래 높이(옆/위 사진의 안 보이는 쪽은 턱 끝 높이)에서 수평으로 자름.
    옆모습 사진은 귓불 아래 높이에서 뒤쪽을 자른다 (목 뒤 후드/옷깃이 머리 옆에 칠해지지 않게).
    """
    jr = P2[JAW_R] + (0, drop)
    jl = P2[JAW_L] + (0, drop)
    chin = P2[152] + (0, drop)
    ears = ears or {}
    if view == "right":       # 사람의 오른쪽(사진 왼쪽)이 보임. 반대쪽 턱선은 가려져 있으니 턱 끝 높이로
        line = list(jr) + [(w, chin[1])]
        start = (0, jr[0][1])
        if "ear_r_bot" in ears:
            ex, ey = ears["ear_r_bot"]
            line = [(ex, ey + drop)] + line
            start = (0, ey + drop)
    elif view == "left":
        line = [(0, chin[1])] + list(jl) + [(w, jl[-1][1])]
        if "ear_l_bot" in ears:
            ex, ey = ears["ear_l_bot"]
            line = [(0, chin[1])] + list(jl) + [(ex, ey + drop), (w, ey + drop)]
        start = None
    else:
        line = list(jr) + list(jl[1:]) + [(w, jl[-1][1])]
        start = (0, jr[0][1])
    pts = ([start] if start else []) + line + [(w, 0), (0, 0)]
    return np.array(pts, np.int32)


def oval_polygon(P2):
    return np.array(P2[OVAL_L].tolist() + P2[OVAL_R][::-1][1:-1].tolist(), np.int32)


def front_landmarks(P2, mask, top_override=None):
    """
    정면 사진의 MediaPipe 점 + 머리 마스크 -> build_monster.mesh_landmarks 와 같은 뜻의 특징점.
    볼/턱: 눈~코끝 75%, 입꼬리~턱 38% 높이의 얼굴 윤곽. 관자놀이: 눈~정수리 19% 높이의 머리(머리카락 포함) 바깥.
    """
    L = {k: (float(P2[i, 0]), float(P2[i, 1])) for k, i in MP_NAMED.items()}
    ye = (L["eye_r"][1] + L["eye_l"][1]) / 2
    yn = L["nose_tip"][1]
    ym = (L["mouth_r"][1] + L["mouth_l"][1]) / 2
    yc = L["chin"][1]
    y = ye + 0.75 * (yn - ye)
    L["cheek_r"], L["cheek_l"] = (chain_x(P2, OVAL_R, y), y), (chain_x(P2, OVAL_L, y), y)
    y = ym + 0.38 * (yc - ym)
    L["jaw_r"], L["jaw_l"] = (chain_x(P2, OVAL_R, y), y), (chain_x(P2, OVAL_L, y), y)
    cx = (L["eye_r"][0] + L["eye_l"][0]) / 2
    ipd = abs(L["eye_l"][0] - L["eye_r"][0])
    band = mask[:, int(cx - 0.45 * ipd):int(cx + 0.45 * ipd)].any(axis=1)
    top = float(np.argmax(band)) if top_override is None else float(top_override)
    L["head_top"] = (cx, top)
    y = ye - 0.19 * (ye - top)
    xs = np.where(mask[int(round(max(0, y)))])[0]
    L["temple_r"], L["temple_l"] = (float(xs.min()), y), (float(xs.max()), y)
    return L


def pitch_fixed(P3, pitch_deg, L, mask):
    """
    고개를 숙인/든 사진(pitch)을 바로 세운 모습으로: MediaPipe 3D 점을 두 눈 가운데를 축으로 -pitch 만큼 돌려
    정면에 다시 비춘다. 정수리(사진 속 머리 윤곽 꼭대기)는 머리를 공으로 보고 그 중심이 움직인 만큼 옮김.
    반환: (고친 특징점, 사진 줄 -> 고친 줄 대응표)
    """
    th = np.radians(pitch_deg)
    pv = (P3[468] + P3[473]) / 2
    Q = P3.copy()
    dy, dz = P3[:, 1] - pv[1], P3[:, 2] - pv[2]
    Q[:, 1] = pv[1] + dy * np.cos(th) + dz * np.sin(th)
    Q2 = Q[:, :2]
    F = front_landmarks(Q2, mask, top_override=L["head_top"][1])   # 정수리/관자놀이는 아래에서 다시
    face_w = abs(P3[454, 0] - P3[234, 0])
    r = 0.5 * abs(L["temple_l"][0] - L["temple_r"][0])
    yc = L["head_top"][1] + r                               # 머리 공의 중심 (사진 줄)
    zc = 0.55 * face_w                                      # 눈보다 뒤쪽 깊이
    top = pv[1] + (yc - pv[1]) * np.cos(th) + zc * np.sin(th) - r
    keys = ["head_top", "eye", "nose_tip", "lip_top", "lip_bottom", "chin"]
    raw = {"head_top": L["head_top"][1], "eye": (L["eye_r"][1] + L["eye_l"][1]) / 2}
    fix = {"head_top": top, "eye": (F["eye_r"][1] + F["eye_l"][1]) / 2}
    for k in keys[2:]:
        raw[k], fix[k] = L[k][1], F[k][1]
    rows_raw = [raw[k] for k in keys]
    rows_fix = [fix[k] for k in keys]
    F["head_top"] = (F["head_top"][0], float(top))
    yt_raw = L["temple_r"][1]
    yt = float(np.interp(yt_raw, rows_raw, rows_fix))
    F["temple_r"], F["temple_l"] = (L["temple_r"][0], yt), (L["temple_l"][0], yt)
    return F, [rows_raw, rows_fix]


def ear_rows(P2, mask, L):
    """귀가 얼굴 윤곽 밖으로 튀어나온 줄 (머리 윤곽을 맞출 때 건너뜀)"""
    ipd = abs(L["eye_l"][0] - L["eye_r"][0])
    ye = (L["eye_r"][1] + L["eye_l"][1]) / 2
    ym = (L["mouth_r"][1] + L["mouth_l"][1]) / 2
    rows = []
    for y in range(int(ye - 0.1 * ipd), int(ym)):
        xs = np.where(mask[y])[0]
        if len(xs) < 2:
            continue
        if xs.min() < chain_x(P2, OVAL_R, y) - 0.06 * ipd or xs.max() > chain_x(P2, OVAL_L, y) + 0.06 * ipd:
            rows.append(y)
    if not rows:
        return None
    return [float(min(rows) - 0.05 * ipd), float(max(rows) + 0.05 * ipd)]


def lab_median(img, mask, boxes, dark=False):
    px = []
    for y0, y1, x0, x1 in boxes:
        y0, y1, x0, x1 = (max(0, int(v)) for v in (y0, y1, x0, x1))
        sel = mask[y0:y1, x0:x1].astype(bool)
        px.append(img[y0:y1, x0:x1][sel])
    px = np.concatenate(px) if px else np.zeros((0, 3), np.uint8)
    if dark:
        px = px[px.astype(int).sum(1) < 150]
    if not len(px):
        return None
    return np.median(cv2.cvtColor(px.reshape(-1, 1, 3), cv2.COLOR_BGR2LAB).reshape(-1, 3).astype(np.float32), 0)


def auto_boxes(P2, P3, mask, view, top):
    """피부색 표본(볼) / 머리카락색 표본(정수리~앞머리) 상자: (y0, y1, x0, x1)"""
    ipd = float(np.linalg.norm(P2[468] - P2[473]))
    ye = float((P2[468, 1] + P2[473, 1]) / 2)
    cx = float((P2[468, 0] + P2[473, 0]) / 2)
    sides = ["r", "l"]
    if view in ("right", "left"):
        sides = [view[0]]
    s = 0.09 * ipd
    skin = [(P2[CHEEK_MP[k], 1] - s, P2[CHEEK_MP[k], 1] + s, P2[CHEEK_MP[k], 0] - s, P2[CHEEK_MP[k], 0] + s)
            for k in sides]
    hair = [(top + 0.12 * (ye - top), top + 0.42 * (ye - top), cx - 0.5 * ipd, cx + 0.5 * ipd)]
    return skin, hair


def match_colors_lab(img, skin_s, hair_s, skin_r, hair_r):
    """
    이 사진의 색을 기준 사진에 맞춘다. 밝기(Lab L)는 머리카락/피부 두 점으로 선형 대응, 색감(a, b)은 피부/머리카락
    차이만큼 옮김 (어두운 곳일수록 머리카락 쪽 차이를 씀).
    """
    lab = cv2.cvtColor(img, cv2.COLOR_BGR2LAB).astype(np.float32)
    span = max(1.0, skin_s[0] - hair_s[0])
    dark = np.clip((skin_s[0] - lab[..., 0]) / span, 0, 1)[..., None]
    lab[..., 0] = (lab[..., 0] - hair_s[0]) / span * (skin_r[0] - hair_r[0]) + hair_r[0]
    lab[..., 1:] += (skin_r[1:] - skin_s[1:]) * (1 - dark) + (hair_r[1:] - hair_s[1:]) * dark
    return cv2.cvtColor(lab.clip(0, 255).astype(np.uint8), cv2.COLOR_LAB2BGR)


def match_colors(img, mask, P, ref_name):
    """(예전 방식) 다른 프로필 사진(ref_name)에 색을 맞춘다. 상자는 프로필에 직접 적은 것."""
    R = PROFILES[ref_name]
    ref = cv2.imread(os.path.join(SRC_DIR, R["src"]), cv2.IMREAD_COLOR)
    full = np.ones(ref.shape[:2], np.uint8)
    sk_s = lab_median(img, np.ones(img.shape[:2], np.uint8), P["skin_boxes"])
    sk_r = lab_median(ref, full, R["skin_boxes"])
    hr_s = lab_median(img, np.ones(img.shape[:2], np.uint8), [P["hair_box"]], True)
    hr_r = lab_median(ref, full, [R["hair_box"]], True)
    return match_colors_lab(img, sk_s, hr_s, sk_r, hr_r)


def make_hair_tile(img, box, path):
    """머리카락 무늬 타일: 사진의 머리카락 부분을 반 칸 밀린 복사본과 가장자리에서 섞어 이음매 없이 반복되게"""
    y0, y1, x0, x1 = box
    t = img[y0:y1, x0:x1].astype(np.float32)
    th, tw = t.shape[:2]
    # 큰 명암(빛 방향, 머리 곡면 그늘)은 지우고 머리카락 결만 남김: 반복해서 깔 때 네모난 얼룩이 안 보이게
    low = cv2.GaussianBlur(t, (0, 0), max(th, tw) / 6)
    t = t - low + t.reshape(-1, 3).mean(0)
    t2 = np.roll(t, (th // 2, tw // 2), axis=(0, 1))
    wy = 1 - np.abs(np.linspace(-1, 1, th))[:, None]
    wx = 1 - np.abs(np.linspace(-1, 1, tw))[None, :]
    wgt = np.clip(np.minimum(wy, wx) * 2.2, 0, 1)[..., None]
    tile = t * wgt + t2 * (1 - wgt)
    soft = cv2.GaussianBlur(tile, (0, 0), 2.0 * max(1.0, th / 260))
    tile = cv2.addWeighted(tile, 1.6, soft, -0.6, 0)          # 머리카락 결이 보이게 선명하게
    if th > 512:
        tile = cv2.resize(tile, (512, int(round(512 * tw / th))), interpolation=cv2.INTER_AREA)
    cv2.imwrite(path, tile.clip(0, 255).astype(np.uint8))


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


def read_info(name):
    with open(os.path.join(OUT_DIR, f"face_info_{name}.json")) as f:
        return json.load(f)


def _rodrigues(w):
    th = float(np.linalg.norm(w))
    if th < 1e-12:
        return np.eye(3)
    k = w / th
    K = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
    return np.eye(3) + np.sin(th) * K + (1 - np.cos(th)) * K @ K


def _point_normals(X, k=12):
    """점 구름의 법선 (가까운 점 k개의 주성분), 카메라 쪽(-z)을 향하게"""
    d = np.linalg.norm(X[:, None, :] - X[None, :, :], axis=2)
    nb = np.argsort(d, axis=1)[:, :k]
    n = np.zeros_like(X)
    for i in range(len(X)):
        Q = X[nb[i]] - X[nb[i]].mean(0)
        n[i] = np.linalg.svd(Q)[2][-1]
    n[n[:, 2] > 0] *= -1
    return n


def bundle_adjust(D0, view_srcs):
    """
    얼굴의 실제 입체 모양: 정면 + 여러 방향 사진의 MediaPipe 점 468개를 함께 맞춘다 (약한 원근 카메라 번들 조정).
    정면 사진 좌표계 (x 오른쪽, y 아래 픽셀, z = 깊이(카메라 반대쪽 +), 단위 = 정면 사진 픽셀)로 돌려준다.
    처음 값 = 정면 사진의 MediaPipe 3D 점, 다른 사진의 카메라 = MediaPipe 고개 각도 차이에서 시작.
    """
    from scipy.optimize import least_squares
    from scipy.sparse import lil_matrix
    N = 468
    P0 = np.array(D0["pts"], np.float64)[:N]
    X0 = P0.copy()
    c0 = X0.mean(0)
    views = []
    for src in view_srcs:
        D = load_mp(src)
        if D is None:
            raise SystemExit(f"no landmarks for {src}")
        views.append((np.array(D["pts"], np.float64)[:N], D))

    def rvec(R):
        ang = np.arccos(np.clip((np.trace(R) - 1) / 2, -1, 1))
        if ang < 1e-6:
            return np.zeros(3)
        return ang / (2 * np.sin(ang)) * np.array([R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1]])

    cams = []
    for P, D in views:
        yaw, pitch, roll = (np.radians(D[k] - D0[k]) for k in ("yaw", "pitch", "roll"))
        best = None
        for sy in (1, -1):
            for sp in (1, -1):
                R = _rodrigues(np.array([0, 0, roll])) @ _rodrigues(np.array([sp * pitch, 0, 0])) @ \
                    _rodrigues(np.array([0, sy * yaw, 0]))
                A = ((X0 - c0) @ R.T)[:, :2]
                Pc = P[:, :2] - P[:, :2].mean(0)
                sc = np.sum(A * Pc) / np.sum(A * A)
                t = P[:, :2].mean(0) - sc * A.mean(0)
                err = np.linalg.norm(sc * A + t - P[:, :2], axis=1).mean()
                if best is None or err < best[0]:
                    best = (err, np.concatenate([rvec(R), [np.log(max(sc, 1e-6))], t]))
        cams.append(best[1])
    nv = len(views)
    n0 = _point_normals(X0)
    vis = [(n0 @ (_rodrigues(c[:3]).T @ np.array([0, 0, -1.0]))) > 0.2 for c in cams]
    vis_f = n0[:, 2] < 0

    def unpack(q):
        return q[:N * 3].reshape(N, 3), q[N * 3:].reshape(nv, 6)

    def proj(X, c):
        return np.exp(c[3]) * ((X - c0) @ _rodrigues(c[:3]).T)[:, :2] + c[4:6]

    def resid(q):
        X, C = unpack(q)
        r = [((X[:, :2] - P0[:, :2]) * vis_f[:, None]).ravel()]
        for (P, _), c, vv in zip(views, C, vis):
            r.append(((proj(X, c) - P[:, :2]) * vv[:, None]).ravel())
        r.append((X[:, 2] - X0[:, 2]) * 0.15)              # 잘 안 보이는 점은 정면 MediaPipe 깊이 쪽으로
        return np.concatenate(r)

    S = lil_matrix((N * 2 * (1 + nv) + N, N * 3 + nv * 6), dtype=int)
    for i in range(N):
        S[2 * i:2 * i + 2, 3 * i:3 * i + 3] = 1
        for v in range(nv):
            o = N * 2 * (1 + v)
            S[o + 2 * i:o + 2 * i + 2, 3 * i:3 * i + 3] = 1
            S[o + 2 * i:o + 2 * i + 2, N * 3 + 6 * v:N * 3 + 6 * v + 6] = 1
        S[N * 2 * (1 + nv) + i, 3 * i + 2] = 1
    res = least_squares(resid, np.concatenate([X0.ravel(), np.concatenate(cams)]), jac_sparsity=S,
                        loss="soft_l1", f_scale=4.0, max_nfev=200)
    X, C = unpack(res.x)
    errs = []
    for (P, _), c, vv in zip(views, C, vis):
        errs.append(float(np.median(np.linalg.norm(proj(X, c) - P[:, :2], axis=1)[vv])))
    span = float(np.linalg.norm(X[33] - X[263]))
    print(f"  3D face from {nv + 1} photos: reprojection median {', '.join(f'{e:.1f}' for e in errs)} px "
          f"(eye-corner span {span:.0f} px)")
    return X


def build_mp(name, P):
    """MediaPipe 특징점이 있는 사진 (정면/옆모습)"""
    view = P.get("view", "front")
    raw = cv2.imread(os.path.join(SRC_DIR, P["src"]), cv2.IMREAD_UNCHANGED)
    if raw is None:
        raise SystemExit(f"cannot read {P['src']}")
    D = load_mp(P["src"])
    if D is None:
        raise SystemExit(f"no landmarks for {P['src']}: run tools/detect_landmarks.py")
    P3 = np.array(D["pts"], np.float64)
    P2 = P3[:, :2]
    if raw.ndim == 3 and raw.shape[2] == 4:
        alpha_src = raw[..., 3]
        img = raw[..., :3].copy()
        base = (alpha_src > 127).astype(np.uint8)
    else:
        img = raw
        base = wall_mask(img) if P.get("bg") == "wall" else np.ones(img.shape[:2], np.uint8)
    h, w = img.shape[:2]
    ipd = float(np.linalg.norm(P2[468] - P2[473]))

    if P.get("glasses"):
        G = dict(P["glasses"])
        G.setdefault("ridge", max(7, int(round(ipd / 22)) | 1))
        img, gm = remove_glasses(img, G)
        if view == "front":
            img = clean_lenses(img, G, P2)
        cv2.imwrite(os.path.join(OUT_DIR, f"face_glasses_mask_{name}.png"), gm * 255)

    cut = np.zeros((h, w), np.uint8)
    cv2.fillPoly(cut, [jaw_cut_polygon(P2, w, h, view, 0.04 * ipd, P.get("ears"))], 1)
    mask = keep_main((base & cut).astype(np.uint8), 4000)

    ye = float((P2[468, 1] + P2[473, 1]) / 2)
    top_override = None
    if P.get("head_top_ratio"):
        top_override = ye - P["head_top_ratio"] * (P2[152, 1] - ye)
    info = {"size": [w, h], "view": view, "yaw": D.get("yaw", 0.0), "pitch": D.get("pitch", 0.0),
            "mp": [[round(float(x), 2), round(float(y), 2)] for x, y in P2]}

    if view == "front":
        L = front_landmarks(P2, mask, top_override)
        info["landmarks"] = {k: [round(v[0], 2), round(v[1], 2)] for k, v in L.items()}
        # 고개 각도는 반만 바로잡는다: 완전히 세우면 사진과 달라 보이고(얼굴 아래가 길어짐), 게임에서도 보통 살짝 위에서 봄
        pitch = float(D.get("pitch", 0.0)) * P.get("pitch_fix", 0.5)
        info["shape_pitch"] = round(pitch, 2) if abs(pitch) > 1.0 else 0.0
        if abs(pitch) > 1.0:
            F, rowmap = pitch_fixed(P3, pitch, L, mask)
            info["shape_landmarks"] = {k: [round(v[0], 2), round(v[1], 2)] for k, v in F.items()}
            info["row_map"] = [[round(v, 2) for v in r] for r in rowmap]
            print(f"  {name}: pitch {pitch:.1f} deg -> head shape uses straightened landmarks "
                  f"(top {L['head_top'][1]:.0f}->{F['head_top'][1]:.0f}, nose {L['nose_tip'][1]:.0f}->{F['nose_tip'][1]:.0f}, "
                  f"chin {L['chin'][1]:.0f}->{F['chin'][1]:.0f})")
        er = ear_rows(P2, mask, L)
        if er:
            info["ear_rows"] = er
        if P.get("ba_views"):
            # 여러 방향 사진으로 계산한 얼굴의 입체 모양 (build_monster.fit_face_shape_to_photos 가 3D 얼굴을 이 모양에 맞춤)
            X3 = bundle_adjust(D, P["ba_views"])
            info["mp3d"] = [[round(float(v), 1) for v in p] for p in X3]
        top = L["head_top"][1]
    else:
        L = {}
        info["ears"] = {k: [float(v[0]), float(v[1])] for k, v in P.get("ears", {}).items()}
        band = mask[:, int(P2[:, 0].min()):int(P2[:, 0].max())].any(axis=1)
        top = float(np.argmax(band))

    skin_boxes, hair_boxes = auto_boxes(P2, P3, mask, view, max(0.0, top))
    skin_lab = lab_median(img, mask, skin_boxes)
    hair_lab = lab_median(img, mask, hair_boxes, dark=True)
    if P.get("match_colors_to"):
        R = read_info(P["match_colors_to"])
        img = match_colors_lab(img, skin_lab, hair_lab, np.array(R["skin_lab"]), np.array(R["hair_lab"]))
        skin_lab, hair_lab = np.array(R["skin_lab"]), np.array(R["hair_lab"])
    info["skin_lab"] = [float(v) for v in skin_lab]
    info["hair_lab"] = [float(v) for v in hair_lab]
    lab2bgr = lambda c: cv2.cvtColor(np.uint8([[np.clip(c, 0, 255)]]), cv2.COLOR_LAB2BGR)[0, 0].astype(int)  # noqa: E731
    hair_bgr = tuple(int(v) for v in lab2bgr(hair_lab))
    skin_bgr = tuple(int(v) for v in lab2bgr(skin_lab))
    info["hair_rgb"] = [hair_bgr[2], hair_bgr[1], hair_bgr[0]]
    info["skin_rgb"] = [skin_bgr[2], skin_bgr[1], skin_bgr[0]]

    if P.get("hair_tile"):
        ht = P["hair_tile"]
        if isinstance(ht, dict):         # 다른 사진(위에서 찍은 사진)에서 따옴
            timg = cv2.imread(os.path.join(SRC_DIR, ht["src"]), cv2.IMREAD_COLOR)
            TD = load_mp(ht["src"])
            box = ht["box"]
            t_ipd = float(np.linalg.norm(np.array(TD["pts"][468][:2]) - np.array(TD["pts"][473][:2])))
            # 같은 사람의 머리카락이라도 사진마다 밝기가 다름: 정면 사진의 머리카락색에 맞춤
            t_hair = lab_median(timg, np.ones(timg.shape[:2], np.uint8), [box], dark=True)
            if t_hair is not None:
                lab = cv2.cvtColor(timg, cv2.COLOR_BGR2LAB).astype(np.float32)
                lab += (np.array(hair_lab) - t_hair)
                timg = cv2.cvtColor(lab.clip(0, 255).astype(np.uint8), cv2.COLOR_LAB2BGR)
        else:
            timg, box, t_ipd = img, ht, ipd
        make_hair_tile(timg, box, os.path.join(OUT_DIR, f"face_hairtile_{name}.png"))
        info["hair_tile_m"] = round((box[1] - box[0]) / t_ipd * 0.063, 4)   # 타일 한 장의 실제 크기 (눈 사이 63mm 기준)

    filled = fill_outside(img, mask, hair_bgr)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_projection_{name}.png"), filled)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_mask_{name}.png"), mask * 255)
    er_, bl = P.get("alpha_erode", 25), P.get("alpha_blur", 14)
    amask = mask.copy()
    if view == "front" and info.get("ear_rows"):
        # 귀(얼굴 윤곽 밖으로 튀어나온 부분)는 정면 사진을 쓰지 않음: 볼 옆면에 늘어져 귀가 두 개처럼 보이지 않게
        oval = np.zeros((h, w), np.uint8)
        cv2.fillPoly(oval, [oval_polygon(P2)], 1)
        oval = cv2.dilate(oval, np.ones((int(0.04 * ipd) | 1, int(0.04 * ipd) | 1), np.uint8))
        y0, y1 = int(info["ear_rows"][0]), int(info["ear_rows"][1])
        rows = np.zeros((h, w), np.uint8)
        rows[max(0, y0):max(0, y1)] = 1
        amask = amask & ~(rows & ~oval).astype(bool)
        amask = amask.astype(np.uint8)
    soft = cv2.GaussianBlur(cv2.erode(amask * 255, np.ones((er_, er_), np.uint8)), (0, 0), bl)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_head_alpha_{name}.png"), soft)

    if P.get("glasses") and view == "front":
        G = P["glasses"]
        info["glasses"] = {"rims": [[list(p) for p in r] for r in G["rims"]], "bridge": [list(p) for p in G["bridge"]],
                           "temples": [[list(p) for p in t] for t in G["temples"]],
                           "rim_width": G["rim_width"], "bridge_width": G["bridge_width"],
                           "temple_width": G["temple_width"]}

    dbg = filled.copy()
    dbg[mask == 0] = (dbg[mask == 0] * 0.35).astype(np.uint8)
    r = max(2, int(ipd / 60))
    for x, y in P2:
        cv2.circle(dbg, (int(x), int(y)), max(1, r // 2), (0, 160, 0), -1)
    for lm, (x, y) in list(L.items()) + list(info.get("ears", {}).items()):
        cv2.circle(dbg, (int(x), int(y)), r * 2, (0, 255, 255), -1)
        cv2.putText(dbg, lm, (int(x) + 12, int(y) + 6), cv2.FONT_HERSHEY_SIMPLEX, ipd / 300, (0, 255, 255), 2)
    for k, v in info.get("shape_landmarks", {}).items():
        cv2.circle(dbg, (int(v[0]), int(v[1])), r * 2, (255, 0, 255), 2)
    for y in info.get("ear_rows", []):
        cv2.line(dbg, (0, int(y)), (w, int(y)), (255, 128, 0), 2)
    for y0, y1, x0, x1 in skin_boxes + hair_boxes:
        cv2.rectangle(dbg, (int(x0), int(y0)), (int(x1), int(y1)), (0, 0, 255), 2)
    cv2.imwrite(os.path.join(OUT_DIR, f"face_mask_debug_{name}.png"), dbg)
    with open(os.path.join(OUT_DIR, f"face_info_{name}.json"), "w") as f:
        json.dump(info, f, indent=1)
    print(name, view, "hair", info["hair_rgb"], "skin", info["skin_rgb"])


def build(name, P):
    if load_mp(P["src"]) is not None and "pr_fg" not in P:
        return build_mp(name, P)
    src = os.path.join(SRC_DIR, P["src"])
    img = cv2.imread(src, cv2.IMREAD_COLOR)
    if img is None:
        raise SystemExit(f"cannot read {src}")
    if P.get("glasses"):
        # 안경테를 지우고 주변 피부로 메움 (원본 크기에서. 3D 안경을 따로 씌움)
        img, gm = remove_glasses(img, P["glasses"])
        cv2.imwrite(os.path.join(OUT_DIR, f"face_glasses_mask_{name}.png"), gm * 255)
    if P.get("teeth_box"):
        y0, y1, x0, x1 = P["teeth_box"]
        roi = img[y0:y1, x0:x1].astype(np.float32)
        lum = roi.mean(axis=2, keepdims=True)
        teeth = np.clip((lum - 120) / 60, 0, 1)            # 밝은 곳(이)만
        roi = roi + teeth * (roi * 0.22 + 18)
        img[y0:y1, x0:x1] = roi.clip(0, 255).astype(np.uint8)
    k = P.get("upscale", 1)
    if k != 1:
        # 작은 사진: 크게 키우고 살짝 선명하게 (텍스처로 구울 때 덜 뭉개지게)
        img = cv2.resize(img, None, fx=k, fy=k, interpolation=cv2.INTER_LANCZOS4)
        soft = cv2.GaussianBlur(img, (0, 0), 1.2 * k)
        img = cv2.addWeighted(img, 1.3, soft, -0.3, 0)
    P = scaled_profile(P, k)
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

    if P.get("hair_tile"):
        make_hair_tile(img, P["hair_tile"], os.path.join(OUT_DIR, f"face_hairtile_{name}.png"))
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
        "landmarks": {n: [float(x), float(y)] for n, (x, y) in L.items()},
    }
    if P.get("ear_rows"):
        info["ear_rows"] = [P["ear_rows"][0] * k, P["ear_rows"][1] * k]
    if P.get("glasses"):
        G = P["glasses"]
        sc = lambda line: [[x * k, y * k] for x, y in line]  # noqa: E731
        info["glasses"] = {
            "rims": [sc(r) for r in G["rims"]],
            "bridge": sc(G["bridge"]),
            "temples": [sc(t) for t in G["temples"]],
            "rim_width": G["rim_width"] * k, "bridge_width": G["bridge_width"] * k, "temple_width": G["temple_width"] * k,
        }
    with open(os.path.join(OUT_DIR, f"face_info_{name}.json"), "w") as f:
        json.dump(info, f, indent=2)
    print(name, "hair", info["hair_rgb"], "skin", info["skin_rgb"])


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    names = sys.argv[1:] or list(PROFILES)
    for name in names:
        build(name, PROFILES[name])
        # 옆/위 사진 프로필은 정면 프로필의 색에 맞추므로 정면 다음에 이어서 만든다
        if len(sys.argv) > 1:
            for other, Q in PROFILES.items():
                if Q.get("match_colors_to") == name and other not in names:
                    build(other, Q)


if __name__ == "__main__":
    main()
