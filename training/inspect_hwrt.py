"""Resumo do HWRT: amostras, escritores, aparelhos e cobertura das classes do MGRWhiteboard."""
import csv
import sys
from collections import Counter
from pathlib import Path

csv.field_size_limit(1 << 30)
ROOT = Path(__file__).resolve().parents[1] / "data" / "external" / "hwrt"

symbols = {}
with open(ROOT / "symbols.csv", encoding="utf-8") as f:
    for row in csv.DictReader(f, delimiter=";"):
        symbols[row["symbol_id"]] = row["latex"]

def device(agent: str) -> str:
    a = agent.lower()
    if any(k in a for k in ("android", "iphone", "ipad", "mobile", "tablet")):
        return "toque"
    return "computador"

for split in ("train-data.csv", "test-data.csv"):
    counts, writers, devices = Counter(), set(), Counter()
    with open(ROOT / split, encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter=";"):
            counts[symbols.get(row["symbol_id"], "?")] += 1
            writers.add(row["user_id"])
            devices[device(row.get("user_agent") or "")] += 1
    print(f"{split}: {sum(counts.values())} amostras, {len(writers)} escritores, aparelhos {dict(devices)}")

wanted = [str(d) for d in range(10)] + list("abcdefghijklmnopqrstuvwxyz") + list("ABCDEFGHIJKLMNOPQRSTUVWXYZ") + [
    "+", "-", "=", "\\times", "\\cdot", "\\rightarrow", "\\leftarrow", "\\rightleftharpoons", "\\rightharpoonup",
    "\\leftharpoondown", "(", ")", "[", "]", "\\Delta", "\\pi", "\\alpha", "\\theta", "\\sqrt{}", "\\int", "\\sum",
    "<", ">", "\\leq", "\\geq", "\\neq", "\\pm", "/", "|", "\\infty", "\\lambda", "\\mu", "\\omega", "\\rho", "\\sigma"]
present = set(symbols.values())
print("Faltam no HWRT:", [w for w in wanted if w not in present])
print("Total de classes no HWRT:", len(present))
