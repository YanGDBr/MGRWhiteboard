<div align="center">

<img src="assets/app-icon/mgrwhiteboard-256.png" width="96" alt="Ícone do MGRWhiteboard">

# MGRWhiteboard

**Lousa infinita offline para matemática, física e química que transforma a sua escrita à mão em notação bonita, sem nunca perder o que você escreveu.**

[![Licença: GPL-3.0-only](https://img.shields.io/badge/licen%C3%A7a-GPL--3.0--only-blue.svg)](LICENSE)
![Plataforma: Windows](https://img.shields.io/badge/plataforma-Windows%2011%20x64-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Avalonia UI](https://img.shields.io/badge/interface-Avalonia-8B44AC)
![Offline](https://img.shields.io/badge/funciona-100%25%20offline-2EA44F)
![Testes](https://img.shields.io/badge/testes-900%2B-2EA44F)

[English](README.md) · **Português**

</div>

## O que é

Escreva à mão `x² + 2x = 3`, `F = m·a` ou `N₂ + 3H₂ ⇌ 2NH₃`, com o mouse ou uma mesa digitalizadora. O MGRWhiteboard lê cada símbolo, entende a estrutura (frações, expoentes, índices, setas) e redesenha tudo como notação caprichada, numa escrita à mão bonita ou em tipografia matemática.

Toda conversão **pode ser desfeita**: os seus traços originais ficam guardados, um clique direito os traz de volta e, quando o app não tem certeza, ele deixa o manuscrito como está e pergunta.

Roda **inteiro no seu computador**. Sem conta, sem nuvem, sem chamadas de rede, sem telemetria.

## Destaques

**Reconhecimento da escrita**
- Classificador neural de símbolos (ONNX, no processador) que conhece cerca de **130 símbolos**: algarismos, letras latinas e gregas, operadores, relações, setas, conjuntos, geometria e sinais de química.
- Agrupamento de traços aprendido e um analisador espacial que monta a árvore da expressão: frações, expoentes, índices, raízes, somatórios e equações químicas.
- **Minha caligrafia**: ensine ao app o seu jeito de escrever qualquer símbolo; cada correção vira um exemplo pessoal.
- Contexto por matéria (matemática, física, química) para decidir entre parecidos como `x` e `×`, ou `Co` e `CO`.
- Leituras em dúvida ganham um contorno tracejado e uma sugestão, em vez de um erro silencioso.
- Modelos opcionais de "segunda opinião", que leem a fórmula inteira de uma vez.

**Notação bonita**
- Transcrição padrão em **escrita à mão caprichada**, desenhada com traços de caneta, não com uma fonte.
- 4 canetas, 12 fontes manuscritas e 4 estilos tipográficos (STIX Two, Latin Modern como no LaTeX, Cambria Math como no Word, Fira Math).
- O significado fica separado da aparência: troque o estilo de uma letra só sem mudar o que ela significa.

**Uma lousa de estudo completa**
- Lousa infinita com zoom suave, fundos de pontos, quadriculado, pautado e milimetrado, temas claro e escuro que seguem o Windows.
- Caneta de fórmula, caneta livre, marca-texto, borracha parcial ou do traço inteiro, laço (mover, redimensionar, girar, mudar a cor), formas que se endireitam sozinhas, sólidos 3D.
- Fórmulas digitadas (`x^2 + 2x = 3`, `N_2 + 3H_2 <=> 2NH_3`), texto, imagens coladas, tabelas.
- Física (vetores, ângulos, plano inclinado, circuitos), química (fórmulas estruturais, átomo de Bohr, tabela periódica completa), gráficos.
- Para estudar: cartões que escondem a resposta, ponteiro laser, modo apresentação, rever a resolução traço a traço, lugares marcados e ligações.
- Paleta de comandos, atalhos configuráveis, desfazer e refazer em tudo, salvamento automático e recuperação.
- 9 tintas digitais (entre elas os estilos Signature Pad, Atrament, Google Ink e Wacom WILL) e 5 técnicas de curva.

## Em números

| | |
|---|---|
| Símbolos reconhecidos | ~130 no vocabulário do app, de um modelo com 375 classes |
| Estilos de transcrição | 20 (4 canetas, 12 fontes manuscritas, 4 tipográficos) |
| Chamadas de rede | 0 |
| Testes automáticos | 900+ (xUnit, incluindo testes da interface sem janela) |
| Código-fonte | ~35.000 linhas de C# e XAML |
| Tempo de reconhecimento | dezenas de milissegundos por fórmula, num processador de notebook comum |

Os números de acerto medidos com pessoas novas entram aqui depois do teste com usuários previsto para a primeira versão.

## Download

A primeira versão pública (**v0.1.0**) está sendo preparada. Ela virá num ZIP portátil e num instalador para Windows x64, com tudo incluído: não precisa instalar o .NET.

Até lá, dá para compilar a partir do código (abaixo).

> **SmartScreen do Windows**: as primeiras versões não têm assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Clique em *Mais informações* → *Executar assim mesmo*. O SHA-256 de cada arquivo estará na página da versão.

## Compilar a partir do código

Requisitos: Windows 11 x64 e o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.404 ou mais novo, ver `global.json`).

```powershell
git clone <endereço-do-repositório>
cd MGRWhiteboard
dotnet build MGRWhiteboard.slnx
dotnet test --solution MGRWhiteboard.slnx
dotnet run --project src/MGR.App
```

## Primeiros passos

| Ação | Como |
|---|---|
| Caneta de fórmula (reconhece) / caneta livre (nunca converte) | `F` / `P` |
| Converter agora | `Enter` (também converte sozinho depois de uma pausa curta) |
| Corrigir uma conversão | clique direito: outra leitura, separar ou unir traços, restaurar o manuscrito, ensinar |
| Borracha / laço / formas / texto | `E` / `L` / `G` / `T` |
| Mover a lousa / zoom | espaço + arrastar ou botão do meio / roda do mouse |
| Desfazer / refazer | `Ctrl+Z` / `Ctrl+Y` |
| Paleta de comandos e todos os atalhos | `Ctrl+K` |
| Nova / abrir / salvar lousa (`.mgrwb`) | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` |

## Privacidade

Tudo fica no seu computador. As lousas são arquivos `.mgrwb` onde você salvar; as preferências e o seu perfil de caligrafia ficam em `%AppData%\MGRWhiteboard`. Apague essa pasta para apagá-los.

## Idiomas

Hoje a interface está em português do Brasil. Inglês, espanhol, chinês simplificado, hindi, árabe, francês, russo, japonês e alemão estão previstos para a primeira versão. O reconhecimento da escrita lê algarismos, letras latinas e gregas e símbolos matemáticos, qualquer que seja o idioma da interface.

## Como funciona

```
traços ──► agrupamento em símbolos ──► classificador neural (+ seus exemplos)
       ──► analisador espacial ──► árvore da expressão (significado)
       ──► motor de layout ──► escrita à mão ou tipografia (aparência)
```

| Projeto | Papel |
|---|---|
| `src/MGR.Core` | Documento, traços com versão, geometria, índice espacial, comandos de desfazer e refazer |
| `src/MGR.Recognition` | Agrupamento de traços, classificador neural, analisador espacial, perfil de caligrafia |
| `src/MGR.Rendering` | Layout das expressões, estilos de transcrição, tinta digital |
| `src/MGR.App` | Interface em Avalonia |
| `tools/MGR.InkRecorder` | Grava e anota escritas para medir o reconhecimento |
| `training/` | Scripts em Python que treinam os modelos incluídos |

As bibliotecas do núcleo não dependem de nenhuma biblioteca de interface, então o reconhecimento e o desenho são testados por inteiro sem abrir janela.

## Como contribuir

Relatos de erros, erros de reconhecimento, traduções e pull requests são bem-vindos.

Ao relatar um erro de reconhecimento, você pode anexar a lousa `.mgrwb`. Lembre-se de que tudo o que é anexado a uma issue pública, inclusive a sua escrita, fica público.

## Licença

O código-fonte é distribuído sob a [licença GPL-3.0-only](LICENSE).

As fontes incluídas (SIL OFL, GUST) e os modelos treinados mantêm as próprias licenças, listadas em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). O classificador de símbolos e os modelos de agrupamento foram treinados com o [HWRT database](https://zenodo.org/records/50022) (ODbL) e a [UJI Pen Characters v2](https://doi.org/10.24432/C5FG8S) (CC BY 4.0). Os modelos opcionais da segunda opinião ([ink2latex](https://github.com/aburousan/ink2latex) e [screen2tex](https://huggingface.co/wei2hu0/screen2tex-student)) são CC BY-NC-SA 4.0: os pacotes que os incluem são só para uso não comercial. O app funciona por completo sem eles.
