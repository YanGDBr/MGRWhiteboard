"""Converte os CSVs do HWRT em data/external/hwrt/hwrt.pkl (traços como arrays float32), uma vez."""
import csv
import json
import pickle
from pathlib import Path

import numpy as np

csv.field_size_limit(1 << 30)
ROOT = Path(__file__).resolve().parents[1] / "data" / "external" / "hwrt"


def load(split):
    symbols = {}
    with open(ROOT / "symbols.csv", encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter=";"):
            symbols[row["symbol_id"]] = row["latex"]
    samples = []
    with open(ROOT / split, encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter=";"):
            strokes = []
            for stroke in json.loads(row["data"]):
                pts = np.array([(p["x"], p["y"]) for p in stroke], dtype=np.float32)
                if len(pts):
                    strokes.append(pts)
            if strokes:
                samples.append((symbols[row["symbol_id"]], int(row["user_id"]), strokes))
    return samples


if __name__ == "__main__":
    data = {"train": load("train-data.csv"), "test": load("test-data.csv")}
    with open(ROOT / "hwrt.pkl", "wb") as f:
        pickle.dump(data, f, protocol=pickle.HIGHEST_PROTOCOL)
    print({k: len(v) for k, v in data.items()})
