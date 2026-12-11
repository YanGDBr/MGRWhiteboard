"""
Contexto da expressão (R20): treina o modelo de linguagem de fórmulas usado por FormulaContext (C#).

Corpus: fórmulas do ensino médio escritas à mão em training/formulas.txt, as fórmulas das fichas de consulta (C24)
e contas e equações sorteadas por um gerador simples daqui (não a gramática do conjunto sintético de medição, para
a medição nele valer). Toda sequência igual à de uma gravação de teste da pessoa sai do corpus. A sequência de símbolos e estrutura de cada uma vem do próprio app
(tools/MGR.RecognitionBench --tokenizar), para o treino e o C# verem a mesma coisa. Saídas, em
assets/models/formula-context.json:
  - trigrama de classes (algarismo, minúscula, maiúscula, grega, operador...) com marcadores de estrutura;
  - frequência de cada símbolo dentro da sua classe;
  - viés do treino do classificador (amostragem ∝ √quantidade do HWRT, com as junções do app), para ser
    trocado pela frequência em fórmulas.

Uso: .venv/Scripts/python.exe formula_lm.py
"""
import glob
import json
import math
import pickle
import random
import re
import subprocess
import sys
from collections import Counter
from pathlib import Path


from dataset import DATA
from labels import JUNK, PROCEDURAL_CLASSES, app_label

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "assets" / "models" / "formula-context.json"
WORK = Path(__file__).resolve().parent / "runs" / "formula-lm"
SEP = "\u001f"

# Junções que o classificador do app faz (NeuralShapeClassifier.Merges).
MERGES = {"×": "x", "o": "0", "O": "0", "l": "1", "I": "1", "|": "1", "\\Sigma": "Σ", "\\triangle": "Δ", "\\vartriangle": "Δ",
          "X": "x", "C": "c", "K": "k", "P": "p", "S": "s", "U": "u", "V": "v", "W": "w", "Z": "z"}


def generic(rng):
    """Contas e equações com números e letras quaisquer (algarismos bem distribuídos, coeficientes de vários tamanhos)."""
    def num():
        return str(rng.choice([rng.randint(0, 9), rng.randint(10, 99), rng.randint(100, 999)]))
    v = rng.choice("xyzabcmnpqtk")
    op = rng.choice(["+", "−"])
    choice = rng.randrange(7)
    if choice == 0:
        return f"{num()}{rng.choice(['+', '−', '·'])}{num()}={num()}"
    if choice == 1:
        return f"{num()}{v}{op}{num()}={num()}"
    if choice == 2:
        return f"{v}^{{{rng.randint(2, 5)}}}{op}{num()}{v}{op}{num()}=0"
    if choice == 3:
        return f"\\frac{{{num()}}}{{{num()}}}{op}\\frac{{{num()}}}{{{num()}}}"
    if choice == 4:
        return f"{v}{rng.choice(['<', '>', '≤', '≥', '≠'])}{num()}"
    if choice == 5:
        return f"{num()}({v}{op}{num()})={num()}"
    return f"{v}_{{{rng.randint(0, 9)}}}{op}{v}_{{{rng.randint(0, 9)}}}={num()}"


def corpus_lines(rng):
    here = Path(__file__).resolve().parent
    formulas = [l.strip() for l in (here / "formulas.txt").read_text(encoding="utf-8").splitlines() if l.strip()]
    # Fórmulas das fichas de consulta (C24): os textos entre @"..." e "..." das listas de fórmulas.
    source = (ROOT / "src" / "MGR.Core" / "Items" / "Diagrams.Reference.cs").read_text(encoding="utf-8")
    cards = [m for m in re.findall(r'@?"([^"]*[=_^\\][^"]*)"', source) if not m.startswith("Diagram.")]
    return [l for l in formulas + cards for _ in range(10)] + [generic(rng) for _ in range(6000)]


def test_sequences():
    """Sequências das gravações de teste, para tirar do corpus (o contexto nunca pode decorar o teste)."""
    expected = sorted({json.load(open(f, encoding="utf-8"))["expected"] for f in glob.glob(str(ROOT / "data" / "samples" / "test" / "*.json"))} - {""})
    return {tuple(t for t, _ in seq) for seq in tokenize(expected)}


def tokenize(lines):
    WORK.mkdir(parents=True, exist_ok=True)
    (WORK / "corpus.txt").write_text("\n".join(lines), encoding="utf-8")
    print(f"tokenizando {len(lines)} linhas")
    artifacts = Path(sys.argv[1]) if len(sys.argv) > 1 else None
    command = ["dotnet", "run", "--project", str(ROOT / "tools" / "MGR.RecognitionBench")]
    if artifacts:
        command += ["--artifacts-path", str(artifacts), "--no-build"]
    command += ["--", "--tokenizar", str(WORK / "corpus.txt"), str(WORK / "tokens.txt")]
    print(subprocess.run(command, capture_output=True, text=True, encoding="utf-8").stdout.strip())
    sequences = []
    for line in (WORK / "tokens.txt").read_text(encoding="utf-8").splitlines():
        sequences.append([tuple(item.split(SEP)) for item in line.split(" ") if item])
    return sequences


def train_prior():
    """Viés do classificador: massa de cada leitura do app na amostragem do treino (∝ √quantidade por classe)."""
    with open(DATA, "rb") as f:
        raw = pickle.load(f)["train"]
    counts = Counter(latex for latex, _, _ in raw)
    for c in PROCEDURAL_CLASSES:
        counts[c] = 600
    mass = Counter()
    for latex, n in counts.items():
        label = app_label(latex)
        label = MERGES.get(label, label)
        mass[label] += math.sqrt(n)
    total = sum(mass.values())
    return {label: math.log(m / total) for label, m in mass.items()}


def main():
    rng = random.Random(1000)
    banned = test_sequences()
    sequences = tokenize(corpus_lines(rng))
    kept = [s for s in sequences if tuple(t for t, _ in s) not in banned]
    print(f"corpus: {len(sequences)} sequências, {len(sequences) - len(kept)} iguais às do teste retiradas")
    sequences = kept
    classes = sorted({c for seq in sequences for _, c in seq} | {"<s>", "</s>", "?"})
    index = {c: i for i, c in enumerate(classes)}
    n = len(classes)
    tri, bi_ctx, tri_ctx, bi, uni = Counter(), Counter(), Counter(), Counter(), Counter()
    tokens = Counter()
    for seq in sequences:
        cls = ["<s>", "<s>"] + [c for _, c in seq] + ["</s>"]
        for t, c in seq:
            tokens[(t, c)] += 1
        for k in range(2, len(cls)):
            a, b, c = cls[k - 2], cls[k - 1], cls[k]
            tri[(a, b, c)] += 1
            tri_ctx[(a, b)] += 1
            bi[(b, c)] += 1
            bi_ctx[b] += 1
            uni[c] += 1
    total = sum(uni.values())
    table = []
    for a in classes:
        for b in classes:
            for c in classes:
                p1 = (uni[c] + 0.5) / (total + 0.5 * n)
                p2 = bi[(b, c)] / bi_ctx[b] if bi_ctx[b] else p1
                p3 = tri[(a, b, c)] / tri_ctx[(a, b)] if tri_ctx[(a, b)] else p2
                p = 0.6 * p3 + 0.28 * p2 + 0.1 * p1 + 0.02 / n
                table.append(math.log(p))
    # Frequência dentro da classe: membros vistos no corpus mais os do vocabulário do app (suavização 0,5).
    members = {}
    vocabulary = list("0123456789abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNOPQRSTUVWXYZ") + list("αβδθλμπρσωΔΣΩ") + \
        ["+", "−", "=", "·", "±", "/", "<", ">", "≤", "≥", "≠", "∞", "→", "←", "⇀", "↽", "⇌", "⇒", "(", ")", "[", "]", "√", "%", "l", "o"]
    from_tokens = {t: c for (t, c) in tokens}
    for t in vocabulary:
        if t not in from_tokens:
            continue
    class_of = dict(from_tokens)
    # Classes dos símbolos do vocabulário que não apareceram: pela mesma regra do C# (pedida ao app pelo tokenizador).
    missing = [t for t in vocabulary if t not in class_of]
    if missing:
        (WORK / "vocab.txt").write_text("\n".join(missing), encoding="utf-8")
        for seq in tokenize(missing):
            for t, c in seq:
                class_of[t] = c
    for t, c in class_of.items():
        members.setdefault(c, set()).add(t)
    # Frequência dentro da classe misturada meio a meio com a distribuição uniforme: o corpus diz que "x" é mais comum
    # que "q", mas não deve decidir que "9" é raro só porque os expoentes são quase sempre "2".
    token_in_class = {}
    for c, group in members.items():
        count = sum(tokens[(t, c)] for t in group)
        for t in group:
            learned = (tokens[(t, c)] + 0.5) / (count + 0.5 * len(group))
            token_in_class[t] = math.log(0.5 * learned + 0.5 / len(group))
    prior = train_prior()
    OUTPUT.write_text(json.dumps({
        "classes": classes,
        "trigram": [round(v, 5) for v in table],
        "tokenInClass": {k: round(v, 5) for k, v in token_in_class.items()},
        "trainPrior": {k: round(v, 5) for k, v in prior.items()},
        "unknownToken": round(min(token_in_class.values()) - 1, 5),
        "unknownPrior": round(sorted(prior.values())[len(prior) // 2], 5),
    }, ensure_ascii=False), encoding="utf-8")
    print(f"{len(sequences)} expressões, {n} classes, {len(token_in_class)} símbolos; {OUTPUT}")
    for c in ("D", "v", "V", "g", "+"):
        top = sorted(((t, v) for t, v in token_in_class.items() if class_of.get(t) == c), key=lambda x: -x[1])[:8]
        print(c, " ".join(f"{t}:{math.exp(v):.2f}" for t, v in top))


if __name__ == "__main__":
    main()
