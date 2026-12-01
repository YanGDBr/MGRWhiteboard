"""
Experimento: camada pessoal contra protótipos pessoais (o que o app usa hoje).

A camada pessoal aprende um ajuste δ para o protótipo de cada classe do modelo a partir dos exemplos de
"Minha caligrafia" (logit pessoal = logit + escala·(e·δ)/T), com penalidade λ‖δ‖² para não se afastar do
modelo. Mede, com as regras de conversão do app (p ≥ 0,5, folga ≥ 0,1): os exemplos do perfil (cada um
contra a camada treinada com os outros), as gravações de símbolo único de data/samples/train e a escrita
de outras pessoas (teste do HWRT).

Resultado em 01/12/2026, modelo v2, 61 exemplos (3 por símbolo): a camada empata com os protótipos e,
somada a eles, aumenta os erros na escrita de outras pessoas (decora os exemplos). Fica de fora do app até
o perfil ter bem mais exemplos (as correções na lousa vão acumulando); rode de novo nesse momento.

Uso: .venv/Scripts/python.exe personal_head.py <pasta training> [run]
"""
import sys
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F

sys.path.insert(0, str(Path(sys.argv[1])))
import personalize as Z  # noqa: E402

run = Path(sys.argv[1]) / 'runs' / (sys.argv[2] if len(sys.argv) > 2 else 'v2')
model, labels, T = Z.load(run)
scale = float(model.scale.detach())
W = F.normalize(model.weight.detach(), dim=1).numpy()
allowed = np.array([lab in Z.ELIGIBLE or lab == Z.JUNK for lab in labels])
canon = [Z.canon(l) for l in labels]

profile = Z.profile_samples()
p_truth = [l for l, _ in profile]
p_emb = Z.embed(model, profile)
recorded = Z.recorded_symbols()
r_truth = [l for l, _ in recorded]
r_emb = Z.embed(model, recorded)
t_emb, t_truth = Z.hwrt_app_test(model, run, labels)
print(f"perfil {len(p_truth)}, gravações {len(r_truth)}, HWRT {len(t_truth)}")


def base_logits(E):
    z = scale * (E @ W.T) / T
    return np.where(allowed[None, :], z, -1e9)


def train_head(E, truths, lam, iters=300, lr=0.5):
    """δ por classe; alvo no nível do rótulo do app (classes juntadas somam)."""
    keep = [i for i, t in enumerate(truths) if any(c == t for c in canon)]
    if not keep:
        return np.zeros_like(W)
    E = E[keep]
    targets = np.array([[c == truths[i] for c in canon] for i in keep], dtype=np.float64)
    z0 = base_logits(E)
    delta = np.zeros_like(W, dtype=np.float64)
    k = scale / T
    for _ in range(iters):
        z = z0 + k * (E @ delta.T)
        z = z - z.max(1, keepdims=True)
        p = np.exp(z)
        p /= p.sum(1, keepdims=True)
        pg = (p * targets).sum(1, keepdims=True)
        g = p - targets * p / np.maximum(pg, 1e-12)  # d(-log P_G)/dz
        grad = k * (g.T @ E) / len(E) + 2 * lam * delta
        delta -= lr * grad
    return delta


def classify(E, delta, protos, bonus):
    z = base_logits(E) + (scale / T) * (E @ delta.T if delta is not None else 0)
    out = []
    for i in range(len(E)):
        terms = {}
        for lab, zi, ok in zip(canon, z[i], allowed):
            if ok:
                terms[lab] = np.logaddexp(terms.get(lab, -np.inf), zi)
        if protos:
            personal = {}
            for lab, pe in protos:
                personal[lab] = max(personal.get(lab, -np.inf), scale * (float(pe @ E[i]) + bonus) / T)
            for lab, v in personal.items():
                terms[lab] = np.logaddexp(terms.get(lab, -np.inf), v)
        names = list(terms)
        v = np.array([terms[n] for n in names])
        p = np.exp(v - v.max()); p /= p.sum()
        o = np.argsort(-p)
        out.append((names[o[0]], p[o[0]], p[o[0]] - (p[o[1]] if len(o) > 1 else 0)))
    return out


def score(results, truths):
    hits = conf = wrong = 0
    for (got, p, m), t in zip(results, truths):
        ok = got == Z.canon(t)
        hits += ok
        if p >= 0.5 and m >= 0.1 and got != Z.JUNK:
            conf += 1
            wrong += not ok
    return f"{hits}/{len(truths)} (conv {conf}, {wrong} err)"


configs = [("sem perfil", None, False), ("protótipos", None, True)]
for lam in (0.003, 0.01, 0.03, 0.1):
    configs.append((f"camada λ={lam}", lam, False))
    configs.append((f"camada λ={lam} + protótipos", lam, True))

for name, lam, use_protos in configs:
    # Perfil: cada exemplo contra a camada treinada com os outros.
    loo = []
    for i in range(len(p_truth)):
        others = [j for j in range(len(p_truth)) if j != i]
        delta = train_head(p_emb[others], [p_truth[j] for j in others], lam) if lam else None
        protos = [(p_truth[j], p_emb[j]) for j in others] if use_protos else []
        loo.append(classify(p_emb[i:i + 1], delta, protos, -0.1)[0])
    delta = train_head(p_emb, p_truth, lam) if lam else None
    protos = list(zip(p_truth, p_emb)) if use_protos else []
    rec = classify(r_emb, delta, protos, -0.1)
    hw = classify(t_emb, delta, protos, -0.1)
    print(f"{name:32s} perfil {score(loo, p_truth)} | gravações {score(rec, r_truth)} | HWRT {score(hw, t_truth)}", flush=True)
