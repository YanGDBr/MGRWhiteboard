"""
Treina o classificador de símbolos, calibra a temperatura, mede e exporta para ONNX.

Uso: .venv/Scripts/python.exe train.py [--epochs 30] [--out runs/<nome>]
Saídas em runs/<nome>/: symbol-classifier.onnx, symbol-classifier.json, report.txt, model.pt
"""
import argparse
import json
import math
import os
import random
import sys
import time
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F
from torch.utils.data import DataLoader

import preprocess as P
import uji
from dataset import SymbolDataset
from labels import JUNK, app_label
from model import SymbolNet

ROOT = Path(__file__).resolve().parent
APP_SYMBOLS = set("0123456789") | set("abcdefghijklmnopqrstuvwxyz") | set("ABCDEFGHIJKLMNOPQRSTUVWXYZ") | {
    "+", "−", "=", "(", ")", "×", "·", "→", "←", "⇀", "↽", "⇌", "Δ", "<", ">", "/", "|"}
PROFILE_LABELS = {"x": "x", "plus": "+", "hline": "−", "equals": "=", "arrow-right": "→", "arrow-left": "←",
                  "harpoon-right": "⇀", "harpoon-left": "↽", **{str(d): str(d) for d in range(10)}}


def split_users(seed=0, fraction=0.1):
    import pickle
    from dataset import DATA
    with open(DATA, "rb") as f:
        users = sorted({u for _, u, _ in pickle.load(f)["train"]})
    rng = random.Random(seed)
    rng.shuffle(users)
    n = max(1, int(len(users) * fraction))
    return set(users[n:]), set(users[:n])


def precompute(dataset, cache: Path):
    """
    Validação e teste sem aumento: calcula as entradas uma vez (com processos auxiliares) e guarda.
    O cache guarda a lista de classes e o tamanho do conjunto; se mudaram, é refeito (os índices dos
    rótulos dependem da ordem das classes).
    """
    key = (list(dataset.classes), len(dataset))
    if cache.exists():
        saved = torch.load(cache)
        if len(saved) == 5 and saved[4] == key:
            return torch.utils.data.TensorDataset(*saved[:4])
        print(f"cache {cache.name} de outra configuração: refazendo", flush=True)
    parts = list(DataLoader(dataset, batch_size=1024, num_workers=6))
    image, traj, extra, y = (torch.cat([p[k] for p in parts]) for k in range(4))
    torch.save((image, traj, extra, y, key), cache)
    return torch.utils.data.TensorDataset(image, traj, extra, y)


@torch.no_grad()
def predict(model, loader, device):
    model.eval()
    logits, labels = [], []
    for image, traj, extra, y in loader:
        out, _ = model(image.to(device), traj.to(device), extra.to(device))
        logits.append(out.float().cpu())
        labels.append(y)
    return torch.cat(logits), torch.cat(labels)


def fit_temperature(logits, labels):
    t = torch.ones(1, requires_grad=True)
    opt = torch.optim.LBFGS([t], lr=0.05, max_iter=200)

    def closure():
        opt.zero_grad()
        loss = F.cross_entropy(logits / t.clamp(min=0.05), labels)
        loss.backward()
        return loss

    opt.step(closure)
    return float(t.clamp(min=0.05).item())


def ece(probs, labels, bins=15):
    conf, pred = probs.max(1)
    correct = pred.eq(labels).float()
    total = 0.0
    for i in range(bins):
        lo, hi = i / bins, (i + 1) / bins
        m = (conf > lo) & (conf <= hi)
        if m.any():
            total += m.float().mean().item() * abs(conf[m].mean().item() - correct[m].mean().item())
    return total


def app_metrics(logits, labels, class_labels, temperature):
    """Acerto e precisão × cobertura só nos símbolos do app, com as outras classes mascaradas (lixo mantido)."""
    allowed = torch.tensor([lab in APP_SYMBOLS or lab == JUNK for lab in class_labels])
    keep = torch.tensor([class_labels[y] in APP_SYMBOLS for y in labels.tolist()])
    masked = logits[keep].masked_fill(~allowed, -1e9) / temperature
    probs = masked.softmax(1)
    y = labels[keep]
    conf, pred = probs.max(1)
    acc = pred.eq(y).float().mean().item()
    per_class = {}
    for label_index in y.unique().tolist():
        m = y == label_index
        per_class[class_labels[label_index]] = (pred[m].eq(y[m]).float().mean().item(), int(m.sum()))
    curve = []
    for tau in (0.5, 0.7, 0.8, 0.9, 0.95, 0.98):
        sel = conf >= tau
        cov = sel.float().mean().item()
        prec = pred[sel].eq(y[sel]).float().mean().item() if sel.any() else float("nan")
        curve.append((tau, prec, cov))
    return acc, int(keep.sum()), curve, per_class


def profile_check(model, class_labels, temperature, device):
    """Acerto nos exemplos de 'Minha caligrafia' do usuário (escrita real de mouse, rótulo certo)."""
    path = Path(os.environ.get("APPDATA", "")) / "MGRWhiteboard" / "handwriting-profile.json"
    if not path.exists():
        return "perfil de caligrafia não encontrado"
    samples = json.loads(path.read_text(encoding="utf-8"))["samples"]
    allowed = torch.tensor([lab in APP_SYMBOLS or lab == JUNK for lab in class_labels])
    lines, hits, total = [], 0, 0
    model.eval()
    for s in samples:
        expected = PROFILE_LABELS.get(s["shape"])
        if expected is None:
            continue
        strokes = [[(p[0], p[1]) for p in stroke] for stroke in s["strokes"]]
        img, traj, ext = P.features(strokes)
        with torch.no_grad():
            logits, _ = model(torch.from_numpy(img)[None].to(device), torch.from_numpy(traj)[None].to(device), torch.from_numpy(ext)[None].to(device))
        probs = (logits.float().cpu()[0].masked_fill(~allowed, -1e9) / temperature).softmax(0)
        top = probs.topk(3)
        got = [(class_labels[i], round(float(p), 3)) for p, i in zip(top.values, top.indices)]
        total += 1
        hits += got[0][0] == expected
        lines.append(f"  {expected!r:>6} → {got}")
    return f"perfil: {hits}/{total} certos\n" + "\n".join(lines)


def export(model, classes, temperature, out: Path):
    model.eval().cpu()
    image = torch.zeros(2, 1, P.IMAGE_SIZE, P.IMAGE_SIZE)
    traj = torch.zeros(2, P.TRAJECTORY_POINTS, 5)
    extra = torch.zeros(2, 3)
    onnx_path = out / "symbol-classifier.onnx"
    torch.onnx.export(
        model, (image, traj, extra), str(onnx_path),
        input_names=["image", "trajectory", "extras"], output_names=["logits", "embedding"],
        dynamic_axes={"image": {0: "n"}, "trajectory": {0: "n"}, "extras": {0: "n"}, "logits": {0: "n"}, "embedding": {0: "n"}},
        opset_version=17, dynamo=False)
    # A escala da cabeça de cosseno permite comparar exemplos pessoais com os protótipos do modelo.
    meta = {"version": 1, "temperature": temperature, "scale": float(model.scale.detach()), "junkClass": classes.index(JUNK),
            "classes": [{"latex": c, "label": app_label(c)} for c in classes]}
    (out / "symbol-classifier.json").write_text(json.dumps(meta, ensure_ascii=False, indent=1), encoding="utf-8")
    return onnx_path


def main():
    # O relatório tem letras gregas: sem isto, a saída redirecionada para arquivo no Windows (cp1252) quebra no fim.
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--epochs", type=int, default=30)
    parser.add_argument("--batch", type=int, default=256)
    parser.add_argument("--workers", type=int, default=6)
    parser.add_argument("--width", type=float, default=1.0, help="multiplica os canais do modelo (1 = v2)")
    parser.add_argument("--resume", action="store_true", help="continua do último checkpoint.pt da pasta de saída")
    parser.add_argument("--mouse", action="store_true", help="v4: defeitos de mouse no aumento de dados (R15)")
    parser.add_argument("--uji", type=int, default=0, help="v5: soma letras e algarismos de tantas pessoas da UJI (trn)")
    parser.add_argument("--latin", type=float, default=1.0, help="v5: peso extra das classes que a UJI tem")
    parser.add_argument("--hard", type=float, default=1.0, help="v4: peso extra dos pares difíceis na amostragem (R16)")
    parser.add_argument("--out", default=f"runs/{time.strftime('%Y%m%d-%H%M%S')}")
    args = parser.parse_args()
    out = ROOT / args.out
    out.mkdir(parents=True, exist_ok=True)
    torch.manual_seed(0)
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")

    train_users, val_users = split_users()
    train_ds = SymbolDataset("train", users=train_users, train=True, mouse=args.mouse, extra=uji.training_samples(args.uji) if args.uji else (),
                             procedural=100 if args.uji else 600)
    classes = train_ds.classes
    val_ds = SymbolDataset("train", classes=classes, users=val_users, train=False, seed=1, procedural=60)
    test_ds = SymbolDataset("test", classes=classes, train=False, seed=2, procedural=100)
    # Amostragem balanceada: classes raras (algarismos e letras, ~100 amostras) aparecem mais vezes que as
    # frequentes (letras gregas, milhares). Peso ∝ 1/√quantidade; o lixo fica com o peso médio.
    counts = np.bincount(train_ds.labels_array, minlength=len(classes)).astype(np.float64)
    per_class = np.where(counts > 0, 1.0 / np.sqrt(np.maximum(counts, 1)), 0.0)
    # Pares que a escrita de mouse confunde (R16): aparecem mais vezes, para o modelo separar melhor.
    hard = set("b6g9qs5Sp(C2zZ4yl1oO0tuvVa+") | {"\\rho", "\\alpha", "\\mu", "\\pi", "\\lambda"}
    for name in hard:
        if name in train_ds.index:
            per_class[train_ds.index[name]] *= args.hard
    for name in set(uji.CLASSES.values()) if args.uji else ():
        if name in train_ds.index:
            per_class[train_ds.index[name]] *= args.latin
    weights = per_class[train_ds.labels_array]
    weights = np.concatenate([weights, np.full(train_ds.junk, weights.mean())])
    sampler = torch.utils.data.WeightedRandomSampler(torch.from_numpy(weights), num_samples=len(train_ds), replacement=True)
    train_dl = DataLoader(train_ds, batch_size=args.batch, sampler=sampler, num_workers=args.workers,
                          persistent_workers=True, pin_memory=True)
    val_dl = DataLoader(precompute(val_ds, out / "val.pt"), batch_size=1024)
    test_dl = DataLoader(precompute(test_ds, out / "test.pt"), batch_size=1024)

    model = SymbolNet(len(classes), width=args.width).to(device)
    print(f"{len(classes)} classes, {len(train_ds)} treino, {len(val_ds)} validação, {len(test_ds)} teste, "
          f"{sum(p.numel() for p in model.parameters()) / 1e6:.2f}M parâmetros, {device}", flush=True)
    opt = torch.optim.AdamW(model.parameters(), lr=2e-3, weight_decay=1e-4)
    steps = args.epochs * len(train_dl)
    sched = torch.optim.lr_scheduler.OneCycleLR(opt, max_lr=2e-3, total_steps=steps, pct_start=0.1)
    scaler = torch.amp.GradScaler(enabled=device.type == "cuda")

    # Retomada: um treino longo interrompido (sessão fechada, queda de energia) continua da última época salva.
    checkpoint = out / "checkpoint.pt"
    first_epoch = 0
    if args.resume and checkpoint.exists():
        state = torch.load(checkpoint, map_location=device)
        if state["classes"] != classes or state["width"] != args.width or state["epochs"] != args.epochs:
            raise SystemExit("checkpoint.pt é de outra configuração (classes, largura ou épocas)")
        model.load_state_dict(state["model"])
        opt.load_state_dict(state["optimizer"])
        sched.load_state_dict(state["scheduler"])
        scaler.load_state_dict(state["scaler"])
        first_epoch = state["epoch"]
        print(f"retomando depois da época {first_epoch}", flush=True)

    for epoch in range(first_epoch, args.epochs):
        model.train()
        start, total, correct, count = time.time(), 0.0, 0, 0
        for image, traj, extra, y in train_dl:
            image, traj, extra, y = image.to(device, non_blocking=True), traj.to(device), extra.to(device), y.to(device)
            with torch.autocast(device.type, enabled=device.type == "cuda"):
                logits, _ = model(image, traj, extra)
                loss = F.cross_entropy(logits.float(), y, label_smoothing=0.05)
            opt.zero_grad(set_to_none=True)
            scaler.scale(loss).backward()
            scaler.step(opt)
            scaler.update()
            sched.step()
            total += loss.item() * len(y)
            correct += (logits.argmax(1) == y).sum().item()
            count += len(y)
        val_logits, val_labels = predict(model, val_dl, device)
        val_acc = (val_logits.argmax(1) == val_labels).float().mean().item()
        print(f"época {epoch + 1}/{args.epochs}: perda {total / count:.3f}, treino {correct / count:.3f}, "
              f"validação {val_acc:.3f} ({time.time() - start:.0f}s)", flush=True)
        torch.save({"model": model.state_dict(), "optimizer": opt.state_dict(), "scheduler": sched.state_dict(),
                    "scaler": scaler.state_dict(), "epoch": epoch + 1, "classes": classes, "width": args.width,
                    "epochs": args.epochs}, checkpoint.with_suffix(".tmp"))
        checkpoint.with_suffix(".tmp").replace(checkpoint)

    torch.save({"model": model.state_dict(), "classes": classes, "width": args.width}, out / "model.pt")
    val_logits, val_labels = predict(model, val_dl, device)
    temperature = fit_temperature(val_logits, val_labels)
    test_logits, test_labels = predict(model, test_dl, device)
    probs = (test_logits / temperature).softmax(1)
    top1 = probs.argmax(1).eq(test_labels).float().mean().item()
    top5 = (probs.topk(5, dim=1).indices == test_labels[:, None]).any(1).float().mean().item()
    labels = [app_label(c) for c in classes]
    app_acc, app_n, curve, per_class = app_metrics(test_logits, test_labels, labels, temperature)
    worst = sorted(per_class.items(), key=lambda kv: kv[1][0])[:15]

    report = [
        f"temperatura {temperature:.3f}; ECE teste antes {ece(test_logits.softmax(1), test_labels):.3f}, depois {ece(probs, test_labels):.3f}",
        f"teste HWRT + procedurais (todas as {len(classes)} classes): top-1 {top1:.4f}, top-5 {top5:.4f}",
        f"teste só símbolos do app ({app_n} amostras): top-1 {app_acc:.4f}",
        "precisão × cobertura (símbolos do app): " + "; ".join(f"τ={t}: {p:.3f} @ {c:.3f}" for t, p, c in curve),
        "piores símbolos do app: " + ", ".join(f"{k} {a:.2f} ({n})" for k, (a, n) in worst),
        "procedurais: " + ", ".join(f"{k} {per_class[k][0]:.2f}" for k in ("(", ")", "t", "=") if k in per_class),
        profile_check(model, labels, temperature, device),
    ]
    text = "\n".join(report)
    (out / "report.txt").write_text(text, encoding="utf-8")
    print(text, flush=True)
    path = export(model, classes, temperature, out)
    print(f"exportado: {path} ({path.stat().st_size / 1e6:.1f} MB)", flush=True)


if __name__ == "__main__":
    main()
