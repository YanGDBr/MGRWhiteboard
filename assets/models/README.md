# Modelos

| Arquivo | Conteúdo |
|---|---|
| `symbol-classifier.onnx` | Classificador neural de símbolos isolados (imagem 48×48 + trajetória de 64 pontos + 3 medidas). Saídas: `logits` (uma por classe) e `embedding` (vetor de 128 posições usado na personalização). |
| `symbol-classifier.json` | Metadados: versão do contrato, temperatura de calibração, índice da classe de lixo e, para cada classe, o LaTeX de origem e o rótulo usado pelo app. |

Os dois arquivos são embutidos em `MGR.Recognition` (`NeuralShapeClassifier.CreateDefault`). Se não puderem ser carregados, o app volta para o $Q.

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

Licença dos dados: ver `THIRD-PARTY-NOTICES.md`.
