"""
Modelo de grupo: um conjunto de traços é um símbolo completo, só um pedaço, ou tem traços de mais de um símbolo?

Diferente do modelo de pares (pair_model.py), vê o desenho do grupo inteiro e o que há em volta: três imagens pequenas
(os traços do grupo; os outros; os feitos logo antes e logo depois) e algumas medidas proporcionais. Treina só com
fórmulas montadas de pessoas do treino (HWRT e UJI). O agrupamento escolhe a divisão dos traços com a melhor nota.

Uso: .venv/Scripts/python.exe group_model.py treino PASTA... --out runs/grupo
     .venv/Scripts/python.exe group_model.py medir --out runs/grupo PASTA...
"""
import argparse
import collections
import math
import sys
import time
from multiprocessing import Pool
from pathlib import Path

import numpy as np
import torch
from torch import nn

from group_lab import ROOT, load, score

DEVICE = "cuda" if torch.cuda.is_available() else "cpu"
SIZE = 32
MAX_STROKES = 4
SCALARS = 9
REACH = 0.6  # vizinhos: até esta fração do tamanho do maior dos dois traços ou do traço típico
NEAREST = 6


class Region:
    """Traços de uma região com caixas, distâncias e a tinta em pontos igualmente espaçados."""

    def __init__(self, strokes):
        self.n = len(strokes)
        xy = [s[:, :2] for s in strokes]
        self.box = np.array([[p[:, 0].min(), p[:, 1].min(), p[:, 0].max(), p[:, 1].max()] for p in xy])
        self.size = np.maximum(np.maximum(self.box[:, 2] - self.box[:, 0], self.box[:, 3] - self.box[:, 1]), 1e-6)
        self.unit = max(float(np.median(self.size)), 1e-6)
        self.ink = [resample(p, self.unit / 24) for p in xy]
        self.order = np.argsort([s[0, 2] for s in strokes], kind="stable")
        self.rank = np.empty(self.n, int)
        self.rank[self.order] = np.arange(self.n)
        self.gap = np.full((self.n, self.n), np.inf)
        coarse = [p[::2] if len(p) > 4 else p for p in self.ink]
        for a in range(self.n):
            for b in range(a + 1, self.n):
                dx = max(self.box[a, 0] - self.box[b, 2], self.box[b, 0] - self.box[a, 2], 0)
                dy = max(self.box[a, 1] - self.box[b, 3], self.box[b, 1] - self.box[a, 3], 0)
                far = math.hypot(dx, dy)
                if far <= 1.2 * max(self.size[a], self.size[b], self.unit):
                    far = polyline_distance(coarse[a], coarse[b])
                self.gap[a, b] = self.gap[b, a] = far
        limit = REACH * np.maximum(np.maximum.outer(self.size, self.size), self.unit)
        near = self.gap <= limit
        self.neighbors = []
        for a in range(self.n):
            c = [b for b in np.argsort(self.gap[a], kind="stable") if near[a, b] and b != a][:NEAREST]
            self.neighbors.append(set(c))
        for a in range(self.n):
            for b in list(self.neighbors[a]):
                self.neighbors[b].add(a)

    def groups(self):
        """Grupos ligados de até MAX_STROKES traços."""
        seen = set()
        frontier = [frozenset([i]) for i in range(self.n)]
        while frontier:
            following = []
            for g in frontier:
                if g in seen:
                    continue
                seen.add(g)
                if len(g) < MAX_STROKES:
                    following += [g | {b} for a in g for b in self.neighbors[a] if b not in g]
            frontier = following
        return sorted((tuple(sorted(g)) for g in seen), key=lambda g: (len(g), g))

    def features(self, group):
        members = list(group)
        b = self.box[members]
        left, top, right, bottom = b[:, 0].min(), b[:, 1].min(), b[:, 2].max(), b[:, 3].max()
        w, h = right - left, bottom - top
        size = max(w, h, 1e-6)
        side = 1.3 * max(size, 0.5 * self.unit) + 0.6 * self.unit
        origin = np.array([(left + right) / 2 - side / 2, (top + bottom) / 2 - side / 2])
        ranks = self.rank[members]
        inside = np.zeros(self.n, bool)
        inside[members] = True
        near_time = {int(self.order[r]) for r in (ranks.min() - 1, ranks.max() + 1) if 0 <= r < self.n} - set(members)
        image = np.zeros((3, SIZE, SIZE), np.float32)
        for i in range(self.n):
            x = self.box[i]
            if x[0] > origin[0] + side or x[2] < origin[0] or x[1] > origin[1] + side or x[3] < origin[1]:
                continue
            drawn = splat((self.ink[i] - origin) * (SIZE / side))
            channel = 0 if inside[i] else 1
            image[channel] = np.maximum(image[channel], drawn)
            if i in near_time:
                image[2] = np.maximum(image[2], drawn)
        outer = self.gap[members][:, ~inside].min() if (~inside).any() else 4 * self.unit
        inner = 0.0
        if len(members) > 1:
            g = self.gap[np.ix_(members, members)].copy()
            np.fill_diagonal(g, np.inf)
            inner = g.min(1).max()
        local = np.median(self.size[np.argsort(np.abs(self.rank - ranks.mean()), kind="stable")[:7]])
        scalars = np.array([
            len(members) / 4, math.log(size / self.unit), math.log(size / local), min(w / size, 1), min(h / size, 1),
            min(inner / self.unit, 2), min(outer / self.unit, 2), min(inner / (inner + outer + 0.02 * self.unit), 1),
            min((ranks.max() - ranks.min() + 1 - len(members)), 4) / 4], np.float32)
        return image, np.clip(scalars, -3, 3)


def polyline_distance(p, q):
    """Menor distância entre dois traços (zero se eles se cruzam)."""
    p = np.repeat(p, 2, 0) if len(p) == 1 else p
    q = np.repeat(q, 2, 0) if len(q) == 1 else q

    def to_segments(x, a, b):
        d = b - a
        t = np.clip(((x[:, None] - a) * d).sum(2) / np.maximum((d * d).sum(1), 1e-12), 0, 1)
        return ((x[:, None] - (a + t[..., None] * d)) ** 2).sum(2).min()

    def side(a, b, c):
        return (b[..., 0] - a[..., 0]) * (c[..., 1] - a[..., 1]) - (b[..., 1] - a[..., 1]) * (c[..., 0] - a[..., 0])

    a, b, c, d = p[:-1, None], p[1:, None], q[None, :-1], q[None, 1:]
    if ((side(a, b, c) * side(a, b, d) < 0) & (side(c, d, a) * side(c, d, b) < 0)).any():
        return 0.0
    return math.sqrt(min(to_segments(p, q[:-1], q[1:]), to_segments(q, p[:-1], p[1:])))


def resample(p, step):
    """Pontos igualmente espaçados ao longo do traço."""
    if len(p) < 2:
        return p[:1].astype(float)
    d = np.hypot(*np.diff(p, axis=0).T)
    along = np.concatenate([[0], np.cumsum(d)])
    if along[-1] <= 0:
        return p[:1].astype(float)
    t = np.linspace(0, along[-1], max(2, int(math.ceil(along[-1] / step)) + 1))
    return np.stack([np.interp(t, along, p[:, 0]), np.interp(t, along, p[:, 1])], 1)


def splat(q):
    """Desenha os pontos com interpolação bilinear; a tinta de cada pixel vai até 1."""
    q = q - 0.5
    f = np.floor(q).astype(int)
    r = q - f
    out = np.zeros(SIZE * SIZE, np.float32)
    for ox, oy, w in ((0, 0, (1 - r[:, 0]) * (1 - r[:, 1])), (1, 0, r[:, 0] * (1 - r[:, 1])), (0, 1, (1 - r[:, 0]) * r[:, 1]), (1, 1, r[:, 0] * r[:, 1])):
        x, y = f[:, 0] + ox, f[:, 1] + oy
        k = (x >= 0) & (x < SIZE) & (y >= 0) & (y < SIZE)
        np.maximum.at(out, y[k] * SIZE + x[k], w[k].astype(np.float32))
    return out.reshape(SIZE, SIZE)


def answer(group, own):
    """0 = completo, 1 = pedaço, 2 = traços de mais de um símbolo."""
    k = own[list(group)]
    if (k != k[0]).any():
        return 2
    return 0 if (own == k[0]).sum() == len(group) else 1


def examples(job):
    sample, seed = job
    rng = np.random.default_rng(seed)
    region = Region(sample["strokes"])
    by = collections.defaultdict(list)
    for g in region.groups():
        by[answer(g, sample["own"])].append(g)
    complete = by[0]
    picked = [(g, 0) for g in complete] + [(g, 1) for g in by[1]]
    mixed = by[2]
    keep = min(len(mixed), 2 * len(complete) + 4)
    picked += [(mixed[i], 2) for i in rng.choice(len(mixed), keep, replace=False)] if mixed else []
    rows = [(*region.features(g), y) for g, y in picked]
    return (np.stack([(r[0] * 255).astype(np.uint8) for r in rows]), np.stack([r[1] for r in rows]), np.array([r[2] for r in rows], np.int64))


class Net(nn.Module):
    def __init__(self, width=24):
        super().__init__()
        def block(a, b):
            return nn.Sequential(nn.Conv2d(a, b, 3, padding=1, bias=False), nn.BatchNorm2d(b), nn.ReLU(), nn.MaxPool2d(2))
        self.see = nn.Sequential(block(3, width), block(width, 2 * width), block(2 * width, 3 * width), block(3 * width, 4 * width))
        self.decide = nn.Sequential(nn.Linear(4 * width * 4 + SCALARS, 96), nn.ReLU(), nn.Dropout(0.25), nn.Linear(96, 3))

    def forward(self, image, scalars):
        return self.decide(torch.cat([self.see(image).flatten(1), scalars], 1))


def build(folders, pool, step=1):
    jobs = [(s, i) for i, s in enumerate(s for f in folders for s in load(f, step))]
    parts = pool.map(examples, jobs, chunksize=32)
    return tuple(np.concatenate([p[k] for p in parts]) for k in range(3))


def train(args):
    torch.manual_seed(1)
    torch.set_num_threads(8)
    start = time.time()
    with Pool(args.workers) as pool:
        x, s, y = build(args.pastas, pool)
    print(f"{len(y)} grupos {np.bincount(y)} em {time.time() - start:.0f} s", flush=True)
    net = Net().to(DEVICE)
    print(sum(p.numel() for p in net.parameters()), "parâmetros")
    optimizer = torch.optim.AdamW(net.parameters(), 2e-3, weight_decay=1e-3)
    batch = 512
    steps = args.epochs * (len(y) // batch)
    schedule = torch.optim.lr_scheduler.OneCycleLR(optimizer, 3e-3, total_steps=steps)
    rng = np.random.default_rng(1)
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    for epoch in range(args.epochs):
        net.train()
        total = 0.0
        order = rng.permutation(len(y))[:len(y) // batch * batch].reshape(-1, batch)
        for idx in order:
            idx = np.sort(idx)
            noisy = s[idx] + rng.normal(0, 0.03, (batch, SCALARS)).astype(np.float32)
            loss = nn.functional.cross_entropy(net(torch.from_numpy(x[idx]).to(DEVICE).float() / 255, torch.from_numpy(noisy).to(DEVICE)), torch.from_numpy(y[idx]).to(DEVICE), label_smoothing=0.02)
            optimizer.zero_grad()
            loss.backward()
            optimizer.step()
            schedule.step()
            total += loss.item()
        torch.save({k: v.cpu() for k, v in net.state_dict().items()}, out / "group.pt")
        print(f"época {epoch + 1}: perda {total / len(order):.4f}  {time.time() - start:.0f} s", flush=True)


def best_partition(n, groups, cost):
    """Divisão dos traços de menor custo, por programação dinâmica em cada ilha."""
    parent = list(range(n))
    def root(a):
        while parent[a] != a:
            a = parent[a]
        return a
    for g in groups:
        for b in g[1:]:
            parent[root(b)] = root(g[0])
    islands = collections.defaultdict(list)
    for i in range(n):
        islands[root(i)].append(i)
    label = np.zeros(n, int)
    count = 0
    for island in islands.values():
        local = {v: k for k, v in enumerate(island)}
        starts = collections.defaultdict(list)
        for g, c in zip(groups, cost):
            if g[0] in local:
                starts[local[g[0]]].append((sum(1 << local[i] for i in g), c, g))
        # Busca em feixe sobre o primeiro traço ainda livre: exata nas ilhas comuns, limitada nas enormes.
        states = {0: (0.0, None, None)}
        history = {0: (0.0, None, None)}
        full = (1 << len(island)) - 1
        while states and full not in history or any(m != full for m in states):
            following = {}
            for mask, (c0, _, _) in sorted(states.items(), key=lambda kv: kv[1][0])[:3000]:
                if mask == full:
                    continue
                first = (~mask & (mask + 1)).bit_length() - 1
                for m, c, g in starts[first]:
                    if not m & mask:
                        new = mask | m
                        total = c0 + c
                        if new not in history or total < history[new][0] - 1e-12:
                            history[new] = following[new] = (total, mask, g)
            states = following
        mask = full
        while mask:
            _, previous, g = history[mask]
            label[list(g)] = count
            count += 1
            mask = previous
    return label


def grouper(net, mode="peso"):
    net.eval()
    def group(strokes):
        region = Region(strokes)
        groups = region.groups()
        rows = [region.features(g) for g in groups]
        with torch.no_grad():
            logp = torch.log_softmax(net(torch.from_numpy(np.stack([r[0] for r in rows])), torch.from_numpy(np.stack([r[1] for r in rows]))), 1).numpy()
        weight = np.array([len(g) for g in groups]) if mode == "peso" else 1
        return best_partition(region.n, groups, -logp[:, 0] * weight)
    return group


def export(args):
    """Grava o ONNX do app e um exemplo com as notas, para o teste conferir as contas do C#."""
    import json
    net = Net()
    net.load_state_dict(torch.load(Path(args.out) / "group.pt", map_location="cpu"))
    net.eval()
    torch.onnx.export(net, (torch.zeros(2, 3, SIZE, SIZE), torch.zeros(2, SCALARS)), str(ROOT / "assets" / "models" / "group-model.onnx"),
                      input_names=["image", "scalars"], output_names=["logits"],
                      dynamic_axes={"image": {0: "n"}, "scalars": {0: "n"}, "logits": {0: "n"}}, opset_version=17, dynamo=False)
    # Desenho feito aqui, sem letra de ninguém: "1+=" e um "x" pequeno em cima.
    line = lambda a, b, t: np.array([[a[0] + (b[0] - a[0]) * k / 10, a[1] + (b[1] - a[1]) * k / 10, t + 10 * k] for k in range(11)])
    strokes = [line((0, 0), (1, 40), 0), line((20, 21), (45, 20), 300), line((32, 8), (33, 33), 600), line((60, 15), (84, 16), 900),
               line((60, 26), (84, 25), 1200), line((95, -10), (108, 5), 1500), line((107, -11), (94, 6), 1800)]
    region = Region(strokes)
    groups = region.groups()
    rows = [region.features(g) for g in groups]
    with torch.no_grad():
        logp = torch.log_softmax(net(torch.from_numpy(np.stack([r[0] for r in rows])), torch.from_numpy(np.stack([r[1] for r in rows]))), 1).numpy()
    golden = {"strokes": [s.tolist() for s in strokes], "groups": [{"members": [int(i) for i in g], "cost": float(-c[0]), "scalars": [float(v) for v in r[1]]}
                                                                  for g, c, r in zip(groups, logp, rows)]}
    (ROOT / "tests" / "MGR.Recognition.Tests" / "Neural" / "group-model-golden.json").write_text(json.dumps(golden), encoding="utf-8")


def measure(args):
    net = Net()
    net.load_state_dict(torch.load(Path(args.out) / "group.pt", map_location="cpu"))
    for folder in args.pastas:
        samples = load(folder)
        for mode in ("peso", "soma"):
            start = time.time()
            r = score(samples, grouper(net, mode))
            print(f"{Path(folder).name:10} {mode}: símbolos {r['simbolos']:.2%}  fórmulas {r['formulas']}/{r['de']}  partidos {r['partidos']}  juntados {r['juntados']}"
                  f"  vários traços {r['varios_tracos']:.1%}  {1000 * (time.time() - start) / len(samples):.0f} ms  {r['erros'].most_common(8)}", flush=True)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("acao", choices=["treino", "medir", "exportar"])
    parser.add_argument("pastas", nargs="*")
    parser.add_argument("--out", default=str(ROOT / "training" / "runs" / "grupo"))
    parser.add_argument("--epochs", type=int, default=8)
    parser.add_argument("--workers", type=int, default=4)
    args = parser.parse_args()
    {"treino": train, "medir": measure, "exportar": export}[args.acao](args)
