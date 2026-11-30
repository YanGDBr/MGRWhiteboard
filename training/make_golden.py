"""
Gera tests/MGR.Recognition.Tests/Neural/preprocess-golden.json: casos de traços e as saídas exatas de
preprocess.py, para o teste de paridade do C#. Rode de novo sempre que preprocess.py mudar.
"""
import json
import math
from pathlib import Path

import numpy as np

from preprocess import IMAGE_SIZE, TRAJECTORY_POINTS, features

OUT = Path(__file__).resolve().parents[1] / "tests" / "MGR.Recognition.Tests" / "Neural" / "preprocess-golden.json"


def circle(cx, cy, r, n=40):
    return [(cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n)) for i in range(n + 1)]


rng = np.random.default_rng(7)
cases = {
    "x-two-strokes": [[(0, 0), (10, 12), (20, 24)], [(20, 0), (0, 24)]],
    "digit-zero-circle": [circle(50, 50, 18)],
    "horizontal-line": [[(0, 5), (40, 5)]],
    "vertical-line": [[(3, 0), (3, 40)]],
    "single-point": [[(7, 7)]],
    "dot-repeated-points": [[(5, 5), (5, 5), (5, 5)]],
    "plus-crossing": [[(10, 0), (10, 20)], [(0, 10), (20, 10)]],
    "line-plus-dot": [[(0, 0), (30, 0)], [(15, 20)]],
    "noisy-two": [[(0 + i * 1.7 + float(rng.normal(0, 0.6)), 10 * math.sin(i / 3.0) + float(rng.normal(0, 0.6))) for i in range(60)]],
    "many-strokes": [[(i * 3, 0), (i * 3 + 1, 2)] for i in range(70)],
    "negative-and-large-coords": [[(-1000.5, 2000.25), (-900.75, 2100.5), (-950.0, 2150.0)]],
}

result = []
for name, strokes in cases.items():
    image, trajectory, extra = features(strokes)
    rows = ["".join("1" if v > 0.5 else "0" for v in row) for row in image[0]]
    result.append({
        "name": name,
        "strokes": [[[float(x), float(y)] for x, y in s] for s in strokes],
        "image": rows,
        "trajectory": [[float(v) for v in p] for p in trajectory],
        "extras": [float(v) for v in extra],
    })

OUT.parent.mkdir(parents=True, exist_ok=True)
OUT.write_text(json.dumps({"imageSize": IMAGE_SIZE, "trajectoryPoints": TRAJECTORY_POINTS, "cases": result}, indent=1), encoding="utf-8")
print(f"{len(result)} casos em {OUT}")
