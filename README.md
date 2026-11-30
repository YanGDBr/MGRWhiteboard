# MGRWhiteboard

Lousa infinita offline para estudar exatas. Escreva à mão uma conta, uma fórmula de física ou uma reação química, e o MGRWhiteboard organiza a notação sem perder o seu manuscrito.

> Em desenvolvimento.

## Requisitos

- Windows 11 x64
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0), versão 10.0.404 ou mais nova da série 10.0 (ver `global.json`)

## Como rodar

```powershell
dotnet build MGRWhiteboard.slnx
dotnet test --solution MGRWhiteboard.slnx
dotnet run --project src/MGR.App
```

## O que já funciona (etapa 1, protótipo)

| Ação | Como |
|---|---|
| Caneta de fórmula (reconhece) | botão ou `F` |
| Caneta livre (nunca converte) | botão ou `P` |
| Borracha (traço inteiro ou símbolo convertido) | botão ou `E` |
| Laço: selecionar, mover arrastando, apagar | botão ou `L`; `Delete` apaga, `Esc` cancela; a alça no canto redimensiona |
| Formas: reta, seta, círculo/elipse, retângulo, triângulo | botão ou `G`; desenhe à mão e a forma fica regular (seta: a ponta pode vir num segundo traço) |
| Texto digitado | botão ou `T`; clique para escrever, clique num texto para editar |
| Colar imagem | `Ctrl+V` (imagem copiada ou arquivo de imagem copiado no Explorer) |
| Converter agora | `Enter` (também converte sozinho após 1,5 s parado, ou ao começar a escrever em outro lugar) |
| Desfazer / refazer | `Ctrl+Z` / `Ctrl+Y` |
| Mover a lousa / zoom | espaço + arrastar (ou botão do meio) / roda do mouse |
| Corrigir um símbolo convertido | clique direito: outra leitura, separar ou unir traços, restaurar manuscrito, ensinar |
| Leitura em dúvida (contorno tracejado) | clique direito: aceitar a sugestão ou manter manuscrito |
| Minha caligrafia | botão com a assinatura: cadastre exemplos e teste com e sem o perfil |
| Nova / abrir / salvar lousa (`.mgrwb`) | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` (`Ctrl+Shift+S` salva como) |
| Recuperação | o app grava uma cópia a cada 20 s; se fechar sem salvar, oferece recuperar ao abrir |

Repertório da etapa 1: `x`/`×`, `·` (multiplicação), algarismos, `+`, `−`, `=`, frações empilhadas, expoentes e índices, setas `→ ←` e `⇌` (duas meias-setas empilhadas). Letras e química completa chegam na etapa 3.

O perfil de caligrafia fica em `%AppData%\MGRWhiteboard\handwriting-profile.json`.

## Gravar escritas para medir o reconhecimento

```powershell
dotnet run --project tools/MGR.InkRecorder
```

O gravador mostra um roteiro de expressões, pré-anota os símbolos com o reconhecedor e salva cada amostra em `data/samples/{train,validation,test}`. Depois, a skill `medir-reconhecimento` (ou o teste `RecordedTestSamplesMeetTheTargets`) calcula precisão, cobertura e estrutura correta.
