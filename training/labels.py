"""Mapa dos rótulos do HWRT (LaTeX) para o significado usado pelo app (MathText)."""

# Significados do app para os comandos LaTeX que importam; o resto mantém o próprio LaTeX como rótulo.
APP_LABELS = {
    "-": "−",
    "\\times": "×",
    "\\cdot": "·",
    "\\rightarrow": "→",
    "\\leftarrow": "←",
    "\\rightharpoonup": "⇀",
    "\\leftharpoondown": "↽",
    "\\rightleftharpoons": "⇌",
    "\\Delta": "Δ",
    "\\delta": "δ",
    "\\pi": "π",
    "\\alpha": "α",
    "\\beta": "β",
    "\\theta": "θ",
    "\\lambda": "λ",
    "\\mu": "μ",
    "\\omega": "ω",
    "\\sigma": "σ",
    # Gregas que entraram em 10/12/2026 (R29); Π, Θ, κ e χ ficaram fora por roubarem π, θ, k e x.
    "\\gamma": "γ",
    "\\epsilon": "ε",
    "\\varepsilon": "ε",
    "\\zeta": "ζ",
    "\\eta": "η",
    "\\iota": "ι",
    "\\nu": "ν",
    "\\xi": "ξ",
    "\\tau": "τ",
    "\\phi": "φ",
    "\\varphi": "φ",
    "\\psi": "ψ",
    "\\Gamma": "Γ",
    "\\Lambda": "Λ",
    "\\Xi": "Ξ",
    "\\Phi": "Φ",
    "\\Psi": "Ψ",
    "\\Omega": "Ω",
    # Raiz (C1, 10/12/2026): o sinal sozinho; o radicando sob o traço é montado pelo analisador.
    "\\sqrt{}": "√",
    # Porcentagem (C3, 10/12/2026).
    "\\%": "%",
    # Gás e precipitado (C5, 10/12/2026).
    "\\uparrow": "↑",
    "\\downarrow": "↓",
    # Geometria e relações (C9, 10/12/2026).
    "\\angle": "∠",
    "\\cong": "≅",
    "\\sim": "∼",
    "\\parallel": "∥",
    "\\|": "∥",
    "\\perp": "⊥",
    "\\approx": "≈",
    "\\propto": "∝",
    "\\equiv": "≡",
    "\\Leftrightarrow": "⇔",
    "\\frown": "⌒",
    # Conjuntos (C7, 10/12/2026).
    "\\in": "∈",
    "\\notin": "∉",
    "\\subset": "⊂",
    "\\subseteq": "⊆",
    "\\supset": "⊃",
    "\\supseteq": "⊇",
    "\\cup": "∪",
    "\\cap": "∩",
    "\\emptyset": "∅",
    "\\varnothing": "∅",
    "\\{": "{",
    "\\}": "}",
    "\\mathbb{N}": "ℕ",
    "\\mathbb{Z}": "ℤ",
    "\\mathbb{Q}": "ℚ",
    "\\mathbb{R}": "ℝ",
    "\\forall": "∀",
    "\\exists": "∃",
    "\\rho": "ρ",
    "\\pm": "±",
    "\\neq": "≠",
    "\\leq": "≤",
    "\\geq": "≥",
    "\\div": "÷",
    "\\infty": "∞",
    "\\sum": "Σ",
    "\\int": "∫",
    "\\Rightarrow": "⇒",
}

# Classes criadas por transformação de outra (não existem no HWRT): rótulo → (origem, transformação).
SYNTHETIC_CLASSES = {
    "\\leftharpoondown": ("\\rightharpoonup", "rotate180"),
}

# Classes geradas por procedimento (não existem no HWRT): parênteses, "t" e "=" (dois traços "-" reais).
PROCEDURAL_CLASSES = ("(", ")", "t", "=")

JUNK = "<junk>"


def app_label(latex: str) -> str:
    return APP_LABELS.get(latex, latex)
