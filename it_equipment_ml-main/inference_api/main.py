import time
from pathlib import Path

import torch
import torch.nn.functional as F
from fastapi import FastAPI, File, UploadFile, HTTPException
from fastapi.middleware.cors import CORSMiddleware
from PIL import Image
from pydantic import BaseModel
from torchvision import transforms

from model import ITEquipmentClassifier

app = FastAPI(title="IT Equipment CNN Inference")

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_methods=["*"],
    allow_headers=["*"],
)

MODEL_PATH = Path(__file__).resolve().parent / "it_equipment_model.pth"
DEVICE = torch.device("cuda" if torch.cuda.is_available() else "cpu")

_transform = transforms.Compose([
    transforms.Resize((128, 128)),
    transforms.ToTensor(),
    transforms.Normalize(mean=[0.485, 0.456, 0.406], std=[0.229, 0.224, 0.225]),
])

_model: ITEquipmentClassifier | None = None
_classes: list[str] | None = None


class PredictionResult(BaseModel):
    label: str
    confidence: float


class ClassificationResponse(BaseModel):
    predictions: list[PredictionResult]
    processingTimeMs: int
    success: bool
    error: str | None = None


@app.on_event("startup")
def load_model():
    global _model, _classes
    if not MODEL_PATH.exists():
        print(f"Model file not found at {MODEL_PATH}", file=__import__("sys").stderr)
        return
    checkpoint = torch.load(MODEL_PATH, map_location=DEVICE, weights_only=False)
    _model = ITEquipmentClassifier(num_classes=len(checkpoint["classes"]))
    _model.load_state_dict(checkpoint["model_state_dict"])
    _model.to(DEVICE)
    _model.eval()
    _classes = checkpoint["classes"]
    print(f"Model loaded: {len(_classes)} classes, device={DEVICE}")


@app.get("/health")
async def health():
    if _model is None:
        raise HTTPException(503, "Model not loaded")
    return {"status": "ok"}


@app.post("/predict", response_model=ClassificationResponse)
async def predict(file: UploadFile = File(...)):
    if _model is None:
        return ClassificationResponse(
            predictions=[], processingTimeMs=0, success=False,
            error="Model not loaded. Train first with the notebook.",
        )

    start = time.time()
    try:
        image = Image.open(file.file).convert("RGB")
        tensor = _transform(image).unsqueeze(0).to(DEVICE)

        with torch.no_grad():
            logits = _model(tensor)
            probs = F.softmax(logits, dim=1).squeeze(0)

        top_probs, top_idxs = probs.topk(len(_classes))
        elapsed = int((time.time() - start) * 1000)

        predictions = [
            PredictionResult(label=_classes[idx.item()], confidence=round(prob.item(), 4))
            for prob, idx in zip(top_probs, top_idxs)
        ]

        return ClassificationResponse(
            predictions=predictions,
            processingTimeMs=elapsed,
            success=True,
        )
    except Exception as e:
        elapsed = int((time.time() - start) * 1000)
        return ClassificationResponse(
            predictions=[], processingTimeMs=elapsed,
            success=False, error=str(e),
        )


if __name__ == "__main__":
    import uvicorn
    uvicorn.run(app, host="0.0.0.0", port=3000)
