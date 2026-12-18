# Modelos

| Arquivo | Conteúdo |
|---|---|
| `symbol-classifier.onnx` | Classificador neural de símbolos isolados (imagem 48×48 + trajetória de 64 pontos + 3 medidas). Saídas: `logits` (uma por classe) e `embedding` (vetor de 128 posições usado na personalização). |
| `group-model.onnx` | Modelo de agrupamento: diz se um grupo de até 4 traços vizinhos forma um símbolo completo (imagem 3×32×32 do grupo e da vizinhança + 9 medidas na unidade do traço típico). Saída: `logits`. Desligado por padrão (`RecognitionOptions.GroupModelWeight`). Treino e medição: `training/group_model.py`. |
| `symbol-classifier.json` | Metadados: versão do contrato, temperatura de calibração, índice da classe de lixo e, para cada classe, o LaTeX de origem e o rótulo usado pelo app. |

Os arquivos são embutidos em `MGR.Recognition` (`NeuralShapeClassifier.CreateDefault`). Se não puderem ser carregados, o app volta para o $Q.

## Como gerar de novo

O treino fica em `training/` (Python, PyTorch com CUDA). Os dados do HWRT vão para `data/external/hwrt/`, que não é versionado.

```powershell
cd training
.venv/Scripts/python.exe prepare_hwrt.py
.venv/Scripts/python.exe train.py --epochs 30 --out runs/<nome>
.venv/Scripts/python.exe personalize.py runs/<nome>
```

`train.py` grava em `runs/<nome>/` o modelo, os metadados e `report.txt` com as medições. `personalize.py` mede a mistura com os exemplos de "Minha caligrafia". Depois de copiar os dois arquivos para esta pasta, rode `dotnet test` e `dotnet run --project tools/MGR.RecognitionBench` para comparar com o modelo anterior.

O pré-processamento em C# (`SymbolFeatures`) precisa continuar idêntico ao de `training/preprocess.py`: os casos de `tests/MGR.Recognition.Tests/Neural/preprocess-golden.json` são gerados por `training/make_golden.py` e conferidos nos testes.

O pré-processamento do modelo de agrupamento em C# (`GroupRegion`) segue o de `training/group_model.py`, conferido por `tests/MGR.Recognition.Tests/Neural/group-model-golden.json`.

## Segunda opinião (`second-opinion/`)

Dois modelos prontos, de outros autores, que leem a fórmula inteira e devolvem LaTeX. Ficam fora do assembly: são copiados para a pasta do app, e o app funciona sem eles.

| Pasta | Modelo | Entrada |
|---|---|---|
| `ink2latex-r3/` | ink2latex r3 (codificador e decodificador ONNX, vocabulário de 243 símbolos) | traços |
| `screen2tex/` | screen2tex-student 20,9 M, ONNX INT8 | imagem dos traços |

Quando os dois concordam entre si e discordam do app, `SecondOpinionJudge` alinha a leitura deles aos traços e monta a árvore de novo pelo analisador do app; se a árvore não for exatamente a lida, fica a leitura do app. A troca entra marcada como dúvida quando o classificador discorda. Os leitores em C# são conferidos por `tests/MGR.Recognition.Tests/Neural/second-opinion-golden.json`.

Os dois modelos são de uso não comercial (CC BY-NC-SA 4.0). Créditos e licença: `THIRD-PARTY-NOTICES.md`.

Licença dos dados: ver `THIRD-PARTY-NOTICES.md`.
