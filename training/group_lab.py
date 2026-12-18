"""
Laboratório do agrupamento: carrega fórmulas anotadas e mede uma função que agrupa traços (usado pelo group_model.py).

Uso: python training/group_lab.py modulo:funcao [conjunto ...]
A função recebe uma lista de traços (arrays N×3: x, y, tempo em ms), na ordem em que foram feitos, e devolve um número
de grupo por traço. Não recebe rótulos. Sem conjunto, mede var-dev, dev, pessoas e espacado (data/synthetic).
"""
import collections
import glob
import importlib
import json
import sys
import time
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
SETS = ["var-dev", "dev", "pessoas", "espacado"]


def load(folder, step=1):
    samples = []
    for file in sorted(glob.glob(str(folder) + "/**/*.json", recursive=True))[::step]:
        with open(file, encoding="utf-8-sig") as f:
            j = json.load(f)
        own = {i: k for k, s in enumerate(j["symbols"]) for i in s["strokes"]}
        if not j.get("expected") or any(s["id"] not in own for s in j["strokes"]):
            continue
        strokes = sorted(j["strokes"], key=lambda s: s["points"][0][2])
        samples.append(dict(name=Path(file).stem, expected=j["expected"], strokes=[np.array(s["points"], float) for s in strokes],
                            own=np.array([own[s["id"]] for s in strokes]), labels=[s["label"] for s in j["symbols"]]))
    return samples


def score(samples, group):
    """Símbolo certo: exatamente os traços dele num grupo. O "=" também vale em dois riscos separados (o app junta depois)."""
    total = right = whole = split = joined = multi = multi_right = 0
    errors = collections.Counter()
    for r in samples:
        got, own, ok = np.asarray(group(r["strokes"])), r["own"], True
        for k, label in enumerate(r["labels"]):
            mine = own == k
            if not mine.any():
                continue
            ids = set(got[mine])
            alone = not np.isin(got[~mine], list(ids)).any()
            good = alone and (len(ids) == 1 or label == "=")
            total += 1
            right += good
            ok &= good
            split += len(ids) > 1 and label != "="
            joined += not alone
            if mine.sum() > 1 and label != "=":
                multi += 1
                multi_right += good
            if not good:
                errors[("partido " if len(ids) > 1 else "juntado ") + label] += 1
        whole += ok
    return dict(simbolos=right / total, formulas=whole, de=len(samples), partidos=split, juntados=joined,
                varios_tracos=multi_right / max(multi, 1), erros=errors)


def main():
    module, name = sys.argv[1].split(":")
    sys.path.insert(0, str(ROOT / "training"))
    group = getattr(importlib.import_module(module), name)
    for s in sys.argv[2:] or SETS:
        samples = load(s if Path(s).exists() else ROOT / "data" / "synthetic" / s)
        start = time.time()
        r = score(samples, group)
        print(f"{s:10} símbolos {r['simbolos']:.2%}  fórmulas {r['formulas']}/{r['de']}  partidos {r['partidos']}  juntados {r['juntados']}"
              f"  vários traços {r['varios_tracos']:.1%}  {1000 * (time.time() - start) / len(samples):.1f} ms  {r['erros'].most_common(8)}")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
