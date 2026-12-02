"""
Tileable procedural texture building blocks (numpy + OpenCV).

All maps are float32 arrays. Height maps are roughly 0..1, colour maps are linear-ish 0..1 RGB.
Every noise function wraps around, so the generated textures tile without seams.
"""
import numpy as np
import cv2


def rng(seed):
    return np.random.default_rng(seed)


def spectral(h, w, beta=1.8, seed=0, fmin=1.0, fmax=None, ax=1.0, ay=1.0):
    """Periodic 1/f^beta noise, zero mean, unit std. ax > 1 makes features longer along x (ay: along y)."""
    r = rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * h * ay
    fx = np.fft.fftfreq(w)[None, :] * w * ax
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    amp = 1.0 / np.power(f, beta)
    amp[f < fmin] = 0.0
    if fmax is not None:
        amp[f > fmax] = 0.0
    spec = amp * np.exp(1j * r.uniform(0, 2 * np.pi, (h, w)))
    n = np.real(np.fft.ifft2(spec)).astype(np.float32)
    n -= n.mean()
    n /= n.std() + 1e-9
    return n


def norm01(a):
    a = a.astype(np.float32)
    lo, hi = float(a.min()), float(a.max())
    return (a - lo) / (hi - lo + 1e-9)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-9), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def blur(a, sigma):
    """Wrap-around gaussian blur."""
    if sigma <= 0:
        return a
    k = int(sigma * 3) * 2 + 1
    p = k // 2 + 1
    pad = ((p, p), (p, p)) + (((0, 0),) if a.ndim == 3 else ())
    big = np.pad(a, pad, mode="wrap")
    out = cv2.GaussianBlur(big, (k, k), sigma, borderType=cv2.BORDER_REFLECT)
    return out[p:-p, p:-p]


def cells(h, w, n, seed, jitter=1.0, grid=None):
    """Tileable Worley/Voronoi: returns (F1 distance px, cell id, approx distance to the cell edge px)."""
    from scipy.spatial import cKDTree
    r = rng(seed)
    if grid:
        gy, gx = grid
        ys, xs = np.mgrid[0:gy, 0:gx]
        pts = np.stack([(ys + 0.5 + r.uniform(-0.5, 0.5, ys.shape) * jitter) * h / gy,
                        (xs + 0.5 + r.uniform(-0.5, 0.5, xs.shape) * jitter) * w / gx], -1).reshape(-1, 2)
    else:
        pts = r.uniform(0, 1, (n, 2)) * [h, w]
    pts = np.mod(pts, [h, w])
    tree = cKDTree(pts, boxsize=[h, w])
    yy, xx = np.mgrid[0:h, 0:w]
    q = np.mod(np.stack([yy.ravel() + 0.5, xx.ravel() + 0.5], -1), [h, w])
    d, i = tree.query(q, k=2)
    f1 = d[:, 0].reshape(h, w).astype(np.float32)
    f2 = d[:, 1].reshape(h, w).astype(np.float32)
    cid = i[:, 0].reshape(h, w)
    return f1, cid, (f2 - f1) * 0.5


def normal_map(height, strength):
    """Tangent-space normal map (OpenGL / Unity convention, +Y = up in the texture) from a wrapping height map."""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5
    nx = -dx * strength
    ny = dy * strength
    nz = np.ones_like(nx)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / l, ny / l, nz / l], -1) * 0.5 + 0.5


def mix(a, b, t):
    t = np.asarray(t, np.float32)
    t = t[..., None] if (t.ndim == 2 and np.ndim(a) == 3) else t
    return a * (1 - t) + b * t


def rgb(c, shape):
    return np.ones(shape + (3,), np.float32) * np.array(c, np.float32)


def tint_noise(shape, seed, amount, beta=1.6, fmin=1):
    """Slow colour variation (multiplicative): mostly brightness, a little warm/cool shift."""
    h, w = shape
    lum = spectral(h, w, beta, seed, fmin)
    warm = spectral(h, w, beta + 0.3, seed + 7, fmin)
    out = np.stack([lum + warm * 0.25, lum, lum - warm * 0.25], -1)
    return 1.0 + out * amount


def to_u8(a):
    return (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)


def save_jpg(path, img, q=90):
    a = to_u8(img)
    if a.ndim == 3:
        a = cv2.cvtColor(a, cv2.COLOR_RGB2BGR)
    cv2.imwrite(path, a, [cv2.IMWRITE_JPEG_QUALITY, q])


def save_png(path, img):
    a = to_u8(img)
    if a.ndim == 3 and a.shape[2] == 4:
        a = cv2.cvtColor(a, cv2.COLOR_RGBA2BGRA)
    elif a.ndim == 3:
        a = cv2.cvtColor(a, cv2.COLOR_RGB2BGR)
    cv2.imwrite(path, a, [cv2.IMWRITE_PNG_COMPRESSION, 9])


def lines_mask(h, w, positions, width, axis=1):
    """Soft lines at pixel positions along an axis (axis=1: vertical lines at x positions)."""
    n = w if axis == 1 else h
    coord = np.arange(n, dtype=np.float32)
    m = np.zeros(n, np.float32)
    for p in positions:
        d = np.abs(((coord - p + n / 2) % n) - n / 2)
        m = np.maximum(m, 1 - smoothstep(width * 0.5, width, d))
    return np.tile(m[None, :], (h, 1)) if axis == 1 else np.tile(m[:, None], (1, w))


def stains(h, w, seed, coverage=0.25, scale_beta=2.2, ring=True, fmin=3):
    """Water/dirt stains: returns (body, tide-line) masks. Soft interior, darker irregular rim."""
    n = spectral(h, w, scale_beta, seed, fmin=fmin) + spectral(h, w, 1.1, seed + 101, fmin=30) * 0.18
    thr = np.quantile(n, 1 - coverage * 0.6)
    inside = smoothstep(thr - 0.05, thr + 0.6, n)
    body = inside * (0.55 + 0.45 * smoothstep(thr + 0.8, thr, n))  # lighter towards the middle
    if not ring:
        return body, np.zeros_like(body)
    edge = np.exp(-((n - thr) ** 2) / (2 * 0.04 ** 2)).astype(np.float32)
    edge *= 0.5 + 0.5 * smoothstep(-0.5, 1.0, spectral(h, w, 1.5, seed + 102, fmin=8))
    return body, edge


def cracks(h, w, seed, count, step=(4, 9), length=(30, 140), branch=0.08, width=1):
    """Branching random-walk hairline cracks (wrapping). Returns mask 0..1."""
    r = rng(seed)
    big = np.zeros((h * 3, w * 3), np.float32)

    def walk(x, y, ang, n, inten):
        pts = [(x, y)]
        for _ in range(n):
            ang += r.normal(0, 0.35)
            d = r.uniform(*step)
            x, y = x + np.cos(ang) * d, y + np.sin(ang) * d
            pts.append((x, y))
            if r.uniform() < branch and inten > 0.3:
                walk(x, y, ang + r.choice([-1, 1]) * r.uniform(0.5, 1.2), int(n * 0.4), inten * 0.7)
        cv2.polylines(big, [np.array(pts, np.int32)], False, float(inten), width, cv2.LINE_AA)

    for _ in range(count):
        walk(r.uniform(h, 2 * h), r.uniform(w, 2 * w), r.uniform(0, 2 * np.pi), int(r.uniform(*length) / 6), r.uniform(0.6, 1.0))
    m = np.zeros((h, w), np.float32)
    for oy in range(3):
        for ox in range(3):
            m = np.maximum(m, big[oy * h:(oy + 1) * h, ox * w:(ox + 1) * w])
    return m


def clusters(h, w, seed, density=0.5, size_fmin=60, cluster_cov=0.2):
    """Soft speckle clusters (mold, rust spots, dust): speckles inside smooth cluster regions."""
    region = smoothstep(np.quantile(spectral(h, w, 2.2, seed, fmin=2), 1 - cluster_cov), 2.5, spectral(h, w, 2.2, seed, fmin=2))
    sp = smoothstep(1.2 - density, 2.6 - density, spectral(h, w, 0.6, seed + 1, fmin=size_fmin))
    return np.clip(region * (0.35 + sp), 0, 1) * region


def scratches(h, w, seed, count, length=(20, 120), width=1, angle_spread=0.35, base_angle=0.0):
    """Thin random scratch lines (wrapping), returns mask."""
    r = rng(seed)
    big = np.zeros((h * 3, w * 3), np.float32)
    for _ in range(count):
        y, x = r.uniform(h, 2 * h), r.uniform(w, 2 * w)
        a = base_angle + r.normal(0, angle_spread)
        L = r.uniform(*length)
        x2, y2 = x + np.cos(a) * L, y + np.sin(a) * L
        cv2.line(big, (int(x), int(y)), (int(x2), int(y2)), float(r.uniform(0.4, 1.0)), width, cv2.LINE_AA)
    m = np.zeros((h, w), np.float32)
    for oy in range(3):
        for ox in range(3):
            m = np.maximum(m, big[oy * h:(oy + 1) * h, ox * w:(ox + 1) * w])
    return m
