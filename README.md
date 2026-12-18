<div align="center">

<img src="assets/app-icon/mgrwhiteboard-256.png" width="96" alt="MGRWhiteboard icon">

# MGRWhiteboard

**An offline infinite whiteboard for math, physics and chemistry that turns your handwriting into clean notation, without ever losing what you wrote.**

[![License: GPL-3.0-only](https://img.shields.io/badge/license-GPL--3.0--only-blue.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Avalonia UI](https://img.shields.io/badge/UI-Avalonia-8B44AC)
![Offline](https://img.shields.io/badge/works-100%25%20offline-2EA44F)
![Tests](https://img.shields.io/badge/tests-900%2B-2EA44F)

**English** · [Português](README.pt-BR.md)

</div>

## What it is

Write `x² + 2x = 3`, `F = m·a` or `N₂ + 3H₂ ⇌ 2NH₃` by hand, with a mouse or a pen tablet. MGRWhiteboard reads each symbol, understands the structure (fractions, exponents, subscripts, arrows) and redraws it as neat notation, in a handwriting-like style or in proper math typography.

Every conversion is **reversible**: your original strokes are kept, one right-click restores them, and when the app is not sure it leaves your handwriting alone and asks.

It runs **entirely on your computer**. No account, no cloud, no network calls, no telemetry.

## Highlights

**Handwriting recognition**
- A neural symbol classifier (ONNX, on the CPU) that knows about **130 symbols**: digits, Latin and Greek letters, operators, relations, arrows, sets, geometry and chemistry signs.
- Learned stroke grouping and a spatial parser that builds the expression tree: fractions, exponents, subscripts, roots, sums and chemical equations.
- **My handwriting**: teach the app your own way of writing any symbol; every correction you make becomes a personal example.
- Context by subject (math, physics, chemistry) to choose between look-alikes like `x` and `×`, or `Co` and `CO`.
- Doubtful readings get a dashed outline and a suggestion instead of a silent mistake.
- Optional "second opinion" models that read the whole formula at once.

**Notation that looks good**
- Default transcription in **neat handwriting**, drawn as pen strokes, not a font.
- 4 pens, 12 handwriting fonts and 4 typographic styles (STIX Two, Latin Modern as in LaTeX, Cambria Math as in Word, Fira Math).
- Meaning is stored separately from appearance: switch the style of a single letter without changing what it means.

**A complete study board**
- Infinite canvas with smooth zoom, dot/grid/lined/graph paper backgrounds, light and dark themes that follow Windows.
- Formula pen, free pen, highlighter, partial and whole-stroke eraser, lasso (move, resize, rotate, recolor), shapes that straighten themselves, 3D solids.
- Typed formulas (`x^2 + 2x = 3`, `N_2 + 3H_2 <=> 2NH_3`), text, pasted images, tables.
- Physics (vectors, angles, inclined planes, circuits), chemistry (structural formulas, Bohr atom, full periodic table), charts.
- Study tools: hide-the-answer cards, laser pointer, presentation mode, stroke-by-stroke replay, bookmarks and links.
- Command palette, configurable shortcuts, undo/redo for everything, autosave and crash recovery.
- 9 digital ink engines (including Signature Pad, Atrament, Google Ink and Wacom WILL styles) and 5 curve techniques.

## By the numbers

| | |
|---|---|
| Recognized symbols | ~130 in the app vocabulary, from a 375-class model |
| Transcription styles | 20 (4 pens, 12 handwriting fonts, 4 typographic) |
| Network calls | 0 |
| Automated tests | 900+ (xUnit, including headless UI tests) |
| Source code | ~35,000 lines of C# and XAML |
| Recognition time | tens of milliseconds per formula on a regular laptop CPU |

Accuracy figures measured with new writers will be published here after the user study planned for the first release.

## Download

The first public release (**v0.1.0**) is being prepared. It will ship as a portable ZIP and an installer for Windows x64, with everything included: no .NET installation required.

Until then, you can build it from source (below).

> **Windows SmartScreen**: early builds are not code-signed, so Windows may show "Windows protected your PC". Click *More info* → *Run anyway*. The SHA-256 of each file will be listed on the release page.

## Build from source

Requirements: Windows 11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.404 or newer, see `global.json`).

```powershell
git clone <repository-url>
cd MGRWhiteboard
dotnet build MGRWhiteboard.slnx
dotnet test --solution MGRWhiteboard.slnx
dotnet run --project src/MGR.App
```

## Quick start

| Action | How |
|---|---|
| Formula pen (recognizes) / free pen (never converts) | `F` / `P` |
| Convert now | `Enter` (also converts by itself after a short pause) |
| Fix a conversion | right-click: another reading, split or join strokes, restore handwriting, teach |
| Eraser / lasso / shapes / text | `E` / `L` / `G` / `T` |
| Pan / zoom | space + drag or middle button / mouse wheel |
| Undo / redo | `Ctrl+Z` / `Ctrl+Y` |
| Command palette and all shortcuts | `Ctrl+K` |
| New / open / save board (`.mgrwb`) | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` |

## Privacy

Everything stays on your computer. Boards are `.mgrwb` files wherever you save them; preferences and your handwriting profile live in `%AppData%\MGRWhiteboard`. Delete that folder to erase them.

## Languages

The interface is currently in Brazilian Portuguese. English, Spanish, Simplified Chinese, Hindi, Arabic, French, Russian, Japanese and German are planned for the first release. Handwriting recognition covers digits, Latin and Greek letters and math symbols, whatever the interface language.

## How it works

```
strokes ──► grouping into symbols ──► neural classifier (+ your examples)
        ──► spatial parser ──► expression tree (meaning)
        ──► layout engine ──► handwriting or typographic rendering (appearance)
```

| Project | Role |
|---|---|
| `src/MGR.Core` | Document, versioned strokes, geometry, spatial index, undo/redo commands |
| `src/MGR.Recognition` | Stroke grouping, neural classifier, spatial parser, handwriting profile |
| `src/MGR.Rendering` | Expression layout and rendering styles, digital ink |
| `src/MGR.App` | Avalonia user interface |
| `tools/MGR.InkRecorder` | Records and annotates handwriting samples for measurement |
| `training/` | Python scripts that train the bundled models |

The core libraries do not depend on any UI library, so recognition and rendering are fully tested without opening a window.

## Contributing

Bug reports, recognition mistakes, translations and pull requests are welcome.

When reporting a recognition mistake, you can attach the `.mgrwb` board. Keep in mind that anything attached to a public issue, including your handwriting, becomes public.

## License

The source code is released under the [GPL-3.0-only License](LICENSE).

Bundled fonts (SIL OFL, GUST) and trained models keep their own licenses, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The symbol classifier and grouping models were trained on the [HWRT database](https://zenodo.org/records/50022) (ODbL) and [UJI Pen Characters v2](https://doi.org/10.24432/C5FG8S) (CC BY 4.0). The optional second-opinion models ([ink2latex](https://github.com/aburousan/ink2latex) and [screen2tex](https://huggingface.co/wei2hu0/screen2tex-student)) are CC BY-NC-SA 4.0: builds that include them are for non-commercial use only. The app works fully without them.
