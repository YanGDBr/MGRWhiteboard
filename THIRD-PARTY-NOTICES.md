# Componentes de terceiros

| Componente | Uso | Licença |
|---|---|---|
| [Avalonia UI](https://github.com/AvaloniaUI/Avalonia) | Interface (`MGR.App`) | MIT |
| [Inter](https://github.com/rsms/inter) (via Avalonia.Fonts.Inter) | Fonte da interface | SIL OFL 1.1 |
| [STIX Two Math](https://github.com/stipub/stixfonts) v2.13b171 | Fonte das fórmulas, embutida no app (`assets/fonts`) | SIL OFL 1.1 ([texto](assets/fonts/STIX-OFL.txt)) |
| [$Q Super-Quick Recognizer](https://depts.washington.edu/acelab/proj/dollar/qdollar.html) | Algoritmo do reconhecedor de formas, reimplementado em `MGR.Recognition` | BSD (algoritmo publicado; nenhum código copiado) |
| [xUnit.net v3](https://github.com/xunit/xunit) | Testes (não distribuído) | Apache 2.0 |
| [Avalonia.Headless](https://github.com/AvaloniaUI/Avalonia) | Testes de interface (não distribuído) | MIT |

O CSharpMath foi avaliado na prova de renderização (`tools/MGR.RenderingSpike`) e não é usado pelo app.
