"""
Mapa de confusões do modelo, para orientar o treino e as regras de contexto.

1. Teste do HWRT (escrita de outras pessoas), no vocabulário do app, SEM juntar leituras: mostra quais
   pares o modelo troca (inclusive maiúscula/minúscula, que o app hoje junta).
2. Semelhança entre os protótipos de classe do modelo (cosseno entre as linhas normalizadas da cabeça):
   o que o modelo "enxerga" como parecido, mesmo quando ainda não erra.

Uso: .venv/Scripts/python.exe confusions.py runs/<nome>
"""
import sys
from collections import Counter
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F

import personalize as Z
from labels import JUNK


def main():
    run = Path(sys.argv[1])
    model, labels, temperature = Z.load(run)
    image, traj, extra, y = torch.load(run / "test.pt")[:4]
    keep = torch.tensor([labels[k] in Z.ELIGIBLE for k in y.tolist()])
    allowed = torch.tensor([lab in Z.ELIGIBLE or lab == JUNK for lab in labels])
    with torch.no_grad():
        logits, _ = model(image[keep], traj[keep], extra[keep])
    pred = logits.masked_fill(~allowed, -1e9).argmax(1).tolist()
    truth = y[keep].tolist()
    pairs = Counter((labels[t], labels[p]) for t, p in zip(truth, pred) if t != p)
    per_class = Counter(labels[t] for t in truth)
    print(f"1. HWRT, vocabulário do app, sem juntar leituras: {sum(pairs.values())} erros em {len(truth)}")
    for (t, p), n in pairs.most_common(45):
        print(f"   {n:3}×  {t} → {p}   ({100 * n / per_class[t]:.0f}% dos {per_class[t]} '{t}')")

    weight = F.normalize(model.weight.detach(), dim=1).numpy()
    vocab = [i for i, lab in enumerate(labels) if lab in Z.ELIGIBLE]
    sims = []
    for a in range(len(vocab)):
        for b in range(a + 1, len(vocab)):
            i, j = vocab[a], vocab[b]
            if Z.canon(labels[i]) != Z.canon(labels[j]) or labels[i].lower() == labels[j].lower():
                sims.append((float(weight[i] @ weight[j]), labels[i], labels[j]))
    sims.sort(reverse=True)
    print("2. Protótipos mais parecidos (cosseno), vocabulário do app:")
    for s, a, b in sims[:45]:
        print(f"   {s:.2f}  {a} ~ {b}")


if __name__ == "__main__":
    main()
