"""
Mede a personalização por "Minha caligrafia", com a mesma regra de NeuralShapeClassifier (C#).

O modelo compara cada escrita com um protótipo por classe: logit = escala × cosseno. Cada exemplo
pessoal vira mais um protótipo do seu símbolo, na mesma escala, com um bônus somado ao cosseno
(negativo: o exemplo pessoal precisa ser um pouco mais parecido que o protótipo do modelo para vencer).
As leituras que o app junta (× e X → x, o e O → 0...) somam as probabilidades.

Mede três coisas para cada bônus:
- perfil: cada exemplo do perfil classificado com os outros (otimista: mesma sessão de gravação);
- gravações: os símbolos isolados de data/samples/train (escrita nova da mesma pessoa, outra sessão);
- HWRT: escrita de outras pessoas, para ver quanto o perfil atrapalha quem não é a pessoa.

Uso: .venv/Scripts/python.exe personalize.py runs/<nome>
"""
import glob
import json
import os
import sys
from collections import Counter
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F

import preprocess as P
from labels import JUNK, app_label
from model import SymbolNet
from train import PROFILE_LABELS

ROOT = Path(__file__).resolve().parent
# Mesmo vocabulário e mesmas junções de NeuralShapeClassifier (C#): as medições valem para o app.
VOCABULARY = set("0123456789") | set("abcdefghijkmnpqrstuvwxyz") | set("ABDEFGHJLMNQRTY") | {
    "α", "β", "δ", "Δ", "θ", "λ", "μ", "π", "ρ", "σ", "Σ", "ω",
    # Os símbolos de RareSymbols (γ ε ζ η ι ν ξ τ φ ψ Γ Λ Ξ Φ Ψ Ω ↑ ↓, os de conjunto e os de geometria) só entram no app depois de ensinados: ficam fora daqui.
    "+", "−", "=", "·", "±", "/", "<", ">", "≤", "≥", "≠", "∞",
    "→", "←", "⇀", "↽", "⇌", "⇒", "(", ")", "[", "]", "√", "%"}
MERGES = {"×": "x", "X": "x", "C": "c", "K": "k", "P": "p", "S": "s", "U": "u", "V": "v", "W": "w", "Z": "z",
          "o": "0", "O": "0", "l": "1", "I": "1", "|": "1", "\\Sigma": "Σ", "\\triangle": "Δ", "\\vartriangle": "Δ"}
ELIGIBLE = VOCABULARY | set(MERGES)
# Classe de forma do $Q → significado (ShapeMeanings.For); outras entradas do perfil já são o próprio símbolo.
SHAPE_MEANINGS = {**PROFILE_LABELS, "equals": "=", "dot": "·"}


def canon(label):
    return MERGES.get(label, label)


def load(run: Path):
    state = torch.load(run / "model.pt", map_location="cpu")
    model = SymbolNet(len(state["classes"]), width=state.get("width", 1.0))
    model.load_state_dict(state["model"])
    model.eval()
    meta = json.loads((run / "symbol-classifier.json").read_text(encoding="utf-8"))
    return model, [app_label(c) for c in state["classes"]], meta["temperature"]


def profile_samples():
    path = Path(os.environ["APPDATA"]) / "MGRWhiteboard" / "handwriting-profile.json"
    samples = json.loads(path.read_text(encoding="utf-8"))["samples"]
    return [(canon(SHAPE_MEANINGS.get(s["shape"], s["shape"])), [[(p[0], p[1]) for p in st] for st in s["strokes"]])
            for s in samples]


def recorded_symbols():
    """Gravações de um símbolo só (o texto esperado tem um caractere)."""
    out = []
    for f in sorted(glob.glob(str(ROOT.parent / "data" / "samples" / "train" / "*.json"))):
        d = json.loads(Path(f).read_text(encoding="utf-8"))
        if len(d["expected"]) == 1:
            out.append((d["expected"], [[(p[0], p[1]) for p in s["points"]] for s in d["strokes"]]))
    return out


@torch.no_grad()
def embed(model, samples):
    if not samples:
        return np.zeros((0, model.weight.shape[1]), dtype=np.float32)
    feats = [P.features(st) for _, st in samples]
    image = torch.from_numpy(np.stack([f[0] for f in feats]))
    traj = torch.from_numpy(np.stack([f[1] for f in feats]))
    ext = torch.from_numpy(np.stack([f[2] for f in feats]))
    _, emb = model(image, traj, ext)
    return emb.numpy()


@torch.no_grad()
def hwrt_app_test(model, run: Path, labels):
    """Embeddings das amostras de teste do HWRT só dos símbolos do app (cache de train.py)."""
    image, traj, extra, y = torch.load(run / "test.pt")[:4]
    keep = torch.tensor([labels[k] in ELIGIBLE for k in y.tolist()])
    _, emb = model(image[keep], traj[keep], extra[keep])
    return emb.numpy(), [labels[k] for k in y[keep].tolist()]


class Personalized:
    def __init__(self, model, labels, temperature, prototypes, bonus):
        self.labels = labels
        self.temperature = temperature
        self.scale = float(model.scale.detach())
        self.weight = F.normalize(model.weight.detach(), dim=1).numpy()
        self.allowed = np.array([lab in ELIGIBLE or lab == JUNK for lab in labels])
        self.prototypes = prototypes  # [(rótulo, embedding)]
        self.bonus = bonus

    def classify(self, e, exclude=None):
        terms = {}
        logits = self.scale * (self.weight @ e) / self.temperature
        for lab, z, ok in zip(self.labels, logits, self.allowed):
            if ok:
                key = canon(lab)
                terms[key] = np.logaddexp(terms.get(key, -np.inf), z)
        personal = {}
        for j, (lab, pe) in enumerate(self.prototypes):
            if j != exclude:
                z = self.scale * (float(pe @ e) + self.bonus) / self.temperature
                personal[lab] = max(personal.get(lab, -np.inf), z)
        for lab, z in personal.items():
            terms[lab] = np.logaddexp(terms.get(lab, -np.inf), z)
        names = list(terms)
        values = np.array([terms[n] for n in names])
        p = np.exp(values - values.max())
        p /= p.sum()
        order = np.argsort(-p)
        second = p[order[1]] if len(order) > 1 else 0.0
        return names[order[0]], float(p[order[0]]), float(p[order[0]] - second)


def score(clf, embeddings, truths, leave_one_out=False):
    hits = confident = wrong = 0
    errors = Counter()
    for i, (e, t) in enumerate(zip(embeddings, truths)):
        got, p, margin = clf.classify(e, exclude=i if leave_one_out else None)
        ok = got == canon(t)
        hits += ok
        if p >= 0.9 and margin >= 0.3:
            confident += 1
            if not ok:
                wrong += 1
                errors[(t, got)] += 1
    return hits, confident, wrong, errors


def main():
    run = Path(sys.argv[1])
    model, labels, temperature = load(run)
    profile = profile_samples()
    p_truth = [lab for lab, _ in profile]
    p_emb = embed(model, profile)
    recorded = recorded_symbols()
    r_truth = [lab for lab, _ in recorded]
    r_emb = embed(model, recorded)
    t_emb, t_truth = hwrt_app_test(model, run, labels)
    prototypes = list(zip(p_truth, p_emb))

    def line(name, result, total):
        hits, confident, wrong, _ = result
        return f"{name} {hits}/{total} (confiantes {confident}, {wrong} errados)"

    for bonus in (None, -0.2, -0.15, -0.1, -0.05, 0.0):
        clf = Personalized(model, labels, temperature, [] if bonus is None else prototypes, bonus or 0.0)
        hwrt = score(clf, t_emb, t_truth)
        print(f"bônus {'sem perfil' if bonus is None else bonus}: "
              f"{line('perfil', score(clf, p_emb, p_truth, leave_one_out=True), len(p_truth))}; "
              f"{line('gravações', score(clf, r_emb, r_truth), len(r_truth))}; "
              f"{line('HWRT', hwrt, len(t_truth))}; erros HWRT: {dict(hwrt[3])}")


if __name__ == "__main__":
    main()
