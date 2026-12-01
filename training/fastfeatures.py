"""
Versões vetorizadas (numpy) de preprocess.render_image e preprocess.resample_trajectory, só para o treino.

preprocess.py continua sendo a referência que o C# reproduz (SymbolFeatures, conferido pelos casos de
preprocess-golden.json). Aqui as mesmas contas são feitas em lote, na mesma ordem e em float64, para
que o resultado seja o mesmo: check_fast_features() compara as duas versões em milhares de amostras.
Motivo: no treino, a preparação das amostras em Python puro era o gargalo (a placa de vídeo esperava).
"""
import math

import numpy as np

import preprocess as P

_OFFSETS = np.array([(dx, dy) for dy in range(-2, 3) for dx in range(-2, 3)], dtype=np.int64)


def _clean(strokes):
    """Como preprocess._clean: tira pontos repetidos seguidos e traços vazios (arrays float64 (n, 2))."""
    result = []
    for stroke in strokes:
        s = np.asarray(stroke, dtype=np.float64).reshape(-1, 2)
        if len(s) == 0:
            continue
        keep = np.ones(len(s), dtype=bool)
        keep[1:] = np.any(s[1:] != s[:-1], axis=1)
        result.append(s[keep])
    return result


def _bounds(strokes):
    pts = np.concatenate(strokes)
    return float(pts[:, 0].min()), float(pts[:, 1].min()), float(pts[:, 0].max()), float(pts[:, 1].max())


def render(strokes, size=P.IMAGE_SIZE):
    strokes = _clean(strokes)
    image = np.zeros((size, size), dtype=np.float32)
    if not strokes:
        return image[None]
    left, top, right, bottom = _bounds(strokes)
    w, h = right - left, bottom - top
    extent = max(w, h)
    scale = (size - 2 * P.IMAGE_MARGIN) / extent if extent > 0 else 1.0
    ox = (size - w * scale) / 2.0 - left * scale
    oy = (size - h * scale) / 2.0 - top * scale

    parts = []
    for stroke in strokes:
        pts = np.empty_like(stroke)
        pts[:, 0] = stroke[:, 0] * scale + ox
        pts[:, 1] = stroke[:, 1] * scale + oy
        parts.append(pts[:1])
        if len(pts) > 1:
            a, b = pts[:-1], pts[1:]
            dx, dy = b[:, 0] - a[:, 0], b[:, 1] - a[:, 1]
            length = np.sqrt(dx * dx + dy * dy)
            steps = np.maximum(1, np.ceil(length / P.STAMP_STEP)).astype(np.int64)
            seg = np.repeat(np.arange(len(a)), steps)
            first = np.repeat(np.cumsum(steps) - steps, steps)
            k = np.arange(len(seg), dtype=np.int64) - first + 1
            t = k / steps[seg]
            parts.append(np.stack([a[seg, 0] + (b[seg, 0] - a[seg, 0]) * t, a[seg, 1] + (b[seg, 1] - a[seg, 1]) * t], 1))
    c = np.concatenate(parts)
    base = np.floor(c).astype(np.int64)
    px = base[:, None, 0] + _OFFSETS[None, :, 0]
    py = base[:, None, 1] + _OFFSETS[None, :, 1]
    dx = (px + 0.5) - c[:, None, 0]
    dy = (py + 0.5) - c[:, None, 1]
    hit = (dx * dx + dy * dy <= P.PEN_RADIUS * P.PEN_RADIUS) & (px >= 0) & (px < size) & (py >= 0) & (py < size)
    image[py[hit], px[hit]] = 1.0
    return image[None]


def trajectory(strokes, n=P.TRAJECTORY_POINTS):
    strokes = _clean(strokes)
    out = np.zeros((n, 5), dtype=np.float32)
    if not strokes:
        return out
    left, top, right, bottom = _bounds(strokes)
    extent = max(right - left, bottom - top)
    extent = extent if extent > 0 else 1.0
    cx, cy = (left + right) / 2.0, (top + bottom) / 2.0

    # Comprimentos acumulados em ordem (cumsum soma em sequência, como o laço da referência).
    cumulative = []
    for s in strokes:
        d = np.diff(s, axis=0)
        seg = np.sqrt(d[:, 0] * d[:, 0] + d[:, 1] * d[:, 1])
        cumulative.append((seg, np.cumsum(seg)))
    lengths = [float(c[-1]) if len(c) else 0.0 for _, c in cumulative]
    total = sum(lengths)
    count = len(strokes)
    remaining = n - count
    if remaining < 0:
        strokes, cumulative, lengths, count, remaining = strokes[:n], cumulative[:n], lengths[:n], n, 0
        total = sum(lengths)
    alloc = [1 + (int(math.floor(remaining * l / total)) if total > 0 else 0) for l in lengths]
    leftover = n - sum(alloc)
    order = sorted(range(count), key=lambda i: (-lengths[i], i))
    for k in range(leftover):
        alloc[order[k % count]] += 1

    xs, ys, starts = [], [], []
    for s, (seg, cum), length, m in zip(strokes, cumulative, lengths, alloc):
        k = np.arange(m)
        target = (length * k / (m - 1)) if m > 1 else np.zeros(1)
        px = np.full(m, s[0, 0])
        py = np.full(m, s[0, 1])
        if len(s) > 1:
            inside = target > 0
            i = np.searchsorted(cum, target[inside], side="left")
            past = i >= len(seg)
            i = np.minimum(i, len(seg) - 1)
            walked = np.where(i > 0, cum[np.maximum(i - 1, 0)], 0.0)
            t = (target[inside] - walked) / seg[i]
            qx = s[i, 0] + (s[i + 1, 0] - s[i, 0]) * t
            qy = s[i, 1] + (s[i + 1, 1] - s[i, 1]) * t
            qx[past], qy[past] = s[-1, 0], s[-1, 1]
            px[inside], py[inside] = qx, qy
        xs.append(px)
        ys.append(py)
        st = np.zeros(m, dtype=bool)
        st[0] = True
        starts.append(st)

    nx = (np.concatenate(xs) - cx) / extent
    ny = (np.concatenate(ys) - cy) / extent
    dx = np.concatenate([[0.0], np.diff(nx)])
    dy = np.concatenate([[0.0], np.diff(ny)])
    out[:, 0], out[:, 1], out[:, 2], out[:, 3] = nx, ny, dx, dy
    out[:, 4] = np.concatenate(starts)
    return out


def check_fast_features(samples=3000, seed=0):
    """Compara com a referência em amostras aumentadas do HWRT; devolve (imagens diferentes, maior diferença na trajetória)."""
    import random

    import dataset as D

    ds = D.SymbolDataset("test", train=False, seed=seed)
    rng = random.Random(seed)
    image_mismatch, worst = 0, 0.0
    for _ in range(samples):
        strokes = D.augment(ds._strokes(rng.randrange(ds.count)), rng)
        lists = D._to_lists(strokes)
        image_mismatch += int(not np.array_equal(render(strokes), P.render_image(lists)))
        worst = max(worst, float(np.abs(trajectory(strokes) - P.resample_trajectory(lists)).max()))
    return image_mismatch, worst
