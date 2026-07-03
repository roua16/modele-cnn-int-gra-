"""Crée un modèle dummy valide sans dépendre du code du projet."""

import torch
import torch.nn as nn


class DummyITEquipmentClassifier(nn.Module):
    def __init__(self, num_classes=12):
        super().__init__()
        self.features = nn.Sequential(
            nn.Conv2d(3, 32, kernel_size=3, padding=1),
            nn.BatchNorm2d(32), nn.ReLU(inplace=True), nn.MaxPool2d(2, 2),
            nn.Conv2d(32, 64, kernel_size=3, padding=1),
            nn.BatchNorm2d(64), nn.ReLU(inplace=True), nn.MaxPool2d(2, 2),
            nn.Conv2d(64, 128, kernel_size=3, padding=1),
            nn.BatchNorm2d(128), nn.ReLU(inplace=True), nn.MaxPool2d(2, 2),
            nn.Conv2d(128, 256, kernel_size=3, padding=1),
            nn.BatchNorm2d(256), nn.ReLU(inplace=True), nn.MaxPool2d(2, 2),
        )
        self.classifier = nn.Sequential(
            nn.Flatten(),
            nn.Linear(256 * 8 * 8, 512), nn.ReLU(inplace=True), nn.Dropout(0.5),
            nn.Linear(512, 128), nn.ReLU(inplace=True), nn.Dropout(0.3),
            nn.Linear(128, num_classes),
        )

    def forward(self, x):
        x = self.features(x)
        x = self.classifier(x)
        return x


CLASSES = [
    "Webcam", "Telephone", "Server", "Scanner", "Router",
    "Printer", "Monitor", "Mobile_phone", "Laptop",
    "Keyboard", "Desktop_computer", "Computer_mouse",
]

if __name__ == "__main__":
    import sys
    out_path = sys.argv[1] if len(sys.argv) > 1 else "it_equipment_model.pth"
    model = DummyITEquipmentClassifier(num_classes=len(CLASSES))
    torch.save({"model_state_dict": model.state_dict(), "classes": CLASSES}, out_path)
    print(f"Modèle dummy créé : {out_path}")
