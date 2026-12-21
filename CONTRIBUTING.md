# Contributing · [Português](#português)

Please read our [code of conduct](CODE_OF_CONDUCT.md). Use [private reporting](SECURITY.md) for security issues.

## English

On Windows 11 x64, install the .NET SDK specified in [global.json](global.json). From the repository root, run the commands below. No personal handwriting samples are needed to build the app.

```powershell
dotnet build MGRWhiteboard.slnx
dotnet test --solution MGRWhiteboard.slnx
dotnet run --project src/MGR.App
```

- **Recognition reports.** Include what you wrote, what appeared, the engine, subject and input device. Public attachments expose your original strokes. If necessary, draw a new example on an empty board, save it and put only that file in a ZIP. Leave your profile and personal documents out.
- **Translations.** Compare the relevant `Strings.<language>.axaml` under `src/MGR.App/Assets` with the Brazilian Portuguese `Strings.axaml`. Keep resource keys and placeholders such as `{0}`. Mention the screen and language in your change.
- **Code.** Use English identifiers, Portuguese comments and localized UI resources. Keep Avalonia in the app. Retain the original strokes and make edits undoable. Preserve version checks when applying background results. Include a focused test for changes to recognition, rendering or core logic. Document dependencies in [the notices](THIRD-PARTY-NOTICES.md).
- **Packaging.** With PowerShell 7.2+ and Inno Setup 6 installed, run `./packaging/Build.ps1`. The four Windows files and checksums go to `artifacts/releases/`. Use `-Compiler` to specify the path to ISCC.exe.

## Português

Leia o [código de conduta](CODE_OF_CONDUCT.md). Para falhas de segurança, use o [canal privado](SECURITY.md).

No Windows 11 x64, instale o SDK do .NET indicado em [global.json](global.json). Na raiz do projeto, rode os três comandos acima para compilar, testar e abrir o app. A compilação dispensa gravações pessoais.

- **Erros de leitura.** Informe o que escreveu, o resultado, o motor, a matéria e o dispositivo de entrada. Anexos públicos revelam os traços originais. Se precisar de um exemplo, escreva em uma lousa nova e envie apenas essa lousa em um ZIP. Preserve seu perfil e documentos pessoais.
- **Traduções.** Compare o arquivo `Strings.<idioma>.axaml` de `src/MGR.App/Assets` com `Strings.axaml` em português. Mantenha as chaves e os marcadores como `{0}`. Indique a tela e o idioma.
- **Código.** Use nomes em inglês, comentários em português e textos da interface nos recursos de idioma. Mantenha o Avalonia no app. Preserve os traços, o desfazer e as versões nas operações em segundo plano. Inclua um teste específico para mudanças no núcleo, no reconhecimento ou na renderização. Registre as dependências nos [créditos](THIRD-PARTY-NOTICES.md).
- **Pacotes.** Com PowerShell 7.2 ou superior e Inno Setup 6, rode `./packaging/Build.ps1`. Os quatro arquivos do Windows e as somas de verificação ficam em `artifacts/releases/`. Use `-Compiler` para indicar o caminho do ISCC.exe.
