"""Conjunto de treino: HWRT + classes sintéticas + lixo, com aumento de dados que imita o mouse."""
import math
import pickle
import random
from pathlib import Path

import numpy as np
import torch
from torch.utils.data import Dataset

import preprocess as P
from labels import JUNK, SYNTHETIC_CLASSES, app_label

DATA = Path(__file__).resolve().parents[1] / "data" / "external" / "hwrt" / "hwrt.pkl"
_OFFSETS = np.array([(dx, dy) for dy in range(-2, 3) for dx in range(-2, 3)], dtype=np.int64)


def render_fast(strokes, size=P.IMAGE_SIZE):
    """Mesma imagem de preprocess.render_image (mesmos carimbos e o mesmo teste de distância), vetorizada."""
    strokes = P._clean(strokes)
    image = np.zeros((size, size), dtype=np.float32)
    if not strokes:
        return image[None]
    left, top, right, bottom = P._bounds(strokes)
    w, h = right - left, bottom - top
    extent = max(w, h)
    scale = (size - 2 * P.IMAGE_MARGIN) / extent if extent > 0 else 1.0
    ox = (size - w * scale) / 2.0 - left * scale
    oy = (size - h * scale) / 2.0 - top * scale
    centers = []
    for stroke in strokes:
        pts = [(x * scale + ox, y * scale + oy) for x, y in stroke]
        centers.append(pts[0])
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            length = P._dist(ax, ay, bx, by)
            steps = max(1, int(math.ceil(length / P.STAMP_STEP)))
            k = np.arange(1, steps + 1, dtype=np.float64) / steps
            centers.extend(zip(ax + (bx - ax) * k, ay + (by - ay) * k))
    c = np.asarray(centers, dtype=np.float64)
    base = np.floor(c).astype(np.int64)
    px = base[:, None, 0] + _OFFSETS[None, :, 0]
    py = base[:, None, 1] + _OFFSETS[None, :, 1]
    dx = (px + 0.5) - c[:, None, 0]
    dy = (py + 0.5) - c[:, None, 1]
    hit = (dx * dx + dy * dy <= P.PEN_RADIUS * P.PEN_RADIUS) & (px >= 0) & (px < size) & (py >= 0) & (py < size)
    image[py[hit], px[hit]] = 1.0
    return image[None]


def _to_lists(strokes):
    return [[(float(x), float(y)) for x, y in s] for s in strokes]


def augment(strokes, rng: random.Random):
    """Variações de escrita com mouse: inclinação, proporção, rotação, tremor, pontos esparsos e ordem."""
    pts = np.concatenate(strokes)
    center = (pts.min(0) + pts.max(0)) / 2
    size = max(float(np.ptp(pts[:, 0])), float(np.ptp(pts[:, 1])), 1.0)
    angle = math.radians(rng.uniform(-8, 8))
    shear = rng.uniform(-0.25, 0.25)
    sx, sy = rng.uniform(0.85, 1.2), rng.uniform(0.85, 1.2)
    cos, sin = math.cos(angle), math.sin(angle)
    matrix = np.array([[cos, -sin], [sin, cos]]) @ np.array([[sx, shear], [0, sy]])
    noise = rng.uniform(0, 0.012) * size
    keep = rng.uniform(0.55, 1.0)
    out = []
    for s in strokes:
        s = (s - center) @ matrix.T
        if len(s) > 2:
            mask = np.array([True] + [rng.random() < keep for _ in range(len(s) - 2)] + [True])
            s = s[mask]
        s = s + np.array([[rng.gauss(0, noise), rng.gauss(0, noise)] for _ in range(len(s))])
        if len(strokes) > 1:
            s = s + np.array([rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03)]) * size
        if rng.random() < 0.3:
            s = s[::-1]
        out.append(s)
    if len(out) > 1 and rng.random() < 0.3:
        rng.shuffle(out)
    return out


def _scribble(rng: random.Random):
    strokes = []
    for _ in range(rng.randint(1, 3)):
        n = rng.randint(12, 40)
        p = np.cumsum(np.array([[rng.gauss(0, 1), rng.gauss(0, 1)] for _ in range(n)]), axis=0) * 10
        strokes.append(p)
    return strokes


def _merge(a, b, rng: random.Random, overlap: bool):
    """Dois símbolos colados (agrupamento errado) — lado a lado ou um por cima do outro."""
    def norm(strokes):
        pts = np.concatenate(strokes)
        lo, hi = pts.min(0), pts.max(0)
        s = max(float((hi - lo).max()), 1.0)
        return [(st - lo) / s * 100 for st in strokes]
    a, b = norm(a), norm(b)
    shift = np.array([rng.uniform(10, 40), rng.uniform(-20, 20)]) if overlap else np.array([rng.uniform(80, 115), rng.uniform(-15, 15)])
    return a + [st + shift for st in b]


class SymbolDataset(Dataset):
    def __init__(self, split: str, classes=None, users=None, train=False, junk_ratio=0.08, seed=0):
        self.split, self.train, self.seed = split, train, seed
        with open(DATA, "rb") as f:
            raw = pickle.load(f)[split]
        if users is not None:
            raw = [s for s in raw if s[1] in users]
        samples = [(latex, strokes) for latex, _, strokes in raw]
        by_label = {}
        for latex, strokes in samples:
            by_label.setdefault(latex, []).append(strokes)
        for target, (source, how) in SYNTHETIC_CLASSES.items():
            for strokes in by_label.get(source, []):
                if how == "rotate180":
                    samples.append((target, [-s[::-1] for s in strokes]))
        if classes is None:
            classes = sorted({latex for latex, _ in samples}) + [JUNK]
        self.classes = classes
        self.index = {c: i for i, c in enumerate(classes)}
        kept = [(self.index[latex], strokes) for latex, strokes in samples if latex in self.index]

        # Tudo num bloco contínuo: cópia barata para os processos auxiliares do DataLoader (Windows usa spawn).
        self.labels_array = np.array([label for label, _ in kept], dtype=np.int64)
        stroke_sizes = [len(st) for _, strokes in kept for st in strokes]
        self.points = np.concatenate([st for _, strokes in kept for st in strokes]).astype(np.float32)
        self.stroke_offsets = np.concatenate([[0], np.cumsum(stroke_sizes)]).astype(np.int64)
        self.sample_offsets = np.concatenate([[0], np.cumsum([len(strokes) for _, strokes in kept])]).astype(np.int64)
        self.count = len(kept)
        self.junk = int(self.count * junk_ratio)

    def _strokes(self, i):
        first, last = self.sample_offsets[i], self.sample_offsets[i + 1]
        return [self.points[self.stroke_offsets[k]:self.stroke_offsets[k + 1]] for k in range(first, last)]

    def __len__(self):
        return self.count + self.junk

    def labels(self):
        return [app_label(c) for c in self.classes]

    def __getitem__(self, i):
        rng = random.Random((self.seed, i, torch.initial_seed() if self.train else 0).__hash__())
        if i < self.count:
            label, strokes = int(self.labels_array[i]), self._strokes(i)
            if self.train:
                strokes = augment(strokes, rng)
        else:
            label = self.index[JUNK]
            kind = rng.random()
            if kind < 0.4:
                strokes = _scribble(rng)
            else:
                a = self._strokes(rng.randrange(self.count))
                b = self._strokes(rng.randrange(self.count))
                strokes = _merge(a, b, rng, overlap=kind < 0.7)
            if self.train:
                strokes = augment(strokes, rng)
        lists = _to_lists(strokes)
        image = render_fast(lists)
        trajectory = P.resample_trajectory(lists)
        extra = P.extras(lists)
        return torch.from_numpy(image), torch.from_numpy(trajectory), torch.from_numpy(extra), label
