"""
Prévia da escrita à mão caprichada (src/MGR.Rendering/Handwriting/Glyphs.txt).

Desenha todos os símbolos numa folha, com as linhas de referência (base, altura do x, maiúscula),
e algumas fórmulas de exemplo, para conferir o traçado antes de rodar o app. Precisa do Pillow.

Uso: python tools/handwriting/preview.py [saida.png]
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
GLYPHS = ROOT / "src" / "MGR.Rendering" / "Handwriting" / "Glyphs.txt"

# Mesma inclinação do app (HandwritingInk.Slant): letras, algarismos e gregas.
SLANT = 0.12
SLANTED = set("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZαβδΔθλμπρσΣω")


def parse(path=GLYPHS):
    glyphs = {}
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        parts = [p.strip() for p in line.split("|")]
        head = parts[0].split()
        key = chr(int(head[0][2:], 16)) if head[0].startswith("U+") else head[0]
        glyphs[key] = (float(head[1]), [stroke(p) for p in parts[1:]])
    return glyphs


def stroke(text):
    """Polilinha densa (unidades de em) de um traço."""
    tokens = text.split()
    points = []
    i = 0

    def num(k):
        return float(tokens[i + k])

    while i < len(tokens):
        cmd = tokens[i]
        if cmd in ("M", "D"):
            points.append((num(1), num(2)))
            if cmd == "D":
                points.append((num(1) + 0.004, num(2) + 0.004))
            i += 3
        elif cmd == "L":
            points.append((num(1), num(2)))
            i += 3
        elif cmd == "Q":
            p0, c, p1 = points[-1], (num(1), num(2)), (num(3), num(4))
            points += [quad(p0, c, p1, t / 24) for t in range(1, 25)]
            i += 5
        elif cmd == "C":
            p0, c1, c2, p1 = points[-1], (num(1), num(2)), (num(3), num(4)), (num(5), num(6))
            points += [cubic(p0, c1, c2, p1, t / 32) for t in range(1, 33)]
            i += 7
        elif cmd == "E":
            cx, cy, rx, ry, a0, a1 = (num(k) for k in range(1, 7))
            steps = max(8, int(abs(a1 - a0) / 4))
            arc = [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * t / steps)),
                    cy + ry * math.sin(math.radians(a0 + (a1 - a0) * t / steps))) for t in range(steps + 1)]
            points += arc
            i += 7
        else:
            raise ValueError(f"comando desconhecido {cmd!r} em {text!r}")
    return points


def quad(p0, c, p1, t):
    u = 1 - t
    return (u * u * p0[0] + 2 * u * t * c[0] + t * t * p1[0], u * u * p0[1] + 2 * u * t * c[1] + t * t * p1[1])


def cubic(p0, c1, c2, p1, t):
    u = 1 - t
    return (u ** 3 * p0[0] + 3 * u * u * t * c1[0] + 3 * u * t * t * c2[0] + t ** 3 * p1[0],
            u ** 3 * p0[1] + 3 * u * u * t * c1[1] + 3 * u * t * t * c2[1] + t ** 3 * p1[1])


def draw_glyph(draw, key, glyph, x, baseline, em, width):
    _, strokes = glyph
    slant = SLANT if key in SLANTED else 0
    for points in strokes:
        xy = [(x + (px - slant * py) * em, baseline + py * em) for px, py in points]
        draw.line(xy, fill="black", width=width, joint="curve")
        for px, py in (xy[0], xy[-1]):
            r = width / 2
            draw.ellipse((px - r, py - r, px + r, py + r), fill="black")


def sheet(glyphs, out):
    em, cell, columns = 96, 120, 12
    keys = list(glyphs)
    rows = math.ceil(len(keys) / columns)
    samples = ["x²+2x=3", "y=ax+b", "N₂+3H₂⇌2NH₃", "v=Δs/Δt", "f(x)=3x²−5", "a≤b≠c", "ρ=m/V", "ω=2π/T"]
    height = rows * cell + 40 + len(samples) * 90
    image = Image.new("RGB", (columns * cell, height), "white")
    draw = ImageDraw.Draw(image)
    width = max(2, round(0.065 * em))
    for n, key in enumerate(keys):
        cx, cy = (n % columns) * cell, (n // columns) * cell
        baseline = cy + 88
        for level, color in ((0, "#9ab"), (-0.46, "#dde"), (-0.70, "#dde"), (0.24, "#eee"), (-0.27, "#fde")):
            draw.line((cx + 4, baseline + level * em, cx + cell - 4, baseline + level * em), fill=color)
        draw.text((cx + 4, cy + 2), key, fill="#c33")
        advance = glyphs[key][0]
        x = cx + (cell - advance * em) / 2
        draw.line((x, baseline + 4, x + advance * em, baseline + 4), fill="#fa0")
        draw_glyph(draw, key, glyphs[key], x, baseline, em, width)

    small = {"²": ("2", True), "₂": ("2", False), "₃": ("3", False)}
    y = rows * cell + 60
    for text in samples:
        x, size = 10.0, 64
        for ch in text:
            key, script = (small[ch][0], small[ch][1]) if ch in small else (ch, None)
            if key not in glyphs:
                continue
            s = size * (0.7 if script is not None else 1)
            dy = -0.45 * size if script else (0.22 * size if script is False else 0)
            draw_glyph(draw, key, glyphs[key], x, y + dy, s, max(2, round(0.065 * size)))
            x += glyphs[key][0] * s
        y += 90
    image.save(out)
    print(f"{len(keys)} símbolos → {out}")


if __name__ == "__main__":
    sheet(parse(), sys.argv[1] if len(sys.argv) > 1 else "handwriting-preview.png")
