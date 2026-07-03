from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F
from PIL import Image
from torchvision import transforms

from worker.config import DEVICE, MODEL_PATH
from worker.model import ITEquipmentClassifier

_transform = transforms.Compose([
    transforms.Resize((128, 128)),
    transforms.ToTensor(),
    transforms.Normalize(mean=[0.485, 0.456, 0.406], std=[0.229, 0.224, 0.225]),
])

_model: ITEquipmentClassifier | None = None
_classes: list[str] | None = None


def load_model() -> tuple[ITEquipmentClassifier, list[str]]:
    global _model, _classes
    if _model is not None and _classes is not None:
        return _model, _classes

    checkpoint = torch.load(MODEL_PATH, map_location=DEVICE, weights_only=False)
    _model = ITEquipmentClassifier(num_classes=len(checkpoint["classes"]))
    _model.load_state_dict(checkpoint["model_state_dict"])
    _model.to(DEVICE)
    _model.eval()
    _classes = checkpoint["classes"]
    return _model, _classes


def preprocess_image(image_path: str | Path) -> torch.Tensor:
    image = Image.open(image_path).convert("RGB")
    return _transform(image).unsqueeze(0).to(DEVICE)


def preprocess_array(arr: np.ndarray) -> torch.Tensor:
    image = Image.fromarray(arr).convert("RGB")
    return _transform(image).unsqueeze(0).to(DEVICE)


@torch.no_grad()
def predict(image_path: str | Path) -> dict:
    model, classes = load_model()
    tensor = preprocess_image(image_path)
    logits = model(tensor)
    probs = F.softmax(logits, dim=1)
    top_prob, top_idx = probs.topk(1)
    return {
        "class": classes[top_idx.item()],
        "class_index": top_idx.item(),
        "confidence": round(top_prob.item(), 4),
    }


@torch.no_grad()
def predict_topk(image_path: str | Path, k: int = 3) -> list[dict]:
    model, classes = load_model()
    tensor = preprocess_image(image_path)
    logits = model(tensor)
    probs = F.softmax(logits, dim=1)
    top_probs, top_idxs = probs.topk(k)
    return [
        {"class": classes[idx.item()], "class_index": idx.item(), "confidence": round(prob.item(), 4)}
        for prob, idx in zip(top_probs.squeeze(0), top_idxs.squeeze(0))
    ]


@torch.no_grad()
def predict_from_array(arr: np.ndarray) -> tuple[int, str, float]:
    model, classes = load_model()
    tensor = preprocess_array(arr)
    logits = model(tensor)
    probs = F.softmax(logits, dim=1)
    top_prob, top_idx = probs.topk(1)
    return top_idx.item(), classes[top_idx.item()], round(top_prob.item(), 4)
