# Componentes de terceiros

| Componente | Uso | Licença |
|---|---|---|
| [Avalonia UI](https://github.com/AvaloniaUI/Avalonia) | Interface (`MGR.App`) | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) (via Avalonia.Skia) | Motor de desenho do Avalonia; usado também direto para desenhar o fundo de pontos da lousa | MIT |
| [Inter](https://github.com/rsms/inter) (via Avalonia.Fonts.Inter) | Fonte da interface | SIL OFL 1.1 |
| [STIX Two Math](https://github.com/stipub/stixfonts) v2.13b171 | Fonte das fórmulas, embutida no app (`assets/fonts`) | SIL OFL 1.1 ([texto](assets/fonts/STIX-OFL.txt)) |
| [Latin Modern Math](https://ctan.org/pkg/lm-math) v1.959 (B. Jackowski, P. Strzelczyk e P. Pianowski, GUST) | Fonte da transcrição "como no LaTeX", embutida sem modificação (`assets/fonts/latinmodern-math.otf`); o pacote completo está no CTAN | GUST Font License, instância da LPPL 1.3c ([texto](assets/fonts/GUST-FONT-LICENSE.txt), [leia-me](assets/fonts/README-Latin-Modern-Math.txt), [manifesto](assets/fonts/MANIFEST-Latin-Modern-Math.txt)) |
| [Fira Math](https://github.com/firamath/firamath) v0.3.4 (Xiangdong Zeng) | Fonte da transcrição sem serifa, embutida sem modificação (`assets/fonts/FiraMath-Regular.otf`) | SIL OFL 1.1 ([texto](assets/fonts/FiraMath-OFL.txt)) |
| [$Q Super-Quick Recognizer](https://depts.washington.edu/acelab/proj/dollar/qdollar.html) | Algoritmo do reconhecedor de formas, reimplementado em `MGR.Recognition` | BSD (algoritmo publicado; nenhum código copiado) |
| [perfect-freehand](https://github.com/steveruizok/perfect-freehand) (Steve Ruiz) | Algoritmo do contorno liso do traço à mão, reimplementado em `MGR.Rendering/Ink` | MIT |
| [signature_pad](https://github.com/szimek/signature_pad) (Szymon Nowak) e [Smoother Signatures](https://developer.squareup.com/blog/smoother-signatures/) (Square) | Bézier com largura pela velocidade filtrada, reimplementada em `MGR.Rendering/Ink` | [MIT](https://github.com/szimek/signature_pad/blob/master/LICENSE) (signature_pad) |
| [Atrament](https://github.com/jakubfiala/atrament) (Jakub Fiala) | Filtro de posição e espessura adaptativa, reimplementados em `MGR.Rendering/Ink` | [MIT](https://github.com/jakubfiala/atrament/blob/main/LICENSE.md) |
| [Ink Stroke Modeler](https://github.com/google/ink-stroke-modeler) (Google) | Média móvel antitremor e modelo de ponta massa-mola, reimplementados em `MGR.Rendering/Ink`, com largura inspirada na [pressurePen do Jetpack Ink](https://developer.android.com/reference/androidx/ink/brush/StockBrushes#pressurePen(androidx.ink.brush.StockBrushes.PressurePenVersion)) | [Apache 2.0](https://github.com/google/ink-stroke-modeler/blob/main/LICENSE) (Ink Stroke Modeler) |
| [Pipeline de tinta WILL](https://developer-docs.wacom.com/docs/sdk-for-ink/tech/pipeline/) (Wacom) | Técnica documentada da spline Catmull-Rom centrípeta com largura variável, implementada em `MGR.Rendering/Ink` sem código ou arquivos do SDK | [Licença proprietária do SDK](https://developer-docs.wacom.com/docs/sdk-for-ink/api/LICENSE/) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) (Microsoft.ML.OnnxRuntime) | Executa o classificador neural de símbolos em CPU (`MGR.Recognition`) | MIT |
| [HWRT database](https://zenodo.org/records/50022) (Martin Thoma) | Dados de treino do classificador de símbolos embutido (`assets/models`), do agrupamento aprendido (`StrokePairs.Weights.cs`) e do modelo de agrupamento (`group-model.onnx`) | ODbL 1.0 (ver abaixo) |
| [UJI Pen Characters (Version 2)](https://doi.org/10.24432/C5FG8S) (Prat, Castro, Llorens, Marzal e Vilar, 2008) | Dados de treino do classificador de símbolos e do agrupamento aprendido (32 das 60 pessoas) | CC BY 4.0 (ver abaixo) |
| [ink2latex](https://github.com/aburousan/ink2latex) r3 (Kazi Abu Rousan) | Segunda opinião: lê a fórmula inteira a partir dos traços (`assets/models/second-opinion/ink2latex-r3`). Pesos sem modificação; leitor reescrito em `MGR.Recognition/SecondOpinion`, nenhum código copiado | Pesos CC BY-NC-SA 4.0 (ver abaixo) |
| [screen2tex-student](https://huggingface.co/wei2hu0/screen2tex-student) 20,9 M (Wei Zhuo) | Segunda opinião: lê a fórmula inteira a partir da imagem dos traços (`assets/models/second-opinion/screen2tex`). Pesos sem modificação; leitor reescrito em `MGR.Recognition/SecondOpinion` | Pesos CC BY-NC-SA 4.0 (ver abaixo) |
| [xUnit.net v3](https://github.com/xunit/xunit) | Testes (não distribuído) | Apache 2.0 |
| [Avalonia.Headless](https://github.com/AvaloniaUI/Avalonia) | Testes de interface (não distribuído) | MIT |

A transcrição tipográfica "como no Word" usa a fonte Cambria Math que vem instalada com o Windows. Ela não é distribuída com o app; sem ela, o app usa a STIX Two Math.

O CSharpMath foi avaliado na prova de renderização (`tools/MGR.RenderingSpike`) e não é usado pelo app.

## Aviso de origem dos dados do classificador de símbolos

O modelo `assets/models/symbol-classifier.onnx` foi treinado com dados do HWRT database (Martin Thoma), disponibilizado sob a Open Database License (ODbL) v1.0: https://opendatacommons.org/licenses/odbl/1-0/. O modelo é um trabalho produzido a partir dessa base; a base em si não é distribuída com o app. Classes ausentes no HWRT ("(", ")", "t", "=") foram geradas por procedimento no próprio projeto (`training/dataset.py`). Os pesos do agrupamento aprendido (`src/MGR.Recognition/Layout/StrokePairs.Weights.cs`) e o modelo de agrupamento (`assets/models/group-model.onnx`) foram treinados com expressões montadas a partir de símbolos do HWRT (`training/synth_expressions.py`); as tabelas do contexto da expressão (`assets/models/formula-context.json`) vêm de fórmulas escritas no próprio projeto (`training/formulas.txt`) e da frequência das classes no HWRT. Também são trabalhos produzidos a partir da base, sob a mesma licença.

O mesmo modelo, os pesos de `StrokePairs.Weights.cs` e o modelo de agrupamento também foram treinados com a UJI Pen Characters (Version 2), de F. Prat, M. Castro, D. Llorens, A. Marzal e J. Vilar (2008), UCI Machine Learning Repository, https://doi.org/10.24432/C5FG8S, sob a licença Creative Commons Attribution 4.0 (https://creativecommons.org/licenses/by/4.0/). Os desenhos foram convertidos para milímetros, normalizados e variados no treino; a base não é distribuída com o app.

## Modelos da segunda opinião (uso não comercial)

Os modelos em `assets/models/second-opinion/` são distribuídos sem modificação, sob a licença Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (https://creativecommons.org/licenses/by-nc-sa/4.0/). Por isso o app, que os inclui, não pode ser vendido nem usado comercialmente enquanto eles estiverem nele; sem a pasta, o app funciona normalmente e só deixa de ter a segunda opinião.

- **ink2latex r3**, de Kazi Abu Rousan (https://github.com/aburousan/ink2latex, versão v1.0). Treinado com o MathWriting (Google, CC BY-NC-SA 4.0) e com amostras do autor, segundo o próprio projeto (https://github.com/aburousan/ink2latex/blob/main/DATA.md). O código original está sob PolyForm Noncommercial 1.0.0 e não foi copiado: o leitor do app foi escrito a partir da descrição da entrada e da saída do modelo.
- **screen2tex-student** (20,9 M de parâmetros, ONNX INT8), de Wei Zhuo (https://huggingface.co/wei2hu0/screen2tex-student). Treinado com MathWriting, HME100K e CROHME, com os conjuntos de teste reservados, segundo a página do modelo.

O app não usa o CROHME de outra forma: ele serve só para medir o reconhecimento durante o desenvolvimento e não é distribuído.

O PyTorch e as demais bibliotecas de `training/` só são usados para treinar o modelo e não são distribuídos com o app.
