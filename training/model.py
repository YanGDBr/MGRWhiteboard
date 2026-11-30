"""Classificador de símbolos de dois ramos (imagem + trajetória) com embedding normalizado e cabeça de cosseno."""
import torch
import torch.nn.functional as F
from torch import nn


def _conv(cin, cout):
    return nn.Sequential(nn.Conv2d(cin, cout, 3, padding=1, bias=False), nn.BatchNorm2d(cout), nn.ReLU(inplace=True))


def _conv1d(cin, cout, k):
    return nn.Sequential(nn.Conv1d(cin, cout, k, padding=k // 2, bias=False), nn.BatchNorm1d(cout), nn.ReLU(inplace=True))


class SymbolNet(nn.Module):
    def __init__(self, num_classes: int, embedding: int = 128):
        super().__init__()
        self.image = nn.Sequential(
            _conv(1, 32), _conv(32, 32), nn.MaxPool2d(2),      # 24
            _conv(32, 64), _conv(64, 64), nn.MaxPool2d(2),     # 12
            _conv(64, 128), _conv(128, 128), nn.MaxPool2d(2),  # 6
            _conv(128, 192), nn.AdaptiveAvgPool2d(1), nn.Flatten())
        self.trajectory = nn.Sequential(_conv1d(5, 64, 5), _conv1d(64, 128, 5), _conv1d(128, 128, 3))
        self.fuse = nn.Sequential(
            nn.Linear(192 + 256 + 3, 256), nn.BatchNorm1d(256), nn.ReLU(inplace=True), nn.Dropout(0.2),
            nn.Linear(256, embedding))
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
