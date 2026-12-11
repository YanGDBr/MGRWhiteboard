"""
Agrupamento aprendido (R10): treina a rede pequena que diz se dois traços vizinhos são do mesmo símbolo.

As medidas de cada par vêm do próprio app (tools/MGR.RecognitionBench --pares), para o treino e o C# usarem os
mesmos números. A saída é src/MGR.Recognition/Layout/StrokePairs.Weights.cs.

Uso:
  dotnet run --project tools/MGR.RecognitionBench -- data/synthetic/pairs --pares pares-treino.csv
  dotnet run --project tools/MGR.RecognitionBench -- data/synthetic/dev --pares pares-dev.csv
  .venv/Scripts/python.exe pair_model.py pares-treino.csv --avaliar pares-dev.csv [--avaliar outro.csv]
"""
import argparse
import csv
from pathlib import Path

import numpy as np
import torch

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "src" / "MGR.Recognition" / "Layout" / "StrokePairs.Weights.cs"


def load(path):
    with open(path, encoding="utf-8") as f:
        rows = list(csv.reader(f))
    header, rows = rows[0], rows[1:]
    data = np.array([[float(x) for x in r] for r in rows], dtype=np.float64)
    return header[2:], data[:, 0].astype(int), data[:, 1], data[:, 2:]


def report(name, model, mean, scale, y, x):
    with torch.no_grad():
        p = torch.sigmoid(model(torch.tensor((x - mean) / scale, dtype=torch.float32))).squeeze(1).numpy()
    eps = 1e-6
    loss = -np.mean(y * np.log(p + eps) + (1 - y) * np.log(1 - p + eps))
    acc = np.mean((p > 0.5) == (y > 0.5))
    same, diff = y > 0.5, y < 0.5
    print(f"{name}: {len(y)} pares ({int(same.sum())} do mesmo símbolo); perda {loss:.3f}; acerto {acc:.3f}; "
          f"juntaria errado {np.mean(p[diff] > 0.5):.3f}; separaria errado {np.mean(p[same] < 0.5):.3f}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("train")
    parser.add_argument("--avaliar", action="append", default=[])
    parser.add_argument("--hidden", type=int, default=12)
    parser.add_argument("--epochs", type=int, default=300)
    args = parser.parse_args()
    names, _, y, x = load(args.train)
    mean = x.mean(0)
    scale = np.where(x.std(0) > 1e-9, x.std(0), 1.0)
    torch.manual_seed(0)
    model = torch.nn.Sequential(torch.nn.Linear(x.shape[1], args.hidden), torch.nn.Tanh(), torch.nn.Linear(args.hidden, 1))
    opt = torch.optim.Adam(model.parameters(), lr=0.01, weight_decay=1e-4)
    xt = torch.tensor((x - mean) / scale, dtype=torch.float32)
    yt = torch.tensor(y, dtype=torch.float32).unsqueeze(1)
    for epoch in range(args.epochs):
        opt.zero_grad()
        loss = torch.nn.functional.binary_cross_entropy_with_logits(model(xt), yt)
        loss.backward()
        opt.step()
    report("treino", model, mean, scale, y, x)
    for path in args.avaliar:
        _, _, ye, xe = load(path)
        report(Path(path).stem, model, mean, scale, ye, xe)

    first, second = model[0], model[2]
    w1 = first.weight.detach().numpy().astype(np.float64)
    b1 = first.bias.detach().numpy().astype(np.float64)
    w2 = second.weight.detach().numpy().astype(np.float64)[0]
    b2 = float(second.bias.detach().numpy()[0])

    def array(values):
        return "[" + ", ".join(f"{v:.8g}" for v in values) + "]"

    OUTPUT.write_text(
        "// Gerado por training/pair_model.py. Não editar à mão.\n"
        "namespace MGR.Recognition.Layout;\n\n"
        "public static partial class StrokePairs\n{\n"
        f"    private const int Hidden = {args.hidden};\n"
        f"    private static readonly double[] Mean = {array(mean)};\n"
        f"    private static readonly double[] Scale = {array(scale)};\n"
        f"    private static readonly double[] HiddenWeights = {array(w1.reshape(-1))};\n"
        f"    private static readonly double[] HiddenBias = {array(b1)};\n"
        f"    private static readonly double[] OutputWeights = {array(w2)};\n"
        f"    private const double OutputBias = {b2:.8g};\n"
        "}\n",
        encoding="utf-8")
    print(f"pesos em {OUTPUT} ({len(names)} medidas, {args.hidden} neurônios)")


if __name__ == "__main__":
    main()
