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
| Converter agora | `Enter` (também converte sozinho após 1,5 s parado, ou ao começar a escrever em outro lugar) |
| Desfazer / refazer | `Ctrl+Z` / `Ctrl+Y` |
| Mover a lousa / zoom | espaço + arrastar (ou botão do meio) / roda do mouse |
| Corrigir um símbolo convertido | clique direito: outra leitura, separar ou unir traços, restaurar manuscrito, ensinar |
| Leitura em dúvida (contorno tracejado) | clique direito: aceitar a sugestão ou manter manuscrito |
| Minha caligrafia | botão com a assinatura: cadastre exemplos e teste com e sem o perfil |

Repertório da etapa 1: `x`/`×`, algarismos, `+`, `−`, `=`, frações empilhadas, expoentes e índices, setas `→ ←` e `⇌` (duas meias-setas empilhadas). Letras e química completa chegam na etapa 3.

O perfil de caligrafia fica em `%AppData%\MGRWhiteboard\handwriting-profile.json`.
