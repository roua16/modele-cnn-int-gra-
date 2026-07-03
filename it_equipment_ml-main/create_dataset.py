import shutil
from pathlib import Path

CLASSES = [
    "Webcam", "Telephone", "Server", "Scanner", "Router",
    "Printer", "Monitor", "Mobile_phone", "Laptop",
    "Keyboard", "Desktop_computer", "Computer_mouse",
]

output = Path("augmented_dataset")
output.mkdir(exist_ok=True)

for cls in CLASSES:
    (output / cls).mkdir(exist_ok=True)

print(f"Dossier '{output}' créé avec {len(CLASSES)} classes.")
print("Ajoute des images (jpg/png) dans chaque sous-dossier, puis exécute le notebook.")
