"""
Perfil incompleto (P22): mede se ensinar só alguns símbolos puxa os outros para os ensinados.

Simula pessoas do HWRT com vários desenhos de cada símbolo: ensina 3 exemplos de metade dos símbolos e lê desenhos
novos dos ensinados e dos não ensinados. A regra testada: quando a melhor leitura do modelo é um símbolo que a pessoa
não ensinou, o exemplo pessoal de outro símbolo precisa ser mais parecido (desconto extra no cosseno) para vencer.

Uso: .venv/Scripts/python.exe partial_profile.py
"""
import collections
import pickle
import random
from pathlib import Path

import numpy as np

import personalize as Z
from dataset import DATA
from labels import app_label

AGGREGATE = 16925  # identificador que reúne a coleta de muita gente: não é uma pessoa


def main():
    raw = pickle.load(open(DATA, "rb"))
    model, labels, T = Z.load(Path(__file__).resolve().parent / "runs" / "v2")
    W = Z.F.normalize(model.weight.detach(), dim=1).numpy()
    scale = float(model.scale.detach())
    allowed = [l in Z.ELIGIBLE or l == Z.JUNK for l in labels]
    names = sorted({Z.canon(l) for l, a in zip(labels, allowed) if a})
    index = {n: i for i, n in enumerate(names)}
    by = collections.defaultdict(lambda: collections.defaultdict(list))
    for split in raw:
        for latex, user, strokes in raw[split]:
            label = app_label(latex)
            if user != AGGREGATE and label in Z.ELIGIBLE:
                by[user][Z.canon(label)].append([[(float(x), float(y)) for x, y in s] for s in strokes])
    rng = random.Random(1)
    people = []
    for symbols in by.values():
        rich = {l: v for l, v in symbols.items() if len(v) >= 4}
        if len(rich) >= 8:
            people.append({l: Z.embed(model, [(l, s) for s in rng.sample(v, min(len(v), 12))]) for l, v in rich.items()})
    deltas = (None, 0.0, 0.05, 0.1, 0.15, 0.2, 0.3)
    result = {d: [0, 0, 0, 0] for d in deltas}
    for person in people:
        unit = {l: e / np.linalg.norm(e, axis=1, keepdims=True) for l, e in person.items()}
        for _ in range(10):
            order = list(unit)
            rng.shuffle(order)
            taught = set(order[:len(order) // 2])
            for label, e in unit.items():
                E = e[3:]
                z = scale * (E @ W.T) / T
                base = np.full((len(E), len(names)), -1e9)
                for j, (l, a) in enumerate(zip(labels, allowed)):
                    if a:
                        k = index[Z.canon(l)]
                        base[:, k] = np.logaddexp(base[:, k], z[:, j])
                untaught_top = np.array([names[i] not in taught for i in base.argmax(1)])
                for d in deltas:
                    t = base.copy()
                    if d is not None:
                        for l in taught:
                            personal = scale * ((E @ unit[l][:3].T).max(1) - 0.1 - d * untaught_top) / T
                            t[:, index[l]] = np.logaddexp(t[:, index[l]], personal)
                    hits = int((t.argmax(1) == index[label]).sum())
                    r = result[d]
                    o = 0 if label in taught else 2
                    r[o] += hits
                    r[o + 1] += len(E)
    print(len(people), "pessoas")
    for d, (a, b, c, n) in result.items():
        print(f"desconto {'sem perfil' if d is None else d}: ensinados {100 * a / b:.2f}% de {b}; não ensinados {100 * c / n:.2f}% de {n}")


if __name__ == "__main__":
    main()
