"""Gera o modelo sintético usado nos testes do classificador C#. Execute com o Python do treino."""

import json
from pathlib import Path

import onnx
from onnx import TensorProto, helper


def make_model():
    inputs = [
        helper.make_tensor_value_info("image", TensorProto.FLOAT, ["N", 1, 48, 48]),
        helper.make_tensor_value_info("trajectory", TensorProto.FLOAT, ["N", 64, 5]),
        helper.make_tensor_value_info("extras", TensorProto.FLOAT, ["N", 3]),
    ]
    outputs = [
        helper.make_tensor_value_info("logits", TensorProto.FLOAT, ["N", 4]),
        helper.make_tensor_value_info("embedding", TensorProto.FLOAT, ["N", 128]),
    ]
    weights = [1, 0, 0, 0, 0, 2, 0, 0, 0, 0, 4, 0]
    constants = [
        helper.make_tensor("columns", TensorProto.INT64, [1], [1]),
        helper.make_tensor("start_channel", TensorProto.INT64, [], [4]),
        helper.make_tensor("aspect_column", TensorProto.INT64, [1], [0]),
        helper.make_tensor("pixel_scale", TensorProto.FLOAT, [], [0.25]),
        helper.make_tensor("weights", TensorProto.FLOAT, [3, 4], weights),
        helper.make_tensor("bias", TensorProto.FLOAT, [4], [0, 0, 0, -2]),
        helper.make_tensor("embedding_padding", TensorProto.INT64, [4], [0, 0, 0, 124]),
    ]
    # Logits: [pixels/4, 2*inícios_de_traço, 4*proporção, -2].
    nodes = [
        helper.make_node("Flatten", ["image"], ["pixels"], axis=1),
        helper.make_node("ReduceSum", ["pixels", "columns"], ["ink"], keepdims=1),
        helper.make_node("Mul", ["ink", "pixel_scale"], ["scaled_ink"]),
        helper.make_node("Gather", ["trajectory", "start_channel"], ["starts"], axis=2),
        helper.make_node("ReduceSum", ["starts", "columns"], ["stroke_count"], keepdims=1),
        helper.make_node("Gather", ["extras", "aspect_column"], ["aspect"], axis=1),
        helper.make_node("Concat", ["scaled_ink", "stroke_count", "aspect"], ["features"], axis=1),
        helper.make_node("MatMul", ["features", "weights"], ["scores"]),
        helper.make_node("Add", ["scores", "bias"], ["logits"]),
        helper.make_node("Pad", ["logits", "embedding_padding"], ["padded"]),
        helper.make_node("LpNormalization", ["padded"], ["embedding"], axis=1, p=2),
    ]
    graph = helper.make_graph(nodes, "tiny-symbol-classifier", inputs, outputs, constants)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 13)], ir_version=9)
    onnx.checker.check_model(model, full_check=True)
    return model


def main():
    output = Path(__file__).resolve().parent
    onnx.save_model(make_model(), output / "tiny-symbol-classifier.onnx")
    metadata = {
        "version": 1,
        "temperature": 2.0,
        "junkClass": 3,
        "classes": [
            {"latex": "x", "label": "x"},
            {"latex": r"\times", "label": "×"},
            {"latex": r"\to", "label": "→"},
            {"latex": "", "label": "junk"},
        ],
    }
    (output / "tiny-symbol-classifier.json").write_text(
        json.dumps(metadata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()
