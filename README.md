<div align="center">

<img src="assets/app-icon/mgrwhiteboard-256.png" width="96" alt="MGRWhiteboard icon">

# MGRWhiteboard

**An offline infinite whiteboard for math, physics and chemistry that turns your handwriting into clean notation, without ever losing what you wrote.**

[![License: GPL-3.0-only](https://img.shields.io/badge/license-GPL--3.0--only-blue.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Avalonia UI](https://img.shields.io/badge/UI-Avalonia-8B44AC)
![Offline](https://img.shields.io/badge/works-100%25%20offline-2EA44F)
[![GitHub stars](https://img.shields.io/github/stars/YanGDBr/MGRWhiteboard?style=flat&logo=github&label=stars&color=E5A526)](https://github.com/YanGDBr/MGRWhiteboard/stargazers)
[![Developed by YanGDBr](https://img.shields.io/badge/developed%20by-YanGDBr-356AC3)](https://github.com/YanGDBr)

**English** · [Português](README.pt-BR.md)

</div>

## What it is

Write `x² + 2x = 3`, `F = m·a` or `N₂ + 3H₂ ⇌ 2NH₃` by hand, with a mouse or a pen tablet. MGRWhiteboard reads each symbol, understands the structure (fractions, exponents, subscripts, arrows) and redraws it as neat notation, in a handwriting-like style or in proper math typography.

Every conversion is **reversible**: your original strokes are kept, one right-click restores them, and when the app is not sure it leaves your handwriting alone and asks.

It runs **entirely on your computer**. No account, no cloud, no network calls, no telemetry.

![Seven math, physics and chemistry formulas written and converted on the board](assets/previews/conversion.gif)

*Guided demo with simulated pen strokes and some letter and arrow readings supplied in advance.*

## Correcting a reading

**Right-click to change one symbol.** Here the board read the multiplication sign as the letter `x`. Right-click the `x` and choose **Read as ×** (*Ler como ×* in the demo). The rest of the equation stays in place.

![The correction menu replaces x with the multiplication sign in 2 × 3 = 6](assets/previews/right-click.gif)

**Erase and rewrite just one part.** Press **E** for the eraser and tap the `8`. The board brings back the original strokes for `2 + 3 =`. Press **F** for the formula pen, write `5` and press **Enter**.

![The eraser removes just the 8 and the formula pen completes the equation with 5](assets/previews/rewrite.gif)

## Download for Windows 11 x64

Choose an edition and a format on the [Releases page](https://github.com/YanGDBr/MGRWhiteboard/releases). Both include .NET.

| Edition | Recognition |
|---|---|
| **Full** | Built-in engine, ink2latex r3, screen2tex and Combined. Includes non-commercial models. |
| **Lite** | Built-in engine and My handwriting, without the two additional models. |

- **Setup.exe** installs for the current user, adds a Start menu shortcut and registers `.mgrwb` files.
- **Portable.zip** requires no installation. Extract the entire archive into a new folder and open `MGRWhiteboard.exe`.

Version 0.1.0 is unsigned. Windows may warn about an unknown publisher. Choose a trusted source and compare the output of `Get-FileHash .\filename` in PowerShell with the entry in `SHA256SUMS.txt`.

[Quick guide and FAQ](GUIDE.md) · [What's new](CHANGELOG.md)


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
- Typed formulas (`x^2 + 2x = 3`, `N_2 + 3H_2 <=> 2NH_3`), text, images, imported PDFs and tables.
- Physics (vectors, angles, inclined planes, circuits), chemistry (structural formulas, Bohr atom, full periodic table), charts.
- Study tools: hide-the-answer cards, laser pointer, presentation mode, stroke-by-stroke replay, bookmarks and links.
- Command palette, configurable shortcuts, undo/redo for everything, autosave and crash recovery.
- 9 digital ink engines (including Signature Pad, Atrament, Google Ink and Wacom WILL styles) and 5 curve techniques.

| Inclined plane | Chemical structure |
|---|---|
| ![Physics](assets/previews/physics.png) | ![Chemistry](assets/previews/chemistry.png) |

## Build from source

Requirements: Windows 11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.404 or newer, see `global.json`).

```powershell
git clone https://github.com/YanGDBr/MGRWhiteboard.git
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

## Privacy and languages

The board library defaults to `Documents\MGRWhiteboard`. The [guide](GUIDE.md) covers local storage, backups and `portable.flag`.

The interface supports Brazilian Portuguese, English, Spanish, French, German, Russian, Japanese, Simplified Chinese, Hindi and Arabic. Formula recognition covers digits, Latin and Greek letters and math symbols regardless of the interface language.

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

See [how to contribute](CONTRIBUTING.md) and [how to report a security issue](SECURITY.md). Board files retain your original handwriting. Create a separate, non-sensitive example for public reports.

## License

Copyright © 2026 YanGDBr. MGRWhiteboard code is licensed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`). You may redistribute and modify it under those terms. It comes without warranty.

Bundled fonts (SIL OFL, GUST) and trained models keep their own licenses, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The symbol classifier and grouping models were trained on the [HWRT database](https://zenodo.org/records/50022) (ODbL) and [UJI Pen Characters v2](https://doi.org/10.24432/C5FG8S) (CC BY 4.0). The optional second-opinion models ([ink2latex](https://github.com/aburousan/ink2latex) and [screen2tex](https://huggingface.co/wei2hu0/screen2tex-student)) are CC BY-NC-SA 4.0: builds that include them are for non-commercial use only. The app works fully without them.
