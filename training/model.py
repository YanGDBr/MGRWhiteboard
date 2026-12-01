"""Classificador de símbolos de dois ramos (imagem + trajetória) com embedding normalizado e cabeça de cosseno."""
import torch
import torch.nn.functional as F
from torch import nn


def _conv(cin, cout):
    return nn.Sequential(nn.Conv2d(cin, cout, 3, padding=1, bias=False), nn.BatchNorm2d(cout), nn.ReLU(inplace=True))


def _conv1d(cin, cout, k):
    return nn.Sequential(nn.Conv1d(cin, cout, k, padding=k // 2, bias=False), nn.BatchNorm1d(cout), nn.ReLU(inplace=True))


class SymbolNet(nn.Module):
    """
    width multiplica os canais (1 = modelo v2, 0,8 milhão de parâmetros). O embedding fica com 128
    posições em qualquer largura: é o contrato com o C# (NeuralSymbolClassifier.EmbeddingSize).
    """

    def __init__(self, num_classes: int, embedding: int = 128, width: float = 1.0):
        super().__init__()
        c = [int(round(n * width)) for n in (32, 64, 128, 192)]
        t = [int(round(n * width)) for n in (64, 128, 128)]
        hidden = int(round(256 * width))
        self.width = width
        self.image = nn.Sequential(
            _conv(1, c[0]), _conv(c[0], c[0]), nn.MaxPool2d(2),      # 24
            _conv(c[0], c[1]), _conv(c[1], c[1]), nn.MaxPool2d(2),   # 12
            _conv(c[1], c[2]), _conv(c[2], c[2]), nn.MaxPool2d(2),   # 6
            _conv(c[2], c[3]), nn.AdaptiveAvgPool2d(1), nn.Flatten())
        self.trajectory = nn.Sequential(_conv1d(5, t[0], 5), _conv1d(t[0], t[1], 5), _conv1d(t[1], t[2], 3))
        self.fuse = nn.Sequential(
            nn.Linear(c[3] + (2 * t[2]) + 3, hidden), nn.BatchNorm1d(hidden), nn.ReLU(inplace=True), nn.Dropout(0.2),
            nn.Linear(hidden, embedding))
        self.weight = nn.Parameter(torch.randn(num_classes, embedding) * 0.01)
        self.scale = nn.Parameter(torch.tensor(16.0))

    def embed(self, image, trajectory, extras):
        a = self.image(image)
        t = self.trajectory(trajectory.transpose(1, 2))
        t = torch.cat([t.mean(dim=2), t.amax(dim=2)], dim=1)
        return F.normalize(self.fuse(torch.cat([a, t, extras], dim=1)), dim=1)

    def forward(self, image, trajectory, extras):
        e = self.embed(image, trajectory, extras)
        logits = self.scale * e @ F.normalize(self.weight, dim=1).t()
        return logits, e
