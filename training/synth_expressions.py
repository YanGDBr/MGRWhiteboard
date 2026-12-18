"""
Expressões sintéticas para medir e calibrar o reconhecimento (R3).

Cada símbolo vem da escrita de uma pessoa do HWRT que o modelo nunca viu (o teste do HWRT e as pessoas
separadas para a validação no treino) e é montado numa expressão sorteada por uma gramática de álgebra,
física e química: linha de base, altura de minúscula, expoente, índice e fração com variação de pessoa para
pessoa. Parênteses, "t" e "=" vêm dos mesmos geradores do treino (o HWRT não os tem).

As expressões que estão nas gravações de teste da pessoa ficam de fora, para o conjunto nunca imitar o teste.
A saída fica em data/synthetic/<nome>/, no formato do InkRecorder, fora do git (deriva do HWRT, ODbL).

Uso: .venv/Scripts/python.exe synth_expressions.py --count 600 --out ../data/synthetic/dev --seed 1
"""
import argparse
import glob
import json
import math
import pickle
import random
from pathlib import Path

import numpy as np

from dataset import DATA, _equals, _letter_t, _paren

ROOT = Path(__file__).resolve().parents[1]

# Rótulo do app → rótulos do HWRT (o primeiro que tiver exemplos; Δ tem duas formas).
HWRT = {
    "−": ["-"], "·": ["\\cdot"], "→": ["\\rightarrow"], "⇌": ["\\rightleftharpoons"], "Δ": ["\\Delta", "\\triangle"],
    "π": ["\\pi"], "ρ": ["\\rho"], "ω": ["\\omega"], "λ": ["\\lambda"], "μ": ["\\mu"], "θ": ["\\theta"],
    "α": ["\\alpha"], "≤": ["\\leq"], "≥": ["\\geq"], "≠": ["\\neq"], "<": ["<"], ">": [">"], "+": ["+"],
}
PROCEDURAL = {"(", ")", "t", "="}

# Posição vertical de cada tipo de símbolo, em "em" (altura de algarismo = 1; y cresce para baixo; linha de base em 0).
ASCENDERS = set("bdfhklt") | {"λ", "θ", "δ"}
DESCENDERS = set("gpqy") | {"ρ", "μ"}
SMALL = set("acemnorsuvwxz") | {"α", "ω", "π"}
WIDE = {"−", "=", "→", "⇌", "←"}
OPERATORS = {"+", "−", "=", "·", "→", "⇌", "<", ">", "≤", "≥", "≠"}


class Style:
    """Jeito de escrever de uma "pessoa" sorteada: proporções, espaço entre símbolos e inclinação da linha."""

    def __init__(self, rng: random.Random):
        self.x_height = rng.uniform(0.55, 0.8)
        self.space = rng.uniform(0.12, 0.4)
        self.script = rng.uniform(0.5, 0.72)
        if VARIED:
            self.space = rng.uniform(0.08, 0.6)
            self.touch = rng.choice([0.0, 0.0, 0.05, 0.15])
            self.loose = rng.uniform(0.0, 0.08)
        self.drift = rng.uniform(0.0, 0.05)
        self.size_jitter = rng.uniform(0.0, 0.1)
        self.angle = math.radians(rng.gauss(0, 1.5))
        self.em = rng.uniform(28, 48)  # altura de algarismo em pixels de tela


class Box:
    """Tinta já posicionada: lista de símbolos (rótulo, traços) e a caixa que eles ocupam."""

    def __init__(self, symbols=None):
        self.symbols = symbols or []

    def bounds(self):
        pts = np.concatenate([st for _, strokes in self.symbols for st in strokes])
        return pts[:, 0].min(), pts[:, 1].min(), pts[:, 0].max(), pts[:, 1].max()

    def shifted(self, dx, dy):
        return Box([(label, [st + np.array([dx, dy]) for st in strokes]) for label, strokes in self.symbols])

    def scaled(self, k, ox=0.0, oy=0.0):
        return Box([(label, [(st - np.array([ox, oy])) * k + np.array([ox, oy]) for st in strokes]) for label, strokes in self.symbols])


class Ink:
    """Exemplos de cada símbolo por pessoas que o modelo não viu."""

    def __init__(self, rng: random.Random, source="unseen"):
        with open(DATA, "rb") as f:
            raw = pickle.load(f)
        users = sorted({u for _, u, _ in raw["train"]})
        shuffler = random.Random(0)
        shuffler.shuffle(users)
        held_out = set(users[:max(1, int(len(users) * 0.1))])  # as mesmas pessoas de train.split_users()
        # "unseen": pessoas que o classificador não viu (para medir); "train": as do treino do classificador (para
        # treinar o agrupamento sem repetir os desenhos do conjunto de medição).
        unseen = (raw["test"] + [s for s in raw["train"] if s[1] in held_out]) if source == "unseen" \
            else [s for s in raw["train"] if s[1] not in held_out]
        self.by_label = {}
        for latex, _, strokes in unseen:
            cleaned = clean([np.asarray(s, dtype=np.float64) for s in strokes], latex)
            if cleaned is not None:
                self.by_label.setdefault(latex, []).append(cleaned)
        self.rng = rng

    def use_people(self, people):
        """Letras, algarismos e parênteses passam a vir da UJI, de uma pessoa por expressão, no tamanho real dela."""
        self.people = people

    def next_person(self):
        self.person = self.rng.choice(self.people) if getattr(self, "people", None) else None
        if self.person:
            boxes = [np.concatenate(s)[:, 1] for c in "0123456789" for s in self.person.get(c, {}).values()]
            self.height = float(np.median([b.max() - b.min() for b in boxes]))
            self.base = float(np.median([b.max() for b in boxes]))

    def real_size(self, label):
        """Desenho da pessoa na escala da linha (algarismo = 1, base em 0), ou None se o símbolo não é da UJI."""
        drawings = self.person.get(label) if getattr(self, "person", None) and label not in ("−", "<", ">") else None
        if not drawings:
            return None
        session = getattr(self, "session", None)
        strokes = drawings.get(sorted(drawings)[session]) if session is not None and len(drawings) > session else self.rng.choice(list(drawings.values()))
        return [(s - np.array([0.0, self.base])) / self.height for s in strokes]

    def has(self, label):
        return label in PROCEDURAL or any(self.by_label.get(h) for h in HWRT.get(label, [label]))

    def strokes(self, label):
        rng = self.rng
        if label in ("(", ")"):
            return [np.asarray(s, dtype=np.float64) for s in _paren(rng, label == "(")]
        if label == "t":
            return [np.asarray(s, dtype=np.float64) for s in _letter_t(rng)]
        if label == "=":
            dashes = self.by_label["-"]
            return [np.asarray(s, dtype=np.float64) for s in _equals(rng, rng.choice(dashes), rng.choice(dashes))]
        if label == "8" and rng.random() < 0.25 and self.by_label.get("0"):
            # Oito feito com dois laços (comum no mouse): um "0" pequeno em cima de outro, encostados.
            top, bottom = rng.choice(self.by_label["0"]), rng.choice(self.by_label["0"])
            def fit(strokes, height, y):
                pts = np.concatenate(strokes)
                lo, hi = pts.min(0), pts.max(0)
                k = height / max(hi[1] - lo[1], 1e-6)
                return [(s - (lo + hi) / 2) * k + np.array([0.0, y]) for s in strokes]
            # Proporções variadas: o laço de cima pode ser menor ou maior, mais largo ou mais estreito que o de baixo.
            upper = rng.uniform(0.35, 0.6)
            first = fit(top, upper, -(1 - upper) / 2 - rng.uniform(-0.03, 0.02))
            widen = rng.uniform(0.7, 1.5)
            first = [s * np.array([widen, 1.0]) for s in first]
            return first + fit(bottom, 1 - upper, upper / 2)
        options = [x for h in HWRT.get(label, [label]) for x in self.by_label.get(h, [])]
        return [s.copy() for s in rng.choice(options)]


# Barras de fração às vezes mais curtas que o conteúdo (conjunto "fractions", para o R30).
SHORT_BARS = False

# Escrita espaçada: nenhum símbolo é posto encostado no vizinho de propósito (nas gravações de mouse isso é raro).
SPACED = False

# Escrita variada: cada fórmula sorteia o espaço entre símbolos (apertada a bem solta) e o quanto as partes de um
# símbolo ficam soltas. Serve para o agrupamento não aprender o espaçamento fixo do gerador.
VARIED = False


def curved_x(rng):
    """O "x" de duas curvas de costas uma para a outra, ")(", que se encostam ou quase (comum fora da escrita de risco)."""
    t = np.linspace(0, 1, 24)
    bulge, lean = rng.uniform(0.2, 0.38), rng.uniform(-0.05, 0.12)
    gap = rng.uniform(-0.04, 0.12) if rng.random() < 0.7 else rng.uniform(-0.12, -0.04)
    left = np.stack([bulge * np.sin(math.pi * t) ** rng.uniform(0.7, 1.2) - bulge - gap / 2 + lean * (0.5 - t), t * rng.uniform(0.9, 1.05)], 1)
    right = np.stack([bulge + gap / 2 - bulge * rng.uniform(0.85, 1.1) * np.sin(math.pi * t) + lean * (0.5 - t), t * rng.uniform(0.9, 1.05) + rng.gauss(0, 0.04)], 1)
    if rng.random() < 0.3:
        right = right[::-1]
    wobble = lambda: np.cumsum(np.array([[rng.gauss(0, 0.004), rng.gauss(0, 0.004)] for _ in t]), 0)
    return [left + wobble(), right + wobble()]


def loosen(strokes, amount, rng):
    """Afasta um pouco os traços de um símbolo uns dos outros (barra do F longe da haste, riscos do "=" mais abertos)."""
    if len(strokes) < 2 or rng.random() > 0.5:
        return strokes
    pts = np.concatenate(strokes)
    size = max(float(np.ptp(pts[:, 0])), float(np.ptp(pts[:, 1])), 1e-6)
    return [s + np.array([rng.gauss(0, amount), rng.gauss(0, amount)]) * size for s in strokes]

# Traços que cada símbolo costuma ter, no máximo; exemplos com mais são retoques ou ruído da coleta do HWRT.
MAX_STROKES = {"E": 4, "#": 4, "\\rightleftharpoons": 4, "\\neq": 3, "H": 3, "A": 3, "F": 3, "I": 3, "K": 3, "N": 3,
               "\\pi": 3, "\\leq": 2, "\\geq": 2, "+": 2, "-": 1, "\\cdot": 1, "x": 2, "t": 2, "T": 2, "X": 2}
DOTTED = {"i", "j", "\\cdot", "!", "\\div", ";", ":"}


def clean(strokes, latex):
    """Sem os pingos acidentais (menos de 4% do tamanho) e sem exemplos com traços demais; None se não sobra nada."""
    pts = np.concatenate(strokes)
    size = max(float(np.ptp(pts[:, 0])), float(np.ptp(pts[:, 1])), 1e-6)
    if latex not in DOTTED:
        strokes = [s for s in strokes if max(float(np.ptp(s[:, 0])), float(np.ptp(s[:, 1]))) >= 0.04 * size]
    if not strokes or len(strokes) > MAX_STROKES.get(latex, 3):
        return None
    return strokes


def place(strokes, label, style: Style, rng: random.Random):
    """Põe um símbolo na escala da linha: altura (ou largura) conforme o tipo e a posição vertical."""
    pts = np.concatenate(strokes)
    lo, hi = pts.min(0), pts.max(0)
    w, h = max(hi[0] - lo[0], 1e-6), max(hi[1] - lo[1], 1e-6)
    jitter = 1 + rng.uniform(-style.size_jitter, style.size_jitter)
    xh = style.x_height
    if label in WIDE:
        width = {"−": 0.55, "=": 0.55, "→": 1.1, "⇌": 1.1, "←": 1.1}[label] * jitter
        k = width / w
        center = -0.42
        top = center - h * k / 2
    elif label == "·":
        k = rng.uniform(0.1, 0.2) / max(w, h)
        top = -0.42 - h * k / 2
    elif label in ("+", "<", ">", "≤", "≥", "≠"):
        k = 0.55 * jitter / max(w, h)
        top = -0.42 - h * k / 2
    elif label in ("(", ")"):
        k = 1.25 * jitter / h
        top = -1.02
    elif label in ASCENDERS or label.isupper() or label.isdigit() or label == "Δ":
        k = 1.0 * jitter / h
        top = -h * k
    elif label in DESCENDERS:
        k = (xh + 0.35) * jitter / h
        top = -xh
    elif label == "i":
        k = (xh + 0.25) * jitter / h
        top = -h * k
    else:  # minúsculas sem haste e gregas pequenas
        k = xh * jitter / h
        top = -h * k
    top += rng.gauss(0, style.drift)
    return Box([(label, [(s - lo) * k + np.array([0.0, top]) for s in strokes])])


def layout(node, style: Style, ink: Ink, rng: random.Random):
    """Monta a tinta de um nó: ("sym", rótulo), ("row", [nós]), ("sup", base, row), ("sub", base, row), ("frac", num, den)."""
    kind = node[0]
    if kind == "sym" and VARIED and node[1] == "x" and rng.random() < 0.35:
        return place(curved_x(rng), "x", style, rng)
    if kind == "sym" and (real := ink.real_size(node[1])) is not None:
        if VARIED:
            real = loosen(real, style.loose, rng)
        left = min(s[:, 0].min() for s in real)
        dy = rng.gauss(0, style.drift)
        return Box([(node[1], [s + np.array([-left, dy]) for s in real])])
    if kind == "sym":
        drawn = ink.strokes(node[1])
        return place(loosen(drawn, style.loose, rng) if VARIED else drawn, node[1], style, rng)
    if kind == "row":
        out = Box()
        cursor = 0.0
        for child in node[1]:
            box = layout(child, style, ink, rng)
            if not box.symbols:
                continue
            left, _, right, _ = box.bounds()
            gap = style.space * rng.uniform(0.7, 1.3) if rng.random() > 0.12 else rng.uniform(-0.06, 0.03)
            if VARIED:
                gap = style.space * rng.uniform(0.6, 1.5) if rng.random() >= style.touch else rng.uniform(-0.06, 0.03)
            if SPACED:
                gap = max(style.space, 0.2) * rng.uniform(0.9, 1.7)
            if child[0] == "sym" and child[1] in OPERATORS or out.symbols and out.symbols[-1][0] in OPERATORS:
                gap *= 1.4
            if not out.symbols:
                gap = 0
            out.symbols += box.shifted(cursor + gap - left, 0).symbols
            cursor = out.bounds()[2]
        return out
    if kind in ("sup", "sub"):
        base = layout(node[1], style, ink, rng)
        script = layout(node[2], style, ink, rng)
        bl, bt, br, bb = base.bounds()
        if node[1][0] == "sub":
            # Expoente de uma base com índice (v₀²): a altura vem da letra, não do índice.
            _, bt, _, bb = Box(base.symbols[:1]).bounds()
        # A perna de y, g, p, q não conta: expoente e índice se apoiam na linha de base (y = 0).
        if bt < 0 < bb:
            bb = min(bb, 0.05)
        sl, st, sr, sb = script.bounds()
        k = style.script * rng.uniform(0.9, 1.1)
        script = script.scaled(k, sl, 0)
        sl, st, sr, sb = script.bounds()
        height = bb - bt
        if kind == "sup":
            # O expoente fica com a base (de baixo) perto do meio da altura da base.
            dy = (bt + 0.45 * height) - sb + rng.gauss(0, 0.05)
        else:
            dy = (bb - 0.35 * height) - st + rng.gauss(0, 0.05)
        dx = br + (rng.uniform(0.2, 0.7) * style.space if VARIED and rng.random() >= style.touch else rng.uniform(0.08, 0.25) if SPACED else rng.uniform(0.02, 0.12) if rng.random() > 0.2 else rng.uniform(-0.06, 0.0)) - sl
        return Box(base.symbols + script.shifted(dx, dy).symbols)
    if kind == "sqrt":
        # Raiz: o "visto" à esquerda e a barra em cima do radicando, num traço só ou em dois seguidos.
        radicand = layout(node[1], style, ink, rng)
        rl, rt, rr, rb = radicand.bounds()
        top, bottom = rt - rng.uniform(0.08, 0.2), rb + rng.uniform(0.0, 0.12)
        height = bottom - top
        width = rng.uniform(0.35, 0.55) * height
        x0 = rl - rng.uniform(0.08, 0.2)
        def jitter(points):
            dense = []
            for (ax, ay), (bx, by) in zip(points, points[1:]):
                for t in np.linspace(0, 1, 10, endpoint=False):
                    dense.append((ax + (bx - ax) * t, ay + (by - ay) * t))
            dense.append(points[-1])
            pts = np.array(dense)
            return pts + np.array([[rng.gauss(0, 0.01), rng.gauss(0, 0.01)] for _ in pts])
        tick = rng.random() < 0.7
        check = ([(x0 - width, top + 0.55 * height), (x0 - 0.75 * width, top + 0.45 * height)] if tick else [(x0 - 0.7 * width, top + 0.4 * height)]) \
            + [(x0 - 0.4 * width, bottom), (x0, top)]
        end = rr + rng.uniform(0.05, 0.25)
        bar = [(x0, top + rng.uniform(-0.03, 0.03)), (end, top + rng.uniform(-0.05, 0.05))]
        strokes = [jitter(check + bar[1:])] if rng.random() < 0.4 else [jitter(check), jitter(bar)]
        return Box([("√", strokes)] + radicand.symbols)
    if kind == "frac":
        k = rng.uniform(0.8, 1.0)
        num = layout(node[1], style, ink, rng).scaled(k)
        den = layout(node[2], style, ink, rng).scaled(k)
        nl, nt, nr, nb = num.bounds()
        dl, dt, dr, db = den.bounds()
        width = max(nr - nl, dr - dl) + rng.uniform(0.1, 0.35)
        if SHORT_BARS and rng.random() < 0.5:
            # Barra mais curta que o numerador ou o denominador (o fim do numerador passa da ponta, R30).
            width = max(nr - nl, dr - dl) * rng.uniform(0.6, 0.9)
        bar_strokes = ink.strokes("−")
        bar = place(bar_strokes, "−", style, rng)
        bl, bt, br, bb = bar.bounds()
        bar = bar.scaled(width / max(br - bl, 1e-6), bl, (bt + bb) / 2)
        bl, bt, br, bb = bar.bounds()
        bar = bar.shifted(-bl, -0.42 - (bt + bb) / 2)
        bl, bt, br, bb = bar.bounds()
        gap = rng.uniform(0.08, 0.22) if rng.random() > 0.3 else rng.uniform(-0.04, 0.02)
        if SPACED:
            gap = rng.uniform(0.12, 0.35)
        num = num.shifted((width - (nr - nl)) / 2 - nl + rng.uniform(-0.08, 0.08), bt - gap - nb)
        den = den.shifted((width - (dr - dl)) / 2 - dl + rng.uniform(-0.08, 0.08), bb + gap - dt)
        # A barra vem depois do numerador ou antes dele, como as pessoas fazem.
        parts = num.symbols + [("\\frac", bar.symbols[0][1])] + den.symbols
        return Box(parts)
    raise ValueError(kind)


def text(node):
    """Texto linear do app (MathText) do nó."""
    kind = node[0]
    if kind == "sym":
        return node[1]
    if kind == "row":
        return "".join(text(c) for c in node[1])
    if kind == "sup":
        return f"{text(node[1])}^{{{text(node[2])}}}"
    if kind == "sub":
        return f"{text(node[1])}_{{{text(node[2])}}}"
    if kind == "frac":
        return f"\\frac{{{text(node[1])}}}{{{text(node[2])}}}"
    if kind == "sqrt":
        return f"\\sqrt{{{text(node[1])}}}"
    raise ValueError(kind)


# --- Gramática -------------------------------------------------------------------------------------------------

def S(label):
    return ("sym", label)


def R(*items):
    out = []
    for item in items:
        if isinstance(item, str):
            out.extend(S(c) for c in item)
        elif item[0] == "row":
            out.extend(item[1])
        else:
            out.append(item)
    return ("row", out)


def sup(base, exponent):
    return ("sup", S(base) if isinstance(base, str) else base, R(exponent))


def sub(base, index):
    return ("sub", S(base) if isinstance(base, str) else base, R(index))


def frac(num, den):
    return ("frac", R(num), R(den))


def sqrt(radicand):
    return ("sqrt", R(radicand))


VARIABLES = list("xyzabnmtk")
LETTERS = list("abcdefghkmnpqrstuvwxyz") + list("ABCDEFHKMNPRSTUVWZ")
GREEK = ["α", "θ", "λ", "μ", "π", "ρ", "ω", "Δ"]


def number(rng, low=1, high=20):
    return str(rng.randint(low, high))


def coefficient(rng):
    return "" if rng.random() < 0.35 else str(rng.randint(2, 9))


def op(rng):
    return rng.choice(["+", "−"])


def algebra(rng):
    v = rng.choice(VARIABLES[:5])
    w = rng.choice([x for x in VARIABLES[:5] if x != v])
    choice = rng.randrange(14)
    if choice == 0:
        return R(coefficient(rng) + v, op(rng), number(rng), "=", number(rng))
    if choice == 1:
        return R(sup(v, "2"), op(rng), coefficient(rng) + v, op(rng), number(rng), "=", "0")
    if choice == 2:
        return R(number(rng, 2, 9), "(", v, op(rng), number(rng, 1, 9), ")", "=", number(rng))
    if choice == 3:
        return R(sup(R("(", v, op(rng), w, ")"), str(rng.randint(2, 3))))
    if choice == 4:
        return R(frac(number(rng, 1, 9), number(rng, 2, 9)), op(rng), frac(number(rng, 1, 9), number(rng, 2, 9)))
    if choice == 5:
        return R(frac(R(v, op(rng), number(rng, 1, 9)), R(v, op(rng), number(rng, 1, 9))))
    if choice == 6:
        f = rng.choice("fgh")
        return R(f, "(", v, ")", "=", coefficient(rng), sup(v, str(rng.randint(2, 3))), op(rng), number(rng, 1, 9))
    if choice == 7:
        return R(coefficient(rng) + v, op(rng), number(rng, 1, 9), rng.choice(["<", ">", "≤", "≥"]), number(rng))
    if choice == 8:
        return R(sub(v, "1"), op(rng), sub(v, "2"), "=", number(rng))
    if choice == 9:
        return R(sub("a", "n"), "=", sub("a", "1"), "+", "(", "n", "−", "1", ")", rng.choice(["r", "q"]))
    if choice == 10:
        return R(sup(v, str(rng.randint(2, 4))), "·", sup(v, str(rng.randint(2, 4))), "=", sup(v, str(rng.randint(4, 8))))
    if choice == 11:
        return R(v, "=", frac(R(number(rng, 1, 9), op(rng), w), number(rng, 2, 9)))
    if choice == 12:
        return R(v, "≠", number(rng, 0, 9)) if rng.random() < 0.5 else R(v, "=", sqrt(R(sup("a", "2"), "+", sup("b", "2"))))
    if choice == 13 and rng.random() < 0.5:
        return R(sqrt(number(rng, 2, 99)), "=", number(rng, 2, 9)) if rng.random() < 0.5 else R(sqrt(v), "+", number(rng, 1, 9))
    return R(sup(v, "2"), "+", sup(w, "2"), "=", sup(rng.choice(["r", "c", "d"]), "2"))


PHYSICS = [
    lambda r: R("F", "=", "k", "·", "x"),
    lambda r: R("W", "=", "F", "·", "d"),
    lambda r: R("P", "=", frac("W", "Δt")),
    lambda r: R(sub("E", "c"), "=", frac(R("m", "·", sup("v", "2")), "2")),
    lambda r: R(sub("E", "p"), "=", "m", "·", "g", "·", "h"),
    lambda r: R("Q", "=", "m", "·", "c", "·", "ΔT"),
    lambda r: R("U", "=", "R", "·", "i"),
    lambda r: R("P", "=", "R", "·", sup("i", "2")),
    lambda r: R("Q", "=", "m", "·", "v"),
    lambda r: R("I", "=", "F", "·", "Δt"),
    lambda r: R("d", "=", frac("m", "V")),
    lambda r: R("p", "=", frac("F", "A")),
    lambda r: R("v", "=", "λ", "·", "f"),
    lambda r: R("T", "=", frac("1", "f")),
    lambda r: R("ω", "=", frac("Δθ", "Δt")),
    lambda r: R("v", "=", "ω", "·", "R"),
    lambda r: R(sub("a", "c"), "=", frac(sup("v", "2"), "R")),
    lambda r: R(sup("v", "2"), "=", sup(sub("v", "0"), "2"), "+", "2", "a", "Δs"),
    lambda r: R("s", "=", sub("s", "0"), "+", sub("v", "0"), "t", "+", frac(R("a", sup("t", "2")), "2")),
    lambda r: R("v", "=", sub("v", "0"), "+", "a", "t"),
    lambda r: R("P", "=", "m", "·", "g"),
    lambda r: R(sub("F", "at"), "=", "μ", "·", "N"),
    lambda r: R("F", "=", frac(R("k", "·", "q", "·", "Q"), sup("d", "2"))),
    lambda r: R("E", "=", frac("F", "q")),
    lambda r: R("p", "·", "V", "=", "n", "·", "R", "·", "T"),
    lambda r: R(frac(R(sub("p", "1"), sub("V", "1")), sub("T", "1")), "=", frac(R(sub("p", "2"), sub("V", "2")), sub("T", "2"))),
    lambda r: R("n", "=", frac("c", "v")),
    lambda r: R(frac("1", "f"), "=", frac("1", "p"), "+", frac("1", "q")),
    lambda r: R("i", "=", frac("ΔQ", "Δt")),
    lambda r: R("E", "=", "h", "·", "f"),
    lambda r: R("M", "=", "F", "·", "d"),
    lambda r: R(sub("R", "eq"), "=", sub("R", "1"), "+", sub("R", "2")),
    lambda r: R("μ", "=", frac(sub("F", "at"), "N")),
    lambda r: R("Δs", "=", "v", "·", "Δt"),
    lambda r: R(sub("v", "m"), "=", frac("Δs", "Δt")),
    lambda r: R("F", "=", "m", "·", "g"),
]


ELEMENTS = ["H", "O", "C", "N", "Na", "Cl", "Ca", "K", "Mg", "S", "Al", "Cu", "Zn", "Fe", "Ag"]


def element(rng, name=None, count=None):
    name = name or rng.choice(ELEMENTS)
    count = count if count is not None else (rng.choice(["", "", "2", "3", "4"]))
    items = list(name)
    if count:
        last = items.pop()
        return R(*items, sub(last, count))
    return R(*items)


def compound(rng):
    choice = rng.randrange(10)
    if choice == 0:
        return R(element(rng, "H", "2"), element(rng, "S", ""), element(rng, "O", "4"))
    if choice == 1:
        return R(element(rng, "Na", ""), element(rng, "O", ""), element(rng, "H", ""))
    if choice == 2:
        return R(element(rng, "K", ""), element(rng, "Cl", ""))
    if choice == 3:
        return R(element(rng, "N", ""), element(rng, "H", "3"))
    if choice == 4:
        return R(element(rng, "C", "6"), element(rng, "H", "12"), element(rng, "O", "6"))
    if choice == 5:
        return R(element(rng, "Mg", ""), element(rng, "O", ""))
    if choice == 6:
        return R(element(rng, "Al", "2"), element(rng, "O", "3"))
    if choice == 7:
        return R(element(rng, "H", ""), element(rng, "Cl", ""))
    if choice == 8:
        return R(element(rng, "Zn", ""), element(rng, "S", ""), element(rng, "O", "4"))
    return R(element(rng), element(rng, "O", rng.choice(["", "2", "3"])))


def chemistry(rng):
    choice = rng.randrange(6)
    if choice == 0:
        return compound(rng)
    if choice == 1:
        return R(element(rng, "C", ""), element(rng, "O", "2"), "+", element(rng, "H", "2"), element(rng, "O", ""), "→",
                 element(rng, "H", "2"), element(rng, "C", ""), element(rng, "O", "3"))
    if choice == 2:
        return R("2", element(rng, "Na", ""), "+", element(rng, "Cl", "2"), "→", "2", element(rng, "Na", ""), element(rng, "Cl", ""))
    if choice == 3:
        return R(element(rng, "Zn", ""), "+", "2", element(rng, "H", ""), element(rng, "Cl", ""), "→",
                 element(rng, "Zn", ""), element(rng, "Cl", "2"), "+", element(rng, "H", "2"))
    if choice == 4:
        return R(element(rng, "N", "2"), element(rng, "O", "4"), "⇌", "2", element(rng, "N", ""), element(rng, "O", "2"))
    return R(str(rng.randint(2, 4)), compound(rng))


def arithmetic(rng):
    a, b = rng.randint(1, 30), rng.randint(1, 30)
    choice = rng.randrange(4)
    if choice == 0:
        return R(str(a), "+", str(b), "=", str(a + b))
    if choice == 1:
        a, b = rng.randint(2, 12), rng.randint(2, 12)
        return R(str(a), "·", str(b), "=", str(a * b))
    if choice == 2:
        return R(sup(str(rng.randint(2, 5)), str(rng.randint(2, 4))), "=", number(rng, 4, 99))
    return R(str(max(a, b)), "−", str(min(a, b)), "=", str(max(a, b) - min(a, b)))


def fraction_expression(rng):
    """Frações com numerador ou denominador de vários símbolos (para medir a barra curta, R30)."""
    v = rng.choice(VARIABLES[:6])
    tops = [R(number(rng, 1, 9), rng.choice(["π", "x", "a", "b", "n"])), R(v, op(rng), number(rng, 1, 9)), R(number(rng, 10, 99)),
            R(rng.choice(["Δ", "m", "k"]), rng.choice(["s", "v", "x"])), R(number(rng, 2, 9), v, "·", rng.choice(["a", "b", "c"]))]
    bottoms = [R(number(rng, 2, 9)), R(rng.choice(["T", "t", "R", "V"])), R(number(rng, 2, 9), rng.choice(["a", "x", "π"])), R("Δ", "t")]
    left = rng.choice(["v", "ω", "y", "F", "a"])
    return R(left, "=", ("frac", rng.choice(tops), rng.choice(bottoms)))


def isolated(rng):
    return R(rng.choice(list("0123456789") + LETTERS + GREEK + ["+", "−", "=", "(", ")"]))


def expression(rng):
    kind = rng.random()
    if kind < 0.2:
        return isolated(rng)
    if kind < 0.45:
        return algebra(rng)
    if kind < 0.7:
        return rng.choice(PHYSICS)(rng)
    if kind < 0.88:
        return chemistry(rng)
    return arithmetic(rng)


# --- Saída ------------------------------------------------------------------------------------------------------

def to_sample(node, ink: Ink, rng: random.Random, index: int):
    style = Style(rng)
    ink.next_person()
    box = layout(node, style, ink, rng)
    cos, sin = math.cos(style.angle), math.sin(style.angle)
    rotation = np.array([[cos, -sin], [sin, cos]])
    strokes, symbols = [], []
    clock = 0
    for label, ink_strokes in box.symbols:
        ids = []
        for s in ink_strokes:
            pts = (s @ rotation.T) * style.em + np.array([200.0, 200.0])
            times = clock + np.arange(len(pts)) * rng.randint(6, 12)
            clock = int(times[-1]) + rng.randint(120, 380)
            sid = str(len(strokes) + 1)
            strokes.append({"id": sid, "points": [[round(float(x), 2), round(float(y), 2), int(t)] for (x, y), t in zip(pts, times)]})
            ids.append(sid)
        clock += rng.randint(150, 500)
        symbols.append({"strokes": ids, "label": "−" if label == "\\frac" else label})
    return {
        "version": 1, "writer": "sintetico-hwrt", "split": "validation", "device": "mouse", "expected": text(node),
        "createdAt": "2026-12-11T00:00:00-03:00", "strokes": strokes, "symbols": symbols,
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--count", type=int, default=600)
    parser.add_argument("--out", default=str(ROOT / "data" / "synthetic" / "dev"))
    parser.add_argument("--seed", type=int, default=1)
    parser.add_argument("--source", choices=["unseen", "train"], default="unseen")
    parser.add_argument("--uji", choices=["train", "dev", "tst"], help="letras de pessoas da UJI: train (32 do treino), dev (8, para escolher) ou tst (20, nota final)")
    parser.add_argument("--calibracao", action="store_true", help="por pessoa da UJI: cópia das fórmulas de calibração e fórmulas novas")
    parser.add_argument("--variado", action="store_true", help="espaçamento e partes soltas sorteados por fórmula (treino do agrupamento)")
    parser.add_argument("--espacado", action="store_true", help="símbolos com folga entre si, sem encostar no vizinho de propósito")
    parser.add_argument("--fracoes", action="store_true", help="só frações, metade com a barra mais curta que o conteúdo")
    args = parser.parse_args()
    global SHORT_BARS, SPACED, VARIED
    SHORT_BARS = args.fracoes
    SPACED = args.espacado
    VARIED = args.variado
    rng = random.Random(args.seed)
    ink = Ink(rng, args.source)
    if args.uji:
        import uji
        people = sorted(uji.by_person("tst" if args.uji == "tst" else "trn").items())
        chosen = {"train": people[:32], "dev": people[32:], "tst": people}[args.uji]
        if args.calibracao:
            calibration_sets(ink, chosen, rng, Path(args.out), args.count)
            return
        ink.use_people([p for _, p in {"train": people[:32], "dev": people[32:], "tst": people}[args.uji]])
    excluded = {json.load(open(f, encoding="utf-8"))["expected"] for f in glob.glob(str(ROOT / "data" / "samples" / "test" / "*.json"))}
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    for old in out.glob("*.json"):
        old.unlink()
    made = 0
    attempts = 0
    while made < args.count and attempts < args.count * 20:
        attempts += 1
        node = fraction_expression(rng) if args.fracoes else expression(rng)
        if text(node) in excluded or not all(ink.has(sym) for sym in symbols_of(node)):
            continue
        sample = to_sample(node, ink, rng, made)
        with open(out / f"sintetico-{made:04d}.json", "w", encoding="utf-8") as f:
            json.dump(sample, f, ensure_ascii=False)
        made += 1
    print(f"{made} amostras em {out}")


def parse(text):
    """Nó da gramática a partir do texto simples das fórmulas de calibração (letras, índices, expoentes e frações)."""
    def row(i, stop):
        items = []
        while i < len(text) and text[i] != stop:
            if text.startswith("\\frac{", i):
                num, i = row(i + 6, "}")
                den, i = row(i + 1, "}")
                items.append(("frac", num, den))
            elif text[i] in "^_":
                inner, j = row(i + 2, "}")
                items[-1] = ("sup" if text[i] == "^" else "sub", items[-1], inner)
                i = j
            else:
                items.append(S(text[i]))
                i += 1
        return ("row", items), i + 1
    return row(0, None)[0]


def calibration_sets(ink, people, rng, out, count):
    """Para cada pessoa: copia as fórmulas de Calibration.cs com a 1ª sessão e escreve outras com a 2ª (pasta/pessoa/...)."""
    import re
    source = (ROOT / "src" / "MGR.Recognition" / "Profile" / "Calibration.cs").read_text(encoding="utf-8")
    formulas = re.findall(r'^\s+@"([^"]+)",', source, re.M)
    for name, person in people:
        ink.use_people([person])
        for part, session, nodes in (("calibracao", 0, [parse(f) for f in formulas]), ("uso", 1, None)):
            ink.session = session
            folder = out / name / part
            folder.mkdir(parents=True, exist_ok=True)
            made = 0
            while made < (len(nodes) if nodes else count):
                node = nodes[made] if nodes else expression(rng)
                if not nodes and (len(symbols_of(node)) < 2 or not all(ink.has(x) for x in symbols_of(node))):
                    continue
                with open(folder / f"{made:03d}.json", "w", encoding="utf-8") as f:
                    json.dump(to_sample(node, ink, rng, made), f, ensure_ascii=False)
                made += 1
    print(f"{len(people)} pessoas, {len(formulas)} fórmulas de calibração")


def symbols_of(node):
    if node[0] == "sym":
        return [node[1]]
    if node[0] == "row":
        return [s for c in node[1] for s in symbols_of(c)]
    if node[0] in ("sup", "sub"):
        return symbols_of(node[1]) + symbols_of(node[2])
    if node[0] == "sqrt":
        return symbols_of(node[1])
    return symbols_of(node[1]) + symbols_of(node[2]) + ["−"]


if __name__ == "__main__":
    main()
