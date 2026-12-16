"""
UJI Pen Characters v2 (CC BY 4.0, https://doi.org/10.24432/C5FG8S): 60 pessoas, 97 caracteres, 2 sessões cada.

40 pessoas ("trn") servem para calibrar e treinar; as 20 "tst" ficam só para a nota de escrita de pessoas novas.
O arquivo data/external/uji2/ujipenchars2.txt não vai para o git.
"""
from collections import defaultdict
from pathlib import Path

import numpy as np

FILE = Path(__file__).resolve().parents[1] / "data" / "external" / "uji2" / "ujipenchars2.txt"
# Caractere da UJI → classe do HWRT (letras e algarismos têm o mesmo nome).
CLASSES = {c: c for c in "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ()<>-"} | {"%": "\\%"}


def load():
    """Lista de (caractere, pessoa, sessão, traços); a pessoa começa com "trn" ou "tst"."""
    samples, strokes, head = [], [], None

    def close():
        if head and strokes:
            # As caixas da UPV têm 152 unidades por milímetro, as da UJI, 100: tudo em milímetros.
            unit = 152.0 if "UPV" in head[1] else 100.0
            samples.append((head[0], head[1], head[2], [s / unit for s in strokes]))

    with open(FILE, encoding="utf-8", errors="replace") as f:
        for line in f:
            parts = line.split()
            if not parts or parts[0] == "//":
                continue
            if parts[0] == "WORD":
                close()
                person, session = parts[2].rsplit("-", 1)
                head, strokes = (parts[1], person, int(session)), []
            elif parts[0] == "POINTS":
                values = np.array([float(v) for v in parts[3:]]).reshape(-1, 2)
                strokes.append(values)
    close()
    return [s for s in samples if s[0] in CLASSES]


def training_samples(people):
    """(classe do HWRT, traços) das primeiras "people" pessoas "trn"; as demais "trn" servem para escolher o modelo."""
    chosen = set(sorted({p for _, p, _, _ in load() if p.startswith("trn")})[:people])
    return [(CLASSES[c], [s.astype(np.float32) for s in strokes]) for c, p, _, strokes in load() if p in chosen]


def by_person(split):
    people = defaultdict(lambda: defaultdict(dict))
    for char, person, session, strokes in load():
        if person.startswith(split):
            people[person][char][session] = strokes
    return people
