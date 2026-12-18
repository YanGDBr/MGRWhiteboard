"""
CROHME 2023 (CC BY-NC-SA 3.0, https://zenodo.org/records/8428035) no formato do InkRecorder, SÓ PARA MEDIR.

São fórmulas inteiras escritas por pessoas, com os traços de cada símbolo anotados. Nada daqui entra em treino nem no
app (a licença não permite uso comercial). "dev" (teste de 2016) serve para olhar erros e escolher; "final" (testes de
2019 e 2023) só para a nota. Ficam as fórmulas em que todos os símbolos existem no app; as artificiais ficam de fora.
O arquivo não guarda o tempo, só a ordem dos traços: o tempo é inventado a partir dela.

Uso: .venv/Scripts/python.exe crohme.py   (lê data/external/crohme23/CROHME23.zip, escreve data/external/crohme/)
"""
import json
import re
import zipfile
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
ZIP = ROOT / "data" / "external" / "crohme23" / "CROHME23.zip"
OUT = ROOT / "data" / "external" / "crohme"
SETS = {"dev": ["val/CROHME2016_test"], "final-2019": ["test/CROHME2019_test"], "final-2023": ["test/CROHME2023_test"]}
NS = {"i": "http://www.w3.org/2003/InkML"}

LABELS = {"-": "−", "\\times": "x", "\\cdot": "·", "\\div": "/", "\\pm": "±", "\\leq": "≤", "\\geq": "≥", "\\neq": "≠", "\\lt": "<", "\\gt": ">",
          "\\rightarrow": "→", "\\infty": "∞", "\\sqrt": "√", "\\alpha": "α", "\\beta": "β", "\\delta": "δ", "\\Delta": "Δ", "\\theta": "θ",
          "\\lambda": "λ", "\\mu": "μ", "\\pi": "π", "\\sigma": "σ", "\\frac": "−"}
PLAIN = set("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ+=<>/()[]")


def expected(latex):
    """Texto do app (MathText) a partir do LaTeX, para as estruturas simples."""
    t = latex.replace("$", "").replace("\\left", "").replace("\\right", "").replace("\\limits", "")
    t = re.sub(r"\\(mathrm|mbox|text|hbox)\b", "", t)
    for command in sorted(LABELS, key=len, reverse=True):
        if command not in ("-", "\\sqrt", "\\frac", "\\times"):
            t = re.sub(re.escape(command) + r"(?![a-zA-Z])", LABELS[command], t)
    t = t.replace("\\times", "×").replace("-", "−").replace("\\{", "{").replace("\\}", "}")
    t = re.sub(r"([\^_])\s*([^\s{\\])", r"\1{\2}", t)
    return re.sub(r"\s+", "", t)


def convert(raw, split):
    root = ElementTree.fromstring(raw)
    traces = {}
    for trace in root.findall("i:trace", NS):
        points = [[float(v) for v in p.split()[:2]] for p in (trace.text or "").strip().split(",") if p.strip()]
        traces[trace.get("id")] = np.array(points)
    truth = next((a.text or "" for a in root.findall("i:annotation", NS) if a.get("type") == "truth"), "")
    writer = next((a.text or "" for a in root.findall("i:annotation", NS) if a.get("type") == "writer"), "?")
    symbols, used = [], Counter()
    for group in root.findall("i:traceGroup/i:traceGroup", NS):
        label = (group.findtext("i:annotation", "", NS)).strip()
        ids = [v.get("traceDataRef") for v in group.findall("i:traceView", NS)]
        label = LABELS.get(label, label)
        if label not in PLAIN and label not in LABELS.values():
            return None, label
        symbols.append({"strokes": ids, "label": label})
        used.update(ids)
    if not symbols or set(used) != set(traces) or max(used.values()) > 1:
        return None, "(anotação incompleta)"
    sizes = [max(np.ptp(p[:, 0]), np.ptp(p[:, 1])) for p in traces.values()]
    k = 30 / max(float(np.median(sizes)), 1e-9)
    low = np.min([p.min(0) for p in traces.values()], axis=0)
    strokes, clock = [], 0
    for sid, p in traces.items():
        q = (p - low) * k + 100
        strokes.append({"id": sid, "points": [[round(float(x), 2), round(float(y), 2), clock + 8 * i] for i, (x, y) in enumerate(q)]})
        clock += 8 * len(q) + 250
    return {"version": 1, "writer": f"crohme-{writer}", "split": "validation", "device": "mouse", "expected": expected(truth) or "?",
            "createdAt": "2026-12-17T00:00:00-03:00", "strokes": strokes, "symbols": symbols}, None


def main():
    archive = zipfile.ZipFile(ZIP)
    for name, folders in SETS.items():
        out = OUT / name
        out.mkdir(parents=True, exist_ok=True)
        kept, writers, left = 0, set(), Counter()
        for entry in archive.namelist():
            if not entry.endswith(".inkml") or not any(entry.startswith(f"TC11_CROHME23/INKML/{f}/") for f in folders):
                continue
            try:
                sample, reason = convert(archive.read(entry), name)
            except (ElementTree.ParseError, ValueError) as error:
                sample, reason = None, type(error).__name__
            if sample is None:
                left[reason] += 1
                continue
            # Nome de arquivo só com letras simples, nunca o caminho que vem dentro do zip.
            file = re.sub(r"[^A-Za-z0-9_-]", "_", Path(entry).stem) + ".json"
            (out / file).write_text(json.dumps(sample, ensure_ascii=False), encoding="utf-8")
            kept += 1
            writers.add(sample["writer"])
        print(f"{name}: {kept} fórmulas de {len(writers)} pessoas; fora {sum(left.values())}: {left.most_common(12)}")


if __name__ == "__main__":
    main()
