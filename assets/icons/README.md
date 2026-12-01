# Ícones de ferramentas

Os ícones são desenhados à mão em SVG e usam a cor do texto do tema. Consulte a [folha de contato](preview.html) para comparar os desenhos em fundo claro e escuro a 16, 20 e 24 px.

## Especificação visual

- Use `viewBox="0 0 24 24"` na raiz do SVG. O componente que exibe o ícone define o tamanho final. O arquivo SVG não tem `width` nem `height` na raiz.
- Aplique `fill="none"`, `stroke="currentColor"`, `stroke-width="1.75"`, `stroke-linecap="round"` e `stroke-linejoin="round"` na raiz.
- Mantenha a área útil entre 2 e 22 px, incluindo a espessura do traço. Alinhe a geometria principal à grade de pixels e confira a legibilidade em 16 e 20 px.
- Prefira formas simples e consistentes. Lucide e Fluent servem como referências de linguagem visual. Desenhe cada ícone do zero e mantenha apenas os detalhes necessários para identificá-lo.
- Use um `<path>`, `<line>`, `<circle>` ou `<rect>` por elemento visual. Mantenha o SVG livre de `<style>`, IDs, metadados de editor e dependências externas.
- Ao alterar um SVG, atualize também as suas cópias inline na folha de contato.

## Conjunto inicial

| Arquivo | Ferramenta |
| --- | --- |
| [menu.svg](menu.svg) | Menu do arquivo |
| [file-new.svg](file-new.svg) | Nova lousa |
| [file-open.svg](file-open.svg) | Abrir lousa |
| [file-save.svg](file-save.svg) | Salvar lousa |
| [pen-free.svg](pen-free.svg) | Caneta livre |
| [pen-formula.svg](pen-formula.svg) | Caneta de fórmula |
| [shapes.svg](shapes.svg) | Formas |
| [eraser.svg](eraser.svg) | Borracha |
| [lasso.svg](lasso.svg) | Seleção com laço |
| [hand.svg](hand.svg) | Mover a lousa |
| [undo.svg](undo.svg) | Desfazer |
| [redo.svg](redo.svg) | Refazer |
| [convert-now.svg](convert-now.svg) | Converter agora |
| [restore-ink.svg](restore-ink.svg) | Restaurar manuscrito |
| [merge-strokes.svg](merge-strokes.svg) | Unir traços |
| [split-symbol.svg](split-symbol.svg) | Separar símbolo |
| [teach-symbol.svg](teach-symbol.svg) | Ensinar este símbolo |
| [handwriting-profile.svg](handwriting-profile.svg) | Minha caligrafia |
| [image.svg](image.svg) | Colar imagem |
| [text.svg](text.svg) | Texto digitado |
| [typed-formula.svg](typed-formula.svg) | Fórmula digitada |
| [zoom-fit.svg](zoom-fit.svg) | Ajustar a lousa à tela |
| [zoom-in.svg](zoom-in.svg) | Ampliar |
| [zoom-out.svg](zoom-out.svg) | Reduzir |
| [theme.svg](theme.svg) | Alternar tema claro/escuro |
| [settings.svg](settings.svg) | Preferências |
