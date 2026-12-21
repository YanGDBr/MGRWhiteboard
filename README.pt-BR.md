<div align="center">

<img src="assets/app-icon/mgrwhiteboard-256.png" width="96" alt="Ícone do MGRWhiteboard">

# MGRWhiteboard

**Lousa infinita offline para matemática, física e química que transforma a sua escrita à mão em notação bonita, sem nunca perder o que você escreveu.**

[![Licença: GPL-3.0-only](https://img.shields.io/badge/licen%C3%A7a-GPL--3.0--only-blue.svg)](LICENSE)
![Plataforma: Windows](https://img.shields.io/badge/plataforma-Windows%2011%20x64-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Avalonia UI](https://img.shields.io/badge/interface-Avalonia-8B44AC)
![Offline](https://img.shields.io/badge/funciona-100%25%20offline-2EA44F)
[![Estrelas no GitHub](https://img.shields.io/github/stars/YanGDBr/MGRWhiteboard?style=flat&logo=github&label=estrelas&color=E5A526)](https://github.com/YanGDBr/MGRWhiteboard/stargazers)
[![Desenvolvido por YanGDBr](https://img.shields.io/badge/desenvolvido%20por-YanGDBr-356AC3)](https://github.com/YanGDBr)

[English](README.md) · **Português**

</div>

## O que é

Escreva à mão `x² + 2x = 3`, `F = m·a` ou `N₂ + 3H₂ ⇌ 2NH₃`, com o mouse ou uma mesa digitalizadora. O MGRWhiteboard lê cada símbolo, entende a estrutura (frações, expoentes, índices, setas) e redesenha tudo como notação caprichada, numa escrita à mão bonita ou em tipografia matemática.

Toda conversão **pode ser desfeita**: os seus traços originais ficam guardados, um clique direito os traz de volta e, quando o app não tem certeza, ele deixa o manuscrito como está e pergunta.

Roda **inteiro no seu computador**. Sem conta, sem nuvem, sem chamadas de rede, sem telemetria.

![Sete fórmulas de matemática, física e química escritas e convertidas na lousa](assets/previews/conversion.gif)

*Demonstração guiada com traços simulados e leitura orientada de algumas letras e setas.*

## Como corrigir uma leitura

**Clique com o botão direito para trocar um símbolo.** Na conta abaixo, a lousa leu o sinal de multiplicação como a letra `x`. Clique com o botão direito no `x` e escolha **Ler como ×**. O restante da expressão fica como estava.

![O menu de correção troca a letra x pelo sinal de multiplicação em 2 × 3 = 6](assets/previews/right-click.gif)

**Apague e reescreva só o que precisa mudar.** Selecione a borracha com **E** e toque no `8`. A lousa mostra os traços originais de `2 + 3 =`. Volte à caneta de fórmula com **F**, escreva `5` e pressione **Enter**.

![A borracha remove apenas o 8 e a caneta completa a conta com 5](assets/previews/rewrite.gif)

## Download para Windows 11 x64

Na [página de versões](https://github.com/YanGDBr/MGRWhiteboard/releases), escolha a edição e o formato. O .NET está incluído.

| Edição | Reconhecimento |
|---|---|
| **Completa** | Motor próprio, ink2latex r3, screen2tex e Combinado. Inclui modelos de uso não comercial. |
| **Lite** | Motor próprio e Minha caligrafia, sem os dois modelos extras. |

- **Setup.exe** instala para o usuário atual, cria o atalho no menu Iniciar e associa arquivos `.mgrwb`.
- **Portable.zip** funciona sem instalar. Extraia tudo em uma pasta nova e abra `MGRWhiteboard.exe`.

A v0.1.0 vem sem assinatura digital. O Windows pode mostrar um aviso de editor desconhecido. Baixe apenas de uma fonte de confiança e compare o resultado de `Get-FileHash .\nome-do-arquivo` no PowerShell com o valor em `SHA256SUMS.txt`.

[Guia rápido e dúvidas frequentes](GUIDE.md#português) · [Novidades](CHANGELOG.md)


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
- Fórmulas digitadas (`x^2 + 2x = 3`, `N_2 + 3H_2 <=> 2NH_3`), texto, imagens, PDFs importados e tabelas.
- Física (vetores, ângulos, plano inclinado, circuitos), química (fórmulas estruturais, átomo de Bohr, tabela periódica completa), gráficos.
- Para estudar: cartões que escondem a resposta, ponteiro laser, modo apresentação, rever a resolução traço a traço, lugares marcados e ligações.
- Paleta de comandos, atalhos configuráveis, desfazer e refazer em tudo, salvamento automático e recuperação.
- 9 tintas digitais (entre elas os estilos Signature Pad, Atrament, Google Ink e Wacom WILL) e 5 técnicas de curva.

| Plano inclinado | Estrutura química |
|---|---|
| ![Física](assets/previews/physics.png) | ![Química](assets/previews/chemistry.png) |

## Compilar a partir do código

Requisitos: Windows 11 x64 e o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.404 ou mais novo, ver `global.json`).

```powershell
git clone https://github.com/YanGDBr/MGRWhiteboard.git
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

## Privacidade e idiomas

A biblioteca padrão fica em `Documentos\MGRWhiteboard`. O [guia](GUIDE.md#português) explica onde ficam os dados locais, como fazer backup e como usar `portable.flag`.

A interface está disponível em português do Brasil, inglês, espanhol, francês, alemão, russo, japonês, chinês simplificado, hindi e árabe. A leitura de fórmulas cobre algarismos, letras latinas e gregas e símbolos matemáticos, independentemente do idioma da interface.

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

Veja [como contribuir](CONTRIBUTING.md#português) e [como relatar uma falha de segurança](SECURITY.md). Os arquivos `.mgrwb` preservam sua escrita original. Use um exemplo sem dados pessoais em relatos públicos.

## Licença

Copyright © 2026 YanGDBr. O código do MGRWhiteboard é distribuído sob a [Licença Pública Geral GNU, somente versão 3](LICENSE) (`GPL-3.0-only`). Você pode redistribuí-lo e modificá-lo conforme esses termos. O programa é fornecido sem garantia.

As fontes incluídas (SIL OFL, GUST) e os modelos treinados mantêm as próprias licenças, listadas em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). O classificador de símbolos e os modelos de agrupamento foram treinados com o [HWRT database](https://zenodo.org/records/50022) (ODbL) e a [UJI Pen Characters v2](https://doi.org/10.24432/C5FG8S) (CC BY 4.0). Os modelos opcionais da segunda opinião ([ink2latex](https://github.com/aburousan/ink2latex) e [screen2tex](https://huggingface.co/wei2hu0/screen2tex-student)) são CC BY-NC-SA 4.0: os pacotes que os incluem são só para uso não comercial. O app funciona por completo sem eles.
