"""
Pré-processamento de um símbolo (um ou mais traços) para o classificador.

ESTE ARQUIVO É A REFERÊNCIA. O C# (src/MGR.Recognition/Neural/SymbolFeatures.cs) precisa produzir
exatamente os mesmos números; `make_golden.py` gera arquivos de conferência para os testes do C#.
Qualquer mudança aqui exige mudar o C# e regenerar os arquivos de referência.

Entrada: lista de traços; cada traço é uma lista de (x, y) em qualquer unidade (y cresce para baixo).
Saídas:
  image      float32 [1, 48, 48]  tinta binária, proporção preservada, centralizada
  trajectory float32 [64, 5]      (x, y, dx, dy, início_de_traço) reamostrado por comprimento
  extras     float32 [3]          (proporção h/(w+h), traços/4 limitado a 1, comprimento/tamanho/10 limitado a 1)
"""
from __future__ import annotations

import math

import numpy as np

IMAGE_SIZE = 48
IMAGE_MARGIN = 4.0
PEN_RADIUS = 1.25
TRAJECTORY_POINTS = 64
STAMP_STEP = 0.25


def _dist(ax, ay, bx, by):
    """Distância com a mesma fórmula do C# (Math.Sqrt(dx*dx + dy*dy)), para resultados idênticos."""
    dx = bx - ax
    dy = by - ay
    return math.sqrt(dx * dx + dy * dy)


def _clean(strokes):
    """Remove pontos repetidos seguidos e traços vazios."""
    result = []
    for stroke in strokes:
        cleaned = []
        for x, y in stroke:
            p = (float(x), float(y))
            if not cleaned or cleaned[-1] != p:
                cleaned.append(p)
        if cleaned:
            result.append(cleaned)
    return result


def _bounds(strokes):
    xs = [p[0] for s in strokes for p in s]
    ys = [p[1] for s in strokes for p in s]
    return min(xs), min(ys), max(xs), max(ys)


def render_image(strokes, size=IMAGE_SIZE):
    """Rasterizador determinístico: carimba um disco de raio PEN_RADIUS a cada STAMP_STEP pixels."""
    strokes = _clean(strokes)
    image = np.zeros((size, size), dtype=np.float32)
    if not strokes:
        return image[None]
    left, top, right, bottom = _bounds(strokes)
    w, h = right - left, bottom - top
    extent = max(w, h)
    scale = (size - 2 * IMAGE_MARGIN) / extent if extent > 0 else 1.0
    ox = (size - w * scale) / 2.0 - left * scale
    oy = (size - h * scale) / 2.0 - top * scale

    def stamp(cx, cy):
        r = PEN_RADIUS
        x0, x1 = max(0, int(math.floor(cx - r))), min(size - 1, int(math.ceil(cx + r)))
        y0, y1 = max(0, int(math.floor(cy - r))), min(size - 1, int(math.ceil(cy + r)))
        for py in range(y0, y1 + 1):
            for px in range(x0, x1 + 1):
                dx = (px + 0.5) - cx
                dy = (py + 0.5) - cy
                if dx * dx + dy * dy <= r * r:
                    image[py, px] = 1.0

    for stroke in strokes:
        pts = [(x * scale + ox, y * scale + oy) for x, y in stroke]
        stamp(*pts[0])
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            length = _dist(ax, ay, bx, by)
            steps = max(1, int(math.ceil(length / STAMP_STEP)))
            for k in range(1, steps + 1):
                t = k / steps
                stamp(ax + (bx - ax) * t, ay + (by - ay) * t)
    return image[None]


def resample_trajectory(strokes, n=TRAJECTORY_POINTS):
    """
    Reamostra todos os traços juntos por comprimento de arco (o salto entre traços não conta),
    garantindo pelo menos um ponto por traço. Coordenadas centradas na caixa e divididas pelo maior lado.
    """
    strokes = _clean(strokes)
    out = np.zeros((n, 5), dtype=np.float32)
    if not strokes:
        return out
    left, top, right, bottom = _bounds(strokes)
    extent = max(right - left, bottom - top)
    extent = extent if extent > 0 else 1.0
    cx, cy = (left + right) / 2.0, (top + bottom) / 2.0

    lengths = []
    for s in strokes:
        lengths.append(sum(_dist(a[0], a[1], b[0], b[1]) for a, b in zip(s, s[1:])))
    total = sum(lengths)
    count = len(strokes)
    remaining = n - count  # um ponto garantido por traço
    if remaining < 0:
        # Mais traços que pontos: usa só o primeiro ponto dos primeiros n traços.
        strokes, lengths, count, remaining = strokes[:n], lengths[:n], n, 0
        total = sum(lengths)
    alloc = [1 + (int(math.floor(remaining * l / total)) if total > 0 else 0) for l in lengths]
    # Distribui o que sobrou do arredondamento, do traço mais longo para o mais curto (empates pela ordem).
    leftover = n - sum(alloc)
    order = sorted(range(count), key=lambda i: (-lengths[i], i))
    for k in range(leftover):
        alloc[order[k % count]] += 1

    points = []
    for s, length, m in zip(strokes, lengths, alloc):
        for k in range(m):
            target = (length * k / (m - 1)) if m > 1 else 0.0
            points.append((_point_at(s, target), k == 0))

    prev = None
    for i, ((x, y), start) in enumerate(points):
        nx, ny = (x - cx) / extent, (y - cy) / extent
        dx, dy = (0.0, 0.0) if prev is None else (nx - prev[0], ny - prev[1])
        out[i] = (nx, ny, dx, dy, 1.0 if start else 0.0)
        prev = (nx, ny)
    return out


def _point_at(stroke, distance):
    """Ponto a uma distância de arco do início do traço."""
    if len(stroke) == 1 or distance <= 0:
        return stroke[0]
    walked = 0.0
    for a, b in zip(stroke, stroke[1:]):
        seg = _dist(a[0], a[1], b[0], b[1])
        if seg > 0 and walked + seg >= distance:
            t = (distance - walked) / seg
            return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
        walked += seg
    return stroke[-1]


def extras(strokes):
    strokes = _clean(strokes)
    if not strokes:
        return np.zeros(3, dtype=np.float32)
    left, top, right, bottom = _bounds(strokes)
    w, h = right - left, bottom - top
    extent = max(w, h) if max(w, h) > 0 else 1.0
    length = sum(_dist(a[0], a[1], b[0], b[1]) for s in strokes for a, b in zip(s, s[1:]))
    aspect = h / (w + h) if (w + h) > 0 else 0.5
    return np.array([aspect, min(1.0, len(strokes) / 4.0), min(1.0, length / extent / 10.0)], dtype=np.float32)


def features(strokes):
    return render_image(strokes), resample_trajectory(strokes), extras(strokes)
