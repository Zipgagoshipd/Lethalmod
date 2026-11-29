"""
활/화살 인벤토리 아이콘 (흰색 선, 투명 배경 - 바닐라 아이콘과 같은 스타일)을 그린다.

  python3 Blender/tools/make_item_icons.py   ->  Plugin/Jeongmonster/Assets/bow_icon.png, arrow_icon.png
"""
import math
import os

from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Plugin", "Jeongmonster", "Assets")
S = 4            # 4배로 그린 뒤 줄여서 부드럽게
N = 128 * S
WHITE = (255, 255, 255, 255)


def rot(p, a, c=(64, 64)):
    x, y = p[0] - c[0], p[1] - c[1]
    ca, sa = math.cos(a), math.sin(a)
    return (c[0] + x * ca - y * sa, c[1] + x * sa + y * ca)


def sc(pts):
    return [(x * S, y * S) for x, y in pts]


def bow_points(a):
    # 세로 활 (위아래 끝이 앞으로 살짝 휘는 리커브), 시위는 왼쪽
    pts = []
    for i in range(41):
        t = -1 + 2 * i / 40
        y = 64 + t * 50
        x = 70 - 22 * (1 - t * t) + 6 * max(0, abs(t) - 0.78) ** 2 / 0.22 ** 2 * 0.7
        pts.append(rot((x, y), a))
    return pts


def draw_arrow(d, a, x0, x1, y=64, head=12, w=5):
    tail, tip = rot((x0, y), a), rot((x1, y), a)
    d.line(sc([tail, tip]), fill=WHITE, width=w * S)
    h1, h2 = rot((x1 - head, y - head * 0.6), a), rot((x1 - head, y + head * 0.6), a)
    d.polygon(sc([rot((x1 + 4, y), a), h1, h2]), fill=WHITE)
    for k in (0, 8):   # 깃
        d.line(sc([rot((x0 + k, y), a), rot((x0 + k - 7, y - 8), a)]), fill=WHITE, width=4 * S)
        d.line(sc([rot((x0 + k, y), a), rot((x0 + k - 7, y + 8), a)]), fill=WHITE, width=4 * S)


def bow_icon():
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    a = math.radians(-35)
    pts = bow_points(a)
    d.line(sc(pts), fill=WHITE, width=9 * S, joint="curve")
    top, bot = pts[0], pts[-1]
    d.line(sc([top, bot]), fill=WHITE, width=2 * S)                  # 시위
    grip = rot((48, 64), a)
    d.ellipse([(grip[0] - 6) * S, (grip[1] - 6) * S, (grip[0] + 6) * S, (grip[1] + 6) * S], fill=WHITE)
    draw_arrow(d, a + math.pi, 36, 110, head=11, w=3)   # 시위에서 활 바깥쪽으로
    return img.resize((128, 128), Image.LANCZOS)


def arrow_icon():
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    draw_arrow(d, math.radians(-40), 14, 112, head=16, w=6)
    return img.resize((128, 128), Image.LANCZOS)


bow_icon().save(os.path.join(OUT, "bow_icon.png"))
arrow_icon().save(os.path.join(OUT, "arrow_icon.png"))
print("icons saved")
