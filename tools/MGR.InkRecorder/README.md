# Gravador de amostras de escrita

Execute `dotnet run --project tools/MGR.InkRecorder` na raiz do repositório. Leia o aviso de consentimento, informe um identificador anônimo como `p01` e escolha o conjunto. Use identificadores diferentes para separar as pessoas dos conjuntos de treino, validação e teste.

1. Escreva o alvo com o mouse e clique em **Anotar**.
2. Revise as cores e rótulos sugeridos. Clique nos traços para incluir ou tirar da seleção. Para alterar a composição de um grupo, use **Agrupar seleção** ou **Separar**. Para corrigir o rótulo, selecione um ou mais traços do grupo e digite em **Rótulo do grupo** ou clique em **Marcar como rabisco (?)**.
3. Confira **Estrutura esperada** em texto linear, como `x^{2}` ou `\frac{1}{2}`. Ao clicar em **Salvar amostra**, o gravador avança para o próximo alvo. Todos os traços precisam de rótulo.

O gravador usa o roteiro embutido da etapa 1 quando `data/samples/prompts.txt` está ausente. Para usar seu próprio roteiro, escreva um alvo por linha. O alvo especial `rabisco` reúne todos os traços em um grupo com rótulo `?` e, se o campo for mantido como veio, salva a estrutura esperada vazia.

As amostras ficam em `data/samples/{train|validation|test}/{writer}-{yyyyMMdd-HHmmss}.json`.
