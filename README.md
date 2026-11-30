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
