import zipfile
from pathlib import Path

import torch
import torch.nn as nn
import torch.nn.functional as F
from PIL import Image
from torch.utils.data import DataLoader, Dataset
from torchvision import transforms

ZIP_PATH = Path("augmented_dataset.zip")
EXTRACT_DIR = Path("augmented_dataset")
MODEL_OUT = Path("worker") / "it_equipment_model.pth"
BATCH_SIZE = 32
EPOCHS = 30
DEVICE = torch.device("cuda" if torch.cuda.is_available() else "cpu")
print(f"Device: {DEVICE}")

# 1. Extract dataset
if not EXTRACT_DIR.exists():
    print("Extraction du dataset...")
    with zipfile.ZipFile(ZIP_PATH, "r") as zf:
        zf.extractall(".")
    print("Extraction terminée.")

class_dirs = sorted([d for d in EXTRACT_DIR.iterdir() if d.is_dir()])
classes = [d.name for d in class_dirs]
print(f"{len(classes)} classes: {classes}")

# 2. Dataset
class ITEquipmentDataset(Dataset):
    def __init__(self, root_dir, classes, transform=None):
        self.samples = []
        self.classes = classes
        self.class_to_idx = {cls: i for i, cls in enumerate(classes)}
        self.transform = transform
        exts = {".jpg", ".jpeg", ".png", ".bmp", ".tiff"}
        for cls in classes:
            cls_path = Path(root_dir) / cls
            for f in sorted(cls_path.iterdir()):
                if f.suffix.lower() in exts:
                    self.samples.append((str(f), self.class_to_idx[cls]))

    def __len__(self):
        return len(self.samples)

    def __getitem__(self, idx):
        path, label = self.samples[idx]
        img = Image.open(path).convert("RGB")
        if self.transform:
            img = self.transform(img)
        return img, label

train_transform = transforms.Compose([
    transforms.Resize((128, 128)),
    transforms.RandomHorizontalFlip(p=0.3),
    transforms.RandomRotation(10),
    transforms.ColorJitter(brightness=0.1, contrast=0.1),
    transforms.ToTensor(),
    transforms.Normalize(mean=[0.485, 0.456, 0.406], std=[0.229, 0.224, 0.225]),
])

val_transform = transforms.Compose([
    transforms.Resize((128, 128)),
    transforms.ToTensor(),
    transforms.Normalize(mean=[0.485, 0.456, 0.406], std=[0.229, 0.224, 0.225]),
])

full_dataset = ITEquipmentDataset(EXTRACT_DIR, classes, transform=train_transform)
train_size = int(0.8 * len(full_dataset))
val_size = len(full_dataset) - train_size
train_dataset, val_dataset = torch.utils.data.random_split(
    full_dataset, [train_size, val_size],
    generator=torch.Generator().manual_seed(42),
)
train_dataset.dataset.transform = train_transform
val_dataset.dataset.transform = val_transform

train_loader = DataLoader(train_dataset, batch_size=BATCH_SIZE, shuffle=True, num_workers=0)
val_loader = DataLoader(val_dataset, batch_size=BATCH_SIZE, shuffle=False, num_workers=0)
print(f"Train: {len(train_dataset)} | Val: {len(val_dataset)}")

# 3. Model
class ITEquipmentClassifier(nn.Module):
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

model = ITEquipmentClassifier(num_classes=len(classes)).to(DEVICE)
criterion = nn.CrossEntropyLoss()
optimizer = torch.optim.Adam(model.parameters(), lr=1e-3)
scheduler = torch.optim.lr_scheduler.ReduceLROnPlateau(optimizer, mode="min", factor=0.5, patience=3)
print(f"Modèle créé. Paramètres: {sum(p.numel() for p in model.parameters()):,}")

# 4. Training
best_val_loss = float("inf")
for epoch in range(1, EPOCHS + 1):
    model.train()
    train_loss, correct, total = 0.0, 0, 0
    for images, labels in train_loader:
        images, labels = images.to(DEVICE), labels.to(DEVICE)
        optimizer.zero_grad()
        outputs = model(images)
        loss = criterion(outputs, labels)
        loss.backward()
        optimizer.step()
        train_loss += loss.item() * images.size(0)
        _, predicted = outputs.max(1)
        total += labels.size(0)
        correct += predicted.eq(labels).sum().item()
    epoch_train_loss = train_loss / total
    epoch_train_acc = 100.0 * correct / total

    model.eval()
    val_loss, val_correct, val_total = 0.0, 0, 0
    with torch.no_grad():
        for images, labels in val_loader:
            images, labels = images.to(DEVICE), labels.to(DEVICE)
            outputs = model(images)
            loss = criterion(outputs, labels)
            val_loss += loss.item() * images.size(0)
            _, predicted = outputs.max(1)
            val_total += labels.size(0)
            val_correct += predicted.eq(labels).sum().item()
    epoch_val_loss = val_loss / val_total
    epoch_val_acc = 100.0 * val_correct / val_total

    scheduler.step(epoch_val_loss)
    lr = optimizer.param_groups[0]["lr"]

    if epoch_val_loss < best_val_loss:
        best_val_loss = epoch_val_loss
        torch.save({"model_state_dict": model.state_dict(), "classes": classes}, str(MODEL_OUT))
        print(f"  Epoch {epoch:2d}/{EPOCHS} | Train Loss: {epoch_train_loss:.4f} Acc: {epoch_train_acc:.2f}% | Val Loss: {epoch_val_loss:.4f} Acc: {epoch_val_acc:.2f}% | LR: {lr:.2e} | ** Meilleur modèle sauvegardé **")
    else:
        print(f"  Epoch {epoch:2d}/{EPOCHS} | Train Loss: {epoch_train_loss:.4f} Acc: {epoch_train_acc:.2f}% | Val Loss: {epoch_val_loss:.4f} Acc: {epoch_val_acc:.2f}% | LR: {lr:.2e}")

# 5. Copy to inference_api
import shutil
dst = Path("inference_api") / "it_equipment_model.pth"
shutil.copy2(str(MODEL_OUT), str(dst))
print(f"\nTerminé ! Modèle sauvegardé dans {MODEL_OUT} et copié dans {dst}")
print("Tu peux maintenant tester l'API avec curl.exe -X POST -F 'file=@image.jpg' http://localhost:3000/predict")
