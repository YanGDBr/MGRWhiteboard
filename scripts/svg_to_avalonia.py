"""Gera as geometrias dos ícones SVG para o Avalonia."""

from decimal import Decimal
from pathlib import Path
import re
import xml.etree.ElementTree as ET


SVG_NS = "http://www.w3.org/2000/svg"
AVALONIA_NS = "https://github.com/avaloniaui"
XAML_NS = "http://schemas.microsoft.com/winfx/2006/xaml"

NUMBER = re.compile(r"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?")
SEPARATORS = re.compile(r"[\t\n\r ,]*")
ARGUMENT_COUNTS = {
    "M": 2, "L": 2, "H": 1, "V": 1, "C": 6,
    "S": 4, "Q": 4, "T": 2, "A": 7, "Z": 0,
}


def format_segment(command, *values):
    numbers = (format(value.normalize(), "f") if value else "0" for value in values)
    return " ".join((command, *numbers))


def arc_to(rx, ry, x, y):
    return format_segment("A", rx, ry, Decimal(0), Decimal(0), Decimal(1), x, y)


def read_path_segments(data):
    offset = 0
    command = None
    while True:
        offset = SEPARATORS.match(data, offset).end()
        if offset == len(data):
            return

        if data[offset].upper() in ARGUMENT_COUNTS:
            command = data[offset]
            offset += 1
        if command is None:
            raise ValueError(f"Comando de caminho SVG esperado na posição {offset}.")

        kind = command.upper()
        values = []
        for index in range(ARGUMENT_COUNTS[kind]):
            offset = SEPARATORS.match(data, offset).end()
            if kind == "A" and index in (3, 4):
                # Os dois indicadores do arco podem vir juntos e colados ao destino.
                flag = data[offset:offset + 1]
                if flag not in ("0", "1"):
                    raise ValueError(f"Indicador de arco SVG inválido na posição {offset}.")
                values.append(Decimal(flag))
                offset += 1
            else:
                number = NUMBER.match(data, offset)
                if number is None:
                    raise ValueError(f"Número de caminho SVG esperado na posição {offset}.")
                values.append(Decimal(number[0]))
                offset = number.end()

        yield command, values
        if kind == "M":
            command = "l" if command.islower() else "L"
        elif kind == "Z":
            command = None


def normalize_path(data):
    current = start = (Decimal(0), Decimal(0))
    previous_curve = None
    previous_control = current
    segments = []

    for command, values in read_path_segments(data):
        kind = command.upper()
        if not segments and kind != "M":
            raise ValueError("O caminho SVG deve começar com M ou m.")

        if kind == "Z":
            current = start
            previous_curve = None
            segments.append("Z")
            continue

        if kind in ("H", "V"):
            axis = 0 if kind == "H" else 1
            coordinate = values[0] + current[axis] if command.islower() else values[0]
            values = [coordinate, current[1]] if axis == 0 else [current[0], coordinate]
            kind = "L"
        elif command.islower():
            # No arco, apenas o ponto final é relativo.
            first_coordinate = 5 if kind == "A" else 0
            for index in range(first_coordinate, len(values), 2):
                values[index] += current[0]
                values[index + 1] += current[1]

        end = (values[-2], values[-1])
        if kind in ("S", "T"):
            kind = "C" if kind == "S" else "Q"
            control = current
            if previous_curve == kind:
                control = (2 * current[0] - previous_control[0],
                           2 * current[1] - previous_control[1])
            values[:0] = control

        previous_curve = None
        if kind in ("C", "Q"):
            previous_curve = kind
            previous_control = (values[-4], values[-3])
        elif kind == "M":
            start = end
        elif kind == "A":
            if end == current:
                continue
            if not values[0] or not values[1]:
                kind, values = "L", list(end)
            else:
                values[0], values[1] = abs(values[0]), abs(values[1])

        segments.append(format_segment(kind, *values))
        current = end

    return " ".join(segments)


def read_numbers(data):
    if not SEPARATORS.fullmatch(NUMBER.sub("", data)):
        raise ValueError(f"Lista de coordenadas SVG inválida: {data!r}.")
    return [Decimal(number[0]) for number in NUMBER.finditer(data)]


def element_path(element):
    if "transform" in element.attrib:
        raise ValueError("O ícone SVG usa uma transformação fora do padrão do projeto.")

    tag = element.tag.removeprefix(f"{{{SVG_NS}}}")
    attr = element.attrib
    if tag == "path":
        return normalize_path(attr["d"])
    if tag == "line":
        x1, y1, x2, y2 = (Decimal(attr.get(name, "0")) for name in ("x1", "y1", "x2", "y2"))
        return f"{format_segment('M', x1, y1)} {format_segment('L', x2, y2)}"
    if tag == "polyline":
        points = read_numbers(attr["points"])
        if len(points) % 2:
            raise ValueError("A linha poligonal SVG deve conter pares de coordenadas.")
        return " ".join(format_segment("M" if index == 0 else "L", x, y)
                        for index, (x, y) in enumerate(zip(points[::2], points[1::2])))
    if tag in ("circle", "ellipse"):
        cx, cy = (Decimal(attr.get(name, "0")) for name in ("cx", "cy"))
        if tag == "circle":
            rx = ry = Decimal(attr.get("r", "0"))
        else:
            rx = Decimal(attr.get("rx", "0"))
            ry = Decimal(attr.get("ry", "0"))
        if rx <= 0 or ry <= 0:
            return ""
        left, right = cx - rx, cx + rx
        return " ".join((format_segment("M", right, cy), arc_to(rx, ry, left, cy),
                         arc_to(rx, ry, right, cy), "Z"))
    if tag == "rect":
        return rectangle_path(attr)
    raise ValueError(f"Elemento SVG não suportado: {tag}.")


def rectangle_path(attr):
    x, y, width, height = (Decimal(attr.get(name, "0")) for name in ("x", "y", "width", "height"))
    if width <= 0 or height <= 0:
        return ""
    rx = min(Decimal(attr.get("rx", attr.get("ry", "0"))), width / 2)
    ry = min(Decimal(attr.get("ry", attr.get("rx", "0"))), height / 2)
    right, bottom = x + width, y + height
    if rx <= 0 or ry <= 0:
        return " ".join((format_segment("M", x, y), format_segment("H", right),
                         format_segment("V", bottom), format_segment("H", x), "Z"))

    return " ".join((
        format_segment("M", x + rx, y),
        format_segment("H", right - rx), arc_to(rx, ry, right, y + ry),
        format_segment("V", bottom - ry), arc_to(rx, ry, right - rx, bottom),
        format_segment("H", x + rx), arc_to(rx, ry, x, bottom - ry),
        format_segment("V", y + ry), arc_to(rx, ry, x + rx, y),
        "Z",
    ))


def main():
    repository = Path(__file__).resolve().parents[1]
    sources = sorted((repository / "assets" / "icons").glob("*.svg"))
    if not sources:
        raise SystemExit("Nenhum ícone SVG encontrado em assets/icons.")

    ET.register_namespace("", AVALONIA_NS)
    ET.register_namespace("x", XAML_NS)
    dictionary = ET.Element(f"{{{AVALONIA_NS}}}ResourceDictionary")
    dictionary.append(ET.Comment(" Gerado por scripts/svg_to_avalonia.py. "))
    keys = set()
    for source in sources:
        key = "Icon." + "".join(part[:1].upper() + part[1:] for part in source.stem.split("-"))
        try:
            root = ET.parse(source).getroot()
            if (root.tag != f"{{{SVG_NS}}}svg" or "transform" in root.attrib
                    or read_numbers(root.get("viewBox", "")) != [0, 0, 24, 24]):
                raise ValueError("Esperado SVG com viewBox 0 0 24 24 e sem transformação na raiz.")
            if key in keys:
                raise ValueError(f"Chave de recurso duplicada: {key}.")
            geometry = " ".join(filter(None, map(element_path, root)))
            if not geometry:
                raise ValueError("O ícone SVG não contém geometria.")
        except (ArithmeticError, ET.ParseError, KeyError, ValueError) as error:
            raise SystemExit(f"{source.name}: {error}") from error

        keys.add(key)
        resource = ET.SubElement(dictionary, f"{{{AVALONIA_NS}}}StreamGeometry", {f"{{{XAML_NS}}}Key": key})
        resource.text = geometry

    destination = repository / "src" / "MGR.App" / "Assets" / "Icons.axaml"
    destination.parent.mkdir(parents=True, exist_ok=True)
    ET.indent(dictionary, space="  ")
    destination.write_text(ET.tostring(dictionary, encoding="unicode") + "\n", encoding="utf-8")
    print(f"{len(keys)} ícones gerados em {destination.relative_to(repository)}.")


if __name__ == "__main__":
    main()
