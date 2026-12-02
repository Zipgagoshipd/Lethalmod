import os, sys, cv2, numpy as np
d = sys.argv[1]; out = sys.argv[2]; suffix = sys.argv[3] if len(sys.argv) > 3 else "_a"
names = sorted(f[:-len(suffix) - 6] for f in os.listdir(d) if f.endswith(suffix + ".bytes"))
T = 256
cols = 8
rows = (len(names) + cols - 1) // cols
sheet = np.zeros((rows * (T + 18), cols * T, 3), np.uint8)
for i, n in enumerate(names):
    img = cv2.imread(os.path.join(d, n + suffix + ".bytes"), cv2.IMREAD_UNCHANGED)
    if img is None: continue
    if img.ndim == 2: img = cv2.cvtColor(img, cv2.COLOR_GRAY2BGR)
    if img.shape[2] == 4:
        a = img[..., 3:4].astype(np.float32) / 255
        bg = np.full_like(img[..., :3], 90)
        img = (img[..., :3] * a + bg * (1 - a)).astype(np.uint8)
    h, w = img.shape[:2]
    s = T / max(h, w)
    img = cv2.resize(img, (int(w * s), int(h * s)), interpolation=cv2.INTER_AREA)
    r, c = divmod(i, cols)
    y, x = r * (T + 18), c * T
    sheet[y:y + img.shape[0], x:x + img.shape[1]] = img
    cv2.putText(sheet, n[:30], (x + 3, y + T + 13), cv2.FONT_HERSHEY_SIMPLEX, 0.4, (200, 200, 200), 1)
cv2.imwrite(out, sheet)
print(len(names))
